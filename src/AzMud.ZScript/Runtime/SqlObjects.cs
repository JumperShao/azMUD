using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using AzMud.ZScript.Syntax;
using Microsoft.Data.Sqlite;

namespace AzMud.ZScript.Runtime;

/// <summary>The named SQL connections of <c>#SQLDB</c>, <c>%sqldb</c>, <c>%sql</c> and <c>#SQLCLOSE</c>.</summary>
internal sealed class SqlConnections(ZScriptEngine engine)
{
    private readonly Dictionary<string, SqlConnectionObject> _byName = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<SqlConnectionObject> All => _byName.Values;

    public SqlConnectionObject? Find(string name) => _byName.GetValueOrDefault(name.Trim());

    /// <summary>Creates (or replaces) a named connection; it is not opened.</summary>
    public SqlConnectionObject Create(string name, string database, string protocol = "", string server = "", string port = "", string username = "", string password = "")
    {
        name = name.Trim();
        if (name.Length == 0) throw new ZScriptRuntimeException("an SQL connection needs a name");
        if (_byName.TryGetValue(name, out var old)) old.Close();
        var con = new SqlConnectionObject(engine, name)
        {
            Database = database, Protocol = protocol, Server = server, Port = port, Username = username, Password = password,
        };
        _byName[name] = con;
        return con;
    }

    public bool Close(string name)
    {
        if (!_byName.Remove(name.Trim(), out var con)) return false;
        con.Close();
        return true;
    }
}

/// <summary>
/// An SQL database connection (cMUD's <c>%sqldb</c> object). Only SQLite databases (files in the data directory)
/// are supported: the other protocols were CMUDPro's remote database drivers.
/// </summary>
internal sealed class SqlConnectionObject(ZScriptEngine engine, string name) : ScriptObject
{
    private static readonly HashSet<string> SqliteProtocols = new(StringComparer.OrdinalIgnoreCase) { "", "sqlite", "sqlite3", "sqlite-3" };
    private const int SqliteLimitAttached = 7; // SQLITE_LIMIT_ATTACHED
    private SqliteConnection? _connection;
    private SqliteTransaction? _transaction;

    public override string TypeName => "SQL connection";

    public string Name { get; } = name;

    /// <summary>The database file (for SQLite, <see cref="Database"/> when not set).</summary>
    public string Filename { get; set; } = "";

    public string Database { get; set; } = "";

    public string Protocol { get; set; } = "";

    public string Server { get; set; } = "";

    public string Port { get; set; } = "";

    public string Username { get; set; } = "";

    public string Password { get; set; } = "";

    public bool LoginPrompt { get; set; }

    public string ConnectionString { get; set; } = "";

    public bool ReadOnly { get; set; }

    public bool Connected => _connection is not null;

    public bool InTransaction => _transaction is not null;

    /// <summary>The database file the connection opens (the data-directory path), or null.</summary>
    public string? FilePath
    {
        get
        {
            var file = Filename.Length > 0 ? Filename : Database.Length > 0 ? Database : Name;
            file = file.Trim().Trim('"');
            if (!Path.HasExtension(file)) file += ".db";
            return engine.Files.ResolvePath(file);
        }
    }

    public override string ToString() => $"[{TypeName} {Name}]";

