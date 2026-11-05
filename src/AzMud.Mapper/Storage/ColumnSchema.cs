using System.Globalization;
using AzMud.Mapper.Model;
using SQLitePCL;

namespace AzMud.Mapper.Storage;

/// <summary>On-disk representation used by a boolean column (ZeosLib writes 'Y'/'N'; some builds wrote integers).</summary>
internal enum BoolStyle
{
    YesNo,
    TrueFalse,
    Integer,
    OneZeroText,
}

/// <summary>Per-database storage conventions discovered at load time and reused when writing.</summary>
internal sealed class StorageConventions
{
    public MapTextEncoding TextEncoding { get; set; } = MapTextEncoding.Ansi;

    /// <summary>Boolean style per "Table.Column".</summary>
    public Dictionary<string, BoolStyle> BoolStyles { get; } = new(StringComparer.OrdinalIgnoreCase);

    public BoolStyle GetBoolStyle(string table, string column) =>
        BoolStyles.TryGetValue(table + "." + column, out var s) ? s : BoolStyle.YesNo;
}

internal abstract class Column<T> where T : MapRecord
{
    protected Column(string name) => Name = name;

    public string Name { get; }

    /// <summary>Position in the schema; bit index in <see cref="MapRecord.NullMask"/>.</summary>
    public int Index { get; set; }

    /// <summary>SQL expression wrapping the parameter (e.g. <c>CAST(@p AS TEXT)</c>).</summary>
    public virtual string ParameterExpression(string parameter) => parameter;

    public abstract void Read(T record, RawRow reader, int ordinal, int type, string table, StorageConventions conventions);

    public abstract object Write(T record, string table, StorageConventions conventions);

    protected bool WasNull(T record) => (record.NullMask & (1UL << Index)) != 0;

    protected void MarkNull(T record) => record.NullMask |= 1UL << Index;
}

internal sealed class IntColumn<T>(string name, Func<T, int> get, Action<T, int> set, int nullValue = 0) : Column<T>(name)
    where T : MapRecord
{
    public override void Read(T record, RawRow reader, int ordinal, int type, string table, StorageConventions conventions)
    {
        if (type == raw.SQLITE_NULL)
        {
            set(record, nullValue);
            MarkNull(record);
            return;
        }
        set(record, reader.Int(ordinal, type, nullValue));
    }

    public override object Write(T record, string table, StorageConventions conventions)
    {
        var v = get(record);
        if (v == nullValue && WasNull(record)) return DBNull.Value;
        return (long)v;
    }

}

internal sealed class TextColumn<T>(string name, Func<T, string> get, Action<T, string> set) : Column<T>(name)
    where T : MapRecord
{
    public override string ParameterExpression(string parameter) => $"CAST({parameter} AS TEXT)";

    public override void Read(T record, RawRow reader, int ordinal, int type, string table, StorageConventions conventions)
    {
        if (type == raw.SQLITE_NULL)
        {
            set(record, "");
            MarkNull(record);
            return;
        }
        set(record, reader.Text(ordinal, type));
    }

    public override object Write(T record, string table, StorageConventions conventions)
    {
        var v = get(record);
        if (v.Length == 0 && WasNull(record)) return DBNull.Value;
        return MapText.Encode(v, conventions.TextEncoding);
    }
}

/// <summary>Timestamp stored as TEXT <c>yyyy-MM-dd HH:mm:ss</c>; kept as raw text.</summary>
internal sealed class TimestampColumn<T>(string name, Func<T, string?> get, Action<T, string?> set) : Column<T>(name)
    where T : MapRecord
{
    public override string ParameterExpression(string parameter) => $"CAST({parameter} AS TEXT)";

    public override void Read(T record, RawRow reader, int ordinal, int type, string table, StorageConventions conventions) =>
        set(record, type == raw.SQLITE_NULL ? null : reader.Text(ordinal, type));

    public override object Write(T record, string table, StorageConventions conventions) =>
        get(record) is { } s ? MapText.Encode(s, conventions.TextEncoding) : DBNull.Value;
}

