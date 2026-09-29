using System.Globalization;
using AMud.Core.Model;
using AMud.Import.Cmud;
using Microsoft.Data.Sqlite;
using EventHandler = AMud.Core.Model.EventHandler;

namespace AMud.Import.Package;

/// <summary>
/// Reads a cMUD 3.x package (<c>.pkg</c>, SQLite 3) into a Core <see cref="Profile"/> plus <see cref="CmudProfileData"/>
/// for everything Core cannot hold. Implements the reading algorithm of docs/formats/cmud-package-pkg.md §5.
/// </summary>
public static class CmudPackageReader
{
    /// <summary>Reads a package file.</summary>
    /// <exception cref="UnsupportedLegacyPackageException">The file is an SQLite 2 package from cMUD 1.x/2.x.</exception>
    /// <exception cref="SettingsImportException">The file is not a cMUD package.</exception>
    public static PackageImportResult Read(string path, CmudImportOptions? options = null)
    {
        options ??= CmudImportOptions.Default;
        if (!File.Exists(path)) throw new SettingsImportException($"File not found: {path}", path);
        switch (SqliteFiles.Detect(path, out var header))
        {
            case SqliteFiles.Kind.Sqlite2: throw new UnsupportedLegacyPackageException(path, header);
            case SqliteFiles.Kind.NotSqlite:
                throw new SettingsImportException($"{Path.GetFileName(path)} is not a cMUD package (not an SQLite database).", path);
        }

        try
        {
            using var conn = SqliteFiles.OpenReadOnly(path);
            if (!SqliteFiles.TableExists(conn, "settings"))
                throw new SettingsImportException($"{Path.GetFileName(path)} is an SQLite database but has no 'settings' table; it is not a cMUD package.", path);
            var raw = ReadTables(conn);
            var fallbackName = Path.GetFileNameWithoutExtension(path);
            return new Builder(raw, options, fallbackName).Build(path);
        }
        catch (SqliteException ex)
        {
            throw new SettingsImportException($"{Path.GetFileName(path)}: SQLite error: {ex.Message}", path, ex);
        }
    }

    internal sealed record RawTables(List<CmudRow> Settings, List<CmudConfigEntry> Config, List<CmudViewRow> Views, CmudPackageInfo? Desc);

    internal static RawTables ReadTables(SqliteConnection conn)
    {
        var settings = SqliteFiles.ReadAll(conn, "settings", "id").Select(ToRow).ToList();
        var config = SqliteFiles.TableExists(conn, "config")
            ? SqliteFiles.ReadAll(conn, "config", "pid").Select(d => new CmudConfigEntry
            {
                Pid = Long(d, "pid"), PreferenceId = Int(d, "id"), Parent = Int(d, "parent"), ValInt = Int(d, "valint"),
                ValStr = Str(d, "valstr"),
            }).ToList()
            : new List<CmudConfigEntry>();
        var views = SqliteFiles.TableExists(conn, "views")
            ? SqliteFiles.ReadAll(conn, "views", "id").Select(d => new CmudViewRow
            {
                Id = Long(d, "id"), CurId = Int(d, "curid"), Root = Int(d, "root"), Hint = Str(d, "hint"),
                Caption = Str(d, "caption"), Filter = Str(d, "filter"), KindFilter = Str(d, "kindfilter"),
                FilterField = Int(d, "filterfield"), Flags = Int(d, "flags"), PkgView = Int(d, "pkgview"), Pkg = Int(d, "pkg"),
            }).ToList()
            : new List<CmudViewRow>();
        CmudPackageInfo? desc = null;
        if (SqliteFiles.TableExists(conn, "desc"))
        {
            var d = SqliteFiles.ReadAll(conn, "desc", "id").FirstOrDefault();
            if (d is not null) desc = ParseDesc(d);
        }
        return new RawTables(settings, config, views, desc);
    }

