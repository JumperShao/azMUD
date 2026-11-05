using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AzMud.ZScript.Syntax;
using Microsoft.Data.Sqlite;

namespace AzMud.ZScript.Runtime;

/// <summary>One sort key of a view: a field (optionally reversed) or a score formula (highest score first).</summary>
internal sealed record ViewSortKey(string? Field, string? Formula, bool Descending);

/// <summary>A database view: a sorted, filtered subset of the records with a list of columns.</summary>
internal sealed class RecordView(string name)
{
    public string Name { get; set; } = name;

    public List<ViewSortKey> Sort { get; } = new();

    /// <summary>The columns to display; empty = all fields.</summary>
    public List<string> Columns { get; } = new();

    /// <summary>The view's record filter: an expression using <c>&amp;Field</c>, true for the records in the view.</summary>
    public string? Filter { get; set; }

    /// <summary>Pivot table: only the first (best) record of each value of the first column.</summary>
    public bool Pivot { get; set; }

    /// <summary>The filter of the last <c>#FIND</c>/<c>#QUERY</c> on this view, until <c>#DBRESET</c>.</summary>
    public Func<ZRecord, ExecutionFrame, bool>? QuickFilter { get; set; }

    public bool IsAll => string.Equals(Name, "All", StringComparison.OrdinalIgnoreCase);
}

/// <summary>An open record database: named fields, numbered records and views, stored in an SQLite file.</summary>
internal sealed class RecordDatabase(string path)
{
    public string FilePath { get; set; } = path;

    /// <summary>The file name without extension.</summary>
    public string Name => Path.GetFileNameWithoutExtension(FilePath);

    /// <summary>The script name: the first two characters of the file name (<c>equip.db</c> → <c>eq</c>).</summary>
    public string Code => Name.Length <= 2 ? Name.ToLowerInvariant() : Name[..2].ToLowerInvariant();

    /// <summary>The fields in their defined order (created when a record first uses them).</summary>
    public List<string> Fields { get; } = new();

    public SortedDictionary<int, ZRecord> Records { get; } = new();

    public List<RecordView> Views { get; } = [new RecordView("All")];

    public RecordView CurrentView { get; set; } = null!;

    /// <summary>The current record (<c>%rec</c>), or null.</summary>
    public int? Current { get; set; }

    /// <summary>The cursor of <c>#DBFIRST</c>/<c>#DBNEXT</c>/<c>#DBPREV</c> in the current view.</summary>
    public int Position { get; set; } = -1;

    public bool Dirty { get; set; }

    public string Ref(int num) => num.ToString(System.Globalization.CultureInfo.InvariantCulture) + Code;

    public void AddField(string field)
    {
        if (!Fields.Contains(field, StringComparer.OrdinalIgnoreCase)) Fields.Add(field);
    }

    public bool HasField(string field) => Fields.Contains(field, StringComparer.OrdinalIgnoreCase);

    /// <summary>The record as a database variable: its fields in field order, plus <c>Num</c> (e.g. <c>20eq</c>).</summary>
    public ZRecord Value(int num)
    {
        var rec = new ZRecord();
        if (Records.TryGetValue(num, out var data))
        {
            foreach (var f in Fields)
                if (data.TryGetValue(f, out var v)) rec[f] = v;
        }
        rec["Num"] = Ref(num);
        return rec;
    }

    /// <summary>Sets fields of a record (the <c>Num</c> field is ignored); <paramref name="replace"/> clears the others first.</summary>
    public void Put(int num, ZRecord values, bool replace)
    {
        if (!Records.TryGetValue(num, out var data) || replace)
        {
            data = new ZRecord();
            Records[num] = data;
        }
        foreach (var (k, v) in values)
        {
            if (string.Equals(k, "Num", StringComparison.OrdinalIgnoreCase)) continue;
            AddField(k);
            if (v.IsEmpty) data.Remove(k);
            else data[k] = ZValue.FromString(v.AsString());
        }
        Dirty = true;
    }