internal sealed class BoolColumn<T>(string name, Func<T, bool> get, Action<T, bool> set, bool nullValue) : Column<T>(name)
    where T : MapRecord
{
    private string? _key;

    public override void Read(T record, RawRow reader, int ordinal, int type, string table, StorageConventions conventions)
    {
        if (type == raw.SQLITE_NULL)
        {
            set(record, nullValue);
            MarkNull(record);
            return;
        }
        var key = _key ??= table + "." + Name;
        bool value;
        BoolStyle style;
        if (type is raw.SQLITE_INTEGER or raw.SQLITE_FLOAT)
        {
            value = reader.Int64(ordinal) != 0;
            style = BoolStyle.Integer;
        }
        else
        {
            var bytes = reader.Bytes(ordinal);
            if (bytes.Length == 1)
            {
                (value, style) = (bytes[0] | 0x20) switch
                {
                    'y' => (true, BoolStyle.YesNo),
                    'n' => (false, BoolStyle.YesNo),
                    't' => (true, BoolStyle.TrueFalse),
                    'f' => (false, BoolStyle.TrueFalse),
                    '1' => (true, BoolStyle.OneZeroText),
                    '0' => (false, BoolStyle.OneZeroText),
                    _ => (nullValue, BoolStyle.YesNo),
                };
            }
            else
            {
                (value, style) = MapText.Decode(bytes).Trim().ToUpperInvariant() switch
                {
                    "Y" or "YES" => (true, BoolStyle.YesNo),
                    "N" or "NO" => (false, BoolStyle.YesNo),
                    "T" or "TRUE" => (true, BoolStyle.TrueFalse),
                    "F" or "FALSE" => (false, BoolStyle.TrueFalse),
                    "1" => (true, BoolStyle.OneZeroText),
                    "0" => (false, BoolStyle.OneZeroText),
                    _ => (nullValue, BoolStyle.YesNo),
                };
            }
        }
        conventions.BoolStyles.TryAdd(key, style);
        set(record, value);
    }

    public override object Write(T record, string table, StorageConventions conventions)
    {
        var v = get(record);
        if (v == nullValue && WasNull(record)) return DBNull.Value;
        return conventions.GetBoolStyle(table, Name) switch
        {
            BoolStyle.Integer => v ? 1L : 0L,
            BoolStyle.TrueFalse => v ? "True" : "False",
            BoolStyle.OneZeroText => v ? "1" : "0",
            _ => v ? "Y" : "N",
        };
    }
}

internal sealed class BlobColumn<T>(string name, Func<T, MapBlob?> get, Action<T, MapBlob?> set) : Column<T>(name)
    where T : MapRecord
{
    // @p_t = 1 → the value was TEXT (ZeosLib escaped), keep it as TEXT.
    public override string ParameterExpression(string parameter) => $"CASE {parameter}_t WHEN 1 THEN CAST({parameter} AS TEXT) ELSE {parameter} END";

    public override void Read(T record, RawRow reader, int ordinal, int type, string table, StorageConventions conventions)
    {
        if (type == raw.SQLITE_NULL)
        {
            set(record, null);
            return;
        }
        var isText = type == raw.SQLITE_TEXT;
        var bytes = reader.Bytes(ordinal);
        set(record, new MapBlob(isText ? MapBlob.Unescape(bytes) : bytes.ToArray(), isText));
    }

    public override object Write(T record, string table, StorageConventions conventions)
    {
        var v = get(record);
        if (v is null) return DBNull.Value;
        return v.StoredAsText ? MapBlob.Escape(v.Data) : v.Data;
    }

    public bool IsText(T record) => get(record)?.StoredAsText ?? true;
}

/// <summary>Describes how a record type maps onto a cMUD table.</summary>
internal sealed class TableSchema<T> where T : MapRecord
{
    private readonly Dictionary<string, Column<T>> _byName;

    public TableSchema(string table, string key, Func<T> factory, Func<MapDatabase, MapTable<T>> tableOf,
        Action<T, string>? touch, params Column<T>[] columns)
    {
        Table = table;
        Key = key;
        Factory = factory;
        TableOf = tableOf;
        Touch = touch;
        Columns = columns;
        for (var i = 0; i < columns.Length; i++) columns[i].Index = i;
        _byName = columns.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        if (columns.Length > 64) throw new InvalidOperationException("NullMask supports at most 64 columns.");
    }

