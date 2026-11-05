using AzMud.Mapper.Model;

namespace AzMud.Mapper.Editing;

/// <summary>
/// A public settable property of a map record type, read and written through delegates. This is what
/// <see cref="PropertyEdit"/> (and so <see cref="MapEditor.SetProperty"/>) uses instead of reflection, which the
/// trimmed app cannot rely on.
/// </summary>
public abstract class MapRecordProperty(string name, Type recordType, Type propertyType)
{
    /// <summary>The property name (<c>nameof(MapRoom.X)</c>).</summary>
    public string Name { get; } = name;

    /// <summary>The record type that declares the property.</summary>
    public Type RecordType { get; } = recordType;

    /// <summary>The property type.</summary>
    public Type PropertyType { get; } = propertyType;

    public abstract object? GetValue(MapRecord record);

    /// <summary>
    /// Sets the property. <paramref name="value"/> must be of the property type; null sets the type's default (like
    /// <see cref="System.Reflection.PropertyInfo.SetValue(object, object)"/>).
    /// </summary>
    public abstract void SetValue(MapRecord record, object? value);

    public override string ToString() => $"{RecordType.Name}.{Name}";
}

/// <summary>A <see cref="MapRecordProperty"/> of a known record and value type.</summary>
public sealed class MapRecordProperty<TRecord, TValue>(string name, Func<TRecord, TValue> get, Action<TRecord, TValue> set)
    : MapRecordProperty(name, typeof(TRecord), typeof(TValue)) where TRecord : MapRecord
{
    public TValue Get(TRecord record) => get(record);

    public void Set(TRecord record, TValue value) => set(record, value);

    public override object? GetValue(MapRecord record) => get(Cast(record));

    public override void SetValue(MapRecord record, object? value) => set(Cast(record), value switch
    {
        TValue v => v,
        null => default!,
        _ => throw new ArgumentException($"{this} is {typeof(TValue).Name}, not {value.GetType().Name}.", nameof(value)),
    });

    private TRecord Cast(MapRecord record) => record as TRecord
        ?? throw new ArgumentException($"{this} does not apply to {record.GetType().Name}.", nameof(record));
}

/// <summary>
/// The settable properties of every map record type, by name. A test checks this table against the public
/// properties of the <see cref="MapRecord"/> types, so a new property must be added here.
/// </summary>
public static class MapRecordProperties
{
    private static readonly Dictionary<Type, IReadOnlyDictionary<string, MapRecordProperty>> Tables = new();

