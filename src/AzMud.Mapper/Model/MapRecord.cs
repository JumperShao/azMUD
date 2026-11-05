using System.Runtime.CompilerServices;

namespace AzMud.Mapper.Model;

/// <summary>
/// Base class for one row of a cMUD map table. Every column of the cMUD schema is a typed property on the
/// derived class; columns this version does not know about are kept in <see cref="ExtraColumns"/> so that
/// saving never drops data. Property setters mark the row dirty so saves are incremental.
/// </summary>
public abstract class MapRecord
{
    private Dictionary<string, object?>? _extra;

    internal IMapTable? Table { get; set; }

    /// <summary>Bit <c>i</c> set = column <c>i</c> of the table schema was SQL NULL when loaded (and is still unchanged).</summary>
    internal ulong NullMask { get; set; }

    /// <summary>Primary key of the row (ObjId, ExitId, ZoneId, ...).</summary>
    public int Id { get; internal set; }

    /// <summary>The database this record belongs to, or null while detached.</summary>
    public MapDatabase? Database => Table?.Database;

    /// <summary>
    /// Values of columns that are not part of the known cMUD schema (from other cMUD builds or third-party tools),
    /// keyed by column name. Values are <see cref="long"/>, <see cref="double"/>, <see cref="string"/>,
    /// <see cref="byte"/>[] or null, and are written back unchanged.
    /// </summary>
    public IReadOnlyDictionary<string, object?> ExtraColumns =>
        (IReadOnlyDictionary<string, object?>?)_extra ?? EmptyExtras;

    private static readonly Dictionary<string, object?> EmptyExtras = new();

    /// <summary>Sets an unknown/extra column value (marks the row dirty).</summary>
    public void SetExtraColumn(string column, object? value)
    {
        _extra ??= new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        _extra[column] = value;
        Table?.OnRecordChanged(this, column);
    }

    internal void LoadExtraColumn(string column, object? value)
    {
        _extra ??= new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        _extra[column] = value;
    }

    /// <summary>Assigns a field and raises change tracking when the value actually changes.</summary>
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? property = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Table?.OnRecordChanged(this, property);
        return true;
    }

    /// <summary>Marks this record as modified so the next save writes it.</summary>
    public void Touch() => Table?.OnRecordChanged(this, null);

    /// <summary>Copies every column (known and extra) from <paramref name="source"/>. Used by undo.</summary>
    internal void CopyExtrasFrom(MapRecord source)
    {
        _extra = source._extra is null ? null : new Dictionary<string, object?>(source._extra, StringComparer.OrdinalIgnoreCase);
        NullMask = source.NullMask;
    }
}

internal interface IMapTable
{
    MapDatabase Database { get; }
    string Name { get; }
    void OnRecordChanged(MapRecord record, string? property);
}

/// <summary>Kind of change reported by <see cref="MapDatabase.Changed"/>.</summary>
public enum MapChangeKind
{
    Added,
    Modified,
    Removed,
    /// <summary>Many changes at once (batch end, load, undo); listeners should refresh everything.</summary>
    Reset,
}

/// <summary>Describes a change to the map.</summary>
public sealed class MapChangedEventArgs(MapChangeKind kind, MapRecord? record, string? property) : EventArgs
{
    public MapChangeKind Kind { get; } = kind;
    public MapRecord? Record { get; } = record;
    /// <summary>Changed property name (for <see cref="MapChangeKind.Modified"/>), when known.</summary>
    public string? Property { get; } = property;
}

/// <summary>
/// An in-memory cMUD table: rows keyed by id, plus change tracking (added / modified / removed ids)
/// used for incremental saves.
/// </summary>
public sealed class MapTable<T> : IMapTable, IReadOnlyCollection<T> where T : MapRecord
{
    private readonly Dictionary<int, T> _rows = new();
    private readonly HashSet<int> _dirty = new();
    private readonly HashSet<int> _new = new();
    private readonly HashSet<int> _removed = new();

    internal MapTable(MapDatabase database, string name)
    {
        Database = database;
        Name = name;
    }

    public MapDatabase Database { get; }

    /// <summary>cMUD table name (ObjectTbl, ExitTbl, ...).</summary>
    public string Name { get; }

    public int Count => _rows.Count;

    /// <summary>True when rows were added, changed or removed since the last load/save.</summary>
    public bool HasChanges => _dirty.Count > 0 || _removed.Count > 0;

    internal IReadOnlyCollection<int> DirtyIds => _dirty;
    internal IReadOnlyCollection<int> RemovedIds => _removed;
    internal bool IsNew(int id) => _new.Contains(id);

    /// <summary>Largest id in the table, or -1 when empty.</summary>
    public int MaxId { get; private set; } = -1;

    public T? Get(int id) => _rows.GetValueOrDefault(id);

    public bool TryGet(int id, out T record)
    {
        if (_rows.TryGetValue(id, out var r))
        {
            record = r;
            return true;
        }
        record = null!;
        return false;
    }

    public bool Contains(int id) => _rows.ContainsKey(id);

    public IEnumerator<T> GetEnumerator() => _rows.Values.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Adds a row read from the file (not marked dirty).</summary>
    internal void Load(T record)
    {
        record.Table = this;
        _rows[record.Id] = record;
        if (record.Id > MaxId) MaxId = record.Id;
    }

    /// <summary>Adds a new row (marked for insert).</summary>
    internal void Insert(T record)
    {
        if (_rows.ContainsKey(record.Id)) throw new InvalidOperationException($"{Name} already contains id {record.Id}.");
        record.Table = this;
        _rows[record.Id] = record;
        if (record.Id > MaxId) MaxId = record.Id;
        _dirty.Add(record.Id);
        if (!_removed.Remove(record.Id)) _new.Add(record.Id);
    }

    /// <summary>Removes a row (marked for delete).</summary>
    internal bool Delete(int id)
    {
        if (!_rows.Remove(id, out var record)) return false;
        record.Table = null;
        _dirty.Remove(id);
        if (!_new.Remove(id)) _removed.Add(id);
        return true;
    }

    void IMapTable.OnRecordChanged(MapRecord record, string? property)
    {
        _dirty.Add(record.Id);
        Database.RaiseChanged(MapChangeKind.Modified, record, property);
    }

    /// <summary>Clears change tracking (after a successful save).</summary>
    internal void AcceptChanges()
    {
        _dirty.Clear();
        _new.Clear();
        _removed.Clear();
    }

    /// <summary>Marks every row as new (used when writing the whole map to a fresh file).</summary>
    internal void MarkAllNew()
    {
        _removed.Clear();
        foreach (var id in _rows.Keys)
        {
            _dirty.Add(id);
            _new.Add(id);
        }
    }
}
