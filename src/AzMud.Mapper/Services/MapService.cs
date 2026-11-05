using System.Globalization;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.Pathing;
using AzMud.Mapper.Storage;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Services;

/// <summary>
/// The mapper facade: implements AzMud.Core's <see cref="IMapService"/> and the zScript-facing helpers behind cMUD's
/// <c>%room*</c>, <c>%walk</c>, <c>%pathfrom</c>, <c>%roomlink</c>, <c>%portal</c>, <c>#TELEPORT</c>, <c>#WALK</c>,
/// <c>#MAKEROOM</c>... See src/AzMud.Mapper/README.md for the binding table.
/// </summary>
public sealed class MapService : IMapService
{
    private readonly Dictionary<string, int> _locations = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(int Room, string Key), int> _roomCounts = new();
    private readonly RoomTagAccumulator _tags = new();
    private bool _locked;

    public MapService(MapDatabase database, DirectionTable? directions = null)
    {
        Database = database;
        Directions = directions ?? DirectionTable.FromMap(database);
        Editor = new MapEditor(database);
        Tracker = new RoomTracker(database, Directions, Editor);
        PathFinder = new PathFinder(database, Directions);
        Tracker.CurrentRoomChanged += (_, e) =>
        {
            CurrentRoomChanged?.Invoke(this, e.CurrentRoomId);
            OnMazeWaitRoom(e.CurrentRoomId); // after the walkers and scripts have seen the move
        };
        _locked = Tracker.Mode != MapperMode.Map;
        // cMUD: "This state is automatically changed when switching to and from MapMode".
        Tracker.ModeChanged += (_, _) => Locked = Tracker.Mode != MapperMode.Map;
        Tracker.Options.FastMoves = WalkMode == 0;
    }

    /// <summary>
    /// Opens a cMUD map file (and applies the map's <c>.ini</c> preferences when one sits next to it), with its path
    /// finding prepared (<see cref="PathFinder.Prepare"/>).
    /// </summary>
    public static MapService Open(string path, DirectionTable? directions = null)
    {
        var db = MapDatabase.Load(path);
        PathFinder.Prepare(db);
        var service = new MapService(db, directions);
        service.ApplyPreferences(MapPreferences.ForMap(path));
        return service;
    }

    /// <summary>The cMUD mapper preferences in effect (from the map's .ini, or defaults).</summary>
    public MapPreferences Preferences { get; private set; } = new();

