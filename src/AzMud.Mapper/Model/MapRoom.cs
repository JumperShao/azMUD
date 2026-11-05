namespace AzMud.Mapper.Model;

/// <summary>
/// Known bits of <c>ObjectTbl.Flags</c> (see docs/formats/cmud-map-dbm.md §4.1; mostly INFERRED). Bits azMUD does not
/// know are kept as they are.
/// </summary>
[Flags]
public enum RoomFlags
{
    None = 0,
    /// <summary>Raw bit 8: <see cref="ReloadDescription"/>.</summary>
    Reload8 = 8,
    /// <summary>Raw bit 16: <see cref="ReloadExits"/>.</summary>
    Reload16 = 16,
    /// <summary>Raw bit 32: <see cref="ReloadName"/>.</summary>
    Reload32 = 32,
    /// <summary>
    /// "Reload description" (<c>%roomload</c> 2). Rooms with only this bit almost always have an empty description in
    /// every sample map (INFERRED, strong).
    /// </summary>
    ReloadDescription = Reload8,
    /// <summary>
    /// "Reload exits" (<c>%roomload</c> 4). Rooms with this bit have more unexplored stubs than others (INFERRED, weak).
    /// </summary>
    ReloadExits = Reload16,
    /// <summary>
    /// "Reload name" (<c>%roomload</c> 1). The only rooms with an empty name and some reload bits but not all three
    /// have this bit (INFERRED, weak).
    /// </summary>
    ReloadName = Reload32,
    /// <summary>All three reload bits.</summary>
    ReloadAll = Reload8 | Reload16 | Reload32,
    /// <summary>
    /// "Force entry into this room" (Room Properties › Other). VERIFIED: a map the user saved from cMUD with one room of
    /// each flag (references/custom/Aardwolf.dbm, October 2026) has <c>Flags = 4</c> on its Force Entry room. (azMUD used
    /// 64 before it was known; no map has it.)
    /// </summary>
    ForceEntry = 4,
    /// <summary>
    /// "Pause when speedwalking" (Room Properties › Other; <c>%walkactive</c>: "paused ... via #PAUSE, #STOP, or the Pause
    /// During speedwalking flag for the room"): a walk that reaches the room pauses there until #STEP or Resume. VERIFIED:
    /// the same sample's Pause room has <c>Flags = 512</c>.
    /// </summary>
    PauseWalk = 512,
    /// <summary>
    /// "Real vNum": the room's <c>RefNum</c> is the MUD's room number (from GMCP or the MUD's output), not one the mapper
    /// assigned. VERIFIED: cMUD's Map Preferences › Appearance has "Color rooms without Real vNum" (<c>ColorvNum</c>,
    /// <c>RealCol</c>); in the user's 2021 map the 11,541 rooms with it have unique MUD vnums and the 13 without it
    /// have <c>RefNum = ObjId</c> (auto-numbered) or none.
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

    /// <summary>No Portal: a <c>NoPortal</c> word in <see cref="UserString"/> (<see cref="RoomTravelFlags"/>).</summary>
    public bool IsNoPortal => RoomTravelFlags.IsNoPortal(_userStr);

    /// <summary>No Recall: a <c>NoRecall</c> word in <see cref="UserString"/> (<see cref="RoomTravelFlags"/>).</summary>
    public bool IsNoRecall => RoomTravelFlags.IsNoRecall(_userStr);

    /// <summary>Maze: a <c>Maze</c> word in <see cref="UserString"/> (<see cref="RoomTravelFlags"/>).</summary>
    public bool IsMaze => RoomTravelFlags.IsMaze(_userStr);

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

    /// <summary>Reload the room name the next time the room is entered in Map mode (<see cref="RoomFlags.ReloadName"/>).</summary>
    public bool ReloadName { get => HasFlag(RoomFlags.ReloadName); set => SetFlag(RoomFlags.ReloadName, value); }

    /// <summary>Reload the description the next time the room is entered in Map mode (<see cref="RoomFlags.ReloadDescription"/>).</summary>
    public bool ReloadDescription { get => HasFlag(RoomFlags.ReloadDescription); set => SetFlag(RoomFlags.ReloadDescription, value); }

    /// <summary>Reload the exits the next time the room is entered in Map mode (<see cref="RoomFlags.ReloadExits"/>).</summary>
    public bool ReloadExits { get => HasFlag(RoomFlags.ReloadExits); set => SetFlag(RoomFlags.ReloadExits, value); }

    /// <summary>
    /// "Force Entry": a move into this room is confirmed as soon as it is sent, without waiting for room data
    /// (<see cref="RoomFlags.ForceEntry"/>, cMUD's bit 4).
    /// </summary>
    public bool ForceEntry { get => HasFlag(RoomFlags.ForceEntry); set => SetFlag(RoomFlags.ForceEntry, value); }

