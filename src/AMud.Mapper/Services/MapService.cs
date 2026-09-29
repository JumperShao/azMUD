using System.Globalization;
using AMud.Core.Mapping;
using AMud.Core.Model;
using AMud.Mapper.Directions;
using AMud.Mapper.Editing;
using AMud.Mapper.Model;
using AMud.Mapper.Pathing;
using AMud.Mapper.Storage;
using AMud.Mapper.Tracking;

namespace AMud.Mapper.Services;

/// <summary>
/// The mapper facade: implements AMud.Core's <see cref="IMapService"/> and the zScript-facing helpers behind cMUD's
/// <c>%room*</c>, <c>%walk</c>, <c>%pathfrom</c>, <c>%roomlink</c>, <c>%portal</c>, <c>#TELEPORT</c>, <c>#WALK</c>,
/// <c>#MAKEROOM</c>... See src/AMud.Mapper/README.md for the binding table.
/// </summary>
public sealed class MapService : IMapService
{
    private readonly Dictionary<string, int> _locations = new(StringComparer.OrdinalIgnoreCase);

    public MapService(MapDatabase database, DirectionTable? directions = null)
    {
        Database = database;
        Directions = directions ?? DirectionTable.FromMap(database);
        Editor = new MapEditor(database);
        Tracker = new RoomTracker(database, Directions, Editor);
        PathFinder = new PathFinder(database, Directions);
        Tracker.CurrentRoomChanged += (_, e) => CurrentRoomChanged?.Invoke(this, e.CurrentRoomId);
    }

