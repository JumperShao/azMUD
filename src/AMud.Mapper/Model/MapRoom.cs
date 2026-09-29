namespace AMud.Mapper.Model;

/// <summary>Known bits of <c>ObjectTbl.Flags</c> (see docs/formats/cmud-map-dbm.md §4.1; mostly INFERRED).</summary>
[Flags]
public enum RoomFlags
{
    None = 0,
    /// <summary>Reload flag (bit 8). cMUD rooms with only this bit usually have an empty description.</summary>
    Reload8 = 8,
    /// <summary>Reload flag (bit 16).</summary>
    Reload16 = 16,
    /// <summary>Reload flag (bit 32).</summary>
    Reload32 = 32,
    /// <summary>All three reload bits.</summary>
    ReloadAll = Reload8 | Reload16 | Reload32,
    /// <summary>
    /// Set on GMCP-mapped rooms in the 2011 sample (1032 = 1024+8). Interpreted as "real vNum loaded" (INFERRED).
    /// </summary>
    RealVnum = 1024,
}

/// <summary>A room: one row of <c>ObjectTbl</c>. Property names follow cMUD's column meaning; the column name is noted on each.</summary>
public sealed class MapRoom : MapRecord
{
    /// <summary><c>Cost</c> value meaning "Do Not Enter".</summary>
    public const int DoNotEnterCost = int.MaxValue;

    private string _name = "", _shortName = "", _hint = "", _description = "", _script = "", _param = "", _userStr = "", _content = "";
    private int _kindId, _iconId = -1, _vnum, _fKey, _x, _y, _z, _dx, _dy, _exitX, _exitY, _exitZ, _cost;
    private int _color = CmudColor.NoneValue, _metaId = -1, _styleId, _labelDir = (int)MapDir.None, _userInt, _flags, _userId, _serverId = -1, _zoneId = 1;
    private bool _enabled = true, _deleted;
    private string? _modified, _dateAdded;

    /// <summary>Room key (<c>ObjId</c>).</summary>
    public int Key => Id;

    /// <summary>Room name / short description as captured from the MUD (<c>Name</c>).</summary>
    public string Name { get => _name; set => Set(ref _name, value ?? ""); }

    /// <summary>Short name / room ID used as label and in scripts (<c>IDName</c>).</summary>
    public string ShortName { get => _shortName; set => Set(ref _shortName, value ?? ""); }

    /// <summary>Tooltip text (<c>Hint</c>).</summary>
    public string Hint { get => _hint; set => Set(ref _hint, value ?? ""); }

    /// <summary>Room description, CRLF separated (<c>Desc</c>).</summary>
    public string Description { get => _description; set => Set(ref _description, value ?? ""); }

    /// <summary>Room kind → <see cref="MapRoomKind"/> (<c>KindID</c>).</summary>
    public int KindId { get => _kindId; set => Set(ref _kindId, value); }

    /// <summary><c>IconID</c> → IconTbl (-1 = none).</summary>
    public int IconId { get => _iconId; set => Set(ref _iconId, value); }

    /// <summary>MUD room number (vnum) (<c>RefNum</c>). Unique only within a zone.</summary>
    public int Vnum
    {
        get => _vnum;
        set
        {
            var old = _vnum;
            if (Set(ref _vnum, value)) Database?.OnRoomVnumChanged(this, old);
        }
    }

    /// <summary>Legacy zMUD key (<c>fKey</c>).</summary>
    public int FKey { get => _fKey; set => Set(ref _fKey, value); }

    /// <summary>X (east) of the room centre, map units (<c>X</c>).</summary>
    public int X { get => _x; set => Set(ref _x, value); }

    /// <summary>Y (south) of the room centre, map units (<c>Y</c>).</summary>
    public int Y { get => _y; set => Set(ref _y, value); }

    /// <summary>Level (<c>Z</c>).</summary>
    public int Z { get => _z; set => Set(ref _z, value); }

    /// <summary>Room box width override; 0 = zone default (<c>Dx</c>).</summary>
    public int Width { get => _dx; set => Set(ref _dx, value); }

    /// <summary>Room box height override; 0 = zone default (<c>Dy</c>).</summary>
    public int Height { get => _dy; set => Set(ref _dy, value); }

    /// <summary><c>ExitX</c> (unused by known maps).</summary>
    public int ExitX { get => _exitX; set => Set(ref _exitX, value); }

    /// <summary><c>ExitY</c> (unused by known maps).</summary>
    public int ExitY { get => _exitY; set => Set(ref _exitY, value); }

    /// <summary><c>ExitZ</c> (unused by known maps).</summary>
    public int ExitZ { get => _exitZ; set => Set(ref _exitZ, value); }

    /// <summary>Speedwalk cost of entering the room; 0/1 normal; <see cref="DoNotEnterCost"/> = Do Not Enter (<c>Cost</c>).</summary>
    public int Cost { get => _cost; set => Set(ref _cost, value); }

    /// <summary>Fill colour (TColor, BGR; clNone = default) (<c>Color</c>).</summary>
    public CmudColor Color { get => new(_color); set => Set(ref _color, value.Value); }

    /// <summary><c>MetaID</c> → MetaTbl.</summary>
    public int MetaId { get => _metaId; set => Set(ref _metaId, value); }

    /// <summary>Label style → StyleTbl (<c>StyleID</c>).</summary>
    public int StyleId { get => _styleId; set => Set(ref _styleId, value); }

    /// <summary>Side on which the room label is drawn; <see cref="MapDir.None"/> = no label (<c>LabelDir</c>).</summary>
    public MapDir LabelDir { get => MapDirs.FromCode(_labelDir); set => Set(ref _labelDir, (int)value); }

