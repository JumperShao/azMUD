using AzMud.Mapper.Model;

namespace AzMud.Mapper.Editing;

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

/// <summary>Sets a property of a record, remembering the old value. The property is set through delegates (see <see cref="MapRecordProperties"/>), not reflection.</summary>
public sealed class PropertyEdit : IMapEdit
{
    private readonly MapRecord _record;
    private readonly MapRecordProperty _property;
    private readonly object? _old;
    private readonly object? _new;

    /// <summary>Sets the property <paramref name="propertyName"/> (<c>nameof(MapRoom.X)</c>) of <paramref name="record"/>.</summary>
    public PropertyEdit(MapRecord record, string propertyName, object? value, string? description = null)
        : this(record, MapRecordProperties.Find(record.GetType(), propertyName)
                       ?? throw new ArgumentException($"{record.GetType().Name} has no settable property {propertyName}.", nameof(propertyName)),
               value, description)
    {
    }

    public PropertyEdit(MapRecord record, MapRecordProperty property, object? value, string? description = null)
    {
        if (!property.RecordType.IsInstanceOfType(record))
            throw new ArgumentException($"{property} does not apply to {record.GetType().Name}.", nameof(property));
        if (value is not null && !property.PropertyType.IsInstanceOfType(value))
            throw new ArgumentException($"{property} is {property.PropertyType.Name}, not {value.GetType().Name}.", nameof(value));
        _record = record;
        _property = property;
        _old = property.GetValue(record);
        _new = value;
        Description = description ?? $"Set {property.Name}";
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