    public void Open()
    {
        if (_connection is not null) return;
        if (!SqliteProtocols.Contains(Protocol.Trim()))
            throw new ZScriptRuntimeException($"the \"{Protocol}\" database protocol is not supported (it needed CMUDPro's remote database drivers); azMUD supports SQLite databases");
        var path = FilePath ?? throw new ZScriptRuntimeException($"the database file of \"{Name}\" is outside the data directory");
        try
        {
            var cs = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = ReadOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
                Pooling = false,
            }.ToString();
            var con = new SqliteConnection(cs);
            con.Open();
            // Scripts reach only the data directory: ATTACH (and VACUUM INTO, which attaches) could open any file.
            SQLitePCL.raw.sqlite3_limit(con.Handle, SqliteLimitAttached, 0);
            _connection = con;
        }
        catch (SqliteException ex)
        {
            throw new ZScriptRuntimeException($"cannot open database \"{Name}\": {ex.Message}");
        }
    }

    public void Close()
    {
        _transaction?.Dispose();
        _transaction = null;
        _connection?.Dispose();
        _connection = null;
    }

    private SqliteConnection Connection => _connection ?? throw new ZScriptRuntimeException($"database \"{Name}\" is not open");

    /// <summary>A command on this connection (in the open transaction, if any).</summary>
    public SqliteCommand Command(string sql, IReadOnlyList<ZValue>? parameters = null)
    {
        var cmd = Connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = _transaction;
        if (parameters is not null)
            for (var i = 0; i < parameters.Count; i++) cmd.Parameters.AddWithValue("$p" + i.ToString(CultureInfo.InvariantCulture), ToDb(parameters[i]));
        return cmd;
    }

    public static object ToDb(ZValue v) => v.Kind switch
    {
        ZValueKind.Null => DBNull.Value,
        ZValueKind.Integer => v.AsInteger(),
        ZValueKind.Float => v.AsDouble(),
        _ => v.AsString(),
    };

    public static ZValue FromDb(object? value) => value switch
    {
        null or DBNull => ZValue.Null,
        long l => l,
        int i => i,
        double d => d,
        byte[] b => ZValue.FromString(Convert.ToBase64String(b)),
        string s => s,
        _ => ZValue.FromString(Convert.ToString(value, CultureInfo.InvariantCulture)),
    };

    public long Execute(string sql)
    {
        try
        {
            using var cmd = Command(sql);
            return cmd.ExecuteNonQuery();
        }
        catch (SqliteException ex)
        {
            throw new ZScriptRuntimeException($"SQL error in \"{Name}\": {ex.Message}");
        }
    }

    public SqlQueryObject Query(string sql)
    {
        var q = new SqlQueryObject(this, sql);
        q.Execute();
        return q;
    }

    protected override bool TryGet(string member, IReadOnlyList<ZValue> args, out ZValue value)
    {
        value = ZValue.Null;
        switch (member.ToLowerInvariant())
        {
            case "name": value = Name; return true;
            case "filename": value = Filename.Length > 0 ? Filename : Database; return true;
            case "database": value = Database; return true;
            case "protocol": value = Protocol.Length > 0 ? Protocol : "sqlite"; return true;
            case "server" or "hostname": value = Server; return true;
            case "port": value = Port; return true;
            case "username" or "user": value = Username; return true;
            case "password": value = Password; return true;
            case "loginprompt": value = LoginPrompt; return true;
            case "connectionstring": value = ConnectionString.Length > 0 ? ConnectionString : Database; return true;
            case "readonly": value = ReadOnly; return true;
            case "connected": value = Connected; return true;
            case "intransaction": value = InTransaction; return true;
            case "open": Open(); value = ZValue.True; return true;
            case "close": Close(); value = ZValue.True; return true;
            case "starttransaction":
                if (_transaction is not null) throw new ZScriptRuntimeException($"database \"{Name}\" is already in a transaction");
                _transaction = Connection.BeginTransaction();
                value = ZValue.True;
                return true;
            case "commit":
            case "rollback":
                if (_transaction is null) throw new ZScriptRuntimeException($"database \"{Name}\" is not in a transaction");
                if (Is(member, "commit")) _transaction.Commit();
                else _transaction.Rollback();
                _transaction.Dispose();
                _transaction = null;
                value = ZValue.True;
                return true;
            case "execute" or "execsql":
                value = Execute(Arg(args, 0).AsString());
                return true;
            case "query" or "sql":
                value = ZValue.FromObject(Query(Arg(args, 0).AsString()));
                return true;
        }
        return false;
    }

    protected override bool TrySet(string member, IReadOnlyList<ZValue> args, ZValue value)
    {
        switch (member.ToLowerInvariant())
        {
            case "filename": Filename = value.AsString(); return true;
            case "database": Database = value.AsString(); return true;
            case "protocol": Protocol = value.AsString(); return true;
            case "server" or "hostname": Server = value.AsString(); return true;
            case "port": Port = value.AsString(); return true;
            case "username" or "user": Username = value.AsString(); return true;
            case "password": Password = value.AsString(); return true;
            case "loginprompt": LoginPrompt = value.AsBool(); return true;
            case "connectionstring": ConnectionString = value.AsString(); return true;
            case "readonly":
                if (Connected && ReadOnly != value.AsBool()) throw new ZScriptRuntimeException("ReadOnly can only be changed while the database is closed");
                ReadOnly = value.AsBool();
                return true;
            case "connected":
                if (value.AsBool()) Open();
                else Close();
                return true;
        }
        return false;
    }
}

