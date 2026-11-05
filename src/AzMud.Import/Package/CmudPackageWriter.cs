using System.Globalization;
using System.Security;
using AzMud.Core.Model;
using AzMud.Import.Cmud;
using Microsoft.Data.Sqlite;

namespace AzMud.Import.Package;

/// <summary>Outcome of <see cref="CmudPackageWriter.Write"/>.</summary>
public sealed class PackageWriteResult
{
    internal PackageWriteResult(string path, int rowCount, IReadOnlyList<ImportWarning> warnings)
    {
        Path = path;
        RowCount = rowCount;
        Warnings = warnings;
    }

    /// <summary>The written file.</summary>
    public string Path { get; }

    /// <summary>Number of <c>settings</c> rows written.</summary>
    public int RowCount { get; }

    /// <summary>Things that could not be encoded exactly.</summary>
    public IReadOnlyList<ImportWarning> Warnings { get; }
}

/// <summary>
/// Writes a <see cref="Profile"/> (plus its attached <see cref="CmudProfileData"/>) as a cMUD 3.x package: SQLite 3 with the
/// exact <c>settings</c>/<c>config</c>/<c>desc</c>/<c>views</c> schema and encodings of docs/formats/cmud-package-pkg.md.
/// Rows imported from a package are written back with their original ids and unmodelled columns.
/// The file is written to a temporary file and renamed into place.
/// </summary>
public static class CmudPackageWriter
{
    /// <summary>The schema cMUD 3.x writes (taken verbatim from sample packages).</summary>
    internal static readonly string[] Schema =
    [
        "CREATE TABLE config (pid INTEGER PRIMARY KEY, id INTEGER, parent INTEGER, valint INTEGER, valstr TEXT)",
        "CREATE INDEX configid ON config (id, parent)",
        "CREATE TABLE settings (id INTEGER PRIMARY KEY, kind INTEGER, subkind INTEGER, valkind INTEGER, parent INTEGER, owner INTEGER, pkgid INTEGER, enabled INTEGER, priority INTEGER, flag INTEGER, opt INTEGER, state INTEGER, userint INTEGER, name TEXT, idname VARCHAR(64), val TEXT, userval TEXT, comment TEXT, options TEXT)",
        "CREATE TABLE views (id INTEGER PRIMARY KEY, curid INTEGER, root INTEGER, hint VARCHAR(255), caption VARCHAR(255), filter VARCHAR(255), kindfilter VARCHAR(255), filterfield INTEGER, flags INTEGER, pkgview INTEGER, pkg INTEGER)",
        "CREATE TABLE desc (id INTEGER PRIMARY KEY, pkgid INTEGER, flags INTEGER, name VARCHAR(255), version VARCHAR(64), desc TEXT)",
        "CREATE INDEX settingname ON settings (kind, idname, parent)",
        "CREATE INDEX settingclass ON settings (parent)",
        "CREATE INDEX settingpkg ON settings (pkgid)",
        "CREATE INDEX settingid ON settings (idname)",
    ];