    private static CmudRow ToRow(Dictionary<string, object?> d) => new()
    {
        Id = Long(d, "id"), Kind = Int(d, "kind"), Subkind = Int(d, "subkind"), Valkind = Int(d, "valkind"),
        Parent = Int(d, "parent"), Owner = Int(d, "owner"), PkgId = Int(d, "pkgid"), Enabled = Int(d, "enabled"),
        Priority = Int(d, "priority"), Flag = Int(d, "flag"), Opt = Int(d, "opt"), State = Int(d, "state"),
        UserInt = Int(d, "userint"), Name = Str(d, "name"), IdName = Str(d, "idname"), Val = Str(d, "val"),
        UserVal = Str(d, "userval"), Comment = Str(d, "comment"), Options = Str(d, "options"),
    };

    internal static CmudPackageInfo ParseDesc(Dictionary<string, object?> d)
    {
        var rawDesc = Str(d, "desc");
        var info = new CmudPackageInfo
        {
            RowId = Long(d, "id"), PkgId = Int(d, "pkgid"), Flags = Int(d, "flags"), Name = Str(d, "name") ?? "",
            Version = Str(d, "version"), RawDesc = rawDesc,
        };
        var x = OptionsXml.Parse("<opt>" + rawDesc + "</opt>");
        info.Description = x.Get("desc");
        if (int.TryParse(x.Get("minvers"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var min)) info.MinVersion = min;
        if (int.TryParse(x.Get("maxvers"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var max)) info.MaxVersion = max;
        return info;
    }

    private static long Long(Dictionary<string, object?> d, string k) => CmudInt.FromDb(d.GetValueOrDefault(k)).Or(0);
    private static CmudInt Int(Dictionary<string, object?> d, string k) => CmudInt.FromDb(d.GetValueOrDefault(k));

    private static string? Str(Dictionary<string, object?> d, string k) => d.GetValueOrDefault(k) switch
    {
        null => null,
        string s => s,
        byte[] b => System.Text.Encoding.UTF8.GetString(b),
        var o => Convert.ToString(o, CultureInfo.InvariantCulture),
    };

    // ======================================================================================================

    private sealed class Builder
    {
        private readonly RawTables _raw;
        private readonly CmudImportOptions _opt;
        private readonly string _fallbackName;
        private readonly ImportWarningList _w = new();
        private readonly Profile _profile = new();
        private readonly CmudProfileData _data = new();
        private readonly Dictionary<long, CmudRow> _byId = new();
        private readonly Dictionary<long, List<CmudRow>> _children = new();
        private readonly Dictionary<long, List<CmudRow>> _conditions = new();
        private readonly List<CmudRow> _roots = new();

        public Builder(RawTables raw, CmudImportOptions opt, string fallbackName)
        {
            _raw = raw;
            _opt = opt;
            _fallbackName = fallbackName;
        }

        private static string Loc(CmudRow r) => $"settings.id={r.Id}";

        public PackageImportResult Build(string path)
        {
            foreach (var r in _raw.Settings) _byId[r.Id] = r;
            ClassifyRows();

            _data.Package = _raw.Desc;
            _data.Config = _raw.Config;
            _data.Views = _raw.Views;

            CmudRow? primary = null;
            if (_opt.FlattenPrimaryWindow)
                primary = _roots.Where(r => r.KindCode == CmudKind.Object && ObjectTypeOf(r) == CmudObjectType.Window)
                    .OrderBy(r => r.Id).FirstOrDefault();

            _profile.Name = primary?.Name is { Length: > 0 } pn ? pn
                : _raw.Desc?.Name is { Length: > 0 } dn ? dn : _fallbackName;

            foreach (var root in _roots)
            {
                if (root == primary) BuildPrimary(root);
                else BuildRow(root, _profile.Root);
            }

            ApplyProfileSettings(primary);

            var counts = _raw.Settings.GroupBy(r => (int)r.Kind.Or(-1)).ToDictionary(g => g.Key, g => g.Count());
            return new PackageImportResult(path, _profile, _data, _w, counts);
        }

        private void ClassifyRows()
        {
            foreach (var r in _raw.Settings)
            {
                if (TryGetConditionOwner(r, out var ownerId))
                {
                    (_conditions.TryGetValue(ownerId, out var l) ? l : _conditions[ownerId] = new()).Add(r);
                    continue;
                }
                var p = r.Parent.Value;
                if (p is null || p == CmudRow.NoParent || !_byId.ContainsKey(p.Value) || p == r.Id)
                {
                    if (r.KindCode != CmudKind.Object)
                        _w.Warn(ImportWarningCodes.OrphanRow, $"parent {r.Parent} does not exist; placed at the top level.", Loc(r));
                    _roots.Add(r);
                    continue;
                }
                (_children.TryGetValue(p.Value, out var list) ? list : _children[p.Value] = new()).Add(r);
            }
            foreach (var l in _children.Values) l.Sort(SiblingOrder);
            foreach (var l in _conditions.Values) l.Sort((a, b) => a.Id.CompareTo(b.Id));
            _roots.Sort((a, b) => a.Id.CompareTo(b.Id));
        }

        private static int SiblingOrder(CmudRow a, CmudRow b)
        {
            var c = a.Priority.Or(0).CompareTo(b.Priority.Or(0));
            return c != 0 ? c : a.Id.CompareTo(b.Id);
        }

        // Multi-state trigger sub-states: UNVERIFIED encoding. A kind-5 row whose owner (differing from parent) or parent
        // is another kind-5 row is taken as an additional state of that trigger.
        private bool TryGetConditionOwner(CmudRow r, out long ownerId)
        {
            ownerId = 0;
            if (r.KindCode != CmudKind.Trigger) return false;
            if (r.Owner.Value is { } o && o != r.Parent.Value && o != r.Id && _byId.TryGetValue(o, out var ow) && ow.KindCode == CmudKind.Trigger)
            {
                ownerId = o;
                return true;
            }
            if (r.Parent.Value is { } p && p != r.Id && _byId.TryGetValue(p, out var pr) && pr.KindCode == CmudKind.Trigger)
            {
                ownerId = p;
                return true;
            }
            return false;
        }

        internal static CmudObjectType ObjectTypeOf(CmudRow r)
        {
            var o = OptionsXml.Parse(r.Options);
            if (o.Has("mapdb")) return CmudObjectType.Map;
            return (r.Opt.Or(0) & CmudCodec.ObjectOptModule) != 0 ? CmudObjectType.Module : CmudObjectType.Window;
        }

        private void BuildPrimary(CmudRow row)
        {
            var root = _profile.Root;
            root.Enabled = row.Enabled.Or(-1) != 0;
            root.Priority = (int)row.Priority.Or(0);
            root.Comment = NullIfEmpty(row.Comment);
            var ex = _data.For(root);
            ex.PackageRow = row.Clone();
            ex.ObjectType = CmudObjectType.Window;
            ex.Guid = NullIfEmpty(row.UserVal);
            CheckOptions(row);
            BuildChildren(row, root);
        }

        private void BuildChildren(CmudRow row, ClassFolder folder)
        {
            if (!_children.TryGetValue(row.Id, out var kids)) return;
            foreach (var k in kids) BuildRow(k, folder);
        }

        private void BuildRow(CmudRow row, ClassFolder target)
        {
            switch (row.KindCode)
            {
                case CmudKind.Object:
                {
                    var type = ObjectTypeOf(row);
                    var f = target.Add(new ClassFolder { Name = row.Name ?? "", Flags = ClassFlags.Module });
                    Common(f, row);
                    var ex = _data.For(f);
                    ex.PackageRow = row.Clone();
                    ex.ObjectType = type;
                    ex.Guid = NullIfEmpty(row.UserVal);
                    if (target != _profile.Root)
                        _w.Info(ImportWarningCodes.OrphanRow, "module/window object nested below the top level.", Loc(row));
                    CheckOptions(row);
                    BuildChildren(row, f);
                    return;
                }
                case CmudKind.Class:
                {
                    var f = target.Add(new ClassFolder { Name = row.Name ?? "" });
                    Common(f, row);
                    var opts = (CmudClassOptions)(row.Opt.Or(0) & 0x3F);
                    f.Flags = CmudCodec.ToCoreClassFlags(opts);
                    var rest = opts & ~(CmudClassOptions.Enable | CmudClassOptions.Disable);
                    var ex = _data.For(f);
                    ex.PackageRow = row.Clone();
                    if (rest != 0) ex.ClassOptions = rest;
                    if ((row.Opt.Or(0) & ~1L) != 0)
                        _w.Info(ImportWarningCodes.UnverifiedBits, $"class opt={row.Opt}: only bit 0 (enable on connect) is inferred.", Loc(row));
                    BuildChildren(row, f);
                    return;
                }
            }

            // Leaf settings: children (other than trigger states) are not expected; re-home them in the same folder.
            BuildLeaf(row, target);
            if (_children.TryGetValue(row.Id, out var kids))
                foreach (var k in kids)
                {
                    _w.Warn(ImportWarningCodes.OrphanRow, $"parent {row.Id} is a {row.KindCode}, not a class; placed in its folder.", Loc(k));
                    BuildRow(k, target);
                }
        }

        private void Common(SettingItem item, CmudRow row)
        {
            item.Enabled = row.Enabled.Or(-1) != 0;
            item.Priority = (int)row.Priority.Or(0);
            item.Comment = NullIfEmpty(row.Comment);
        }

        private void Scripted(ScriptedSetting s, CmudRow row)
        {
            Common(s, row);
            s.Script = Script(row.Val);
            s.Language = Language(row);
        }

        private string Script(string? val) => _opt.NormalizeLineEndings ? LineEndings.ToLf(val) : val ?? "";

        private ScriptLanguage Language(CmudRow row)
        {
            var vk = row.Valkind.Or(0);
            var lang = CmudCodec.LanguageFromValkind(vk);
            if (lang is null)
                _w.Warn(ImportWarningCodes.UnknownLanguage, $"valkind={vk} is not a known script language; treated as zScript.", Loc(row));
            else if (lang == ScriptLanguage.Lua)
                _w.Info(ImportWarningCodes.UnknownLanguage, "valkind=1 interpreted as Lua (UNVERIFIED).", Loc(row));
            return lang ?? ScriptLanguage.ZScript;
        }

        private OptionsXml CheckOptions(CmudRow row)
        {
            var o = OptionsXml.Parse(row.Options);
            if (o.IsInvalid)
                _w.Warn(ImportWarningCodes.InvalidOptionsXml, "options column is not valid XML; kept verbatim.", Loc(row));
            return o;
        }

        private string? ParentIdOf(ClassFolder target) => target.IsRoot ? null : target.Id;

        private void BuildLeaf(CmudRow row, ClassFolder target)
        {
            var opts = CheckOptions(row);
            switch (row.KindCode)
            {
                case CmudKind.Alias:
                {
                    var a = target.Add(new Alias { Name = row.Name ?? "" });
                    Scripted(a, row);
                    var ex = _data.For(a);
                    ex.PackageRow = row.Clone();
                    ex.ArgList = opts.Get("arglist");
                    if (row.Opt.Or(0) != 0)
                        _w.Info(ImportWarningCodes.UnverifiedBits, $"alias opt={row.Opt} (auto-append bit unverified); kept raw.", Loc(row));
                    break;
                }
                case CmudKind.Variable:
                {
                    var v = target.Add(new Variable { Name = row.Name ?? "", Value = row.Val ?? "" });
                    Common(v, row);
                    var sub = row.Subkind.Or(0);
                    var ex = _data.For(v);
                    ex.PackageRow = row.Clone();
                    if (!Enum.IsDefined(typeof(CmudVariableType), (int)sub))
                        _w.Warn(ImportWarningCodes.UnknownSubkind, $"variable type {sub} is unknown; imported as Auto.", Loc(row));
                    var vt = (CmudVariableType)sub;
                    v.Type = CmudCodec.ToCoreVariableType(vt);
                    if (CmudCodec.FromCoreVariableType(v.Type) != vt) ex.VariableType = vt;
                    v.DefaultValue = NullIfEmpty(row.UserVal);
                    ex.ArgList = opts.Get("arglist");
                    ex.Json = opts.Get("json");
                    break;
                }
                case CmudKind.Path:
                {
                    var p = target.Add(new PathSetting { Name = row.Name ?? "", Speedwalk = row.Val ?? "" });
                    Common(p, row);
                    _data.For(p).PackageRow = row.Clone();
                    break;
                }
                case CmudKind.Trigger:
                    BuildTrigger(row, target, opts);
                    break;
                case CmudKind.Macro:
                {
                    var name = row.Name;
                    if (string.IsNullOrEmpty(name)) name = KeyNames.FromShortcut(row.Subkind.Or(0)) ?? "";
                    var m = target.Add(new Macro { Key = name });
                    Scripted(m, row);
                    var ex = _data.For(m);
                    ex.PackageRow = row.Clone();
                    ex.MacroOptions = (CmudMacroOptions)(row.Opt.Or(0) & 7);
                    if (KeyNames.ToShortcut(name) is { } sc && sc != row.Subkind.Or(sc))
                        _w.Info(ImportWarningCodes.UnknownSubkind, $"macro key code {row.Subkind} does not match key name '{name}'; the name is used.", Loc(row));
                    break;
                }
                case CmudKind.Button:
                    BuildButton(row, target, opts);
                    break;
                case CmudKind.Direction:
                {
                    var rev = row.Opt.Or(0) is > 0 and < 0x110000 and var rc ? char.ConvertFromUtf32((int)rc) : null;
                    if (rev is null && row.UserInt.Or(0) is > 0 and < 0x110000 and var uc) rev = char.ConvertFromUtf32((int)uc);
                    var sub = row.Subkind.Or((long)MapDirection.None);
                    if (!Enum.IsDefined(typeof(MapDirection), (int)sub))
                        _w.Warn(ImportWarningCodes.UnknownSubkind, $"map direction code {sub} is unknown.", Loc(row));
                    _data.Directions.Add(new DirectionDefinition
                    {
                        Character = row.Name ?? "", ReverseCharacter = rev, MapDirection = (MapDirection)sub,
                        Commands = StringList.Parse(row.Val), Enabled = row.Enabled.Or(-1) != 0,
                        Priority = (int)row.Priority.Or(0), Comment = NullIfEmpty(row.Comment),
                        ParentId = ParentIdOf(target), PackageRow = row.Clone(),
                    });
                    break;
                }
                case CmudKind.Status:
                {
                    var s = target.Add(new StatusBarItem { Name = row.Name ?? "", Expression = row.Val ?? "" });
                    Common(s, row);
                    _data.For(s).PackageRow = row.Clone();
                    _w.Info(ImportWarningCodes.UnverifiedBits, "status-bar item encoding is unverified (no sample).", Loc(row));
                    break;
                }
                case CmudKind.Event:
                {
                    var e = target.Add(new EventHandler { EventName = row.Name ?? "" });
                    Scripted(e, row);
                    var ex = _data.For(e);
                    ex.PackageRow = row.Clone();
                    ex.ArgList = opts.Get("arglist");
                    e.Parameters.AddRange(CmudCodec.ParseArgList(ex.ArgList));
                    break;
                }
                case CmudKind.Location:
                    _data.Locations.Add(new LocationObject
                    {
                        Name = row.Name ?? "", Color = row.Subkind.Or(0xFF0000), RoomId = row.Val, MapGuid = NullIfEmpty(row.UserVal),
                        Enabled = row.Enabled.Or(-1) != 0, Priority = (int)row.Priority.Or(0), Comment = NullIfEmpty(row.Comment),
                        ParentId = ParentIdOf(target), PackageRow = row.Clone(),
                    });
                    break;
                case CmudKind.Menu or CmudKind.TabWord or CmudKind.Function:
                    _data.Unsupported.Add(new PreservedSetting { Kind = row.KindCode, Row = row.Clone(), ParentId = ParentIdOf(target) });
                    _w.Warn(ImportWarningCodes.UnsupportedKind,
                        $"{row.KindCode} '{row.Name}' has no aMUD equivalent yet; preserved verbatim for export.", Loc(row));
                    break;
                default:
                    _data.Unsupported.Add(new PreservedSetting { Kind = row.KindCode, Row = row.Clone(), ParentId = ParentIdOf(target) });
                    _w.Warn(ImportWarningCodes.UnknownKind, $"unknown setting kind {row.Kind}; preserved verbatim.", Loc(row));
                    break;
            }
        }

        private void BuildTrigger(CmudRow row, ClassFolder target, OptionsXml opts)
        {
            var st = (CmudTriggerStateType)row.Subkind.Or(0);
            if (!Enum.IsDefined(st))
                _w.Warn(ImportWarningCodes.UnknownSubkind, $"trigger type {row.Subkind} is unknown (Telnet/GSL/MCP/GMCP?); kept raw.", Loc(row));
            var opt = row.Opt.Or(0);
            if ((opt & ~(long)CmudCodec.TriggerOptSeenMask) != 0 || (opt & (4 | 16)) != 0)
                _w.Info(ImportWarningCodes.UnverifiedBits,
                    $"trigger opt={opt} has bits whose meaning is unverified ({opt & ~(long)(1 | 2 | 8 | 32 | 64 | 128)}); kept raw.", Loc(row));
            var id = DeriveId(row.Name, row.IdName);
            _conditions.TryGetValue(row.Id, out var states);

            if (st == CmudTriggerStateType.Alarm)
            {
                var spec = row.Name ?? "";
                var a = target.Add(new Alarm { Name = id, TimeSpec = spec, Temporary = spec.TrimStart().StartsWith('+') });
                Scripted(a, row);
                _data.For(a).PackageRow = row.Clone();
                if (states is not null)
                    foreach (var s in states)
                    {
                        _data.Unsupported.Add(new PreservedSetting { Kind = CmudKind.Trigger, Row = s.Clone(), ParentId = ParentIdOf(target) });
                        _w.Warn(ImportWarningCodes.NotRepresentable, "additional state of an alarm cannot be represented; preserved verbatim.", Loc(s));
                    }
                return;
            }

            var t = target.Add(new Trigger { Name = id, Pattern = row.Name ?? "" });
            Scripted(t, row);
            (t.Flags, t.PatternType) = DecodeTriggerOpt(opt, st);
            var ex = _data.For(t);
            ex.PackageRow = row.Clone();
            if (st is not (CmudTriggerStateType.Pattern or CmudTriggerStateType.Regex or CmudTriggerStateType.CommandInput))
                ex.StateType = st;
            if (row.UserInt.Or(0) != 0) ex.Param = (int)row.UserInt.Or(0);
            if (opts.Get("TrigColor") is { Length: > 0 } lc) ex.LineColor = lc;

            if (states is null) return;
            _w.Info(ImportWarningCodes.UnverifiedMultiState,
                $"trigger has {states.Count} additional state row(s); the pkg encoding of trigger states is unverified.", Loc(row));
            for (var i = 0; i < states.Count; i++)
            {
                var s = states[i];
                var sst = (CmudTriggerStateType)s.Subkind.Or(0);
                var so = OptionsXml.Parse(s.Options);
                var cond = new TriggerCondition
                {
                    Pattern = s.Name ?? "",
                    ConditionType = CmudCodec.ToCoreConditionType(sst, out var exact),
                    Param = (int)s.UserInt.Or(0),
                    Script = Script(s.Val),
                    Language = Language(s),
                };
                (cond.Flags, cond.PatternType) = DecodeTriggerOpt(s.Opt.Or(0), sst);
                t.Conditions.Add(cond);
                var cex = ex.ForCondition(i);
                cex.PackageRow = s.Clone();
                if (!exact || sst == CmudTriggerStateType.Regex) cex.StateType = sst;
                if (so.Get("TrigColor") is { Length: > 0 } slc) cex.LineColor = slc;
                if (_children.ContainsKey(s.Id))
                    _w.Warn(ImportWarningCodes.OrphanRow, "rows parented to a trigger state are ignored.", Loc(s));
            }
        }

        private void BuildButton(CmudRow row, ClassFolder target, OptionsXml opts)
        {
            var bt = (CmudButtonType)row.Subkind.Or(0);
            _w.Info(ImportWarningCodes.UnverifiedBits, "button encoding is unverified (no sample); raw row kept.", Loc(row));
            var id = DeriveId(row.Name, row.IdName);
            if (bt == CmudButtonType.Gauge)
            {
                var g = target.Add(new Gauge
                {
                    Name = id, Caption = row.Name ?? "", ValueExpression = row.Val ?? "",
                    MaxExpression = opts.Get("gaugemax") ?? "", Color = opts.Get("color"),
                });
                Common(g, row);
                _data.For(g).PackageRow = row.Clone();
                return;
            }
            var b = target.Add(new Button
            {
                Name = id, Caption = row.Name ?? "", IsToggle = bt == CmudButtonType.Toggle,
                OffCaption = opts.Get("offcaption"), OffScript = opts.Get("offcommand") is { } oc ? Script(oc) : null,
            });
            Scripted(b, row);
            var ex = _data.For(b);
            ex.PackageRow = row.Clone();
            if (bt is not (CmudButtonType.Push or CmudButtonType.Toggle)) ex.ButtonType = bt;
        }

        private void ApplyProfileSettings(CmudRow? primary)
        {
            if (primary is not null)
            {
                var o = OptionsXml.Parse(primary.Options);
                var host = o.Get("host");
                if (!string.IsNullOrWhiteSpace(host) && host.Trim() != "*") _profile.Host = host.Trim();
                if (int.TryParse(o.Get("port"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) && port > 0)
                    _profile.Port = port;
            }
            if (_data.FindConfig(ConfigIds.Character)?.ValStr is { Length: > 0 } ch) _profile.Character = ch;
            if (_data.FindConfig(ConfigIds.MapFile)?.ValStr is { Length: > 0 } mf) _profile.MapFile = mf;
            else
            {
                var map = _raw.Settings.FirstOrDefault(r => r.KindCode == CmudKind.Object && OptionsXml.Parse(r.Options).Has("mapdb"));
                if (map is not null) _profile.MapFile = OptionsXml.Parse(map.Options).Get("mapdb");
            }
        }
    }

    /// <summary>The trigger ID stored in <c>idname</c>, or "" when <c>idname</c> is just a (possibly truncated) copy of the pattern.</summary>
    internal static string DeriveId(string? name, string? idName)
    {
        if (string.IsNullOrEmpty(idName)) return "";
        name ??= "";
        if (idName == name) return "";
        if (name.Length > CmudCodec.IdNameMaxLength && idName == name[..CmudCodec.IdNameMaxLength]) return "";
        return idName;
    }

    internal static (TriggerFlags, TriggerPatternType) DecodeTriggerOpt(long opt, CmudTriggerStateType st)
    {
        var f = TriggerFlags.None;
        if ((opt & CmudCodec.TriggerOptNewline) != 0) f |= TriggerFlags.OnLine;
        if ((opt & CmudCodec.TriggerOptPrompt) != 0) f |= TriggerFlags.OnPrompt;
        if ((opt & CmudCodec.TriggerOptAnsi) != 0) f |= TriggerFlags.MatchColor;
        if (st == CmudTriggerStateType.CommandInput) f |= TriggerFlags.OnInput;
        var pt = (opt & CmudCodec.TriggerOptRegex) != 0 || st == CmudTriggerStateType.Regex ? TriggerPatternType.Regex : TriggerPatternType.ZMud;
        return (f, pt);
    }

    internal static string? NullIfEmpty(string? s) => string.IsNullOrEmpty(s) ? null : s;
}

/// <summary>Known <c>config</c> preference numbers (docs/formats/cmud-package-pkg.md §2.3; meanings INFERRED).</summary>
public static class ConfigIds
{
    /// <summary>
    /// Row present in every file (<c>pid=1, id=0, parent=NULL, valint=3</c>); probably a format version.
    /// (docs §2.3 describes it as <c>id=1</c>; the samples show <c>pid=1, id=0</c>.)
    /// </summary>
    public const int FormatVersion = 0;
    /// <summary>Session icon name.</summary>
    public const int Icon = 51;
    /// <summary>Map database file name.</summary>
    public const int MapFile = 294;
    /// <summary>Main window font/colour spec (<c>fore:clSilver,back:clBlack,size:17,font:Courier</c>).</summary>
    public const int FontSpec = 350;
    /// <summary>Child window font/colour spec.</summary>
    public const int WindowFontSpec = 376;
    /// <summary>Character name.</summary>
    public const int Character = 397;
    /// <summary>First of the 15 MUD colour-code letters (141..155).</summary>
    public const int ColorCodeFirst = 141;
    /// <summary>Colour-code prefix (e.g. <c>@F</c> for Aardwolf).</summary>
    public const int ColorCodePrefix = 164;
    /// <summary>Enable colour-code translation.</summary>
    public const int ColorCodeEnabled = 168;
}