    /// <summary>"Pause when speedwalking": a walk that reaches this room pauses there (<see cref="RoomFlags.PauseWalk"/>).</summary>
    public bool PauseWalk { get => HasFlag(RoomFlags.PauseWalk); set => SetFlag(RoomFlags.PauseWalk, value); }

    /// <summary>
    /// The reload flags as <c>%roomload</c> numbers them: 1 name, 2 description, 4 exits (azMUD also reports 8 for
    /// <see cref="RoomFlags.RealVnum"/>).
    /// </summary>
    public int LoadBits
    {
        get => (ReloadName ? 1 : 0) | (ReloadDescription ? 2 : 0) | (ReloadExits ? 4 : 0) | (HasFlag(RoomFlags.RealVnum) ? 8 : 0);
        set
        {
            var f = Flags & ~(RoomFlags.ReloadAll | RoomFlags.RealVnum);
            if ((value & 1) != 0) f |= RoomFlags.ReloadName;
            if ((value & 2) != 0) f |= RoomFlags.ReloadDescription;
            if ((value & 4) != 0) f |= RoomFlags.ReloadExits;
            if ((value & 8) != 0) f |= RoomFlags.RealVnum;
            Flags = f;
        }
    }

    private bool HasFlag(RoomFlags flag) => ((RoomFlags)_flags & flag) != 0;

    private void SetFlag(RoomFlags flag, bool on) => Flags = on ? (RoomFlags)_flags | flag : (RoomFlags)_flags & ~flag;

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
    /// <summary>The event names of legacy scripts (zMUD room-script modes: any entry, speedwalking, mapping).</summary>
    public static readonly IReadOnlyList<string> LegacyEvents = ["All", "Walk", "Explore"];

    /// <summary>
    /// Parses a legacy script. zMUD form: <c>Event\x1Escript</c> entries separated by <c>\x1D</c>. cMUD record form
    /// (<c>Explore|All="#T+ ""Insanitaria"""</c>: <c>Event</c> or <c>Event=value</c> parts separated by <c>|</c>, values
    /// quoted CSV-style) when every part names a <see cref="LegacyEvents">legacy event</see>; a bare event name
    /// (<c>All</c>) has an empty script. Other plain text is returned as ("All", text).
    /// </summary>
    public static IReadOnlyList<(string Event, string Script)> ParseLegacy(string? script)
    {
        if (string.IsNullOrEmpty(script)) return [];
        if (script.IndexOf('\x1E') < 0) return ParseRecord(script) ?? [("All", script)];
        var list = new List<(string, string)>();
        foreach (var entry in script.Split('\x1D'))
        {
            if (entry.Length == 0) continue;
            var sep = entry.IndexOf('\x1E');
            list.Add(sep < 0 ? ("All", entry) : (entry[..sep], entry[(sep + 1)..]));
        }
        return list;
    }

    /// <summary>The record form, or null when <paramref name="text"/> is not one (see <see cref="ParseLegacy"/>).</summary>
    private static List<(string, string)>? ParseRecord(string text)
    {
        var list = new List<(string, string)>();
        var i = 0;
        while (i <= text.Length)
        {
            var end = i;
            while (end < text.Length && text[end] != '|' && text[end] != '=') end++;
            var name = text[i..end].Trim();
            if (!LegacyEvents.Contains(name, StringComparer.OrdinalIgnoreCase)) return null;
            var value = "";
            if (end < text.Length && text[end] == '=')
            {
                end++;
                if (end < text.Length && text[end] == '"')
                {
                    // Quoted: "" is a quote; the value ends at the closing quote.
                    var sb = new System.Text.StringBuilder();
                    end++;
                    while (true)
                    {
                        if (end >= text.Length) return null;
                        if (text[end] == '"')
                        {
                            if (end + 1 < text.Length && text[end + 1] == '"') { sb.Append('"'); end += 2; continue; }
                            end++;
                            break;
                        }
                        sb.Append(text[end++]);
                    }
                    if (end < text.Length && text[end] != '|') return null;
                    value = sb.ToString();
                }
                else
                {
                    var start = end;
                    while (end < text.Length && text[end] != '|') end++;
                    value = text[start..end];
                }
            }
            list.Add((name, value));
            if (end >= text.Length) break;
            i = end + 1;
        }
        return list;
    }

    /// <summary>The effective "run on entry" script: non-empty bodies of the <c>All</c> event.</summary>
    public static string EntryScript(string? script) =>
        string.Join(";", ParseLegacy(script).Where(e => e.Event.Equals("All", StringComparison.OrdinalIgnoreCase) && e.Script.Length > 0).Select(e => e.Script));
}