    public RecordView? FindView(string name)
    {
        name = name.Trim();
        return Views.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase))
               ?? Views.FirstOrDefault(v => v.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// cMUD's database module, for scripts: databases of records with named fields, views with sort orders, columns and
/// filters, the current record (<c>%rec</c>), record numbers usable as variables (<c>20eq</c>, <c>@20.Hit</c>) and
/// <c>&amp;Field</c>. cMUD designed fields and views in the database window; here fields are created when a record
/// first uses them, and views with <c>#VIEW</c>. A database is an SQLite file (<c>name.db</c>) in the data directory;
/// changes are kept in memory and saved by <c>#DBSAVE</c>, <c>#DBCLOSE</c> and every five minutes, as in cMUD.
/// </summary>
internal sealed class RecordDatabaseModule(ZScriptEngine engine)
{
    private const string Format = "azmud-record-db";
    private static readonly Regex RecordRef = new(@"^(\d+)([A-Za-z][A-Za-z0-9_]*)?$", RegexOptions.CultureInvariant);
    private static readonly TimeSpan AutosaveInterval = TimeSpan.FromMinutes(5);
    private readonly List<RecordDatabase> _open = new();
    private IDisposable? _autosave;

    public IReadOnlyList<RecordDatabase> Open => _open;

    public RecordDatabase? CurrentDb { get; private set; }

    /// <summary><c>#DBONLINE</c>/<c>#DBOFFLINE</c>. azMUD has no database window, so both modes behave the same.</summary>
    public bool Online { get; set; } = true;

    /// <summary>The record being tested by a query, filter or sort formula (what <c>&amp;Field</c> reads).</summary>
    private ZRecord? _row;

    // ================================================================== opening, saving, closing

    /// <summary>The open database named <paramref name="name"/> (its two-character code, file name or a prefix of it).</summary>
    public RecordDatabase? FindOpen(string name)
    {
        name = name.Trim();
        if (name.EndsWith(".db", StringComparison.OrdinalIgnoreCase)) name = name[..^3];
        if (name.Length == 0) return null;
        if (name.Length <= 2) return _open.FirstOrDefault(d => string.Equals(d.Code, name, StringComparison.OrdinalIgnoreCase));
        return _open.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
               ?? _open.FirstOrDefault(d => d.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase))
               ?? _open.FirstOrDefault(d => string.Equals(d.Code, name[..2], StringComparison.OrdinalIgnoreCase));
    }

    /// <summary><c>#DBLOAD</c>: selects an open database, else loads it from the data directory (creating it if needed).</summary>
    public RecordDatabase Load(string name)
    {
        var db = FindOpen(name) ?? LoadFile(name);
        CurrentDb = db;
        return db;
    }

    private RecordDatabase LoadFile(string name)
    {
        name = name.Trim().Trim('"');
        if (name.Length == 0) throw new ZScriptRuntimeException("no database name given");
        var fileName = Path.HasExtension(name) ? name : name + ".db";
        var path = engine.Files.ResolvePath(fileName) ?? throw new ZScriptRuntimeException($"\"{name}\" is outside the data directory");
        if (!File.Exists(path) && !Path.HasExtension(name) && !name.Contains('/') && !name.Contains('\\'))
        {
            // #DBLOAD eq loads equip.db: databases are named by the first characters of their file name.
            var dir = Path.GetDirectoryName(path)!;
            var match = Directory.Exists(dir)
                ? Directory.GetFiles(dir, "*.db").Order(StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).StartsWith(name, StringComparison.OrdinalIgnoreCase) && IsRecordDatabase(f))
                : null;
            if (match is not null) path = match;
        }
        var db = new RecordDatabase(path);
        if (File.Exists(path)) Read(db);
        else db.Dirty = true;
        db.CurrentView = db.Views[0];
        if (_open.Any(d => d.Code == db.Code))
            engine.WarnOnce("dbcode:" + db.Code, $"Two open databases start with \"{db.Code}\"; record numbers such as 1{db.Code} refer to the first one");
        _open.Add(db);
        ScheduleAutosave();
        return db;
    }

    /// <summary><c>#DBCLOSE</c>: saves (unless <paramref name="save"/> is false) and closes a database.</summary>
    public void Close(RecordDatabase db, bool save)
    {
        if (save) Save(db);
        _open.Remove(db);
        if (ReferenceEquals(CurrentDb, db)) CurrentDb = _open.FirstOrDefault();
    }

    /// <summary><c>#DBSAVE file</c>: saves a database under a new file name, which becomes its name.</summary>
    public void SaveAs(RecordDatabase db, string name)
    {
        name = name.Trim().Trim('"');
        var fileName = Path.HasExtension(name) ? name : name + ".db";
        var path = engine.Files.ResolvePath(fileName) ?? throw new ZScriptRuntimeException($"\"{name}\" is outside the data directory");
        if (File.Exists(path) && !IsRecordDatabase(path)) throw new ZScriptRuntimeException($"{fileName} exists and is not an azMUD database");
        db.FilePath = path;
        db.Dirty = true;
        Save(db);
    }

    public void SaveAll()
    {
        foreach (var db in _open) Save(db);
    }

    private void ScheduleAutosave()
    {
        if (_autosave is not null || engine.Host is not { } host) return;
        _autosave = host.Schedule(AutosaveInterval, () =>
        {
            _autosave = null;
            try
            {
                foreach (var db in _open.Where(d => d.Dirty)) Save(db);
            }
            catch (ZScriptRuntimeException ex)
            {
                engine.ReportError("Database autosave: " + ex.Message);
            }
            if (_open.Count > 0) ScheduleAutosave();
        });
    }

    private static SqliteConnection Connect(string path, SqliteOpenMode mode)
    {
        var cs = new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString();
        var con = new SqliteConnection(cs);
        con.Open();
        return con;
    }

    private static bool IsRecordDatabase(string path)
    {
        try
        {
            using var con = Connect(path, SqliteOpenMode.ReadOnly);
            using var cmd = con.CreateCommand();
            cmd.CommandText = "SELECT value FROM meta WHERE key = 'format'";
            return cmd.ExecuteScalar() as string == Format;
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    private static void Read(RecordDatabase db)
    {
        if (!IsRecordDatabase(db.FilePath)) throw new ZScriptRuntimeException($"{Path.GetFileName(db.FilePath)} is not an azMUD database");
        try
        {
            using var con = Connect(db.FilePath, SqliteOpenMode.ReadOnly);
            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = "SELECT name FROM fields ORDER BY position";
                using var r = cmd.ExecuteReader();
                while (r.Read()) db.AddField(r.GetString(0));
            }
            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = "SELECT num FROM records ORDER BY num";
                using var r = cmd.ExecuteReader();
                while (r.Read()) db.Records[r.GetInt32(0)] = new ZRecord();
            }
            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = "SELECT v.num, v.field, v.value FROM field_values v LEFT JOIN fields f ON f.name = v.field ORDER BY v.num, f.position";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    var num = r.GetInt32(0);
                    if (!db.Records.TryGetValue(num, out var rec)) db.Records[num] = rec = new ZRecord();
                    db.AddField(r.GetString(1));
                    rec[r.GetString(1)] = r.IsDBNull(2) ? ZValue.Empty : ZValue.FromString(r.GetString(2));
                }
            }
            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = "SELECT name, sort, columns, filter, pivot FROM views ORDER BY position";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    var name = r.GetString(0);
                    var view = db.FindView(name) is { } existing && string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase) ? existing : null;
                    if (view is null) db.Views.Add(view = new RecordView(name));
                    view.Sort.Clear();
                    foreach (var key in JsonSerializer.Deserialize(r.IsDBNull(1) ? "[]" : r.GetString(1), ZScriptJsonContext.Default.StringArray) ?? []) view.Sort.Add(ParseSortKey(key));
                    view.Columns.Clear();
                    view.Columns.AddRange(JsonSerializer.Deserialize(r.IsDBNull(2) ? "[]" : r.GetString(2), ZScriptJsonContext.Default.StringArray) ?? []);
                    view.Filter = r.IsDBNull(3) || r.GetString(3).Length == 0 ? null : r.GetString(3);
                    view.Pivot = !r.IsDBNull(4) && r.GetInt64(4) != 0;
                }
            }
        }
        catch (Exception ex) when (ex is SqliteException or JsonException or InvalidCastException)
        {
            throw new ZScriptRuntimeException($"cannot read {Path.GetFileName(db.FilePath)}: {ex.Message}");
        }
    }

    /// <summary>Writes a database to its file (the whole database, in one transaction).</summary>
    public void Save(RecordDatabase db)
    {
        try
        {
            if (File.Exists(db.FilePath) && !IsRecordDatabase(db.FilePath))
                throw new ZScriptRuntimeException($"{Path.GetFileName(db.FilePath)} exists and is not an azMUD database");
            Directory.CreateDirectory(Path.GetDirectoryName(db.FilePath)!);
            using var con = Connect(db.FilePath, SqliteOpenMode.ReadWriteCreate);
            using var tx = con.BeginTransaction();
            void Exec(string sql, params (string Name, object? Value)[] ps)
            {
                using var cmd = con.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = sql;
                foreach (var (n, v) in ps) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }
            Exec("CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT)");
            Exec("CREATE TABLE IF NOT EXISTS fields (position INTEGER, name TEXT PRIMARY KEY COLLATE NOCASE)");
            Exec("CREATE TABLE IF NOT EXISTS records (num INTEGER PRIMARY KEY)");
            Exec("CREATE TABLE IF NOT EXISTS field_values (num INTEGER, field TEXT COLLATE NOCASE, value TEXT, PRIMARY KEY (num, field))");
            Exec("CREATE TABLE IF NOT EXISTS views (position INTEGER, name TEXT PRIMARY KEY COLLATE NOCASE, sort TEXT, columns TEXT, filter TEXT, pivot INTEGER)");
            foreach (var table in new[] { "meta", "fields", "records", "field_values", "views" }) Exec($"DELETE FROM {table}");
            Exec("INSERT INTO meta (key, value) VALUES ('format', $v)", ("$v", Format));
            Exec("INSERT INTO meta (key, value) VALUES ('version', '1')");
            for (var i = 0; i < db.Fields.Count; i++) Exec("INSERT INTO fields (position, name) VALUES ($p, $n)", ("$p", i), ("$n", db.Fields[i]));
            foreach (var (num, rec) in db.Records)
            {
                Exec("INSERT INTO records (num) VALUES ($n)", ("$n", num));
                foreach (var (k, v) in rec)
                    Exec("INSERT INTO field_values (num, field, value) VALUES ($n, $f, $v)", ("$n", num), ("$f", k), ("$v", v.AsString()));
            }
            for (var i = 0; i < db.Views.Count; i++)
            {
                var v = db.Views[i];
                Exec("INSERT INTO views (position, name, sort, columns, filter, pivot) VALUES ($p, $n, $s, $c, $f, $pv)",
                    ("$p", i), ("$n", v.Name), ("$s", JsonSerializer.Serialize(v.Sort.Select(SortKeyText).ToArray(), ZScriptJsonContext.Default.StringArray)),
                    ("$c", JsonSerializer.Serialize(v.Columns.ToArray(), ZScriptJsonContext.Default.StringArray)), ("$f", v.Filter), ("$pv", v.Pivot ? 1 : 0));
            }
            tx.Commit();
            db.Dirty = false;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            throw new ZScriptRuntimeException($"cannot save {Path.GetFileName(db.FilePath)}: {ex.Message}");
        }
    }

    // ================================================================== records

    /// <summary>Parses a record reference (<c>20</c> in the current database, <c>20eq</c>).</summary>
    public bool TryParseRef(string text, out RecordDatabase db, out int num)
    {
        db = null!;
        num = 0;
        if (_open.Count == 0) return false;
        var m = RecordRef.Match(text.Trim());
        if (!m.Success || !int.TryParse(m.Groups[1].Value, out num)) return false;
        var found = m.Groups[2].Success ? FindOpen(m.Groups[2].Value) : CurrentDb;
        if (found is null) return false;
        db = found;
        return true;
    }

    /// <summary>The record a reference names, as a database variable.</summary>
    public bool TryGetRecord(string text, out ZValue value)
    {
        value = ZValue.Null;
        if (!TryParseRef(text, out var db, out var num) || !db.Records.ContainsKey(num)) return false;
        value = ZValue.FromRecord(db.Value(num));
        return true;
    }

    /// <summary>Assigns to a record or one of its fields (<c>20.Hit = 2</c>). False when the name is not a record reference.</summary>
    public bool TryAssign(string reference, IReadOnlyList<string> keys, ZValue value)
    {
        if (!TryParseRef(reference, out var db, out var num)) return false;
        if (!db.Records.ContainsKey(num)) throw new ZScriptRuntimeException($"database record {db.Ref(num)} does not exist");
        if (keys.Count == 0)
        {
            db.Put(num, value.AsRecord(), replace: true);
        }
        else
        {
            var updated = Interpreter.SetMember(ZValue.FromRecord(db.Value(num)), keys, 0, value);
            db.Put(num, updated.AsRecord(), replace: true);
        }
        ScheduleAutosave();
        return true;
    }

    public void Put(RecordDatabase db, int num, ZRecord values)
    {
        if (!db.Records.ContainsKey(num)) throw new ZScriptRuntimeException($"database record {db.Ref(num)} does not exist");
        db.Put(num, values, replace: false);
        ScheduleAutosave();
    }

    public void Delete(RecordDatabase db, int num)
    {
        if (!db.Records.Remove(num)) throw new ZScriptRuntimeException($"database record {db.Ref(num)} does not exist");
        db.Dirty = true;
        if (db.Current == num) db.Current = null;
        ScheduleAutosave();
    }

    /// <summary><c>#NEW</c>: a new record in a view (fields that the view's filter tests for equality are preset).</summary>
    public int New(RecordDatabase db, RecordView view, ZRecord values)
    {
        var num = db.Records.Count == 0 ? 1 : db.Records.Keys.Max() + 1;
        var data = new ZRecord();
        foreach (var (k, v) in FilterDefaults(view.Filter)) data[k] = v;
        foreach (var (k, v) in values) data[k] = v;
        db.Put(num, data, replace: true);
        SetCurrent(db, num);
        ScheduleAutosave();
        return num;
    }

    private static readonly Regex EqualityTerm = new(@"&(?<f>[A-Za-z_][A-Za-z0-9_]*)\s*==?\s*(?:""(?<v>[^""]*)""|(?<v>[^\s&|()""]+))", RegexOptions.CultureInvariant);

    /// <summary>The <c>&amp;Field = value</c> terms of a filter made only of AND-ed terms.</summary>
    private static IEnumerable<(string Field, ZValue Value)> FilterDefaults(string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter) || filter.Contains("||") || Regex.IsMatch(filter, @"\b(or|not)\b|!", RegexOptions.IgnoreCase))
            yield break;
        foreach (Match m in EqualityTerm.Matches(filter)) yield return (m.Groups["f"].Value, ZValue.FromString(m.Groups["v"].Value));
    }

    /// <summary><c>%rec</c>: the current record, or an empty record.</summary>
    public ZValue CurrentRecordValue =>
        CurrentDb is { Current: { } n } db && db.Records.ContainsKey(n) ? ZValue.FromRecord(db.Value(n)) : ZValue.FromRecord(new ZRecord());

    public void SetCurrent(RecordDatabase db, int? num)
    {
        CurrentDb = db;
        db.Current = num;
    }

    /// <summary>
    /// <c>&amp;Field</c>: the field of the record a formula is testing, else of the current record. Outside a formula
    /// a name that is not a field of the current database stays text (<c>R&amp;D</c>).
    /// </summary>
    public bool TryGetField(string field, out ZValue value)
    {
        value = ZValue.Null;
        if (_row is { } row)
        {
            value = row[field];
            return true;
        }
        if (CurrentDb is not { Current: { } n } db || !db.Records.ContainsKey(n)) return false;
        if (!db.HasField(field) && !string.Equals(field, "Num", StringComparison.OrdinalIgnoreCase)) return false;
        value = db.Value(n)[field];
        return true;
    }

    /// <summary>Evaluates a formula (<c>&amp;Hit&gt;2</c>, <c>%diceavg(&amp;Damage)</c>) for one record.</summary>
    public ZValue Evaluate(string formula, ZRecord record, ExecutionFrame f)
    {
        var expr = engine.GetExpression(formula) ?? throw new ZScriptRuntimeException($"invalid database formula \"{formula}\"");
        var saved = _row;
        _row = record;
        try
        {
            return engine.Evaluator.Eval(expr, f);
        }
        finally
        {
            _row = saved;
        }
    }

    // ================================================================== views

    /// <summary>
    /// Resolves a <c>View|Database</c> argument: the view (a prefix of its name) of the database (its code). Empty
    /// parts mean the current view and the current database.
    /// </summary>
    public (RecordDatabase Db, RecordView View) ResolveView(ZValue spec)
    {
        var (db, view, name) = FindView(spec);
        return (db, view ?? throw new ZScriptRuntimeException($"view \"{name}\" not found in database {db.Name}"));
    }

    /// <summary>Like <see cref="ResolveView"/>, but a view that does not exist gives null (and its name).</summary>
    public (RecordDatabase Db, RecordView? View, string Name) FindView(ZValue spec)
    {
        var items = spec.IsEmpty ? [] : spec.AsList().Strings.ToList();
        var viewName = items.Count > 0 ? items[0].Trim() : "";
        var dbName = items.Count > 1 ? items[1].Trim() : "";
        var db = dbName.Length > 0
            ? FindOpen(dbName) ?? throw new ZScriptRuntimeException($"database \"{dbName}\" is not open")
            : CurrentDb ?? throw new ZScriptRuntimeException("no database is open (use #DBLOAD)");
        if (viewName.Length == 0 || viewName == "0") return (db, db.CurrentView, db.CurrentView.Name);
        return (db, db.FindView(viewName), viewName);
    }

    /// <summary>The values of a column in a view (with their record numbers).</summary>
    public List<(int Num, ZValue Value)> Column(RecordDatabase db, RecordView view, string column, ExecutionFrame f)
    {
        var field = ResolveColumn(db, view, column);
        return Records(db, view, f).Select(n => (n, db.Value(n)[field])).ToList();
    }

    /// <summary>The columns of a view (all fields when it lists none).</summary>
    public static IReadOnlyList<string> Columns(RecordDatabase db, RecordView view) => view.Columns.Count > 0 ? view.Columns : db.Fields;

    /// <summary>The record numbers of a view: filtered, quick-filtered (#FIND/#QUERY), sorted and pivoted.</summary>
    public List<int> Records(RecordDatabase db, RecordView view, ExecutionFrame f)
    {
        IEnumerable<int> nums = db.Records.Keys.ToList();
        if (!view.IsAll && !string.IsNullOrWhiteSpace(view.Filter))
            nums = nums.Where(n => Evaluate(view.Filter, db.Value(n), f).AsBool()).ToList();
        if (view.QuickFilter is { } quick) nums = nums.Where(n => quick(db.Value(n), f)).ToList();
        if (view.Sort.Count > 0)
        {
            var keyed = nums.Select(n => (Num: n, Keys: view.Sort.Select(k => SortValue(db, n, k, f)).ToArray())).ToList();
            var comparer = Comparer<ZValue[]>.Create((a, b) =>
            {
                for (var i = 0; i < a.Length; i++)
                {
                    var c = Evaluator.Compare(a[i], b[i]);
                    if (c != 0) return view.Sort[i].Descending ? -c : c;
                }
                return 0;
            });
            nums = keyed.OrderBy(k => k.Keys, comparer).Select(k => k.Num).ToList();
        }
        if (view.Pivot && Columns(db, view).FirstOrDefault() is { } first)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            nums = nums.Where(n => seen.Add(db.Value(n)[first].AsString())).ToList();
        }
        return nums as List<int> ?? nums.ToList();
    }

    private ZValue SortValue(RecordDatabase db, int num, ViewSortKey key, ExecutionFrame f) =>
        key.Formula is { } formula ? Evaluate(formula, db.Value(num), f) : db.Value(num)[key.Field!];

    /// <summary>Parses one item of a #VIEW sort order: <c>Name</c>, <c>-Hit</c> (reversed) or a score formula.</summary>
    public static ViewSortKey ParseSortKey(string item)
    {
        item = item.Trim();
        var reversed = item.StartsWith('-');
        var name = reversed ? item[1..].Trim() : item;
        if (name.Length > 0 && Scan.IsNameStart(name[0]) && name.All(Scan.IsNameChar)) return new ViewSortKey(name, null, reversed);
        return new ViewSortKey(null, item, Descending: true);
    }

    private static string SortKeyText(ViewSortKey k) => k.Formula ?? (k.Descending ? "-" : "") + k.Field;

    /// <summary>Records of a view whose column (default: the first column) contains <paramref name="text"/>.</summary>
    public static Func<ZRecord, ExecutionFrame, bool> FindFilter(RecordDatabase db, RecordView view, string text, string? column)
    {
        var field = ResolveColumn(db, view, column);
        var numeric = ZNumber.TryParse(text.Trim(), out var wanted);
        return (rec, _) =>
        {
            var value = rec[field];
            if (numeric && value.TryGetNumber(out var n)) return n.AsDouble == wanted.AsDouble;
            return value.AsString().Contains(text, StringComparison.OrdinalIgnoreCase);
        };
    }

    /// <summary>A column given by name or number (1-based), or the view's first column.</summary>
    public static string ResolveColumn(RecordDatabase db, RecordView view, string? column)
    {
        var columns = Columns(db, view);
        if (string.IsNullOrWhiteSpace(column))
            return columns.FirstOrDefault() ?? throw new ZScriptRuntimeException($"database {db.Name} has no fields");
        column = column.Trim();
        if (int.TryParse(column, out var index))
            return index >= 1 && index <= columns.Count ? columns[index - 1] : throw new ZScriptRuntimeException($"view {view.Name} has no column {index}");
        return db.Fields.FirstOrDefault(fl => string.Equals(fl, column, StringComparison.OrdinalIgnoreCase)) ?? column;
    }

    public Func<ZRecord, ExecutionFrame, bool> QueryFilter(string formula) => (rec, f) => Evaluate(formula, rec, f).AsBool();

    /// <summary>Displays records as a table (record number and the view's columns).</summary>
    public static IEnumerable<string> Table(RecordDatabase db, RecordView view, IReadOnlyList<int> nums)
    {
        var columns = Columns(db, view);
        var rows = new List<string[]> { new[] { "Num" }.Concat(columns).ToArray() };
        foreach (var n in nums)
        {
            var rec = db.Value(n);
            rows.Add(new[] { db.Ref(n) }.Concat(columns.Select(c => rec[c].AsString())).ToArray());
        }
        var widths = Enumerable.Range(0, rows[0].Length).Select(i => rows.Max(r => r[i].Length)).ToArray();
        foreach (var row in rows)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < row.Length; i++)
            {
                if (i > 0) sb.Append("  ");
                sb.Append(i == row.Length - 1 ? row[i] : row[i].PadRight(widths[i]));
            }
            yield return sb.ToString().TrimEnd();
        }
    }
}