    /// <summary>Writes <paramref name="profile"/> to <paramref name="path"/> (overwriting it).</summary>
    public static PackageWriteResult Write(Profile profile, string path, CmudExportOptions? options = null)
    {
        options ??= CmudExportOptions.Default;
        var warnings = new ImportWarningList();
        var data = profile.TryGetCmudData() ?? new CmudProfileData();
        var rows = BuildRows(profile, data, options, warnings);

        var full = System.IO.Path.GetFullPath(path);
        var dir = System.IO.Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(dir);
        var temp = System.IO.Path.Combine(dir, $".{System.IO.Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var conn = SqliteFiles.OpenCreate(temp))
            {
                Exec(conn, "PRAGMA page_size=1024");
                Exec(conn, "PRAGMA encoding='UTF-8'");
                using var tx = conn.BeginTransaction();
                foreach (var s in Schema) Exec(conn, s, tx);
                InsertSettings(conn, tx, rows);
                InsertConfig(conn, tx, BuildConfig(profile, data));
                InsertViews(conn, tx, data.Views);
                // A package imported without a desc row (e.g. cMUD's "untitled" session) is written back without one.
                var importedWithoutDesc = data.Package is null && data.Items.Values.Any(e => e.PackageRow is not null);
                if (!importedWithoutDesc) InsertDesc(conn, tx, BuildDesc(profile, data, options));
                tx.Commit();
            }
            File.Move(temp, full, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
        return new PackageWriteResult(full, rows.Count, warnings);
    }

    // ================================================================= planning

    private sealed class Node
    {
        public required object Source;
        public SettingExtras? Ex;
        public Node? Container;   // null = top level (parent 1048575)
        public Node? Owner;       // trigger for condition rows
        public long? PreferredId;
        public long Id;
        public bool IsObject;
        public bool IsPrimary;
        public int TriggerPriority;
        public int StateIndex;    // condition rows: 0 = the trigger's second state
    }

    internal static List<CmudRow> BuildRows(Profile profile, CmudProfileData data, CmudExportOptions options, ImportWarningList w)
    {
        var builder = new CmudRowBuilder(options, w);
        var nodes = new List<Node>();
        var folderNodes = new Dictionary<string, Node>(StringComparer.Ordinal);
        var root = profile.Root;

        static bool IsObjectFolder(SettingItem s) => s is ClassFolder { IsObject: true };

        var saved = root.Children.Where(c => !c.Transient).ToList(); // "not saved" settings are skipped
        var folderIds = root.Descendants().OfType<ClassFolder>().Where(f => !f.IsEffectivelyTransient).Select(f => f.Id)
            .ToHashSet(StringComparer.Ordinal);
        bool AtRoot(string? parentId) => parentId is null || !folderIds.Contains(parentId);
        var rootEx = data.Get(root);
        var needPrimary = saved.Any(c => !IsObjectFolder(c)) || rootEx?.PackageRow?.KindCode == CmudKind.Object ||
                          root.ObjectType != ClassObjectType.Class || !saved.Any(IsObjectFolder) ||
                          data.Unsupported.Any(u => AtRoot(u.ParentId));

        Node? primary = null;
        if (needPrimary)
        {
            primary = new Node
            {
                Source = root, Ex = rootEx, IsObject = true, IsPrimary = true,
                PreferredId = rootEx?.PackageRow?.KindCode == CmudKind.Object ? rootEx.PackageRow.Id : 0,
            };
            nodes.Add(primary);
            folderNodes[root.Id] = primary;
        }

        void AddFolderContents(ClassFolder folder, Node? container)
        {
            foreach (var child in folder.Children)
            {
                if (child.Transient) continue;
                var ex = data.Get(child);
                var top = folder.IsRoot && IsObjectFolder(child);
                var node = new Node
                {
                    Source = child, Ex = ex, Container = top ? null : container, IsObject = top,
                    PreferredId = ex?.PackageRow?.Id, TriggerPriority = child.Priority,
                };
                if (!folder.IsRoot && IsObjectFolder(child) && child is ClassFolder nested)
                    w.Warn(ImportWarningCodes.NotRepresentable, $"module folder '{nested.FullPath}' is not at the top level; written as a class folder.");
                nodes.Add(node);
                if (child is ClassFolder cf)
                {
                    folderNodes[cf.Id] = node;
                    AddFolderContents(cf, node);
                }
                else if (child is Trigger t)
                    for (var i = 0; i < t.Conditions.Count; i++)
                    {
                        var cex = ex?.GetCondition(i);
                        nodes.Add(new Node
                        {
                            Source = t.Conditions[i], Ex = cex, Container = container, Owner = node,
                            PreferredId = cex?.PackageRow?.Id, TriggerPriority = t.Priority, StateIndex = i,
                        });
                    }
            }
        }
        AddFolderContents(root, primary);

        Node? ContainerFor(string? parentId, string what)
        {
            if (parentId is not null && folderNodes.TryGetValue(parentId, out var n)) return n;
            if (parentId is not null && parentId != root.Id)
                w.Warn(ImportWarningCodes.OrphanRow, $"{what}: containing class no longer exists; written at the top of the package.");
            return primary;
        }
        foreach (var u in data.Unsupported)
            nodes.Add(new Node { Source = u, Container = ContainerFor(u.ParentId, $"{u.Kind} '{u.Row.Name}'"), PreferredId = u.Row.Id });

        // Ids: keep original ids where they are unique, then allocate the rest sequentially.
        var used = new HashSet<long>();
        foreach (var n in nodes)
            if (n.PreferredId is { } p && p >= 0 && p != CmudRow.NoParent && used.Add(p)) n.Id = p;
            else n.PreferredId = null;
        long next = used.Count == 0 ? 0 : used.Max() + 1;
        foreach (var n in nodes.Where(n => n.PreferredId is null))
        {
            while (used.Contains(next)) next++;
            n.Id = next;
            used.Add(next++);
        }

        long PkgIdOf(Node n)
        {
            var c = n;
            while (c is not null && !c.IsObject) c = c.Container;
            return c?.Id ?? 0;
        }

        var rows = new List<CmudRow>();
        foreach (var n in nodes)
        {
            var container = n.Container is null ? CmudInt.Of(CmudRow.NoParent) : CmudInt.Of(n.Container.Id);
            // A trigger state's parent is its trigger and its owner the trigger's class (cMUD 3.34); other rows own themselves.
            var parent = n.Owner is not null ? CmudInt.Of(n.Owner.Id) : container;
            var owner = container;
            var ctx = new RowContext(n.Id, parent, owner, CmudInt.Of(PkgIdOf(n)));
            CmudRow? row = n.Source switch
            {
                ClassFolder f when n.IsPrimary => builder.BuildObject(f, n.Ex, ctx, profile),
                ClassFolder f when n.IsObject => builder.BuildObject(f, n.Ex, ctx, null),
                ClassFolder f => builder.BuildClass(f, n.Ex, ctx),
                SettingItem s => builder.BuildLeaf(s, n.Ex, ctx),
                TriggerCondition c => builder.BuildCondition(c, n.Ex, ctx, n.TriggerPriority, n.StateIndex),
                PreservedSetting p => CmudRowBuilder.BuildPreserved(p, ctx),
                _ => null,
            };
            if (row is not null) rows.Add(row);
        }
        rows.Sort((a, b) => a.Id.CompareTo(b.Id));
        return rows;
    }

    // ================================================================= other tables

    internal static List<CmudConfigEntry> BuildConfig(Profile profile, CmudProfileData data)
    {
        var config = data.Config.Select(c => c.Clone()).ToList();
        long NextPid() => config.Count == 0 ? 1 : config.Max(c => c.Pid) + 1;
        if (!config.Any(c => c.PreferenceId.Value == ConfigIds.FormatVersion && c.Parent.Or(0) == 0))
            config.Insert(0, new CmudConfigEntry
            {
                Pid = NextPid(), PreferenceId = CmudInt.Of(ConfigIds.FormatVersion), Parent = CmudInt.Null, ValInt = CmudInt.Of(3),
            });

        void SetString(int prefId, string? value, Func<string, string, bool> same)
        {
            var existing = config.FirstOrDefault(c => c.PreferenceId.Value == prefId && c.Parent.Or(0) == 0);
            if (string.IsNullOrEmpty(value))
            {
                if (existing is not null && !string.IsNullOrEmpty(existing.ValStr)) config.Remove(existing);
                return;
            }
            if (existing is null)
                config.Add(new CmudConfigEntry { Pid = NextPid(), PreferenceId = CmudInt.Of(prefId), Parent = CmudInt.Of(0), ValInt = CmudInt.Null, ValStr = value });
            else if (existing.ValStr is null || !same(existing.ValStr, value)) existing.ValStr = value;
        }

        void SetInt(int prefId, long? value)
        {
            var existing = config.FirstOrDefault(c => c.PreferenceId.Value == prefId && c.Parent.Or(0) == 0);
            if (value is null)
            {
                if (existing is not null) config.Remove(existing);
                return;
            }
            if (existing is null)
                config.Add(new CmudConfigEntry { Pid = NextPid(), PreferenceId = CmudInt.Of(prefId), Parent = CmudInt.Of(0), ValInt = CmudInt.Of(value.Value) });
            else if (existing.ValInt.Or(0) != value) existing.ValInt = CmudInt.Of(value.Value);
        }

        var map = profile.MapFile;
        if (map is not null && System.IO.Path.IsPathRooted(map)) map = System.IO.Path.GetFileName(map);
        SetString(ConfigIds.MapFile, map, (a, b) =>
            string.Equals(System.IO.Path.GetFileName(a), System.IO.Path.GetFileName(b), StringComparison.OrdinalIgnoreCase));
        SetString(ConfigIds.Character, profile.Character, string.Equals);
        SetString(ConfigIds.Icon, profile.SessionIcon, string.Equals);

        // MUD colour-code translation (Aardwolf @-codes).
        var cc = profile.ColorCodes;
        var hadCodes = config.Any(c => c.PreferenceId.Value is >= ConfigIds.ColorCodeFirst and < ConfigIds.ColorCodeFirst + 15 && c.Parent.Or(0) == 0);
        if (!cc.IsDefault || hadCodes)
        {
            var codes = cc.EffectiveCodes;
            for (var i = 0; i < 15; i++) SetString(ConfigIds.ColorCodeFirst + i, i < codes.Count ? codes[i] : null, string.Equals);
            SetString(ConfigIds.ColorCodePrefix, cc.Prefix, string.Equals);
        }
        var enabledRow = config.FirstOrDefault(c => c.PreferenceId.Value == ConfigIds.ColorCodeEnabled && c.Parent.Or(0) == 0);
        if (cc.Enabled || (enabledRow is not null && enabledRow.ValInt.Or(0) != 0)) SetInt(ConfigIds.ColorCodeEnabled, cc.Enabled ? 1 : 0);
        return config;
    }

    internal static CmudPackageInfo BuildDesc(Profile profile, CmudProfileData data, CmudExportOptions options)
    {
        var info = data.Package?.Clone() ?? new CmudPackageInfo
        {
            RowId = 0, PkgId = CmudInt.Of(0), Flags = CmudInt.Of(0), Version = "",
            MinVersion = options.DefaultVersionRange.Min, MaxVersion = options.DefaultVersionRange.Max,
        };
        if (string.IsNullOrEmpty(info.Name)) info.Name = profile.Name;
        var current = info.RawDesc is null ? null : CmudPackageReader.ParseDesc(new Dictionary<string, object?> { ["desc"] = info.RawDesc });
        if (current is null || current.Description != info.Description || current.MinVersion != info.MinVersion ||
            current.MaxVersion != info.MaxVersion)
        {
            var s = "";
            if (!string.IsNullOrEmpty(info.Description)) s += $"<desc>{SecurityElement.Escape(info.Description)}</desc>";
            if (info.MinVersion is { } min) s += $"<minvers>{min.ToString(CultureInfo.InvariantCulture)}</minvers>";
            if (info.MaxVersion is { } max) s += $"<maxvers>{max.ToString(CultureInfo.InvariantCulture)}</maxvers>";
            info.RawDesc = s;
        }
        return info;
    }

    // ================================================================= SQL

    private static void Exec(SqliteConnection c, string sql, SqliteTransaction? tx = null)
    {
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static void InsertSettings(SqliteConnection c, SqliteTransaction tx, List<CmudRow> rows)
    {
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        var cols = CmudRow.ColumnNames;
        cmd.CommandText = $"INSERT INTO settings ({string.Join(",", cols)}) VALUES ({string.Join(",", cols.Select((_, i) => "$p" + i))})";
        var ps = cols.Select((_, i) => cmd.Parameters.Add(new SqliteParameter("$p" + i, null))).ToArray();
        foreach (var r in rows)
        {
            var v = r.ToDbValues();
            for (var i = 0; i < v.Length; i++) ps[i].Value = v[i];
            cmd.ExecuteNonQuery();
        }
    }

    private static void InsertConfig(SqliteConnection c, SqliteTransaction tx, List<CmudConfigEntry> config)
    {
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO config (pid, id, parent, valint, valstr) VALUES ($a,$b,$c,$d,$e)";
        var a = cmd.Parameters.Add(new SqliteParameter("$a", null));
        var b = cmd.Parameters.Add(new SqliteParameter("$b", null));
        var cc = cmd.Parameters.Add(new SqliteParameter("$c", null));
        var d = cmd.Parameters.Add(new SqliteParameter("$d", null));
        var e = cmd.Parameters.Add(new SqliteParameter("$e", null));
        foreach (var r in config)
        {
            a.Value = r.Pid;
            b.Value = r.PreferenceId.ToDb();
            cc.Value = r.Parent.ToDb();
            d.Value = r.ValInt.ToDb();
            e.Value = (object?)r.ValStr ?? DBNull.Value;
            cmd.ExecuteNonQuery();
        }
    }

    private static void InsertViews(SqliteConnection c, SqliteTransaction tx, List<CmudViewRow> views)
    {
        foreach (var v in views)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO views (id, curid, root, hint, caption, filter, kindfilter, filterfield, flags, pkgview, pkg) " +
                              "VALUES ($a,$b,$c,$d,$e,$f,$g,$h,$i,$j,$k)";
            cmd.Parameters.AddWithValue("$a", v.Id);
            cmd.Parameters.AddWithValue("$b", v.CurId.ToDb());
            cmd.Parameters.AddWithValue("$c", v.Root.ToDb());
            cmd.Parameters.AddWithValue("$d", (object?)v.Hint ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$e", (object?)v.Caption ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$f", (object?)v.Filter ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$g", (object?)v.KindFilter ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$h", v.FilterField.ToDb());
            cmd.Parameters.AddWithValue("$i", v.Flags.ToDb());
            cmd.Parameters.AddWithValue("$j", v.PkgView.ToDb());
            cmd.Parameters.AddWithValue("$k", v.Pkg.ToDb());
            cmd.ExecuteNonQuery();
        }
    }

    private static void InsertDesc(SqliteConnection c, SqliteTransaction tx, CmudPackageInfo d)
    {
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO desc (id, pkgid, flags, name, version, desc) VALUES ($a,$b,$c,$d,$e,$f)";
        cmd.Parameters.AddWithValue("$a", d.RowId);
        cmd.Parameters.AddWithValue("$b", d.PkgId.ToDb());
        cmd.Parameters.AddWithValue("$c", d.Flags.ToDb());
        cmd.Parameters.AddWithValue("$d", d.Name);
        cmd.Parameters.AddWithValue("$e", (object?)d.Version ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$f", (object?)d.RawDesc ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }
}
