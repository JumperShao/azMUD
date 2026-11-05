namespace AzMud.Mapper.Model;

/// <summary>A room kind / room type (<c>KindTbl</c>): default colour, icon, style and border for rooms.</summary>
public sealed class MapRoomKind : MapRecord
{
    private string _name = "", _desc = "", _script = "";
    private int _iconId = -1, _color = CmudColor.NoneValue, _metaId = -1, _dx, _dy, _ref, _flags, _userId, _styleId, _parentId = -1, _pen;
    private bool _drawDef = true;
    private string? _modified;

    public string Name { get => _name; set => Set(ref _name, value ?? ""); }
    public string Description { get => _desc; set => Set(ref _desc, value ?? ""); }
    public int IconId { get => _iconId; set => Set(ref _iconId, value); }

    /// <summary>Default fill colour for rooms of this kind.</summary>
    public CmudColor Color { get => new(_color); set => Set(ref _color, value.Value); }

    public int MetaId { get => _metaId; set => Set(ref _metaId, value); }
    public int Dx { get => _dx; set => Set(ref _dx, value); }
    public int Dy { get => _dy; set => Set(ref _dy, value); }
    public int Ref { get => _ref; set => Set(ref _ref, value); }
    public int Flags { get => _flags; set => Set(ref _flags, value); }
    public string Script { get => _script; set => Set(ref _script, value ?? ""); }
    public int UserId { get => _userId; set => Set(ref _userId, value); }
    public int StyleId { get => _styleId; set => Set(ref _styleId, value); }
    public int ParentId { get => _parentId; set => Set(ref _parentId, value); }

    /// <summary>"Use default drawing" (<c>DrawDef</c>).</summary>
    public bool DrawDefault { get => _drawDef; set => Set(ref _drawDef, value); }

    /// <summary>Border pen (colour/width, UNVERIFIED encoding) (<c>Pen</c>).</summary>
    public int Pen { get => _pen; set => Set(ref _pen, value); }

    public string? Modified { get => _modified; set => Set(ref _modified, value); }

    public override string ToString() => $"kind #{Id} {Name}";
}

/// <summary>A link kind (<c>ExitKindTbl</c>): normal exit, door, locked door, or user kinds.</summary>
public sealed class MapExitKind : MapRecord
{
    /// <summary>Flag bit: the kind is a door.</summary>
    public const int DoorFlag = 1;

    /// <summary>Flag bit: the door is locked.</summary>
    public const int LockedFlag = 2;

    private string _name = "", _desc = "", _script = "";
    private int _style, _color = CmudColor.NoneValue, _innerWidth, _innerColor = CmudColor.NoneValue, _fillColor = CmudColor.NoneValue;
    private int _doorColor = CmudColor.NoneValue, _flags, _dx, _metaId = -1, _iconId = -1, _userId, _parentId = -1;
    private bool _drawDef = true;
    private string? _modified;

    public string Name { get => _name; set => Set(ref _name, value ?? ""); }
    public string Description { get => _desc; set => Set(ref _desc, value ?? ""); }

    /// <summary>
    /// Commands sent before traversing a link of this kind (e.g. <c>open %1</c>): <c>%1</c> = the direction of the door,
    /// <c>%2</c> = the door name (the map's default door name when the link has none). The door strings of Map Preferences.
    /// </summary>
    public string Script { get => _script; set => Set(ref _script, value ?? ""); }

    /// <summary>Line style (<c>Style</c>).</summary>
    public int Style { get => _style; set => Set(ref _style, value); }

    public CmudColor Color { get => new(_color); set => Set(ref _color, value.Value); }
    public int InnerWidth { get => _innerWidth; set => Set(ref _innerWidth, value); }
    public CmudColor InnerColor { get => new(_innerColor); set => Set(ref _innerColor, value.Value); }

    /// <summary>Door marker fill (white for doors, black for locked doors).</summary>
    public CmudColor FillColor { get => new(_fillColor); set => Set(ref _fillColor, value.Value); }

    public CmudColor DoorColor { get => new(_doorColor); set => Set(ref _doorColor, value.Value); }
    public int Flags { get => _flags; set => Set(ref _flags, value); }
    public int Dx { get => _dx; set => Set(ref _dx, value); }
    public int MetaId { get => _metaId; set => Set(ref _metaId, value); }
    public int IconId { get => _iconId; set => Set(ref _iconId, value); }
    public int UserId { get => _userId; set => Set(ref _userId, value); }
    public int ParentId { get => _parentId; set => Set(ref _parentId, value); }
    public bool DrawDefault { get => _drawDef; set => Set(ref _drawDef, value); }
    public string? Modified { get => _modified; set => Set(ref _modified, value); }

    /// <summary>True when the kind is a door (flag bit 0).</summary>
    public bool IsDoor => (_flags & DoorFlag) != 0;

    /// <summary>True when the kind is a locked door (flag bit 1).</summary>
    public bool IsLocked => (_flags & LockedFlag) != 0;

    public override string ToString() => $"exit kind #{Id} {Name}";
}