    /// <summary>Applies cMUD mapper preferences: door handling for walks and the automapper's linking options.</summary>
    public void ApplyPreferences(MapPreferences preferences)
    {
        Preferences = preferences;
        PathOptions = PathOptions with
        {
            SendDoorCommands = preferences.OpenDoors,
            DoorCommandsInSpeedwalk = preferences.SaveDoorPath,
            DefaultDoorName = preferences.DefaultDoor,
            DoorCommandOnly = preferences.SendDoorDir,
        };
        Tracker.Options.ConnectStub = preferences.ConnectStub;
        Tracker.Options.AlwaysConnect = preferences.AlwaysConnect;
        Tracker.Options.AutoConnect = preferences.AutoConnectMode;
        Tracker.Options.AutoConnectKeypadOnly = preferences.AutoConnectKeypad;
        Tracker.Options.AutoDoorCreation = preferences.AutoDoor;
        Tracker.Options.ParseMode = preferences.ParseMode is >= 0 and <= 2 ? preferences.ParseMode : 0;
        Tracker.Options.FastMoves = WalkMode == 0;
        PreferencesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised when <see cref="ApplyPreferences"/> changed the preferences (Map Preferences, <c>#CONFIG</c>): the views redraw.</summary>
    public event EventHandler? PreferencesChanged;

    public MapDatabase Database { get; }
    public MapEditor Editor { get; }
    public RoomTracker Tracker { get; }
    public PathFinder PathFinder { get; }

    /// <summary>Direction settings (package kind 8 / <c>#DIR</c> merged over the map's DirTbl).</summary>
    public DirectionTable Directions
    {
        get => _directions;
        set
        {
            _directions = value;
            if (Tracker is not null) Tracker.Directions = value;
            if (PathFinder is not null) PathFinder.Directions = value;
        }
    }

    private DirectionTable _directions = DirectionTable.English;

    /// <summary>Path options (doors, portals...). Load them from the map's .ini with <see cref="MapPreferences"/>.</summary>
    public PathOptions PathOptions { get; set; } = PathOptions.Default;

    /// <summary><c>%roommode</c>: false = numbers are vnums (mode 0), true = room keys (mode 1, default here).</summary>
    public bool UseRoomKeys { get; set; } = true;

    /// <summary>Movement character used for speedwalk strings (cMUD default <c>.</c>).</summary>
    public char SpeedwalkChar { get; set; } = '.';

    /// <summary>Named location markers (package kind 14): name → room key, referenced as <c>:name</c>.</summary>
    public IReadOnlyDictionary<string, int> Locations => _locations;

    /// <summary>Defines or moves a location marker.</summary>
    public void SetLocation(string name, int roomKey) => _locations[name.TrimStart(':')] = roomKey;

    /// <summary>
    /// Applies a profile's settings to the map: its enabled <see cref="DirectionSetting"/>s take precedence over the map's
    /// DirTbl directions (<see cref="DirectionTable.With(Profile)"/>), its speedwalk character is used for speedwalk
    /// strings, and its enabled <see cref="LocationSetting"/>s whose room exists become location markers. Returns the
    /// room of the first such location (cMUD keeps the character's marker there), or -1.
    /// </summary>
    public int ApplyProfile(Profile profile)
    {
        Directions = DirectionTable.FromMap(Database).With(profile);
        SpeedwalkChar = profile.Syntax.SpeedwalkChar;
        var first = -1;
        foreach (var loc in profile.Active<LocationSetting>())
        {
            if (loc.Name.Length == 0 || loc.RoomId is not { } room || Database.GetRoom(room) is null) continue;
            SetLocation(loc.Name, room);
            if (first < 0) first = room;
        }
        return first;
    }

    /// <summary>The current zone (of the current room), or null.</summary>
    public MapZone? CurrentZone => Tracker.CurrentRoom?.Zone;

    // =================================================================== IMapService

    public int CurrentRoomId => Tracker.CurrentRoomId;

    public event EventHandler<int>? CurrentRoomChanged;

    public RoomInfo? GetRoom(int id)
    {
        var r = Database.GetRoom(id);
        if (r is null) return null;
        var zone = Database.Zones.Get(r.ZoneId);
        // Unexplored exits are listed too, with ToRoomId -1 (or -2, "no exit"): cMUD 3.34's %roomexit lists them.
        var exits = r.Exits.Select(e => new ExitInfo(
            e.Direction.ToCoreDirection(e.Command),
            e.Command.Length > 0 ? e.Command : Directions.CommandFor(e.Direction),
            e.IsStub ? Math.Min(-1, e.ToId) : e.ToId,
            e.Kind?.IsDoor ?? false,
            e.Kind?.IsLocked ?? false,
            (e.Flags & ExitFlags.DrawLink) == 0)).ToList();
        var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["vnum"] = r.Vnum.ToString(CultureInfo.InvariantCulture),
            ["key"] = r.Id.ToString(CultureInfo.InvariantCulture),
            ["cost"] = r.Cost.ToString(CultureInfo.InvariantCulture),
            ["color"] = r.Color.Value.ToString(CultureInfo.InvariantCulture),
            ["kind"] = r.KindId.ToString(CultureInfo.InvariantCulture),
            ["userstr"] = r.UserString,
            ["userint"] = r.UserInt.ToString(CultureInfo.InvariantCulture),
            ["hint"] = r.Hint,
            ["enabled"] = r.Enabled ? "1" : "0",
            ["flags"] = ((int)r.Flags).ToString(CultureInfo.InvariantCulture),
        };
        return new RoomInfo(r.Id, r.Name, r.Description, r.ZoneId, zone?.Name ?? "", r.X, r.Y, r.Z,
            r.ShortName.Length > 0 ? r.ShortName : null, r.NoteText is { Length: > 0 } n ? n : null, exits, props,
            r.Vnum > 0 ? r.Vnum : null);
    }

    /// <summary>
    /// Finds rooms: numeric queries match the room key, then vnum; otherwise exact short name, exact name, then
    /// partial (contains) name matches. Rooms in the current zone come first within each group.
    /// </summary>
    public IReadOnlyList<RoomInfo> FindRooms(string query) =>
        FindRoomRecords(query).Select(r => GetRoom(r.Id)!).ToList();

    /// <summary>Record-level version of <see cref="FindRooms"/>.</summary>
    public IReadOnlyList<MapRoom> FindRoomRecords(string query, int max = 200)
    {
        var q = query.Trim();
        if (q.Length == 0) return [];
        var zoneId = Tracker.CurrentRoom?.ZoneId ?? -1;
        var result = new List<MapRoom>();
        var seen = new HashSet<int>();

        void AddRange(IEnumerable<MapRoom> rooms)
        {
            foreach (var r in rooms.OrderBy(r => r.ZoneId == zoneId ? 0 : 1).ThenBy(r => r.Id))
                if (result.Count < max && seen.Add(r.Id)) result.Add(r);
        }

        if (int.TryParse(q, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
        {
            if (Database.GetRoom(n) is { } byKey) AddRange([byKey]);
            AddRange(Database.RoomsByVnum(n));
        }
        // One pass over the rooms (the search runs as the user types): exact short names, exact names, then partial.
        List<MapRoom> shortNames = [], names = [], partial = [];
        foreach (var r in Database.Rooms)
        {
            if (r.IsDeleted) continue;
            if (r.ShortName.Equals(q, StringComparison.OrdinalIgnoreCase)) shortNames.Add(r);
            if (r.Name.Equals(q, StringComparison.OrdinalIgnoreCase)) names.Add(r);
            if (r.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || r.ShortName.Contains(q, StringComparison.OrdinalIgnoreCase)) partial.Add(r);
        }
        AddRange(shortNames);
        AddRange(names);
        if (result.Count < max) AddRange(partial);
        return result;
    }

    public bool SetCurrentRoom(int id) => Tracker.SetCurrentRoom(id);

    public IReadOnlyList<string>? FindPath(int fromId, int toId) => PathFinder.FindPath(fromId, toId, PathOptions)?.Commands;

    /// <summary>Room keys along the shortest path, start and destination included (walk highlighting), or null.</summary>
    public IReadOnlyList<int>? FindPathRooms(int fromId, int toId) => PathFinder.FindPath(fromId, toId, PathOptions)?.Rooms;

    public string? GetSpeedwalk(int fromId, int toId) =>
        PathFinder.FindPath(fromId, toId, PathOptions)?.ToSpeedwalk(Directions, SpeedwalkChar);

    /// <summary>
    /// A command is being sent: queues a move when it is a movement (a direction command, an exit command of the expected
    /// room, a portal command, <c>&gt;cmd</c>). Returns true if it was queued.
    /// </summary>
    public string? ExitCommandFor(string command)
    {
        var text = command.Trim();
        if (Tracker.Mode == MapperMode.Off || text.Length == 0 || Tracker.PredictedRoomId is not (var from and >= 0)) return null;
        MapDir dir;
        if (Directions.TryGetDirection(text, out var d)) dir = d;
        else if (MapDirs.TryParse(text, out var md) && md.IsStandard()) dir = md;
        else return null;
        // A plain exit that way is followed as it is; otherwise the exit that way with a command of its own.
        if (Tracker.FindMoveExit(from, text) is { IsStub: false } plain &&
            (plain.Command.Length == 0 || Directions.TryGetDirection(plain.Command, out _))) return null;
        var other = Database.ExitsFrom(from).FirstOrDefault(e => e.Direction == dir && !e.IsStub && e.Command.Trim().Length > 0 &&
                                                                 !Directions.TryGetDirection(e.Command.Trim(), out _));
        return other?.Command.Trim();
    }

    public IReadOnlyList<string> DoorCommandsFor(string command)
    {
        var text = command.Trim();
        if (!PathOptions.SendDoorCommands || Tracker.Mode == MapperMode.Off || text.Length == 0 ||
            Tracker.PredictedRoomId is not (var from and >= 0)) return [];
        MapDir dir;
        if (Directions.TryGetDirection(text, out var d)) dir = d;
        else if (MapDirs.TryParse(text, out var md) && md.IsStandard()) dir = md;
        else return [];
        // The link the move follows: the plain exit that way, else the exit that way with a command of its own
        // (as ExitCommandFor chooses). A door stub counts too: cMUD opens a door on an unexplored exit as well.
        var exit = Tracker.FindMoveExit(from, text) is { } plain &&
                   (plain.Command.Length == 0 || Directions.TryGetDirection(plain.Command, out _))
            ? plain
            : Database.ExitsFrom(from).FirstOrDefault(e => e.Direction == dir && !e.IsStub && e.Command.Trim().Length > 0 &&
                                                           !Directions.TryGetDirection(e.Command.Trim(), out _));
        return exit is { Kind.IsDoor: true } ? PathFinder.MakeStep(exit, PathOptions).DoorCommands : [];
    }

    public bool DoorCommandReplacesMove => PathOptions.DoorCommandOnly;

    public bool NotifyMove(string command)
    {
        // A new command ends the room text tagged so far (#TAG without a prompt tag).
        CompleteTaggedRoom();
        return Tracker.NotifyMove(command);
    }

    // =================================================================== session inputs

    /// <summary><c>#NODIR [1]</c>: cancels the last queued move, or the whole queue.</summary>
    public void CancelMove(bool all = false) => Tracker.CancelMove(all);

    /// <summary><c>#OK</c>: confirms the oldest queued move without room data.</summary>
    public TrackResult ConfirmMove() => Tracker.ConfirmMove();

    void IMapService.ConfirmMove() => ConfirmMove();

    /// <summary>Feeds room data (MXP tags, #TAG, text capture) to the tracker.</summary>
    public TrackResult OnRoomInfo(RoomObservation observation) => Tracker.OnRoomInfo(observation);

    /// <summary>
    /// Feeds a GMCP message. The room message (<c>Room.Info</c>, or the package of <paramref name="mapping"/>) is parsed
    /// with the mapping (<see cref="GmcpRoomMapping.Default"/> when null) and sent to the tracker. The standard
    /// <c>Room.WrongDir</c> ("that direction does not lead anywhere") cancels the pending move as a failure message
    /// ("Alas, you cannot go that way") does (cMUD 3.26 supports it too).
    /// Other packages are ignored. Returns the tracking result, or null when the message was not room data.
    /// </summary>
    public TrackResult? OnGmcp(string package, string json, GmcpRoomMapping? mapping = null)
    {
        mapping ??= GmcpRoomMapping.Default;
        if (package.Trim().Equals("Room.WrongDir", StringComparison.OrdinalIgnoreCase))
        {
            CancelMove();
            return null;
        }
        if (!mapping.Matches(package)) return null;
        var obs = mapping.Parse(json);
        return obs is null ? null : Tracker.OnRoomInfo(obs);
    }

    /// <summary>
    /// Reads a room property by cMUD name: name, desc, shortname/id, notes, kind, kindname, color, cost, zone,
    /// zonename, x, y, z, vnum/num, key, userstr/roomflags, userint, hint, script/com, contents, enabled,
    /// donotenter, exits, load (<c>%roomload</c>: 1 name, 2 description, 4 exits, 8 real vnum; <see cref="MapRoom.LoadBits"/>),
    /// forceentry, flags. Returns null for unknown rooms or keys.
    /// </summary>
    public string? GetRoomProperty(int id, string key)
    {
        var r = Database.GetRoom(id);
        if (r is null) return null;
        return Normalize(key) switch
        {
            "name" => r.Name,
            "desc" or "description" => r.Description,
            "shortname" or "id" or "idname" or "short" => r.ShortName,
            "note" or "notes" => r.NoteText,
            "kind" or "kindid" => RoomKindValue(r).ToString(CultureInfo.InvariantCulture),
            "type" => r.KindId.ToString(CultureInfo.InvariantCulture),
            "pause" or "pausewalk" => r.PauseWalk ? "1" : "0",
            "mobs" or "mob" or "roommob" => _roomCounts.GetValueOrDefault((r.Id, "mobs")).ToString(CultureInfo.InvariantCulture),
            "objects" or "obj" or "roomobj" => _roomCounts.GetValueOrDefault((r.Id, "objects")).ToString(CultureInfo.InvariantCulture),
            "kindname" => Database.RoomKinds.Get(r.KindId)?.Name ?? "",
            "color" or "col" => r.Color.Value.ToString(CultureInfo.InvariantCulture),
            "cost" => r.Cost.ToString(CultureInfo.InvariantCulture),
            "zone" or "zoneid" => r.ZoneId.ToString(CultureInfo.InvariantCulture),
            "zonename" => Database.Zones.Get(r.ZoneId)?.Name ?? "",
            "x" => r.X.ToString(CultureInfo.InvariantCulture),
            "y" => r.Y.ToString(CultureInfo.InvariantCulture),
            "z" => r.Z.ToString(CultureInfo.InvariantCulture),
            "vnum" or "num" or "refnum" => r.Vnum.ToString(CultureInfo.InvariantCulture),
            "key" or "objid" => r.Id.ToString(CultureInfo.InvariantCulture),
            "userstr" or "roomflags" => r.UserString,
            "userint" or "int" or "roomint" => r.UserInt.ToString(CultureInfo.InvariantCulture),
            "hint" => r.Hint,
            "script" or "com" => r.Script,
            "content" or "contents" => r.Content,
            "enabled" => r.Enabled ? "1" : "0",
            "donotenter" => r.DoNotEnter ? "1" : "0",
            "exits" or "exit" => RoomExits(id),
            "load" or "reload" => r.LoadBits.ToString(CultureInfo.InvariantCulture),
            "forceentry" or "force" => r.ForceEntry ? "1" : "0",
            "flags" or "rawflags" => ((int)r.Flags).ToString(CultureInfo.InvariantCulture),
            "labeldir" => ((int)r.LabelDir).ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    /// <summary>Sets a room property by cMUD name (see <see cref="GetRoomProperty"/>). Undoable through <see cref="Editor"/>.</summary>
    public void SetRoomProperty(int id, string key, string value)
    {
        var r = Database.GetRoom(id);
        if (r is null) return;
        int Int() => int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
        switch (Normalize(key))
        {
            case "name": Editor.SetProperty(r, nameof(MapRoom.Name), value); break;
            case "desc" or "description": Editor.SetProperty(r, nameof(MapRoom.Description), value); break;
            case "shortname" or "id" or "idname" or "short": Editor.SetProperty(r, nameof(MapRoom.ShortName), value); break;
            case "note" or "notes": Editor.SetRoomNote(id, value); break;
            case "kind" or "kindid": SetRoomKind(r, value); break;
            case "type":
                if (ResolveRoomKind(value) is var type and >= 0) Editor.SetRoomKind(r.Id, type);
                break;
            case "pause" or "pausewalk": Editor.SetProperty(r, nameof(MapRoom.PauseWalk), IsTrue(value)); break;
            case "color" or "col":
                if (CmudColor.TryParse(value, out var c)) Editor.SetRoomColor(id, c);
                break;
            case "cost": Editor.SetProperty(r, nameof(MapRoom.Cost), Int()); break;
            case "zone" or "zoneid":
                var zone = Database.FindZone(value);
                if (zone is not null) Editor.MoveRoomsToZone([id], zone.Id);
                break;
            case "x": Editor.SetProperty(r, nameof(MapRoom.X), Int()); break;
            case "y": Editor.SetProperty(r, nameof(MapRoom.Y), Int()); break;
            case "z": Editor.SetProperty(r, nameof(MapRoom.Z), Int()); break;
            case "vnum" or "num" or "refnum": Editor.SetProperty(r, nameof(MapRoom.Vnum), Int()); break;
            case "userstr" or "roomflags": Editor.SetProperty(r, nameof(MapRoom.UserString), value); break;
            case "userint" or "int" or "roomint": Editor.SetProperty(r, nameof(MapRoom.UserInt), Int()); break;
            case "hint": Editor.SetProperty(r, nameof(MapRoom.Hint), value); break;
            case "script" or "com": Editor.SetProperty(r, nameof(MapRoom.Script), value); break;
            case "content" or "contents": Editor.SetProperty(r, nameof(MapRoom.Content), value); break;
            case "enabled": Editor.SetProperty(r, nameof(MapRoom.Enabled), IsTrue(value)); break;
            case "donotenter": Editor.SetProperty(r, nameof(MapRoom.Cost), IsTrue(value) ? MapRoom.DoNotEnterCost : 0); break;
            case "exits" or "exit": SetRoomExits(id, value); break;
            case "load" or "reload": Editor.SetProperty(r, nameof(MapRoom.LoadBits), Int()); break;
            case "forceentry" or "force": Editor.SetProperty(r, nameof(MapRoom.ForceEntry), IsTrue(value)); break;
            case "flags" or "rawflags": Editor.SetProperty(r, nameof(MapRoom.Flags), (RoomFlags)Int()); break;
            case "labeldir": Editor.SetProperty(r, nameof(MapRoom.LabelDir), MapDirs.FromCode(Int())); break;
            case "mobs" or "mob" or "roommob": _roomCounts[(id, "mobs")] = Int(); break;
            case "objects" or "obj" or "roomobj": _roomCounts[(id, "objects")] = Int(); break;
        }
    }

    private static string Normalize(string key) => key.Trim().ToLowerInvariant().Replace("_", "").Replace(" ", "");

    private static bool IsTrue(string v) => v.Trim() is "1" or "true" or "True" or "yes" or "Y" or "y" or "-1";

    /// <summary>
    /// <c>%roomkind(room)</c>: cMUD's value, the room type plus 64 for Force Entry and 128 for Do Not Enter (zMUD's
    /// encoding, which leaves only the types 1-63). A room of type 64 or more (set by <c>%roomtype</c>; cMUD could not)
    /// returns its type alone. <c>%roomtype</c>, <c>%roomforceentry</c> and <c>%roomdonotenter</c> read each part on its own.
    /// </summary>
    private static int RoomKindValue(MapRoom r) =>
        r.KindId >= 64 ? r.KindId : r.KindId | (r.ForceEntry ? 64 : 0) | (r.DoNotEnter ? 128 : 0);

    /// <summary>
    /// <c>%roomkind(room, value)</c>, exactly as cMUD: a name is the map's room type of that name; a number under 64 is
    /// the type; any other number is the type plus 64 for Force Entry and 128 for Do Not Enter, which it sets
    /// (<c>%roomkind(room, 0)</c> clears both, as zMUD's reset did). Types of 64 and more are <c>%roomtype</c>'s.
    /// </summary>
    private void SetRoomKind(MapRoom r, string value)
    {
        var v = value.Trim();
        if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var kind))
        {
            using var g = Editor.Group("Set room kind");
            if (kind < 64)
            {
                if (kind == 0)
                {
                    if (r.DoNotEnter) Editor.SetProperty(r, nameof(MapRoom.Cost), 0);
                    if (r.ForceEntry) Editor.SetProperty(r, nameof(MapRoom.ForceEntry), false);
                }
                Editor.SetRoomKind(r.Id, kind);
                return;
            }
            if ((kind & 128) != 0 && !r.DoNotEnter) Editor.SetProperty(r, nameof(MapRoom.Cost), MapRoom.DoNotEnterCost);
            if ((kind & 64) != 0 && !r.ForceEntry) Editor.SetProperty(r, nameof(MapRoom.ForceEntry), true);
            Editor.SetRoomKind(r.Id, kind & ~(128 | 64));
            return;
        }
        var byName = Database.RoomKinds.FirstOrDefault(k => k.Name.Equals(v, StringComparison.OrdinalIgnoreCase));
        if (byName is not null) Editor.SetRoomKind(r.Id, byName.Id);
    }

    // =================================================================== room types

    /// <inheritdoc />
    public IReadOnlyList<RoomKindInfo> RoomKinds =>
        Database.RoomKinds.OrderBy(k => k.Id).Select(k => new RoomKindInfo(k.Id, k.Name, k.Description, k.Color.Value)).ToList();

    /// <inheritdoc />
    public int ResolveRoomKind(string numberOrName)
    {
        var v = numberOrName.Trim();
        if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return Database.RoomKinds.Contains(n) ? n : -1;
        return Database.RoomKinds.FirstOrDefault(k => k.Name.Equals(v, StringComparison.OrdinalIgnoreCase))?.Id ?? -1;
    }

    /// <inheritdoc />
    public int SetRoomKind(string name, string? color = null, int? number = null)
    {
        name = name.Trim();
        if (name.Length == 0) return -1;
        CmudColor? c = color is { Length: > 0 } && CmudColor.TryParse(color.Trim(), out var parsed) ? parsed : null;
        var existing = Database.RoomKinds.FirstOrDefault(k => k.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        using var g = Editor.Group("Room type");
        if (existing is null)
        {
            if (number is { } n && (n < 1 || Database.RoomKinds.Contains(n))) return -1;
            return Editor.AddRoomKind(name, number, c).Id;
        }
        var id = existing.Id;
        if (number is { } m && m != id)
        {
            if (!Editor.RenumberRoomKind(id, m)) return -1;
            id = m;
        }
        if (c is { } colour) Editor.SetProperty(Database.RoomKinds.Get(id)!, nameof(MapRoomKind.Color), colour);
        return id;
    }

    /// <inheritdoc />
    public bool RemoveRoomKind(string numberOrName) => ResolveRoomKind(numberOrName) is var id and > 0 && Editor.RemoveRoomKind(id);

    /// <inheritdoc />
    public string? GetRoomKindProperty(string numberOrName, string property)
    {
        if (Database.RoomKinds.Get(ResolveRoomKind(numberOrName)) is not { } k) return null;
        return property.Trim().ToLowerInvariant() switch
        {
            "name" => k.Name,
            "num" or "number" or "id" => k.Id.ToString(CultureInfo.InvariantCulture),
            "color" or "colour" or "col" => k.Color.Value.ToString(CultureInfo.InvariantCulture),
            "desc" or "description" => k.Description,
            "rooms" => Database.Rooms.Count(r => r.KindId == k.Id).ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    /// <inheritdoc />
    public bool SetRoomKindProperty(string numberOrName, string property, string value)
    {
        if (Database.RoomKinds.Get(ResolveRoomKind(numberOrName)) is not { } k) return false;
        switch (property.Trim().ToLowerInvariant())
        {
            case "name":
                var name = value.Trim();
                if (name.Length == 0 || Database.RoomKinds.Any(o => o.Id != k.Id && o.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return false;
                Editor.SetProperty(k, nameof(MapRoomKind.Name), name);
                return true;
            case "num" or "number" or "id":
                return int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && Editor.RenumberRoomKind(k.Id, n);
            case "color" or "colour" or "col":
                if (value.Trim().Length == 0) Editor.SetProperty(k, nameof(MapRoomKind.Color), CmudColor.None);
                else if (CmudColor.TryParse(value.Trim(), out var c)) Editor.SetProperty(k, nameof(MapRoomKind.Color), c);
                else return false;
                return true;
            case "desc" or "description":
                Editor.SetProperty(k, nameof(MapRoomKind.Description), value);
                return true;
            default:
                return false;
        }
    }

    // =================================================================== room resolution

    /// <summary>
    /// Resolves a room reference as zScript map functions do: empty = current room; <c>:loc</c> = location marker;
    /// a number = room key (<see cref="UseRoomKeys"/>) or vnum (current zone first); otherwise a short name (current
    /// zone first), then an exact room name. <paramref name="zone"/> restricts the search (name or number; "-1" =
    /// current zone only). Returns the room key or -1.
    /// </summary>
    public int ResolveRoom(string? spec, string? zone = null)
    {
        var s = spec?.Trim() ?? "";
        if (s.Length == 0 || s == "-1") return Tracker.CurrentRoomId;
        if (s[0] == ':') return _locations.TryGetValue(s[1..], out var loc) ? loc : -1;

        int? zoneId = null;
        var onlyZone = false;
        if (zone is { Length: > 0 } zs)
        {
            if (zs.Trim() == "-1")
            {
                zoneId = Tracker.CurrentRoom?.ZoneId;
                onlyZone = true;
            }
            else if (zs.Trim() == "0") zoneId = Tracker.CurrentRoom?.ZoneId;
            else
            {
                zoneId = Database.FindZone(zs)?.Id;
                if (zoneId is null) return -1;
                onlyZone = true;
            }
        }
        var preferZone = zoneId ?? Tracker.CurrentRoom?.ZoneId ?? -1;

        MapRoom? Pick(IEnumerable<MapRoom> rooms)
        {
            var list = rooms.Where(r => !r.IsDeleted && (!onlyZone || r.ZoneId == zoneId)).ToList();
            return list.FirstOrDefault(r => r.ZoneId == preferZone) ?? list.FirstOrDefault();
        }

        if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
        {
            if (UseRoomKeys && zone is null)
                return Database.GetRoom(n)?.Id ?? Pick(Database.RoomsByVnum(n))?.Id ?? -1;
            return Pick(Database.RoomsByVnum(n))?.Id ?? (UseRoomKeys ? Database.GetRoom(n)?.Id : null) ?? -1;
        }
        return Pick(Database.Rooms.Where(r => r.ShortName.Equals(s, StringComparison.OrdinalIgnoreCase)))?.Id
               ?? Pick(Database.Rooms.Where(r => r.Name.Equals(s, StringComparison.OrdinalIgnoreCase)))?.Id
               ?? -1;
    }

    /// <summary>Formats a room key as the number scripts see: the key in key mode, the vnum in vnum mode.</summary>
    public string FormatRoom(int roomKey)
    {
        if (roomKey < 0) return "-1";
        if (UseRoomKeys) return roomKey.ToString(CultureInfo.InvariantCulture);
        return (Database.GetRoom(roomKey)?.Vnum ?? -1).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary><c>%roomkey(vnum, zone)</c>: vnum → key regardless of room mode (zone: -1/missing any, 0 current).</summary>
    public int RoomKey(int? vnum = null, string? zone = null)
    {
        if (vnum is null or -1) return Tracker.CurrentRoomId;
        var rooms = Database.RoomsByVnum(vnum.Value);
        if (zone is null || zone.Trim() == "-1")
            return (rooms.FirstOrDefault(r => r.ZoneId == Tracker.CurrentRoom?.ZoneId) ?? rooms.FirstOrDefault())?.Id ?? -1;
        var zid = zone.Trim() == "0" ? Tracker.CurrentRoom?.ZoneId : Database.FindZone(zone)?.Id;
        return rooms.FirstOrDefault(r => r.ZoneId == zid)?.Id ?? -1;
    }

    // =================================================================== exits

    /// <summary><c>%roomexit</c>: '|' list of speedwalk characters of the room's standard exits (stubs included).</summary>
    public string RoomExits(int roomId)
    {
        var chars = new List<string>();
        foreach (var e in Database.ExitsFrom(roomId))
        {
            if (!e.Direction.IsStandard() || e.Command.Length > 0) continue;
            var c = Directions.CharFor(e.Direction);
            var s = c == '\0' ? e.Direction.ShortName() : c.ToString();
            if (!chars.Contains(s)) chars.Add(s);
        }
        return string.Join("|", chars);
    }

    /// <summary>Sets <c>%roomexit</c>: adds stubs for listed directions the room lacks, removes stubs not listed.</summary>
    public void SetRoomExits(int roomId, string exitList)
    {
        var wanted = new HashSet<MapDir>();
        foreach (var item in exitList.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var def = item.Length == 1 ? Directions.ForChar(item[0]) : null;
            if (def is not null) wanted.Add(def.MapDirection);
            else if (Directions.TryGetDirection(item, out var d)) wanted.Add(d);
        }
        using var g = Editor.Group("Set exits");
        var existing = Database.ExitsFrom(roomId).Where(e => e.Direction.IsStandard() && e.Command.Length == 0).ToList();
        foreach (var d in wanted)
            if (existing.All(e => e.Direction != d)) Editor.AddStub(roomId, d);
        foreach (var e in existing.Where(e => e.IsStub && !wanted.Contains(e.Direction)))
            Editor.Unlink(e.Id);
    }

    /// <summary><c>%roomlink(room, dir)</c>: destination of the link in <paramref name="direction"/> (key or vnum per room mode), -2 for a stub, -1 for none.</summary>
    public int RoomLink(int roomId, string direction)
    {
        var exit = FindExit(roomId, direction);
        if (exit is null) return -1;
        if (exit.IsStub) return -2;
        return UseRoomKeys ? exit.ToId : Database.GetRoom(exit.ToId)?.Vnum ?? -1;
    }

    /// <summary>
    /// Sets <c>%roomlink(room, dir, value[, reversedir])</c>: value -1 deletes, -2 makes an unknown stub, -3 links back to
    /// the same room, otherwise links two-way to room key <paramref name="toRoomKey"/> (reverse dir defaults to the opposite).
    /// </summary>
    public void SetRoomLink(int roomId, string direction, int toRoomKey, string? reverseDirection = null)
    {
        if (!TryDirection(direction, out var dir)) return;
        var existing = FindExit(roomId, direction);
        using var g = Editor.Group("Set link");
        switch (toRoomKey)
        {
            case -1:
                if (existing is not null) Editor.Unlink(existing.Id);
                return;
            case -2:
                if (existing is not null) Editor.Unlink(existing.Id);
                Editor.AddStub(roomId, dir);
                return;
            case -3:
                if (existing is not null) Editor.Unlink(existing.Id);
                Editor.AddExit(roomId, roomId, dir, MapDir.None);
                return;
        }
        if (Database.GetRoom(toRoomKey) is null) return;
        if (existing is not null && !existing.IsStub) Editor.Unlink(existing.Id);
        var rev = reverseDirection is not null && TryDirection(reverseDirection, out var rd) ? rd : dir.Reverse();
        Editor.LinkRooms(roomId, dir, toRoomKey, rev, twoWay: rev != MapDir.None);
    }

    /// <summary><c>%roomportal(room, exitname)</c>: "exitname|dest" for a non-standard exit, or null.</summary>
    public string? RoomPortal(int roomId, string exitName)
    {
        var e = Database.FindExitByCommand(roomId, exitName);
        return e is null ? null : $"{e.Command}|{FormatRoom(e.IsStub ? -1 : e.ToId)}";
    }

    /// <summary>Sets <c>%roomportal(room, exitname, dest)</c>: creates or retargets a one-way non-standard exit.</summary>
    public void SetRoomPortal(int roomId, string exitName, int toRoomKey)
    {
        var e = Database.FindExitByCommand(roomId, exitName);
        using var g = Editor.Group("Set room portal");
        if (e is null) Editor.AddExit(roomId, toRoomKey, MapDir.Other, MapDir.None, exitName);
        else Editor.SetProperty(e, nameof(MapExit.ToId), toRoomKey);
    }

    /// <summary><c>%doorname(dir)</c>: door name of the current room's link in that direction.</summary>
    public string DoorName(string direction, int? roomId = null) => FindExit(roomId ?? CurrentRoomId, direction)?.DoorName ?? "";

    /// <summary><c>#DOOR dir [name]</c>: marks the link in <paramref name="direction"/> as a door.</summary>
    public bool SetDoor(string direction, string? name = null, int? roomId = null)
    {
        var room = roomId ?? CurrentRoomId;
        if (Database.GetRoom(room) is null) return false;
        var e = FindExit(room, direction);
        using var g = Editor.Group("Set door");
        if (e is null)
        {
            // "The door is closed": the room behind is not mapped yet, so the door goes on a new unexplored stub.
            if (TryDirection(direction, out var d) && d.IsStandard()) e = Editor.AddStub(room, d);
            else if (direction.Trim().Length > 0) e = Editor.AddStub(room, MapDir.Other, direction.Trim());
            else return false;
        }
        Editor.SetDoor(e.Id, e.KindId == 2 ? 2 : 1, string.IsNullOrWhiteSpace(name) ? null : name.Trim());
        return true;
    }

    private MapExit? FindExit(int roomId, string direction)
    {
        var byCommand = Database.FindExitByCommand(roomId, direction);
        if (byCommand is not null) return byCommand;
        return TryDirection(direction, out var d) ? Database.FindExit(roomId, d) : null;
    }

    private bool TryDirection(string text, out MapDir dir)
    {
        var t = text.Trim();
        if (t.Length == 1 && Directions.ForChar(t[0]) is { } def)
        {
            dir = def.MapDirection;
            return true;
        }
        if (Directions.TryGetDirection(t, out dir)) return true;
        return MapDirs.TryParse(t, out dir);
    }

    // =================================================================== paths

    /// <summary><c>%walk(room, zone)</c>: speedwalk from the current room, or null.</summary>
    public string? Walk(string target, string? zone = null)
    {
        var to = ResolveRoom(target, zone);
        if (to < 0 || CurrentRoomId < 0) return null;
        var opts = zone?.Trim() == "-1" && Tracker.CurrentRoom is { } cur ? PathOptions with { RestrictToZone = cur.ZoneId } : PathOptions;
        return PathFinder.FindPath(CurrentRoomId, to, opts)?.ToSpeedwalk(Directions, SpeedwalkChar);
    }

    /// <summary><c>#WALK room [zone]</c>: the commands to send (door commands included per <see cref="PathOptions"/>), or null.</summary>
    public MapPath? WalkPath(string target, string? zone = null)
    {
        var to = ResolveRoom(target, zone);
        if (to < 0 || CurrentRoomId < 0) return null;
        var opts = zone?.Trim() == "-1" && Tracker.CurrentRoom is { } cur ? PathOptions with { RestrictToZone = cur.ZoneId } : PathOptions;
        return PathFinder.FindPath(CurrentRoomId, to, opts);
    }

    // ------------------------------------------------------------------ mazes

    /// <summary>
    /// Where a walk stops at a maze (Map Preferences › Speedwalking › Walks stop at a maze, the session's): false (the
    /// default) in the maze's first room, before its first step out of a Maze room; true before the step into it.
    /// </summary>
    public bool StopBeforeMaze { get; set; }

    /// <summary>
    /// A walk along <paramref name="path"/> as far as it can go: up to a step a player must take by hand (see
    /// <see cref="RoomTravelFlags"/>: the first step out of a Maze room or, with <see cref="StopBeforeMaze"/>, into one), or
    /// up to a room marked "Pause when speedwalking" (<see cref="MapRoom.PauseWalk"/>; not the destination), whichever
    /// comes first. <paramref name="resumes"/>: the walk goes on afterwards (<see cref="WaitOutMaze"/>,
    /// <see cref="WaitForStep"/>); false when the destination is in the maze itself, where the walk simply ends. The path
    /// itself when nothing is in the way.
    /// </summary>
    public MapPath PlanWalk(MapPath path, out WalkStop stop, out bool resumes)
    {
        stop = WalkStop.None;
        resumes = false;
        for (var i = 0; i < path.Steps.Count; i++)
        {
            var step = path.Steps[i];
            if (Database.GetRoom(step.FromRoomId)?.IsMaze == true || StopBeforeMaze && Database.GetRoom(step.ToRoomId)?.IsMaze == true)
            {
                stop = WalkStop.Maze;
                resumes = Database.GetRoom(path.Rooms[^1])?.IsMaze != true;
                return path.Take(i);
            }
            if (i < path.Steps.Count - 1 && Database.GetRoom(step.ToRoomId)?.PauseWalk == true)
            {
                stop = WalkStop.Pause;
                resumes = true;
                return path.Take(i + 1);
            }
        }
        return path;
    }

    /// <inheritdoc />
    public MapWalkPlan? PlanWalk(int fromId, int toId)
    {
        if (PathFinder.FindPath(fromId, toId, PathOptions) is not { } path) return null;
        var walk = PlanWalk(path, out var stop, out var resumes);
        return new MapWalkPlan(walk.Commands, walk.Rooms, stop, resumes);
    }

    /// <summary>The destination a walk waits to go on to (at a maze, or in a Pause room), or -1.</summary>
    public int MazeWaitDestination => _walkWait?.Destination ?? -1;

    /// <inheritdoc />
    public bool WalkWaiting => _walkWait is not null;

    /// <summary>The walk waits in a Pause room for #STEP or Resume (<see cref="WaitForStep"/>).</summary>
    public bool WalkPausedInRoom => _walkWait is { Manual: true };

    /// <summary>A waiting walk started or ended (the walk display).</summary>
    public event EventHandler? WalkWaitChanged;

    private sealed record WalkWait(int Destination, Action Resume, bool Manual)
    {
        public bool InMaze;
    }

    private WalkWait? _walkWait;

    private void SetWalkWait(WalkWait? wait)
    {
        if (ReferenceEquals(_walkWait, wait)) return;
        _walkWait = wait;
        WalkWaitChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Waits for the player to find their way through a maze by hand: once the current room has been a Maze room and then
    /// is not one, <paramref name="resume"/> runs (the walk to <paramref name="destination"/> goes on from there). Replaces
    /// any wait already set; <see cref="CancelMazeWait"/> (a new walk, Stop) forgets it.
    /// </summary>
    public void WaitOutMaze(int destination, Action resume) =>
        SetWalkWait(new WalkWait(destination, resume, Manual: false) { InMaze = Tracker.CurrentRoom?.IsMaze == true });

    /// <summary>
    /// Pauses a walk in a Pause room: <paramref name="resume"/> runs on <see cref="ResumeWaitingWalk"/> (#STEP, Resume).
    /// Replaces any wait already set; <see cref="CancelMazeWait"/> forgets it.
    /// </summary>
    public void WaitForStep(int destination, Action resume) => SetWalkWait(new WalkWait(destination, resume, Manual: true));

    /// <inheritdoc />
    /// <remarks>A walk waiting at a maze goes on too, from wherever the player is (they need not have left it).</remarks>
    public bool ResumeWaitingWalk()
    {
        if (_walkWait is not { } wait) return false;
        SetWalkWait(null);
        wait.Resume();
        return true;
    }

    /// <summary>Forgets the walk waiting at a maze or in a Pause room.</summary>
    public void CancelMazeWait() => SetWalkWait(null);

    private void OnMazeWaitRoom(int roomId)
    {
        if (_walkWait is not { Manual: false } wait) return;
        if (Database.GetRoom(roomId)?.IsMaze == true) wait.InMaze = true;
        else if (wait.InMaze && roomId >= 0)
        {
            SetWalkWait(null);
            wait.Resume();
        }
    }

    /// <summary>
    /// The walk from the current room to room <paramref name="roomKey"/> (a favourite's Walk To Room), with
    /// <see cref="PathOptions"/>; null when there is no current room or no path.
    /// </summary>
    public MapPath? PathToRoom(int roomKey) =>
        CurrentRoomId < 0 || Database.GetRoom(roomKey) is null ? null : PathFinder.FindPath(CurrentRoomId, roomKey, PathOptions);

    /// <summary>The walk to favourite <paramref name="favoriteId"/>'s room (double-click in the Favorites list), or null.</summary>
    public MapPath? FavoritePath(int favoriteId) =>
        Database.Favorites.Get(favoriteId) is { IsFolder: false } fav ? PathToRoom(fav.RoomId) : null;

    /// <summary><c>%pathfrom([from], tokey)</c>: speedwalk between two rooms (from defaults to the current room).</summary>
    public string? PathFrom(int? fromRoomKey, int toRoomKey) =>
        PathFinder.FindPath(fromRoomKey ?? CurrentRoomId, toRoomKey, PathOptions)?.ToSpeedwalk(Directions, SpeedwalkChar);

    /// <summary><c>%pathcompress("n|n|e")</c> → <c>2ne</c>.</summary>
    public string PathCompress(string stringList) => Speedwalk.Compress(stringList, Directions);

    /// <summary><c>%pathexpand(path)</c> → string list items.</summary>
    public IReadOnlyList<string> PathExpand(string path) => Speedwalk.Expand(path, Directions, SpeedwalkChar);

    /// <summary><c>%pathreverse(path)</c>.</summary>
    public string PathReverse(string path) => Speedwalk.Reverse(path, Directions, SpeedwalkChar);

    /// <summary><c>%reversedir(dir, full)</c>.</summary>
    public string? ReverseDir(string direction, bool full = false) => Directions.ReverseDirection(direction, full);

    /// <summary>
    /// <c>#LMAP path</c>: the rooms visited when walking <paramref name="path"/> on the map from <paramref name="fromRoomKey"/>
    /// (default: current), including the start room. Stops at the first step with no link.
    /// </summary>
    public IReadOnlyList<int> RoomsAlongPath(string path, int? fromRoomKey = null)
    {
        var list = new List<int>();
        var room = fromRoomKey ?? CurrentRoomId;
        if (Database.GetRoom(room) is null) return list;
        list.Add(room);
        foreach (var cmd in Speedwalk.Expand(path, Directions, SpeedwalkChar))
        {
            var exit = FindExit(room, cmd);
            if (exit is null || exit.IsStub) break;
            room = exit.ToId;
            list.Add(room);
        }
        return list;
    }

    // =================================================================== movement / editing commands

    /// <summary><c>#TELEPORT room [zone] [noclear]</c>.</summary>
    public bool Teleport(string room, string? zone = null, bool clearQueue = true)
    {
        var id = ResolveRoom(room, zone);
        return id >= 0 && Tracker.SetCurrentRoom(id, clearQueue);
    }

    /// <summary><c>#MOVE dir</c>: moves the marker without sending.</summary>
    public bool Move(string direction) => Tracker.Move(direction);

    /// <summary><c>#MOVE</c>/<c>#MAP</c>: <see cref="RoomTracker.Move"/>, optionally clearing the queue.</summary>
    public bool MoveCurrentRoom(string direction, bool clearQueue = false) => Tracker.Move(direction, clearQueue);

    /// <summary>
    /// <c>#MAKEROOM direction [name] [desc]</c>. <paramref name="direction"/> may be <c>"cmd|mapdir|returncmd"</c>.
    /// Creates the room next to the current one, links it and moves there.
    /// </summary>
    public MapRoom? MakeRoom(string direction, string? name = null, string? description = null, int fromRoomId = -1)
    {
        var from = fromRoomId >= 0 ? Database.GetRoom(fromRoomId) : Tracker.CurrentRoom;
        if (from is null) return null;
        var fromCurrent = from.Id == Tracker.CurrentRoomId;
        RoomObservation? captured = null;
        if (direction.Trim().Length == 0)
        {
            // No arguments: the direction at the top of the queue, with the room text captured so far.
            if (!fromCurrent || Tracker.NextPendingMove is not { } move) return null;
            Tracker.DequeueMove();
            captured = _tags.Complete() ?? new RoomObservation();
            direction = move.Direction.IsStandard() && move.Exit?.Command is not { Length: > 0 }
                ? move.Direction.ShortName()
                : $"{move.Command}|{(move.Placement ?? move.Direction).ShortName()}";
            name ??= captured.Name;
            description ??= captured.Description;
        }
        var parts = direction.Split('|', StringSplitOptions.TrimEntries);
        var command = parts[0];
        MapDir dir;
        string exitCommand = "", returnCommand = "";
        if (parts.Length >= 2)
        {
            if (!TryDirection(parts[1], out dir)) dir = MapDir.Other;
            exitCommand = command;
            returnCommand = parts.Length >= 3 && parts[2].Length > 0 ? parts[2] : command;
        }
        else if (!TryDirection(command, out dir)) return null;

        var zone = from.Zone ?? Database.Zones.FirstOrDefault();
        if (zone is null) return null;
        var g = Editor.Group("Make room");
        MapRoom room;
        try
        {
            var (x, y, z) = Tracker.PlaceNear(from, zone, dir.IsStandard() ? dir : null);
            room = Editor.AddRoom(zone.Id, x, y, z, name ?? "", description ?? "", captured?.Vnum);
            var reverse = dir.Reverse();
            Editor.LinkRooms(from.Id, dir, room.Id, reverse == MapDir.None ? MapDir.Other : reverse, twoWay: true, exitCommand, returnCommand);
            if (captured?.Exits is { } exits)
                foreach (var oe in exits)
                    if (Directions.TryGetDirection(oe.Direction, out var od) && od != dir.Reverse() && Database.FindExit(room.Id, od) is null)
                        Editor.AddStub(room.Id, od);
        }
        finally
        {
            g.Dispose();
        }
        if (fromCurrent) Tracker.SetCurrentRoom(room.Id, clearQueue: false);
        return room;
    }

    int IMapService.MakeRoom(string direction, string? name, string? description, int fromRoomId) =>
        MakeRoom(direction, name, description, fromRoomId)?.Id ?? -1;

    /// <summary><c>#MERGE</c>: merges the rooms stacked on <paramref name="roomId"/>'s position into it (see <see cref="MapEditor.MergeRooms"/>).</summary>
    public int MergeRooms(int roomId)
    {
        if (Database.GetRoom(roomId) is not { } room) return 0;
        var stacked = Database.RoomsAt(room.ZoneId, room.X, room.Y, room.Z).Where(r => r.Id != roomId).Select(r => r.Id).ToList();
        return Editor.MergeRooms(roomId, stacked);
    }

    // =================================================================== zones & counts

    /// <summary><c>%numrooms</c>.</summary>
    public int NumRooms => Database.Rooms.Count(r => !r.IsDeleted);

    /// <summary><c>%numzones</c>.</summary>
    public int NumZones => Database.Zones.Count;

    /// <summary><c>%zonename(num)</c> (blank/-1 = current zone).</summary>
    public string? ZoneName(int? zoneId = null) => Database.Zones.Get(zoneId ?? CurrentZone?.Id ?? -1)?.Name;

    /// <summary>Sets <c>%zonename(num, name)</c>.</summary>
    public void SetZoneName(int zoneId, string name)
    {
        if (Database.Zones.Get(zoneId) is { } z) Editor.SetProperty(z, nameof(MapZone.Name), name);
    }

    /// <summary><c>%zonenum(name)</c> (blank = current zone); -1 if unknown.</summary>
    public int ZoneNum(string? name = null) =>
        string.IsNullOrWhiteSpace(name) ? CurrentZone?.Id ?? -1 : Database.FindZone(name)?.Id ?? -1;

    /// <summary><c>%zonevnum(index)</c>: zone id of the index-th zone (1-based, by id).</summary>
    public int ZoneVnum(int index)
    {
        var zones = Database.Zones.OrderBy(z => z.Id).ToList();
        return index >= 1 && index <= zones.Count ? zones[index - 1].Id : -1;
    }

    /// <summary>
    /// <c>#ZONE name</c>: switches to (or creates) the named zone. In Map mode the current room moves into it, so that the
    /// rooms mapped from here on are created in that zone.
    /// </summary>
    public MapZone SwitchZone(string name)
    {
        using var g = Editor.Group("Switch zone");
        var zone = Database.FindZone(name) ?? Editor.AddZone(name.Trim());
        if (Tracker.Mode == MapperMode.Map && Tracker.CurrentRoom is { } r && r.ZoneId != zone.Id) Editor.MoveRoomsToZone([r.Id], zone.Id);
        return zone;
    }

    int IMapService.SwitchZone(string name) => name.Trim().Length == 0 ? -1 : SwitchZone(name).Id;

    /// <summary>The zones, by key.</summary>
    public IReadOnlyList<ZoneInfo> Zones => Database.Zones.OrderBy(z => z.Id).Select(z => new ZoneInfo(z.Id, z.Name, z.ParentId)).ToList();

    /// <summary>Sets a zone's name (<c>%zonename(num, name)</c>).</summary>
    public bool RenameZone(int zoneId, string name)
    {
        if (Database.Zones.Get(zoneId) is null) return false;
        SetZoneName(zoneId, name);
        return true;
    }

    // =================================================================== portals

    /// <summary><c>%portal(name)</c>: destination key, or -1.</summary>
    public int Portal(string name) =>
        Database.Portals.FirstOrDefault(p => p.Command.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))?.ToId ?? -1;

    /// <summary><c>#PORTAL name [room]</c> / <c>%portal(name, room)</c>: creates or retargets a portal (default: current room).</summary>
    public MapPortal? SetPortal(string name, int? roomKey = null)
    {
        var to = roomKey ?? CurrentRoomId;
        return to < 0 ? null : Editor.SetPortal(name.Trim(), to);
    }

    int IMapService.GetPortal(string name) => Portal(name);

    bool IMapService.SetPortal(string name, int toRoomId) => Database.GetRoom(toRoomId) is not null && SetPortal(name, toRoomId) is not null;

    /// <summary><c>#UNPORTAL name</c>.</summary>
    public bool RemovePortal(string name) => Editor.RemovePortal(name.Trim());

    /// <summary><c>%portalenabled(name[, value])</c>: returns the previous state (null if no such portal).</summary>
    public bool? PortalEnabled(string name, bool? value = null)
    {
        var p = Database.Portals.FirstOrDefault(x => x.Command.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (p is null) return null;
        var old = p.Enabled;
        if (value is { } v) Editor.SetProperty(p, nameof(MapPortal.Enabled), v);
        return old;
    }

    // =================================================================== IMapService optional members

    int IMapService.RoomKeyOfVnum(int vnum, string? zone) => RoomKey(vnum, zone);

    public bool SetCurrentRoom(int id, bool clearQueue) => Tracker.SetCurrentRoom(id, clearQueue);

    int IMapService.GetRoomLink(int roomId, string direction)
    {
        var exit = Database.GetRoom(roomId) is null ? null : FindExit(roomId, direction);
        return exit is null ? -1 : exit.IsStub ? -2 : exit.ToId;
    }

    bool IMapService.SetRoomLink(int roomId, string direction, int toRoomId, string? reverseDirection)
    {
        if (Database.GetRoom(roomId) is null || !TryDirection(direction, out _)) return false;
        if (toRoomId >= 0 && Database.GetRoom(toRoomId) is null) return false;
        SetRoomLink(roomId, direction, toRoomId, reverseDirection);
        return true;
    }

    int IMapService.GetRoomPortal(int roomId, string exitName)
    {
        var e = Database.FindExitByCommand(roomId, exitName);
        return e is null ? -1 : e.IsStub ? -2 : e.ToId;
    }

    bool IMapService.SetRoomPortal(int roomId, string exitName, int toRoomId)
    {
        if (Database.GetRoom(roomId) is null || Database.GetRoom(toRoomId) is null || exitName.Trim().Length == 0) return false;
        SetRoomPortal(roomId, exitName.Trim(), toRoomId);
        return true;
    }

    string? IMapService.DoorName(int roomId, string direction) => Database.GetRoom(roomId) is null ? null : DoorName(direction, roomId);

    bool IMapService.SetDoor(int roomId, string direction, string? name) => SetDoor(direction, name, roomId);

    // ------------------------------------------------------------------ filter

    private string _filter = "";
    private List<int>? _filtered;
    private long _filteredRevision = -1;

    /// <summary><c>%mapfilter</c>: an SQL WHERE clause over ObjectTbl limiting <see cref="FilteredRoomCount"/>/<see cref="FilteredRoom"/>.</summary>
    public string MapFilter
    {
        get => _filter;
        set
        {
            _filter = value?.Trim() ?? "";
            _filtered = null;
        }
    }

    /// <summary>The rooms of the current filter, by key (every room without a filter).</summary>
    public IReadOnlyList<int> FilteredRooms
    {
        get
        {
            if (_filtered is null || _filteredRevision != Database.Revision)
            {
                _filtered = _filter.Length == 0
                    ? Database.Rooms.Where(r => !r.IsDeleted).Select(r => r.Id).Order().ToList()
                    : (QueryRooms(_filter) ?? []).Order().ToList();
                _filteredRevision = Database.Revision;
            }
            return _filtered;
        }
    }

    /// <summary><c>%numrooms</c>.</summary>
    public int FilteredRoomCount => FilteredRooms.Count;

    /// <summary><c>%mapvnum(n)</c>: the key of the n-th room (1-based) of the filter, or -1.</summary>
    public int FilteredRoom(int index) => index >= 1 && index <= FilteredRooms.Count ? FilteredRooms[index - 1] : -1;

    /// <summary><c>%mapquery</c>: <see cref="MapQuery"/>, or null for a map that has no file yet (SQL needs the file).</summary>
    public IReadOnlyList<int>? QueryRooms(string whereClause) => MapQuery(whereClause);

    // ------------------------------------------------------------------ queue, walking, highlighting

    /// <summary>The commands of the queued moves, oldest first.</summary>
    public IReadOnlyList<string> PendingMoves => Tracker.Queue.Select(m => m.Command).ToList();

    /// <summary><c>%nextroom</c>: the room the oldest queued move should reach, or -1.</summary>
    public int NextRoomId => Tracker.NextPendingMove?.ExpectedRoomId ?? -1;

    /// <summary><c>#QUEUE</c>: <see cref="RoomTracker.RequeueMoves"/>.</summary>
    public void RequeueMoves(IReadOnlyList<string> commands) => Tracker.RequeueMoves(commands);

    /// <summary><c>#RECALL</c>: the map's recall room (<c>[Startup] RecallRoom</c>, else <c>StartRoom</c>), or -1.</summary>
    public int RecallRoomId
    {
        get
        {
            if (Preferences.RecallRoom > 0 && Database.GetRoom(Preferences.RecallRoom) is not null) return Preferences.RecallRoom;
            if (Preferences.StartRoom > 0 && Database.GetRoom(Preferences.StartRoom) is not null) return Preferences.StartRoom;
            return -1;
        }
    }

    /// <summary>
    /// The start location (cMUD's Actions › Set start location, <c>[Startup] StartRoom</c> with <c>DoStart</c>): where a
    /// session starts when it opens the map, or -1 when none is set or the room is gone.
    /// </summary>
    public int StartRoomId =>
        Preferences is { DoStart: true, StartRoom: > 0 and var room } && Database.GetRoom(room) is not null ? room : -1;

    /// <summary>
    /// Makes <paramref name="updated"/> the map's preferences and writes what changed into the map's <c>.ini</c> (next to
    /// the <c>.dbm</c>; only the changed keys, see <see cref="MapPreferences.SaveChanges"/>). A map without a file only
    /// applies them. Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> when the file cannot
    /// be written (the preferences are then not applied).
    /// </summary>
    public void SavePreferences(MapPreferences updated)
    {
        var original = Preferences;
        if (Database.FilePath is { } file) updated.SaveChanges(Path.ChangeExtension(file, ".ini"), original);
        ApplyPreferences(updated);
    }

    /// <summary>The rooms highlighted by <c>#PATHHIGH</c> (empty when nothing is highlighted).</summary>
    public IReadOnlyList<int> HighlightedRooms { get; private set; } = [];

    /// <summary>Raised when <see cref="HighlightedRooms"/> changes; the map view draws them like a walk path.</summary>
    public event EventHandler? PathHighlighted;

    /// <summary><c>#PATHHIGH</c>: highlights rooms on the map.</summary>
    public void HighlightPath(IReadOnlyList<int> roomIds)
    {
        HighlightedRooms = roomIds.Where(id => Database.GetRoom(id) is not null).ToList();
        PathHighlighted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary><c>%walkmode</c>: 0 fast, 1 safe, 2 slow (the map's <c>MapSpeed</c> preference).</summary>
    public int WalkMode
    {
        get => Preferences.MapSpeed is >= 0 and <= 2 ? Preferences.MapSpeed : 1;
        set
        {
            Preferences.MapSpeed = Math.Clamp(value, 0, 2);
            Tracker.Options.FastMoves = Preferences.MapSpeed == 0; // cMUD's Fast mode tracks every move without the MUD
        }
    }

    // ------------------------------------------------------------------ room text, modes, configuration

    /// <summary>
    /// <c>#TAG kind value</c>: accumulates room data from scripts; the room is sent to the tracker on a prompt tag, a new
    /// name tag, the next command sent (<see cref="NotifyMove"/>) or <see cref="CompleteTaggedRoom"/>.
    /// </summary>
    public void TagRoom(string kind, string value)
    {
        switch (kind.Trim().ToLowerInvariant())
        {
            case "name":
                if (_tags.Name(value) is { } previous) Tracker.OnRoomInfo(previous);
                break;
            case "desc" or "descpara": _tags.Description(value); break;
            case "exit" or "exits" or "exitpara": _tags.Exits(value); break;
            case "vnum" or "num": _tags.Vnum(value); break;
            case "flags" or "flag": _tags.Flags(value); break;
            case "prompt": CompleteTaggedRoom(); break;
        }
    }

    /// <summary>Sends the room data tagged so far (<see cref="TagRoom"/>) to the tracker. Hosts call it on the MUD prompt.</summary>
    public TrackResult? CompleteTaggedRoom() => _tags.Complete() is { } obs ? Tracker.OnRoomInfo(obs) : null;

    /// <summary><c>#NOMAP</c>: attached text captures ignore the line.</summary>
    public void IgnoreLine(string text) => Tracker.IgnoreLine(text);

    /// <summary><c>%look</c>: the look command (map preference <c>LookCommand</c>).</summary>
    public string LookCommand
    {
        get => Preferences.LookCommand is { Length: > 0 } c ? c : "look";
        set => Preferences.LookCommand = value?.Trim() is { Length: > 0 } v ? v : "look";
    }

    /// <summary><c>#LOOK</c> / <c>#FIND</c>: sets <see cref="RoomTracker.PendingLook"/>.</summary>
    public void ExpectLook(MapLookMode mode) => Tracker.PendingLook = mode;

    /// <summary>
    /// <c>%maplocked</c>: the map is locked against editing in the map view (scripts can still edit). It follows the
    /// mode: locked in Follow mode, unlocked in Map mode, until set.
    /// </summary>
    public bool Locked
    {
        get => _locked;
        set
        {
            if (_locked == value) return;
            _locked = value;
            LockedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised when <see cref="Locked"/> changes.</summary>
    public event EventHandler? LockedChanged;

    /// <summary>
    /// Makes <see cref="Locked"/> the master switch for every change to the map but a script's portal state (the App's sessions do:
    /// "if we're not in edit mode, we can't edit the map"): while locked, the editor refuses every edit
    /// (<see cref="MapLockedException"/>), undo and redo do nothing, and Map mode and vnum recording write nothing. A
    /// script's portal changes (<see cref="ScriptEdits"/>: <c>%portalenable</c>, <c>#PORTAL</c>, <c>#UNPORTAL</c>) still go through. Off (a standalone service, as
    /// cMUD's scripts see <c>%maplocked</c>): the lock is only the map view's.
    /// </summary>
    public bool EnforceLock
    {
        get => Editor.WriteGuard is not null;
        set => Editor.WriteGuard = value ? () => !_locked || _scriptEdits > 0 : null;
    }

    private int _scriptEdits;
    private ScriptEditScope? _scriptEditScope;

    /// <inheritdoc />
    /// <remarks>Nested calls count; one scope object per map, so a call allocates nothing.</remarks>
    public IDisposable ScriptEdits()
    {
        _scriptEdits++;
        return _scriptEditScope ??= new ScriptEditScope(this);
    }

    private sealed class ScriptEditScope(MapService map) : IDisposable
    {
        public void Dispose()
        {
            if (map._scriptEdits > 0) map._scriptEdits--;
        }
    }

    bool? IMapService.MapLocked { get => Locked; set { if (value is { } v) Locked = v; } }

    /// <summary><c>%parsemode</c>: 0 full, 1 brief, 2 look (see <see cref="TrackerOptions.ParseMode"/>).</summary>
    public int ParseMode
    {
        get => Tracker.Options.ParseMode;
        set => Tracker.Options.ParseMode = Math.Clamp(value, 0, 2);
    }

    /// <summary>
    /// <c>#CONFIG name</c>: reads a mapper configuration file from the map's folder (<c>.zfg</c> assumed; the file name
    /// only, so scripts cannot reach other folders) and applies its <c>[Options]</c> keys over the current preferences.
    /// cMUD's own binary <c>.zfg</c> (<see cref="CmudMapperConfigFile"/>) holds no <c>[Options]</c>: it is accepted and
    /// nothing is applied to the map (its room-capture options belong to the session's mapper settings).
    /// </summary>
    public bool LoadConfiguration(string fileName)
    {
        if (Database.FilePath is not { } mapFile || Path.GetFileName(fileName.Trim()) is not { Length: > 0 } name) return false;
        if (Path.GetExtension(name).Length == 0) name += ".zfg";
        var path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(mapFile)) ?? ".", name);
        if (!File.Exists(path)) return false;
        var bytes = File.ReadAllBytes(path);
        if (CmudMapperConfigFile.IsBinary(bytes)) return true;
        ApplyPreferences(MapPreferences.Parse(System.Text.Encoding.UTF8.GetString(bytes), Preferences, configFile: true));
        return true;
    }

    /// <summary>Removes a location marker.</summary>
    public void RemoveLocation(string name) => _locations.Remove(name.TrimStart(':'));

    // =================================================================== queries & persistence

    /// <summary>
    /// <c>%mapquery(where)</c>: runs an SQL WHERE clause over ObjectTbl and returns room keys. Pending changes are saved
    /// first so the query sees them (cMUD's map is database-backed, so it behaves the same). Null for a map that has no file yet.
    /// </summary>
    public IReadOnlyList<int>? MapQuery(string whereClause)
    {
        if (Database.FilePath is null) return null; // SQL needs the file: the caller falls back to its own evaluation
        if (Database.HasChanges) Database.Save();
        return CmudMapStore.QueryRoomKeys(Database.FilePath, whereClause);
    }

    /// <summary>Saves pending changes to the map file.</summary>
    public void Save() => Database.Save();
}
