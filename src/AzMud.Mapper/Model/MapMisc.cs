namespace AzMud.Mapper.Model;

/// <summary>A room note (<c>NoteTbl</c>). A room may have several.</summary>
public sealed class MapNote : MapRecord
{
    private int _objId = -1, _category, _flags, _userId;
    private string _note = "";
    private bool _deleted;
    private string? _modified;

    /// <summary>Room key (<c>ObjID</c>).</summary>
    public int RoomId
    {
        get => _objId;
        set
        {
            var old = _objId;
            if (Set(ref _objId, value)) Database?.OnNoteRoomChanged(this, old);
        }
    }

    /// <summary>Note text, CRLF separated (<c>Note</c>).</summary>
    public string Text { get => _note; set => Set(ref _note, value ?? ""); }

    public int Category { get => _category; set => Set(ref _category, value); }
    public int Flags { get => _flags; set => Set(ref _flags, value); }
    public int UserId { get => _userId; set => Set(ref _userId, value); }
    public bool IsDeleted { get => _deleted; set => Set(ref _deleted, value); }
    public string? Modified { get => _modified; set => Set(ref _modified, value); }

    internal MapNote Clone()
    {
        var c = (MapNote)MemberwiseClone();
        c.Table = null;
        c.CopyExtrasFrom(this);
        return c;
    }
}

/// <summary>
/// A portal (<c>PortalTbl</c>): a command usable from any room (e.g. <c>recall</c>) that leads to a fixed room.
/// </summary>
public sealed class MapPortal : MapRecord
{
    private int _toId, _cost, _zoneId = -1, _flags;
    private string _name = "";
    private bool _enabled = true;
    private string? _modified;

    /// <summary>Destination room key (<c>ToID</c>).</summary>
    public int ToId { get => _toId; set => Set(ref _toId, value); }

    /// <summary>Path cost of using the portal (<c>Cost</c>).</summary>
    public int Cost { get => _cost; set => Set(ref _cost, value); }

    /// <summary>Zone restriction; -1 (or 0) = usable from anywhere (<c>ZoneID</c>, INFERRED).</summary>
    public int ZoneId { get => _zoneId; set => Set(ref _zoneId, value); }

    /// <summary>Command sent to the MUD (<c>Name</c>).</summary>
    public string Command { get => _name; set => Set(ref _name, value ?? ""); }

    /// <summary>
    /// <c>Flags</c>: cMUD documents no meaning for them (every sample map has 0). azMUD keeps the portal's type in two high
    /// bits (<see cref="RecallTypeFlag"/>, <see cref="PortalTypeFlag"/>, see <see cref="PortalType"/>) and keeps any other
    /// bit as it found it.
    /// </summary>
    public int Flags { get => _flags; set => Set(ref _flags, value); }

    /// <summary>azMUD's <see cref="Flags"/> bit for a <see cref="Model.PortalType.Recall"/> portal (blocked by No Recall rooms).</summary>
    public const int RecallTypeFlag = 0x10000;

    /// <summary>
    /// azMUD's <see cref="Flags"/> bit for a <see cref="Model.PortalType.Portal"/> portal whose command would otherwise make it a
    /// recall (<c>recall</c>, <c>home</c>; see <see cref="PortalType"/>). Other portals of that type have neither bit.
    /// </summary>
    public const int PortalTypeFlag = 0x20000;

    /// <summary>
    /// The portal's type, for the rooms that block it (<see cref="RoomTravelFlags"/>): <see cref="RecallTypeFlag"/> makes
    /// it a recall, <see cref="PortalTypeFlag"/> a portal; with neither (every map cMUD wrote) a portal whose command is
    /// exactly <c>recall</c> or <c>home</c> (ignoring case and surrounding spaces) is a recall, any other a portal.
    /// </summary>
    public PortalType PortalType => TypeOf(_flags, _name);

    /// <summary>The type of a portal with <paramref name="flags"/> and <paramref name="command"/> (see <see cref="PortalType"/>).</summary>
    public static PortalType TypeOf(int flags, string command) =>
        (flags & RecallTypeFlag) != 0 ? PortalType.Recall
        : (flags & PortalTypeFlag) != 0 ? PortalType.Portal
        : IsRecallCommand(command) ? PortalType.Recall : PortalType.Portal;

    /// <summary>
    /// <paramref name="flags"/> with the type bits set for <paramref name="type"/> (other bits kept): a recall gets
    /// <see cref="RecallTypeFlag"/>; a portal gets <see cref="PortalTypeFlag"/> only when its command would make it a
    /// recall, else neither bit (as cMUD writes it).
    /// </summary>
    public static int WithType(int flags, PortalType type, string command)
    {
        flags &= ~(RecallTypeFlag | PortalTypeFlag);
        if (type == PortalType.Recall) return flags | RecallTypeFlag;
        return IsRecallCommand(command) ? flags | PortalTypeFlag : flags;
    }

    /// <summary>The commands that are recalls when the portal's flags do not say: <c>recall</c> and <c>home</c>.</summary>
    public static bool IsRecallCommand(string? command) =>
        command?.Trim() is { } c && (c.Equals("recall", StringComparison.OrdinalIgnoreCase) || c.Equals("home", StringComparison.OrdinalIgnoreCase));