    static MapRecordProperties()
    {
        Register(new PropertyTable<MapRoom>()
            .Add(nameof(MapRoom.Name), r => r.Name, (r, v) => r.Name = v)
            .Add(nameof(MapRoom.ShortName), r => r.ShortName, (r, v) => r.ShortName = v)
            .Add(nameof(MapRoom.Hint), r => r.Hint, (r, v) => r.Hint = v)
            .Add(nameof(MapRoom.Description), r => r.Description, (r, v) => r.Description = v)
            .Add(nameof(MapRoom.KindId), r => r.KindId, (r, v) => r.KindId = v)
            .Add(nameof(MapRoom.IconId), r => r.IconId, (r, v) => r.IconId = v)
            .Add(nameof(MapRoom.Vnum), r => r.Vnum, (r, v) => r.Vnum = v)
            .Add(nameof(MapRoom.FKey), r => r.FKey, (r, v) => r.FKey = v)
            .Add(nameof(MapRoom.X), r => r.X, (r, v) => r.X = v)
            .Add(nameof(MapRoom.Y), r => r.Y, (r, v) => r.Y = v)
            .Add(nameof(MapRoom.Z), r => r.Z, (r, v) => r.Z = v)
            .Add(nameof(MapRoom.Width), r => r.Width, (r, v) => r.Width = v)
            .Add(nameof(MapRoom.Height), r => r.Height, (r, v) => r.Height = v)
            .Add(nameof(MapRoom.ExitX), r => r.ExitX, (r, v) => r.ExitX = v)
            .Add(nameof(MapRoom.ExitY), r => r.ExitY, (r, v) => r.ExitY = v)
            .Add(nameof(MapRoom.ExitZ), r => r.ExitZ, (r, v) => r.ExitZ = v)
            .Add(nameof(MapRoom.Cost), r => r.Cost, (r, v) => r.Cost = v)
            .Add(nameof(MapRoom.Color), r => r.Color, (r, v) => r.Color = v)
            .Add(nameof(MapRoom.MetaId), r => r.MetaId, (r, v) => r.MetaId = v)
            .Add(nameof(MapRoom.StyleId), r => r.StyleId, (r, v) => r.StyleId = v)
            .Add(nameof(MapRoom.LabelDir), r => r.LabelDir, (r, v) => r.LabelDir = v)
            .Add(nameof(MapRoom.Enabled), r => r.Enabled, (r, v) => r.Enabled = v)
            .Add(nameof(MapRoom.Script), r => r.Script, (r, v) => r.Script = v)
            .Add(nameof(MapRoom.Param), r => r.Param, (r, v) => r.Param = v)
            .Add(nameof(MapRoom.UserString), r => r.UserString, (r, v) => r.UserString = v)
            .Add(nameof(MapRoom.UserInt), r => r.UserInt, (r, v) => r.UserInt = v)
            .Add(nameof(MapRoom.Content), r => r.Content, (r, v) => r.Content = v)
            .Add(nameof(MapRoom.Flags), r => r.Flags, (r, v) => r.Flags = v)
            .Add(nameof(MapRoom.IsDeleted), r => r.IsDeleted, (r, v) => r.IsDeleted = v)
            .Add(nameof(MapRoom.UserId), r => r.UserId, (r, v) => r.UserId = v)
            .Add(nameof(MapRoom.Modified), r => r.Modified, (r, v) => r.Modified = v)
            .Add(nameof(MapRoom.DateAdded), r => r.DateAdded, (r, v) => r.DateAdded = v)
            .Add(nameof(MapRoom.ServerId), r => r.ServerId, (r, v) => r.ServerId = v)
            .Add(nameof(MapRoom.ZoneId), r => r.ZoneId, (r, v) => r.ZoneId = v)
            .Add(nameof(MapRoom.DoNotEnter), r => r.DoNotEnter, (r, v) => r.DoNotEnter = v)
            .Add(nameof(MapRoom.ReloadName), r => r.ReloadName, (r, v) => r.ReloadName = v)
            .Add(nameof(MapRoom.ReloadDescription), r => r.ReloadDescription, (r, v) => r.ReloadDescription = v)
            .Add(nameof(MapRoom.ReloadExits), r => r.ReloadExits, (r, v) => r.ReloadExits = v)
            .Add(nameof(MapRoom.ForceEntry), r => r.ForceEntry, (r, v) => r.ForceEntry = v)
            .Add(nameof(MapRoom.PauseWalk), r => r.PauseWalk, (r, v) => r.PauseWalk = v)
            .Add(nameof(MapRoom.LoadBits), r => r.LoadBits, (r, v) => r.LoadBits = v));
        Register(new PropertyTable<MapExit>()
            .Add(nameof(MapExit.ReverseId), r => r.ReverseId, (r, v) => r.ReverseId = v)
            .Add(nameof(MapExit.FromId), r => r.FromId, (r, v) => r.FromId = v)
            .Add(nameof(MapExit.ToId), r => r.ToId, (r, v) => r.ToId = v)
            .Add(nameof(MapExit.KindId), r => r.KindId, (r, v) => r.KindId = v)
            .Add(nameof(MapExit.Command), r => r.Command, (r, v) => r.Command = v)
            .Add(nameof(MapExit.DoorName), r => r.DoorName, (r, v) => r.DoorName = v)
            .Add(nameof(MapExit.Label), r => r.Label, (r, v) => r.Label = v)
            .Add(nameof(MapExit.X0), r => r.X0, (r, v) => r.X0 = v)
            .Add(nameof(MapExit.Y0), r => r.Y0, (r, v) => r.Y0 = v)
            .Add(nameof(MapExit.Z0), r => r.Z0, (r, v) => r.Z0 = v)
            .Add(nameof(MapExit.X1), r => r.X1, (r, v) => r.X1 = v)
            .Add(nameof(MapExit.Y1), r => r.Y1, (r, v) => r.Y1 = v)
            .Add(nameof(MapExit.Z1), r => r.Z1, (r, v) => r.Z1 = v)
            .Add(nameof(MapExit.Distance), r => r.Distance, (r, v) => r.Distance = v)
            .Add(nameof(MapExit.Script), r => r.Script, (r, v) => r.Script = v)
            .Add(nameof(MapExit.Color), r => r.Color, (r, v) => r.Color = v)
            .Add(nameof(MapExit.MetaId), r => r.MetaId, (r, v) => r.MetaId = v)
            .Add(nameof(MapExit.DrawReverse), r => r.DrawReverse, (r, v) => r.DrawReverse = v)
            .Add(nameof(MapExit.Direction), r => r.Direction, (r, v) => r.Direction = v)
            .Add(nameof(MapExit.ArrivalDirection), r => r.ArrivalDirection, (r, v) => r.ArrivalDirection = v)
            .Add(nameof(MapExit.Tested), r => r.Tested, (r, v) => r.Tested = v)
            .Add(nameof(MapExit.Flags), r => r.Flags, (r, v) => r.Flags = v)
            .Add(nameof(MapExit.UserId), r => r.UserId, (r, v) => r.UserId = v)
            .Add(nameof(MapExit.Modified), r => r.Modified, (r, v) => r.Modified = v));
        Register(new PropertyTable<MapZone>()
            .Add(nameof(MapZone.Name), r => r.Name, (r, v) => r.Name = v)
            .Add(nameof(MapZone.ZoneFile), r => r.ZoneFile, (r, v) => r.ZoneFile = v)
            .Add(nameof(MapZone.UserId), r => r.UserId, (r, v) => r.UserId = v)
            .Add(nameof(MapZone.Modified), r => r.Modified, (r, v) => r.Modified = v)
            .Add(nameof(MapZone.Script), r => r.Script, (r, v) => r.Script = v)
            .Add(nameof(MapZone.Description), r => r.Description, (r, v) => r.Description = v)
            .Add(nameof(MapZone.X), r => r.X, (r, v) => r.X = v)
            .Add(nameof(MapZone.Y), r => r.Y, (r, v) => r.Y = v)
            .Add(nameof(MapZone.Z), r => r.Z, (r, v) => r.Z = v)
            .Add(nameof(MapZone.Dx), r => r.Dx, (r, v) => r.Dx = v)
            .Add(nameof(MapZone.Dy), r => r.Dy, (r, v) => r.Dy = v)
            .Add(nameof(MapZone.MinX), r => r.MinX, (r, v) => r.MinX = v)
            .Add(nameof(MapZone.MinY), r => r.MinY, (r, v) => r.MinY = v)
            .Add(nameof(MapZone.MinZ), r => r.MinZ, (r, v) => r.MinZ = v)
            .Add(nameof(MapZone.MaxX), r => r.MaxX, (r, v) => r.MaxX = v)
            .Add(nameof(MapZone.MaxY), r => r.MaxY, (r, v) => r.MaxY = v)
            .Add(nameof(MapZone.MaxZ), r => r.MaxZ, (r, v) => r.MaxZ = v)
            .Add(nameof(MapZone.Background), r => r.Background, (r, v) => r.Background = v)
            .Add(nameof(MapZone.XScale), r => r.XScale, (r, v) => r.XScale = v)
            .Add(nameof(MapZone.YScale), r => r.YScale, (r, v) => r.YScale = v)
            .Add(nameof(MapZone.XOffset), r => r.XOffset, (r, v) => r.XOffset = v)
            .Add(nameof(MapZone.YOffset), r => r.YOffset, (r, v) => r.YOffset = v)
            .Add(nameof(MapZone.Divisor), r => r.Divisor, (r, v) => r.Divisor = v)
            .Add(nameof(MapZone.Multiplier), r => r.Multiplier, (r, v) => r.Multiplier = v)
            .Add(nameof(MapZone.DefSize), r => r.DefSize, (r, v) => r.DefSize = v)
            .Add(nameof(MapZone.DefSizeY), r => r.DefSizeY, (r, v) => r.DefSizeY = v)
            .Add(nameof(MapZone.Res), r => r.Res, (r, v) => r.Res = v)
            .Add(nameof(MapZone.Color), r => r.Color, (r, v) => r.Color = v)
            .Add(nameof(MapZone.GridXInc), r => r.GridXInc, (r, v) => r.GridXInc = v)
            .Add(nameof(MapZone.GridYInc), r => r.GridYInc, (r, v) => r.GridYInc = v)
            .Add(nameof(MapZone.GridXOff), r => r.GridXOff, (r, v) => r.GridXOff = v)
            .Add(nameof(MapZone.GridYOff), r => r.GridYOff, (r, v) => r.GridYOff = v)
            .Add(nameof(MapZone.GridColor), r => r.GridColor, (r, v) => r.GridColor = v)
            .Add(nameof(MapZone.Flags), r => r.Flags, (r, v) => r.Flags = v)
            .Add(nameof(MapZone.ParentId), r => r.ParentId, (r, v) => r.ParentId = v));
        Register(new PropertyTable<MapNote>()
            .Add(nameof(MapNote.RoomId), r => r.RoomId, (r, v) => r.RoomId = v)
            .Add(nameof(MapNote.Text), r => r.Text, (r, v) => r.Text = v)
            .Add(nameof(MapNote.Category), r => r.Category, (r, v) => r.Category = v)
            .Add(nameof(MapNote.Flags), r => r.Flags, (r, v) => r.Flags = v)
            .Add(nameof(MapNote.UserId), r => r.UserId, (r, v) => r.UserId = v)
            .Add(nameof(MapNote.IsDeleted), r => r.IsDeleted, (r, v) => r.IsDeleted = v)
            .Add(nameof(MapNote.Modified), r => r.Modified, (r, v) => r.Modified = v));
        Register(new PropertyTable<MapLabel>()
            .Add(nameof(MapLabel.X), r => r.X, (r, v) => r.X = v)
            .Add(nameof(MapLabel.Y), r => r.Y, (r, v) => r.Y = v)
            .Add(nameof(MapLabel.Z), r => r.Z, (r, v) => r.Z = v)
            .Add(nameof(MapLabel.Width), r => r.Width, (r, v) => r.Width = v)
            .Add(nameof(MapLabel.Height), r => r.Height, (r, v) => r.Height = v)
            .Add(nameof(MapLabel.Text), r => r.Text, (r, v) => r.Text = v)
            .Add(nameof(MapLabel.Hint), r => r.Hint, (r, v) => r.Hint = v)
            .Add(nameof(MapLabel.MetaId), r => r.MetaId, (r, v) => r.MetaId = v)
            .Add(nameof(MapLabel.StyleId), r => r.StyleId, (r, v) => r.StyleId = v)
            .Add(nameof(MapLabel.ZoneId), r => r.ZoneId, (r, v) => r.ZoneId = v)
            .Add(nameof(MapLabel.Flags), r => r.Flags, (r, v) => r.Flags = v)
            .Add(nameof(MapLabel.UserId), r => r.UserId, (r, v) => r.UserId = v)
            .Add(nameof(MapLabel.Modified), r => r.Modified, (r, v) => r.Modified = v));
        Register(new PropertyTable<MapPortal>()
            .Add(nameof(MapPortal.ToId), r => r.ToId, (r, v) => r.ToId = v)
            .Add(nameof(MapPortal.Cost), r => r.Cost, (r, v) => r.Cost = v)
            .Add(nameof(MapPortal.ZoneId), r => r.ZoneId, (r, v) => r.ZoneId = v)
            .Add(nameof(MapPortal.Command), r => r.Command, (r, v) => r.Command = v)
            .Add(nameof(MapPortal.Flags), r => r.Flags, (r, v) => r.Flags = v)
            .Add(nameof(MapPortal.Enabled), r => r.Enabled, (r, v) => r.Enabled = v)
            .Add(nameof(MapPortal.Modified), r => r.Modified, (r, v) => r.Modified = v));
        Register(new PropertyTable<MapRoomKind>()
            .Add(nameof(MapRoomKind.Name), r => r.Name, (r, v) => r.Name = v)
            .Add(nameof(MapRoomKind.Description), r => r.Description, (r, v) => r.Description = v)
            .Add(nameof(MapRoomKind.IconId), r => r.IconId, (r, v) => r.IconId = v)
            .Add(nameof(MapRoomKind.Color), r => r.Color, (r, v) => r.Color = v)
            .Add(nameof(MapRoomKind.MetaId), r => r.MetaId, (r, v) => r.MetaId = v)
            .Add(nameof(MapRoomKind.Dx), r => r.Dx, (r, v) => r.Dx = v)
            .Add(nameof(MapRoomKind.Dy), r => r.Dy, (r, v) => r.Dy = v)
            .Add(nameof(MapRoomKind.Ref), r => r.Ref, (r, v) => r.Ref = v)
            .Add(nameof(MapRoomKind.Flags), r => r.Flags, (r, v) => r.Flags = v)
            .Add(nameof(MapRoomKind.Script), r => r.Script, (r, v) => r.Script = v)
            .Add(nameof(MapRoomKind.UserId), r => r.UserId, (r, v) => r.UserId = v)
            .Add(nameof(MapRoomKind.StyleId), r => r.StyleId, (r, v) => r.StyleId = v)
            .Add(nameof(MapRoomKind.ParentId), r => r.ParentId, (r, v) => r.ParentId = v)
            .Add(nameof(MapRoomKind.DrawDefault), r => r.DrawDefault, (r, v) => r.DrawDefault = v)
            .Add(nameof(MapRoomKind.Pen), r => r.Pen, (r, v) => r.Pen = v)
            .Add(nameof(MapRoomKind.Modified), r => r.Modified, (r, v) => r.Modified = v));
        Register(new PropertyTable<MapExitKind>()
            .Add(nameof(MapExitKind.Name), r => r.Name, (r, v) => r.Name = v)
            .Add(nameof(MapExitKind.Description), r => r.Description, (r, v) => r.Description = v)
            .Add(nameof(MapExitKind.Script), r => r.Script, (r, v) => r.Script = v)
            .Add(nameof(MapExitKind.Style), r => r.Style, (r, v) => r.Style = v)
            .Add(nameof(MapExitKind.Color), r => r.Color, (r, v) => r.Color = v)
            .Add(nameof(MapExitKind.InnerWidth), r => r.InnerWidth, (r, v) => r.InnerWidth = v)
            .Add(nameof(MapExitKind.InnerColor), r => r.InnerColor, (r, v) => r.InnerColor = v)
            .Add(nameof(MapExitKind.FillColor), r => r.FillColor, (r, v) => r.FillColor = v)
            .Add(nameof(MapExitKind.DoorColor), r => r.DoorColor, (r, v) => r.DoorColor = v)
            .Add(nameof(MapExitKind.Flags), r => r.Flags, (r, v) => r.Flags = v)
            .Add(nameof(MapExitKind.Dx), r => r.Dx, (r, v) => r.Dx = v)
            .Add(nameof(MapExitKind.MetaId), r => r.MetaId, (r, v) => r.MetaId = v)
            .Add(nameof(MapExitKind.IconId), r => r.IconId, (r, v) => r.IconId = v)
            .Add(nameof(MapExitKind.UserId), r => r.UserId, (r, v) => r.UserId = v)
            .Add(nameof(MapExitKind.ParentId), r => r.ParentId, (r, v) => r.ParentId = v)
            .Add(nameof(MapExitKind.DrawDefault), r => r.DrawDefault, (r, v) => r.DrawDefault = v)
            .Add(nameof(MapExitKind.Modified), r => r.Modified, (r, v) => r.Modified = v));
        Register(new PropertyTable<MapMeta>()
            .Add(nameof(MapMeta.X), r => r.X, (r, v) => r.X = v)
            .Add(nameof(MapMeta.Y), r => r.Y, (r, v) => r.Y = v)
            .Add(nameof(MapMeta.Z), r => r.Z, (r, v) => r.Z = v)
            .Add(nameof(MapMeta.Dx), r => r.Dx, (r, v) => r.Dx = v)
            .Add(nameof(MapMeta.Dy), r => r.Dy, (r, v) => r.Dy = v)
            .Add(nameof(MapMeta.Label), r => r.Label, (r, v) => r.Label = v)
            .Add(nameof(MapMeta.DrawData), r => r.DrawData, (r, v) => r.DrawData = v)
            .Add(nameof(MapMeta.HasData), r => r.HasData, (r, v) => r.HasData = v)
            .Add(nameof(MapMeta.Ref), r => r.Ref, (r, v) => r.Ref = v)
            .Add(nameof(MapMeta.Uid1), r => r.Uid1, (r, v) => r.Uid1 = v)
            .Add(nameof(MapMeta.Uid2), r => r.Uid2, (r, v) => r.Uid2 = v)
            .Add(nameof(MapMeta.IconId), r => r.IconId, (r, v) => r.IconId = v)
            .Add(nameof(MapMeta.ZoneId), r => r.ZoneId, (r, v) => r.ZoneId = v)
            .Add(nameof(MapMeta.Color), r => r.Color, (r, v) => r.Color = v)
            .Add(nameof(MapMeta.Flags), r => r.Flags, (r, v) => r.Flags = v)
            .Add(nameof(MapMeta.ParentId), r => r.ParentId, (r, v) => r.ParentId = v)
            .Add(nameof(MapMeta.UserId), r => r.UserId, (r, v) => r.UserId = v)
            .Add(nameof(MapMeta.Modified), r => r.Modified, (r, v) => r.Modified = v));
        Register(new PropertyTable<MapStyle>()
            .Add(nameof(MapStyle.Name), r => r.Name, (r, v) => r.Name = v)
            .Add(nameof(MapStyle.ParentId), r => r.ParentId, (r, v) => r.ParentId = v)
            .Add(nameof(MapStyle.FontName), r => r.FontName, (r, v) => r.FontName = v)
            .Add(nameof(MapStyle.FontSize), r => r.FontSize, (r, v) => r.FontSize = v)
            .Add(nameof(MapStyle.FontStyle), r => r.FontStyle, (r, v) => r.FontStyle = v)
            .Add(nameof(MapStyle.Color), r => r.Color, (r, v) => r.Color = v)
            .Add(nameof(MapStyle.Color2), r => r.Color2, (r, v) => r.Color2 = v)
            .Add(nameof(MapStyle.Flags), r => r.Flags, (r, v) => r.Flags = v)
            .Add(nameof(MapStyle.UserId), r => r.UserId, (r, v) => r.UserId = v)
            .Add(nameof(MapStyle.Modified), r => r.Modified, (r, v) => r.Modified = v));
        Register(new PropertyTable<MapIcon>()
            .Add(nameof(MapIcon.Bitmap), r => r.Bitmap, (r, v) => r.Bitmap = v)
            .Add(nameof(MapIcon.Filename), r => r.Filename, (r, v) => r.Filename = v)
            .Add(nameof(MapIcon.Uid1), r => r.Uid1, (r, v) => r.Uid1 = v)
            .Add(nameof(MapIcon.Uid2), r => r.Uid2, (r, v) => r.Uid2 = v)
            .Add(nameof(MapIcon.UserId), r => r.UserId, (r, v) => r.UserId = v)
            .Add(nameof(MapIcon.Modified), r => r.Modified, (r, v) => r.Modified = v));
        Register(new PropertyTable<MapFavorite>()
            .Add(nameof(MapFavorite.Name), r => r.Name, (r, v) => r.Name = v)
            .Add(nameof(MapFavorite.KindId), r => r.KindId, (r, v) => r.KindId = v)
            .Add(nameof(MapFavorite.ParentId), r => r.ParentId, (r, v) => r.ParentId = v)
            .Add(nameof(MapFavorite.RoomId), r => r.RoomId, (r, v) => r.RoomId = v));
        Register(new PropertyTable<MapDirectionRow>()
            .Add(nameof(MapDirectionRow.Name), r => r.Name, (r, v) => r.Name = v)
            .Add(nameof(MapDirectionRow.SpeedwalkCode), r => r.SpeedwalkCode, (r, v) => r.SpeedwalkCode = v)
            .Add(nameof(MapDirectionRow.ReverseId), r => r.ReverseId, (r, v) => r.ReverseId = v)
            .Add(nameof(MapDirectionRow.Dx), r => r.Dx, (r, v) => r.Dx = v)
            .Add(nameof(MapDirectionRow.Dy), r => r.Dy, (r, v) => r.Dy = v)
            .Add(nameof(MapDirectionRow.Dz), r => r.Dz, (r, v) => r.Dz = v));
        Register(new PropertyTable<MapVersionInfo>()
            .Add(nameof(MapVersionInfo.SchemaVersion), r => r.SchemaVersion, (r, v) => r.SchemaVersion = v));
    }

    /// <summary>The settable properties of a record type (empty for an unknown type).</summary>
    public static IReadOnlyCollection<MapRecordProperty> Of(Type recordType) =>
        Tables.TryGetValue(recordType, out var t) ? (IReadOnlyCollection<MapRecordProperty>)t.Values : [];

    /// <summary>Finds a settable property of a record type by name (case-sensitive, like <c>nameof</c>).</summary>
    public static MapRecordProperty? Find(Type recordType, string name) =>
        Tables.TryGetValue(recordType, out var t) ? t.GetValueOrDefault(name) : null;

    private static void Register<T>(PropertyTable<T> table) where T : MapRecord => Tables[typeof(T)] = table.Properties;

    private sealed class PropertyTable<T> where T : MapRecord
    {
        public Dictionary<string, MapRecordProperty> Properties { get; } = new(StringComparer.Ordinal);

        public PropertyTable<T> Add<TValue>(string name, Func<T, TValue> get, Action<T, TValue> set)
        {
            Properties.Add(name, new MapRecordProperty<T, TValue>(name, get, set));
            return this;
        }
    }
}