    public string Table { get; }
    public string Key { get; }
    public Func<T> Factory { get; }
    public Func<MapDatabase, MapTable<T>> TableOf { get; }

    /// <summary>Sets the <c>Modified</c> timestamp before writing a dirty row (null if the table has none).</summary>
    public Action<T, string>? Touch { get; }

    public IReadOnlyList<Column<T>> Columns { get; }

    public Column<T>? Find(string name) => _byName.GetValueOrDefault(name);
}

/// <summary>Helpers to declare columns tersely.</summary>
internal static class Col
{
    public static IntColumn<T> Int<T>(string name, Func<T, int> get, Action<T, int> set, int nullValue = 0) where T : MapRecord =>
        new(name, get, set, nullValue);

    public static TextColumn<T> Text<T>(string name, Func<T, string> get, Action<T, string> set) where T : MapRecord =>
        new(name, get, set);

    public static TimestampColumn<T> Time<T>(string name, Func<T, string?> get, Action<T, string?> set) where T : MapRecord =>
        new(name, get, set);

    public static BoolColumn<T> Bool<T>(string name, Func<T, bool> get, Action<T, bool> set, bool nullValue) where T : MapRecord =>
        new(name, get, set, nullValue);

    public static BlobColumn<T> Blob<T>(string name, Func<T, MapBlob?> get, Action<T, MapBlob?> set) where T : MapRecord =>
        new(name, get, set);

    public static IntColumn<T> Id<T>(string name) where T : MapRecord => new(name, r => r.Id, (r, v) => r.Id = v);

    public static IntColumn<T> Color<T>(string name, Func<T, CmudColor> get, Action<T, CmudColor> set) where T : MapRecord =>
        new(name, r => get(r).Value, (r, v) => set(r, new CmudColor(v)), CmudColor.NoneValue);
}

/// <summary>Zero-copy access to the current row of a raw SQLite statement (keeps text bytes exactly as stored).</summary>
internal sealed class RawRow(sqlite3_stmt stmt, StringPool? strings = null)
{
    /// <summary>SQLite storage class of the value (call before any accessor: accessors may convert it).</summary>
    public int Type(int i) => raw.sqlite3_column_type(stmt, i);

    public bool IsNull(int i) => raw.sqlite3_column_type(stmt, i) == raw.SQLITE_NULL;

    public long Int64(int i) => raw.sqlite3_column_int64(stmt, i);

    public double Double(int i) => raw.sqlite3_column_double(stmt, i);

    /// <summary>Raw bytes of a TEXT or BLOB value, without any re-encoding.</summary>
    public ReadOnlySpan<byte> Bytes(int i) => raw.sqlite3_column_blob(stmt, i);

    public int Int(int i, int fallback) => Int(i, Type(i), fallback);

    public int Int(int i, int type, int fallback)
    {
        switch (type)
        {
            case raw.SQLITE_INTEGER:
                var l = Int64(i);
                return l > int.MaxValue ? int.MaxValue : l < int.MinValue ? int.MinValue : (int)l;
            case raw.SQLITE_FLOAT:
                return (int)Double(i);
            case raw.SQLITE_NULL:
                return fallback;
            default:
                return int.TryParse(MapText.Decode(Bytes(i)), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : fallback;
        }
    }

    public string Text(int i) => Text(i, Type(i));

    public string Text(int i, int type)
    {
        switch (type)
        {
            case raw.SQLITE_INTEGER:
                return Int64(i).ToString(CultureInfo.InvariantCulture);
            case raw.SQLITE_FLOAT:
                return Double(i).ToString(CultureInfo.InvariantCulture);
            case raw.SQLITE_NULL:
                return "";
            default:
                return MapText.Decode(Bytes(i), strings);
        }
    }

    /// <summary>The value as a CLR object: long, double, string (text) or byte[] (blob).</summary>
    public object? Value(int i) => Type(i) switch
    {
        raw.SQLITE_INTEGER => Int64(i),
        raw.SQLITE_FLOAT => Double(i),
        raw.SQLITE_TEXT => MapText.Decode(Bytes(i), strings),
        raw.SQLITE_BLOB => Bytes(i).ToArray(),
        _ => null,
    };
}