    /// <summary>Opens a cMUD map file (and applies the map's <c>.ini</c> preferences when one sits next to it).</summary>
    public static MapService Open(string path, DirectionTable? directions = null)
    {
        var service = new MapService(MapDatabase.Load(path), directions);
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
            SendDoorCommands = preferences.AutoDoor,
            DoorCommandsInSpeedwalk = preferences.SaveDoorPath,
        };
        Tracker.Options.ConnectStub = preferences.ConnectStub;
        Tracker.Options.AlwaysConnect = preferences.AlwaysConnect;
    }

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
        var exits = r.Exits.Where(e => !e.IsStub).Select(e => new ExitInfo(
            e.Direction.ToCoreDirection(e.Command),
            e.Command.Length > 0 ? e.Command : Directions.CommandFor(e.Direction),
            e.ToId,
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
        var live = Database.Rooms.Where(r => !r.IsDeleted).ToList();
        AddRange(live.Where(r => r.ShortName.Equals(q, StringComparison.OrdinalIgnoreCase)));
        AddRange(live.Where(r => r.Name.Equals(q, StringComparison.OrdinalIgnoreCase)));
        AddRange(live.Where(r => r.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                 r.ShortName.Contains(q, StringComparison.OrdinalIgnoreCase)));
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
    public bool NotifyMove(string command) => Tracker.NotifyMove(command);

    // =================================================================== session inputs

    /// <summary><c>#NODIR [1]</c>: cancels the last queued move, or the whole queue.</summary>
    public void CancelMove(bool all = false) => Tracker.CancelMove(all);

    /// <summary><c>#OK</c>: confirms the oldest queued move without room data.</summary>
    public TrackResult ConfirmMove() => Tracker.ConfirmMove();

    void IMapService.ConfirmMove() => ConfirmMove();

    /// <summary>Feeds room data (MXP tags, #TAG, text capture) to the tracker.</summary>
    public TrackResult OnRoomInfo(RoomObservation observation) => Tracker.OnRoomInfo(observation);

    /// <summary>
    /// Feeds a GMCP message. <c>Room.Info</c> is parsed (<see cref="RoomObservation.FromGmcpRoomInfo"/>) and sent to the
    /// tracker; other packages are ignored. Returns the tracking result, or null when the message was not room data.
    /// </summary>
    public TrackResult? OnGmcp(string package, string json)
    {
        if (!package.Trim().Equals("Room.Info", StringComparison.OrdinalIgnoreCase)) return null;
        var obs = RoomObservation.FromGmcpRoomInfo(json);
        return obs is null ? null : Tracker.OnRoomInfo(obs);
    }

    /// <summary>
    /// Reads a room property by cMUD name: name, desc, shortname/id, notes, kind, kindname, color, cost, zone,
    /// zonename, x, y, z, vnum/num, key, userstr/roomflags, userint, hint, script/com, contents, enabled,
    /// donotenter, exits, load, flags. Returns null for unknown rooms or keys.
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
            "kind" or "kindid" or "type" => r.KindId.ToString(CultureInfo.InvariantCulture),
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
            "load" or "reload" => GetReloadBits(r).ToString(CultureInfo.InvariantCulture),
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
            case "kind" or "kindid" or "type": SetRoomKind(r, value); break;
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
            case "load" or "reload": SetReloadBits(r, Int()); break;
            case "flags" or "rawflags": Editor.SetProperty(r, nameof(MapRoom.Flags), (RoomFlags)Int()); break;
            case "labeldir": Editor.SetProperty(r, nameof(MapRoom.LabelDir), MapDirs.FromCode(Int())); break;
        }
    }

    private static string Normalize(string key) => key.Trim().ToLowerInvariant().Replace("_", "").Replace(" ", "");

    private static bool IsTrue(string v) => v.Trim() is "1" or "true" or "True" or "yes" or "Y" or "y" or "-1";

    private void SetRoomKind(MapRoom r, string value)
    {
        var v = value.Trim();
        if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var kind))
        {
            // zMUD legacy: +128 = Do Not Enter; %roomkind(,0) resets Do Not Enter.
            using var g = Editor.Group("Set room kind");
            if ((kind & 128) != 0) Editor.SetProperty(r, nameof(MapRoom.Cost), MapRoom.DoNotEnterCost);
            else if (kind == 0 && r.DoNotEnter) Editor.SetProperty(r, nameof(MapRoom.Cost), 0);
            Editor.SetRoomKind(r.Id, kind & ~(128 | 64));
            return;
        }
        var byName = Database.RoomKinds.FirstOrDefault(k => k.Name.Equals(v, StringComparison.OrdinalIgnoreCase));
        if (byName is not null) Editor.SetRoomKind(r.Id, byName.Id);
    }

    /// <summary>
    /// <c>%roomload</c> bits: 1 name, 2 description, 4 exits, 8 real vnum. Stored bits (INFERRED): 16 = name,
    /// 8 = description, 32 = exits, 1024 = real vnum.
    /// </summary>
    private static int GetReloadBits(MapRoom r)
    {
        var f = r.Flags;
        var bits = 0;
        if ((f & RoomFlags.Reload16) != 0) bits |= 1;
        if ((f & RoomFlags.Reload8) != 0) bits |= 2;
        if ((f & RoomFlags.Reload32) != 0) bits |= 4;
        if ((f & RoomFlags.RealVnum) != 0) bits |= 8;
        return bits;
    }

    private void SetReloadBits(MapRoom r, int bits)
    {
        var f = r.Flags & ~(RoomFlags.ReloadAll | RoomFlags.RealVnum);
        if ((bits & 1) != 0) f |= RoomFlags.Reload16;
        if ((bits & 2) != 0) f |= RoomFlags.Reload8;
        if ((bits & 4) != 0) f |= RoomFlags.Reload32;
        if ((bits & 8) != 0) f |= RoomFlags.RealVnum;
        Editor.SetProperty(r, nameof(MapRoom.Flags), f);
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
        var e = FindExit(roomId ?? CurrentRoomId, direction);
        if (e is null) return false;
        Editor.SetDoor(e.Id, 1, name);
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

    /// <summary>
    /// <c>#MAKEROOM direction [name] [desc]</c>. <paramref name="direction"/> may be <c>"cmd|mapdir|returncmd"</c>.
    /// Creates the room next to the current one, links it and moves there.
    /// </summary>
    public MapRoom? MakeRoom(string direction, string? name = null, string? description = null)
    {
        var from = Tracker.CurrentRoom;
        if (from is null) return null;
        var parts = direction.Split('|', StringSplitOptions.TrimEntries);
        var command = parts[0];
        MapDir dir;
        string exitCommand = "", returnCommand = "";
        if (parts.Length >= 2)
        {
            if (!TryDirection(parts[1], out dir)) dir = MapDir.Other;
            exitCommand = command;
            returnCommand = parts.Length >= 3 ? parts[2] : command;
        }
        else if (!TryDirection(command, out dir)) return null;

        var zone = from.Zone ?? Database.Zones.FirstOrDefault();
        if (zone is null) return null;
        using var g = Editor.Group("Make room");
        var (x, y, z) = Tracker.PlaceNear(from, zone, dir.IsStandard() ? dir : null);
        var room = Editor.AddRoom(zone.Id, x, y, z, name ?? "", description ?? "");
        var reverse = dir.Reverse();
        Editor.LinkRooms(from.Id, dir, room.Id, reverse == MapDir.None ? MapDir.Other : reverse, twoWay: true, exitCommand, returnCommand);
        g.Dispose();
        Tracker.SetCurrentRoom(room.Id, clearQueue: false);
        return room;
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

    /// <summary><c>#ZONE name</c>: switches to (or creates) the named zone and moves the current room into it.</summary>
    public MapZone SwitchZone(string name)
    {
        var zone = Database.FindZone(name) ?? Editor.AddZone(name);
        if (Tracker.CurrentRoom is { } r && r.ZoneId != zone.Id) Editor.MoveRoomsToZone([r.Id], zone.Id);
        return zone;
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

    /// <summary><c>%portalenabled(name[, value])</c>: returns the previous state (null if no such portal).</summary>
    public bool? PortalEnabled(string name, bool? value = null)
    {
        var p = Database.Portals.FirstOrDefault(x => x.Command.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (p is null) return null;
        var old = p.Enabled;
        if (value is { } v) Editor.SetProperty(p, nameof(MapPortal.Enabled), v);
        return old;
    }

    // =================================================================== queries & persistence

    /// <summary>
    /// <c>%mapquery(where)</c>: runs an SQL WHERE clause over ObjectTbl and returns room keys. Pending changes are saved
    /// first so the query sees them (cMUD's map is database-backed, so it behaves the same).
    /// </summary>
    public IReadOnlyList<int> MapQuery(string whereClause)
    {
        if (Database.FilePath is null) return [];
        if (Database.HasChanges) Database.Save();
        return CmudMapStore.QueryRoomKeys(Database.FilePath, whereClause);
    }

    /// <summary>Saves pending changes to the map file.</summary>
    public void Save() => Database.Save();
}
