namespace AzMud.Mapper.Model;

/// <summary>A zone (area): one row of <c>ZoneTbl</c>. Each zone has its own coordinate space.</summary>
public sealed class MapZone : MapRecord
{
    /// <summary>cMUD's default room box size (map units).</summary>
    public const int DefaultRoomSize = 120;

    private string _name = "", _zoneFile = "", _script = "", _desc = "", _background = "";
    private int _userId, _x, _y, _z, _dx, _dy, _minX, _minY, _minZ, _maxX, _maxY, _maxZ;
    private int _xScale, _yScale, _xOffset, _yOffset, _divisor = 1, _multiplier = 1, _defSize, _defSizeY, _res;
    private int _color = CmudColor.NoneValue, _gridXInc = 120, _gridYInc = 120, _gridXOff, _gridYOff, _gridCol, _flags, _parent = -1;
    private string? _modified;

    /// <summary><c>Name</c>.</summary>
    public string Name { get => _name; set => Set(ref _name, value ?? ""); }

    /// <summary>Original zMUD per-zone map file (<c>ZoneFile</c>).</summary>
    public string ZoneFile { get => _zoneFile; set => Set(ref _zoneFile, value ?? ""); }

    public int UserId { get => _userId; set => Set(ref _userId, value); }
    public string? Modified { get => _modified; set => Set(ref _modified, value); }

    /// <summary>Legacy zone script (<c>Script</c>).</summary>
    public string Script { get => _script; set => Set(ref _script, value ?? ""); }

    /// <summary><c>Desc</c>.</summary>
    public string Description { get => _desc; set => Set(ref _desc, value ?? ""); }

    /// <summary>Last viewed position (<c>X</c>, UNVERIFIED).</summary>
    public int X { get => _x; set => Set(ref _x, value); }
    public int Y { get => _y; set => Set(ref _y, value); }
    public int Z { get => _z; set => Set(ref _z, value); }
    public int Dx { get => _dx; set => Set(ref _dx, value); }
    public int Dy { get => _dy; set => Set(ref _dy, value); }

    /// <summary>Cached bounds (<c>MinX..MaxZ</c>). Recomputed by <see cref="MapDatabase.RecomputeZoneBounds"/>.</summary>
    public int MinX { get => _minX; set => Set(ref _minX, value); }
    public int MinY { get => _minY; set => Set(ref _minY, value); }
    public int MinZ { get => _minZ; set => Set(ref _minZ, value); }
    public int MaxX { get => _maxX; set => Set(ref _maxX, value); }
    public int MaxY { get => _maxY; set => Set(ref _maxY, value); }
    public int MaxZ { get => _maxZ; set => Set(ref _maxZ, value); }

    /// <summary>Background image file (<c>Background</c>).</summary>
    public string Background { get => _background; set => Set(ref _background, value ?? ""); }

    public int XScale { get => _xScale; set => Set(ref _xScale, value); }
    public int YScale { get => _yScale; set => Set(ref _yScale, value); }
    public int XOffset { get => _xOffset; set => Set(ref _xOffset, value); }
    public int YOffset { get => _yOffset; set => Set(ref _yOffset, value); }
    public int Divisor { get => _divisor; set => Set(ref _divisor, value); }
    public int Multiplier { get => _multiplier; set => Set(ref _multiplier, value); }

    /// <summary>Default room width (<c>DefSize</c>; 0 = 120).</summary>
    public int DefSize { get => _defSize; set => Set(ref _defSize, value); }

    /// <summary>Default room height (<c>DefSizeY</c>; 0 = 120).</summary>
    public int DefSizeY { get => _defSizeY; set => Set(ref _defSizeY, value); }

    public int Res { get => _res; set => Set(ref _res, value); }

    /// <summary>Background colour (<c>Color</c>).</summary>
    public CmudColor Color { get => new(_color); set => Set(ref _color, value.Value); }

    public int GridXInc { get => _gridXInc; set => Set(ref _gridXInc, value); }
    public int GridYInc { get => _gridYInc; set => Set(ref _gridYInc, value); }
    public int GridXOff { get => _gridXOff; set => Set(ref _gridXOff, value); }
    public int GridYOff { get => _gridYOff; set => Set(ref _gridYOff, value); }

    /// <summary>Grid colour (<c>GridCol</c>, TColor).</summary>
    public CmudColor GridColor { get => new(_gridCol); set => Set(ref _gridCol, value.Value); }

    public int Flags { get => _flags; set => Set(ref _flags, value); }

    /// <summary>Parent zone in the zone tree; -1 = top level (<c>Parent</c>).</summary>
    public int ParentId { get => _parent; set => Set(ref _parent, value); }

    /// <summary>Effective default room width.</summary>
    public int RoomWidth => _defSize > 0 ? _defSize : DefaultRoomSize;

    /// <summary>Effective default room height.</summary>
    public int RoomHeight => _defSizeY > 0 ? _defSizeY : (_defSize > 0 ? _defSize : DefaultRoomSize);

    /// <summary>Distance between adjacent room centres used when auto-placing rooms (one room plus one empty cell).</summary>
    public int SpacingX => RoomWidth * 2;

    /// <summary>Vertical placement spacing.</summary>
    public int SpacingY => RoomHeight * 2;

    public override string ToString() => $"zone #{Id} {Name}";
}