    internal int LabelDirRaw { get => _labelDir; set => Set(ref _labelDir, value, nameof(LabelDir)); }

    /// <summary><c>Enabled</c> ('Y'/'N'). Disabled rooms are not used by the path finder.</summary>
    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }

    /// <summary>Legacy (zMUD / cMUD 2) room script (<c>Script</c>), see <see cref="LegacyScript"/>.</summary>
    public string Script { get => _script; set => Set(ref _script, value ?? ""); }

    /// <summary><c>Param</c> (unused by known maps).</summary>
    public string Param { get => _param; set => Set(ref _param, value ?? ""); }

    /// <summary>User string (<c>UserStr</c>), exposed as <c>%roomflags</c>.</summary>
    public string UserString { get => _userStr; set => Set(ref _userStr, value ?? ""); }

    /// <summary>User integer (<c>UserInt</c>), exposed as <c>%roomint</c>.</summary>
    public int UserInt { get => _userInt; set => Set(ref _userInt, value); }

    /// <summary>Database-module contents cross-reference (<c>Content</c>), <c>%roomcontents</c>.</summary>
    public string Content { get => _content; set => Set(ref _content, value ?? ""); }

    /// <summary>Raw flag bits (<c>Flags</c>).</summary>
    public RoomFlags Flags { get => (RoomFlags)_flags; set => Set(ref _flags, (int)value); }

    /// <summary>Soft-delete flag (<c>Deleted</c>). Soft-deleted rooms are kept for round-tripping but hidden from queries.</summary>
    public bool IsDeleted
    {
        get => _deleted;
        set
        {
            if (Set(ref _deleted, value)) Database?.OnRoomIndexChanged(this, _zoneId);
        }
    }

    /// <summary><c>UserID</c>.</summary>
    public int UserId { get => _userId; set => Set(ref _userId, value); }

    /// <summary><c>Modified</c> timestamp text (<c>yyyy-MM-dd HH:mm:ss</c>).</summary>
    public string? Modified { get => _modified; set => Set(ref _modified, value); }

    /// <summary><c>DateAdded</c> timestamp text.</summary>
    public string? DateAdded { get => _dateAdded; set => Set(ref _dateAdded, value); }

    /// <summary><c>ServerID</c>.</summary>
    public int ServerId { get => _serverId; set => Set(ref _serverId, value); }

    /// <summary>Zone → <see cref="MapZone"/> (<c>ZoneID</c>).</summary>
    public int ZoneId
    {
        get => _zoneId;
        set
        {
            var old = _zoneId;
            if (Set(ref _zoneId, value)) Database?.OnRoomIndexChanged(this, old);
        }
    }

    /// <summary>True when <see cref="Cost"/> is the Do Not Enter value.</summary>
    public bool DoNotEnter
    {
        get => _cost == DoNotEnterCost;
        set => Cost = value ? DoNotEnterCost : (_cost == DoNotEnterCost ? 0 : _cost);
    }

    /// <summary>Parsed legacy script (zMUD <c>Event\x1Escript</c> entries separated by <c>\x1D</c>).</summary>
    public IReadOnlyList<(string Event, string Script)> LegacyScript => MapScripts.ParseLegacy(_script);

    /// <summary>Notes attached to this room (NoteTbl rows, not deleted).</summary>
    public IEnumerable<MapNote> Notes => Database?.NotesFor(Id) ?? [];

    /// <summary>All notes joined with CRLF (what <c>%roomnote</c> returns).</summary>
    public string NoteText => string.Join("\r\n", Notes.Select(n => n.Text));

    /// <summary>Exits leaving this room.</summary>
    public IReadOnlyList<MapExit> Exits => Database?.ExitsFrom(Id) ?? [];

    /// <summary>The zone record, if present.</summary>
    public MapZone? Zone => Database?.Zones.Get(_zoneId);

    public override string ToString() => $"#{Id} {Name} (vnum {Vnum}, zone {ZoneId}, {X},{Y},{Z})";

    /// <summary>Returns a detached copy with all columns (including extra columns). Used by undo.</summary>
    public MapRoom Clone()
    {
        var c = (MapRoom)MemberwiseClone();
        c.Table = null;
        c.CopyExtrasFrom(this);
        return c;
    }
}

/// <summary>Helpers for the legacy room/zone <c>Script</c> column encodings (docs §4.2).</summary>
public static class MapScripts
{
    /// <summary>
    /// Parses a legacy script. zMUD form: <c>Event\x1Escript</c> entries separated by <c>\x1D</c>.
    /// cMUD record form (<c>key=value|...</c>) is returned as a single ("", text) entry.
    /// Plain text without separators is returned as ("All", text).
    /// </summary>
    public static IReadOnlyList<(string Event, string Script)> ParseLegacy(string? script)
    {
        if (string.IsNullOrEmpty(script)) return [];
        if (script.IndexOf('\x1E') < 0) return [("All", script)];
        var list = new List<(string, string)>();
        foreach (var entry in script.Split('\x1D'))
        {
            if (entry.Length == 0) continue;
            var sep = entry.IndexOf('\x1E');
            list.Add(sep < 0 ? ("All", entry) : (entry[..sep], entry[(sep + 1)..]));
        }
        return list;
    }

    /// <summary>The effective "run on entry" script: non-empty bodies of the <c>All</c> event.</summary>
    public static string EntryScript(string? script) =>
        string.Join(";", ParseLegacy(script).Where(e => e.Event.Equals("All", StringComparison.OrdinalIgnoreCase) && e.Script.Length > 0).Select(e => e.Script));
}