    /// <summary><c>Enable</c>.</summary>
    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }

    public string? Modified { get => _modified; set => Set(ref _modified, value); }

    public override string ToString() => $"portal #{Id} '{Command}' -> {ToId}";
}

/// <summary>
/// A favourite room or folder (<c>FavTbl</c>): cMUD's Favorites list, a tree through <see cref="ParentId"/>. A favourite
/// that names a room can have children too (<c>Discworld.dbm</c> has one); a folder is a row without a room
/// (<see cref="RoomId"/> = -1, INFERRED: no sample map has one).
/// </summary>
public sealed class MapFavorite : MapRecord
{
    /// <summary><c>KindID</c> of a favourite room (every sample row has 0).</summary>
    public const int RoomKind = 0;

    /// <summary>
    /// <c>KindID</c> azMUD writes for a folder: -1, the column default (cMUD's value is unknown). Folders are recognised by
    /// <see cref="RoomId"/> = -1, not by the kind.
    /// </summary>
    public const int FolderKind = -1;

    private string _name = "";
    private int _kindId = -1, _parentId = -1, _objId = -1;

    /// <summary>The name shown in the list (<c>Name</c>).</summary>
    public string Name { get => _name; set => Set(ref _name, value ?? ""); }

    /// <summary><c>KindID</c>: <see cref="RoomKind"/> or <see cref="FolderKind"/>.</summary>
    public int KindId { get => _kindId; set => Set(ref _kindId, value); }

    /// <summary>Parent folder (<c>ParentID</c> → FavId, -1 = root).</summary>
    public int ParentId { get => _parentId; set => Set(ref _parentId, value); }

    /// <summary>Room key (<c>ObjID</c>), -1 for folders.</summary>
    public int RoomId { get => _objId; set => Set(ref _objId, value); }

    /// <summary>True for a folder: a row that names no room.</summary>
    public bool IsFolder => _objId < 0;

    public override string ToString() => IsFolder ? $"favourite folder #{Id} '{Name}'" : $"favourite #{Id} '{Name}' -> {RoomId}";
}

/// <summary>A mapper direction definition stored in the map (<c>DirTbl</c>). <c>DirType = DirId - 1</c>.</summary>
public sealed class MapDirectionRow : MapRecord
{
    private string _name = "";
    private int _dirRef, _revId, _dx, _dy, _dz;

    /// <summary>Direction name (north, ne, east...) (<c>DirName</c>).</summary>
    public string Name { get => _name; set => Set(ref _name, value ?? ""); }

    /// <summary>ASCII code of the speedwalk character (<c>DirRef</c>).</summary>
    public int SpeedwalkCode { get => _dirRef; set => Set(ref _dirRef, value); }

    /// <summary>DirId of the reverse direction (<c>RevId</c>).</summary>
    public int ReverseId { get => _revId; set => Set(ref _revId, value); }

    public int Dx { get => _dx; set => Set(ref _dx, value); }
    public int Dy { get => _dy; set => Set(ref _dy, value); }
    public int Dz { get => _dz; set => Set(ref _dz, value); }

    /// <summary>The cMUD direction code of this row.</summary>
    public MapDir Direction => MapDirs.FromCode(Id - 1);

    /// <summary>Speedwalk character.</summary>
    public char SpeedwalkChar => _dirRef is > 0 and < 128 ? (char)_dirRef : '\0';
}

/// <summary>
/// The single <c>VersTbl</c> row: schema version and the <b>next free id</b> for every table.
/// </summary>
public sealed class MapVersionInfo : MapRecord
{
    /// <summary>Schema version written by cMUD 3.x.</summary>
    public const int CurrentSchemaVersion = 42;

    private int _versNum = CurrentSchemaVersion;
    private readonly Dictionary<string, int> _counters = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Counter column names in VersTbl and the table each one belongs to.</summary>
    public static readonly IReadOnlyDictionary<string, string> CounterTables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["IconID"] = "IconTbl",
        ["MetaID"] = "MetaTbl",
        ["DrawID"] = "DrawTbl",
        ["KindID"] = "KindTbl",
        ["FavID"] = "FavTbl",
        ["ZoneID"] = "ZoneTbl",
        ["ObjID"] = "ObjectTbl",
        ["ExitKindID"] = "ExitKindTbl",
        ["NoteID"] = "NoteTbl",
        ["StyleID"] = "StyleTbl",
        ["ExitID"] = "ExitTbl",
        ["PortalID"] = "PortalTbl",
        ["DirID"] = "DirTbl",
    };

    /// <summary><c>VersNum</c>.</summary>
    public int SchemaVersion { get => _versNum; set => Set(ref _versNum, value); }

    /// <summary>Next free id for the counter column (<c>ObjID</c>, <c>ExitID</c>, ...).</summary>
    public int GetCounter(string column) => _counters.GetValueOrDefault(column, 1);

    /// <summary>Sets a counter column value.</summary>
    public void SetCounter(string column, int value)
    {
        if (_counters.TryGetValue(column, out var old) && old == value) return;
        _counters[column] = value;
        Touch();
    }

    internal void LoadCounter(string column, int value) => _counters[column] = value;

    internal IEnumerable<string> CounterNames => _counters.Keys;
}