/// <summary>
/// The result of <c>%sql</c>: the rows of a query with a current row (cMUD's query object). Rows of a simple
/// single-table <c>SELECT</c> can be edited, inserted and deleted; the changes are written to the table.
/// </summary>
internal sealed class SqlQueryObject(SqlConnectionObject connection, string text) : ScriptObject
{
    private const string RowIdColumn = "__azmud_rowid";
    private static readonly Regex SelectPrefix = new(@"^\s*SELECT\s+(?!DISTINCT\b|ALL\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex FromTable = new(@"\bFROM\s+(?<t>""[^""]+""|\[[^\]]+\]|`[^`]+`|[A-Za-z_][A-Za-z0-9_]*)(?<rest>[^;]*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex NotSimple = new(@"\b(JOIN|UNION|INTERSECT|EXCEPT|GROUP\s+BY)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private string _text = text;
    private string _filter = "";
    private bool _filtered;
    private readonly List<string> _columns = new();
    private readonly List<string?> _baseColumns = new();
    private readonly List<ZValue[]> _rows = new();
    private readonly List<long?> _rowIds = new();
    private string? _table;
    private int _index = -1;
    private bool _eof = true;
    private bool _bof = true;
    private ZValue[]? _buffer;
    private bool _inserting;

    public override string TypeName => "SQL query";

    public int RecordCount => _rows.Count;

    // ------------------------------------------------------------------ running the query

    public void Execute()
    {
        _buffer = null;
        _inserting = false;
        _columns.Clear();
        _baseColumns.Clear();
        _rows.Clear();
        _rowIds.Clear();
        _table = SingleTable(_text);
        try
        {
            if (_table is not null)
            {
                try
                {
                    Load(SelectPrefix.Replace(_text, $"SELECT rowid AS {RowIdColumn}, ", 1), withRowId: true);
                }
                catch (SqliteException)
                {
                    _table = null; // a view, a WITHOUT ROWID table...: read-only rows
                }
            }
            if (_table is null) Load(_text, withRowId: false);
        }
        catch (SqliteException ex)
        {
            throw new ZScriptRuntimeException($"SQL error in \"{connection.Name}\": {ex.Message}");
        }
        _index = _rows.Count > 0 ? 0 : -1;
        _bof = true;
        _eof = _rows.Count == 0;
    }

    private void Load(string sql, bool withRowId)
    {
        _columns.Clear();
        _baseColumns.Clear();
        _rows.Clear();
        _rowIds.Clear();
        if (_filtered && _filter.Trim().Length > 0) sql = $"SELECT * FROM ({sql.TrimEnd().TrimEnd(';')}) WHERE {_filter}";
        using var cmd = connection.Command(sql);
        using var reader = cmd.ExecuteReader();
        var first = withRowId ? 1 : 0;
        DataTable? schema = null;
        try
        {
            schema = reader.GetSchemaTable();
        }
        catch (Exception ex) when (ex is SqliteException or InvalidOperationException or NotSupportedException)
        {
            // No column origins: the rows are read-only.
        }
        for (var i = first; i < reader.FieldCount; i++)
        {
            _columns.Add(reader.GetName(i));
            var baseName = schema is not null && i < schema.Rows.Count && schema.Columns.Contains("BaseColumnName") ? schema.Rows[i]["BaseColumnName"] as string : null;
            _baseColumns.Add(string.IsNullOrEmpty(baseName) ? null : baseName);
        }
        while (reader.Read())
        {
            var row = new ZValue[reader.FieldCount - first];
            for (var i = first; i < reader.FieldCount; i++) row[i - first] = SqlConnectionObject.FromDb(reader.GetValue(i));
            _rows.Add(row);
            _rowIds.Add(withRowId && !reader.IsDBNull(0) ? reader.GetInt64(0) : null);
        }
    }

    /// <summary>The table of a simple single-table SELECT (whose rows can be edited), or null.</summary>
    private static string? SingleTable(string sql)
    {
        if (!SelectPrefix.IsMatch(sql) || NotSimple.IsMatch(sql)) return null;
        var m = FromTable.Match(sql);
        if (!m.Success) return null;
        var rest = m.Groups["rest"].Value;
        var clauseEnd = Regex.Match(rest, @"\b(WHERE|ORDER|LIMIT)\b", RegexOptions.IgnoreCase);
        var fromClause = clauseEnd.Success ? rest[..clauseEnd.Index] : rest;
        if (fromClause.Contains(',') || fromClause.Contains('(')) return null;
        var t = m.Groups["t"].Value;
        return t[0] is '"' or '[' or '`' ? t[1..^1] : t;
    }

    // ------------------------------------------------------------------ fields

    private int ColumnIndex(ZValue index)
    {
        if (index.IsInteger)
        {
            var i = index.AsInteger();
            if (i >= 0 && i < _columns.Count) return (int)i;
            throw new ZScriptRuntimeException($"field index {i} is out of range (0 to {_columns.Count - 1})");
        }
        var name = index.AsString().Trim();
        var found = _columns.FindIndex(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase));
        return found >= 0 ? found : throw new ZScriptRuntimeException($"the query has no field \"{name}\"");
    }

    private ZValue[]? CurrentValues => _buffer ?? (_index >= 0 && _index < _rows.Count ? _rows[_index] : null);

    private ZValue Item(ZValue index)
    {
        var i = ColumnIndex(index);
        return CurrentValues is { } row ? row[i] : ZValue.Null;
    }

    private ZRecord List()
    {
        var rec = new ZRecord();
        var row = CurrentValues;
        for (var i = 0; i < _columns.Count; i++) rec[_columns[i]] = row is null ? ZValue.Null : row[i];
        return rec;
    }

    private string Data()
    {
        var rec = new ZRecord();
        var row = CurrentValues;
        for (var i = 0; i < _columns.Count; i++) rec[_columns[i]] = row is null ? ZValue.Null : row[i];
        return ZFormat.ToJson(ZValue.FromRecord(rec));
    }

    /// <summary>Changes fields; outside Edit/Insert mode the row is edited and posted at once (as cMUD does).</summary>
    private void SetFields(IEnumerable<(int Column, ZValue Value)> changes)
    {
        var autoPost = _buffer is null;
        if (autoPost) Edit();
        foreach (var (column, value) in changes) _buffer![column] = value;
        if (autoPost) Post();
    }

    // ------------------------------------------------------------------ editing

    private string Table => _table ?? throw new ZScriptRuntimeException("the rows of this query cannot be changed (only a simple SELECT from one table can)");

    private void Edit()
    {
        if (_buffer is not null) return;
        if (_index < 0) throw new ZScriptRuntimeException("the query has no current row");
        _ = Table;
        _buffer = (ZValue[])_rows[_index].Clone();
        _inserting = false;
    }

    private void Insert()
    {
        _ = Table;
        _buffer = new ZValue[_columns.Count];
        _inserting = true;
    }

    private void Cancel()
    {
        _buffer = null;
        _inserting = false;
    }

    private void Post()
    {
        if (_buffer is not { } buffer) return;
        var table = Table;
        var changed = new List<int>();
        for (var i = 0; i < _columns.Count; i++)
        {
            if (!_inserting && buffer[i] == _rows[_index][i]) continue;
            if (_inserting && buffer[i].Kind == ZValueKind.Null) continue;
            if (_baseColumns[i] is null) throw new ZScriptRuntimeException($"field \"{_columns[i]}\" cannot be changed (it is not a column of {table})");
            changed.Add(i);
        }
        var values = changed.Select(i => buffer[i]).ToList();
        try
        {
            if (_inserting)
            {
                var sql = changed.Count == 0
                    ? $"INSERT INTO {Quote(table)} DEFAULT VALUES"
                    : $"INSERT INTO {Quote(table)} ({string.Join(", ", changed.Select(i => Quote(_baseColumns[i]!)))}) VALUES ({string.Join(", ", changed.Select((_, n) => "$p" + n))})";
                using (var cmd = connection.Command(sql, values)) cmd.ExecuteNonQuery();
                long rowId;
                using (var cmd = connection.Command("SELECT last_insert_rowid()")) rowId = (long)cmd.ExecuteScalar()!;
                // The new row is added at the end (where a refresh of a table in rowid order shows it).
                _rows.Add(buffer);
                _rowIds.Add(rowId);
                _index = _rows.Count - 1;
                _eof = _bof = false;
            }
            else if (changed.Count > 0)
            {
                if (_rowIds[_index] is not { } rowId) throw new ZScriptRuntimeException("the current row cannot be changed");
                var sets = string.Join(", ", changed.Select((i, n) => $"{Quote(_baseColumns[i]!)} = $p{n}"));
                using var cmd = connection.Command($"UPDATE {Quote(table)} SET {sets} WHERE rowid = $p{changed.Count}", [.. values, rowId]);
                cmd.ExecuteNonQuery();
                _rows[_index] = buffer;
            }
        }
        catch (SqliteException ex)
        {
            throw new ZScriptRuntimeException($"SQL error in \"{connection.Name}\": {ex.Message}");
        }
        finally
        {
            _buffer = null;
            _inserting = false;
        }
    }

    private void Delete()
    {
        if (_index < 0) throw new ZScriptRuntimeException("the query has no current row");
        var table = Table;
        if (_rowIds[_index] is not { } rowId) throw new ZScriptRuntimeException("the current row cannot be deleted");
        try
        {
            using var cmd = connection.Command($"DELETE FROM {Quote(table)} WHERE rowid = $p0", [rowId]);
            cmd.ExecuteNonQuery();
        }
        catch (SqliteException ex)
        {
            throw new ZScriptRuntimeException($"SQL error in \"{connection.Name}\": {ex.Message}");
        }
        _rows.RemoveAt(_index);
        _rowIds.RemoveAt(_index);
        _buffer = null;
        if (_index >= _rows.Count) _index = _rows.Count - 1;
        _eof = _rows.Count == 0;
    }

    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

    // ------------------------------------------------------------------ navigation (Delphi TDataSet semantics)

    private void First()
    {
        Post();
        _index = _rows.Count > 0 ? 0 : -1;
        _bof = true;
        _eof = _rows.Count == 0;
    }

    private void Last()
    {
        Post();
        _index = _rows.Count - 1;
        _eof = true;
        _bof = _rows.Count == 0;
    }

    private void MoveBy(long n)
    {
        Post();
        if (_rows.Count == 0)
        {
            _bof = _eof = true;
            return;
        }
        var target = _index + n;
        _eof = target > _rows.Count - 1;
        _bof = target < 0;
        _index = (int)Math.Clamp(target, 0, _rows.Count - 1);
    }

    private void Refresh()
    {
        var keep = _index;
        Execute();
        if (keep >= 0 && _rows.Count > 0)
        {
            _index = Math.Min(keep, _rows.Count - 1);
            _bof = _index == 0;
        }
    }

    // ------------------------------------------------------------------ members

    protected override bool TryGet(string member, IReadOnlyList<ZValue> args, out ZValue value)
    {
        value = ZValue.True;
        switch (member.ToLowerInvariant())
        {
            case "text" or "sql": value = _text; return true;
            case "recordcount": value = _rows.Count; return true;
            case "data": value = Data(); return true;
            case "position" or "recno": value = _index + 1; return true;
            case "fieldcount": value = _columns.Count; return true;
            case "filter": value = _filter; return true;
            case "filtered": value = _filtered; return true;
            case "item" or "fields":
                value = Item(Arg(args, 0));
                return true;
            case "list": value = ZValue.FromRecord(List()); return true;
            case "fieldnames": value = ZValue.FromList(new ZList(_columns)); return true;
            case "first": First(); return true;
            case "last": Last(); return true;
            case "next": MoveBy(1); return true;
            case "prior": MoveBy(-1); return true;
            case "moveby": MoveBy(Arg(args, 0).AsInteger()); return true;
            case "edit": Edit(); return true;
            case "post": Post(); return true;
            case "cancel": Cancel(); return true;
            case "insert" or "append": Insert(); return true;
            case "delete": Delete(); return true;
            case "eof": value = _eof; return true;
            case "bof": value = _bof; return true;
            case "refresh": Refresh(); return true;
        }
        return false;
    }

    protected override bool TrySet(string member, IReadOnlyList<ZValue> args, ZValue value)
    {
        switch (member.ToLowerInvariant())
        {
            case "text" or "sql":
                _text = value.AsString();
                Execute();
                return true;
            case "position" or "recno":
                if (_rows.Count == 0) return true;
                Post();
                _index = (int)Math.Clamp(value.AsInteger() - 1, 0, _rows.Count - 1);
                _bof = _eof = false;
                return true;
            case "filter":
                _filter = value.AsString();
                if (_filtered) Execute();
                return true;
            case "filtered":
                _filtered = value.AsBool();
                Execute();
                return true;
            case "item" or "fields":
                SetFields([(ColumnIndex(Arg(args, 0)), value)]);
                return true;
            case "list":
                var changes = new List<(int, ZValue)>();
                foreach (var (k, v) in value.AsRecord())
                {
                    var i = _columns.FindIndex(c => string.Equals(c, k, StringComparison.OrdinalIgnoreCase));
                    if (i >= 0) changes.Add((i, v));
                }
                SetFields(changes);
                return true;
        }
        return false;
    }
}
