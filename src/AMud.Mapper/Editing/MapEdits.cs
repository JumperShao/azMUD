using System.Reflection;
using AMud.Mapper.Model;

namespace AMud.Mapper.Editing;

/// <summary>An undoable change to a map.</summary>
public interface IMapEdit
{
    /// <summary>Short human-readable description ("Delete room", "Link rooms"...).</summary>
    string Description { get; }

    void Apply(MapDatabase db);

    void Revert(MapDatabase db);
}

/// <summary>Adds a record (with an id allocated when the edit is created, so redo reuses it).</summary>
public sealed class AddRecordEdit<T>(MapTable<T> table, T record, string description = "Add") : IMapEdit where T : MapRecord
{
    public T Record { get; } = record;
    public string Description { get; } = description;

    public void Apply(MapDatabase db)
    {
        if (!table.Contains(Record.Id)) db.Add(table, Record, keepId: true);
    }

    public void Revert(MapDatabase db) => db.Remove(table, Record.Id);
}

/// <summary>Removes a record; undo re-inserts the same instance (all columns, including extra columns, preserved).</summary>
public sealed class RemoveRecordEdit<T>(MapTable<T> table, T record, string description = "Remove") : IMapEdit where T : MapRecord
{
    public T Record { get; } = record;
    public string Description { get; } = description;

    public void Apply(MapDatabase db) => db.Remove(table, Record.Id);

    public void Revert(MapDatabase db)
    {
        if (!table.Contains(Record.Id)) db.Add(table, Record, keepId: true);
    }
}

/// <summary>Sets a property of a record by name, remembering the old value.</summary>
public sealed class PropertyEdit : IMapEdit
{
    private readonly MapRecord _record;
    private readonly PropertyInfo _property;
    private readonly object? _old;
    private readonly object? _new;

    public PropertyEdit(MapRecord record, string propertyName, object? value, string? description = null)
    {
        _record = record;
        _property = record.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)
                    ?? throw new ArgumentException($"{record.GetType().Name} has no property {propertyName}.", nameof(propertyName));
        if (!_property.CanWrite) throw new ArgumentException($"{propertyName} is read-only.", nameof(propertyName));
        _old = _property.GetValue(record);
        _new = value;
        Description = description ?? $"Set {propertyName}";
    }

    public string Description { get; }

    /// <summary>True when the edit would not change anything.</summary>
    public bool IsNoOp => Equals(_old, _new);

    public void Apply(MapDatabase db) => _property.SetValue(_record, _new);

    public void Revert(MapDatabase db) => _property.SetValue(_record, _old);
}

/// <summary>Several edits applied as one undo step.</summary>
public sealed class CompositeEdit(string description, IReadOnlyList<IMapEdit> edits) : IMapEdit
{
    public string Description { get; } = description;
    public IReadOnlyList<IMapEdit> Edits { get; } = edits;

    public void Apply(MapDatabase db)
    {
        foreach (var e in Edits) e.Apply(db);
    }

    public void Revert(MapDatabase db)
    {
        for (var i = Edits.Count - 1; i >= 0; i--) Edits[i].Revert(db);
    }
}
