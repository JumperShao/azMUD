using System.Globalization;
using System.Runtime.CompilerServices;
using AzMud.Core.Mapping;
using AzMud.Core.Model;

namespace AzMud.ZScript.Runtime;

/// <summary>
/// The engine's mapper state: the current scripting location (<c>#LOCATION</c>, <c>#WITHLOC</c>), the tracked location
/// (<c>#TRACK</c>), the speedwalk started by <c>#WALK</c> (<c>%destroom</c>, <c>%walkroom</c>, <c>onRoomWalk</c>,
/// <c>onWalkEnd</c>) and room reference resolution for the map commands and functions.
/// </summary>
/// <remarks>
/// cMUD has several location markers per map: the <b>tracked</b> one follows the character (it is the mapper's current
/// room, <see cref="IMapService.CurrentRoomId"/>), and the <b>scripting</b> one is the room the <c>%room*</c> functions
/// and the mapper commands act on. Both default to the mapper's own marker (null here). A named marker is a
/// <see cref="LocationSetting"/>; while it is tracked its room is the mapper's current room.
/// </remarks>
internal sealed class MapperState
{
    private static readonly ConditionalWeakTable<ZScriptEngine, MapperState> States = new();
    private readonly ZScriptEngine _engine;
    private IMapService? _watched;

    private MapperState(ZScriptEngine engine) => _engine = engine;

    public static MapperState For(ZScriptEngine engine) => States.GetValue(engine, e => new MapperState(e));

    /// <summary>The scripting location (a location marker name), or null for the mapper's current room.</summary>
    public string? ScriptLocation { get; set; }

    /// <summary>The tracked location (<c>#TRACK</c>), or null for the mapper's own marker.</summary>
    public string? TrackedLocation { get; private set; }

    /// <summary><c>%walkmode</c> when no map is loaded.</summary>
    public int WalkModeWithoutMap { get; set; }

    /// <summary><c>%destroom</c>: the room key the current <c>#WALK</c> goes to, or -1.</summary>
    public int Destination { get; private set; } = -1;

    /// <summary>The rooms of the current <c>#WALK</c> (start and destination included).</summary>
    public IReadOnlyList<int> WalkRooms { get; private set; } = [];

    /// <summary><c>%walkroom</c>: the room the current walk reached last (its walk script runs there), or -1.</summary>
    public int WalkRoom { get; private set; } = -1;

    /// <summary>True while the current walk is sent step by step (<c>%walkmode</c> slow).</summary>
    public bool SlowMapWalk { get; private set; }

    public LocationSetting? FindLocation(string name)
    {
        var n = name.Trim().TrimStart(':');
        return _engine.Profile.Active<LocationSetting>().FirstOrDefault(l => string.Equals(l.Name, n, StringComparison.OrdinalIgnoreCase));
    }

    private bool IsTracked(string? name) =>
        name is null || TrackedLocation is not null && string.Equals(name, TrackedLocation, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the scripting location is the character (the mapper's current room).</summary>
    public bool ScriptingIsTracked => IsTracked(ScriptLocation);

    /// <summary>The room of a location marker (the mapper's current room while it is tracked), or -1.</summary>
    public int LocationRoom(IMapService map, string name)
    {
        if (IsTracked(name.Trim().TrimStart(':')) && FindLocation(name) is not null) return map.CurrentRoomId;
        return FindLocation(name)?.RoomId ?? -1;
    }

    /// <summary>The room of the scripting location: the room that "current room" means for map commands and functions.</summary>
    public int CurrentRoom(IMapService map)
    {
        if (ScriptingIsTracked) return map.CurrentRoomId;
        return FindLocation(ScriptLocation!)?.RoomId ?? -1;
    }

    /// <summary>Resolves a script room reference: empty/-1 = the scripting location, <c>:name</c> = a marker, else the map's rules.</summary>
    public int Resolve(IMapService map, string? reference, string? zone = null)
    {
        var s = reference?.Trim() ?? "";
        if (s.Length == 0 || s == "-1") return CurrentRoom(map);
        if (s.Length > 1 && s[0] == ':') return LocationRoom(map, s[1..]);
        var zoneText = zone?.Trim();
        return map.ResolveRoom(s, zoneText is { Length: > 0 } ? zoneText : null);
    }

    /// <summary>Moves the scripting location (#TELEPORT, #MOVE, #LOC 123...). The tracked location moves the mapper.</summary>
    public bool MoveScriptingLocation(IMapService map, int room, bool clearQueue = true)
    {
        if (room < 0 || map.GetRoom(room) is null) return false;
        if (ScriptingIsTracked) return map.SetCurrentRoom(room, clearQueue);
        if (FindLocation(ScriptLocation!) is not { } loc) return false;
        loc.RoomId = room;
        map.SetLocation(loc.Name, room);
        _engine.OnSettingsChanged(loc);
        return true;
    }

    /// <summary>
    /// <c>#TRACK name</c>: the marker follows the character from now on. The mapper's current room moves to the marker
    /// (the map window follows it), and the previously tracked marker keeps the room it was in.
    /// </summary>
    public void Track(IMapService map, LocationSetting location)
    {
        if (TrackedLocation is { } old && FindLocation(old) is { } previous && !ReferenceEquals(previous, location) && map.CurrentRoomId >= 0)
        {
            previous.RoomId = map.CurrentRoomId;
            map.SetLocation(previous.Name, map.CurrentRoomId);
            _engine.OnSettingsChanged(previous);
        }
        TrackedLocation = location.Name;
        ScriptLocation = location.Name;
        if (location.RoomId is { } room && room != map.CurrentRoomId) map.SetCurrentRoom(room);
    }

    /// <summary>A marker was removed (<c>#UNLOC</c>).</summary>
    public void Forget(string name)
    {
        if (ScriptLocation is not null && string.Equals(ScriptLocation, name, StringComparison.OrdinalIgnoreCase)) ScriptLocation = null;
        if (TrackedLocation is not null && string.Equals(TrackedLocation, name, StringComparison.OrdinalIgnoreCase)) TrackedLocation = null;
    }

    /// <summary>The current zone: the zone of the scripting location's room, or -1.</summary>
    public int CurrentZone(IMapService map) => map.GetRoom(CurrentRoom(map))?.ZoneId ?? -1;

    public static string Format(IMapService map, int room) => room < 0 ? room.ToString(CultureInfo.InvariantCulture) : map.FormatRoom(room);

    // ------------------------------------------------------------------ walks

    /// <summary>Starts following a <c>#WALK</c> to <paramref name="destination"/> (raises onRoomWalk / onWalkEnd).</summary>
    public void BeginWalk(IMapService map, int destination, IReadOnlyList<int>? rooms, bool slow)
    {
        Watch(map);
        Destination = destination;
        WalkRooms = rooms ?? [];
        WalkRoom = -1;
        SlowMapWalk = slow;
        _atRoom = -1;
        _atRoomAction = null;
    }

    private int _atRoom = -1;
    private Action? _atRoomAction;

    /// <summary>Runs <paramref name="action"/> once, when the walk in progress reaches <paramref name="room"/> (a Pause room on the way).</summary>
    public void WhenWalkReaches(int room, Action action)
    {
        _atRoom = room;
        _atRoomAction = action;
    }

    /// <summary>Ends the walk; raises onWalkEnd when <paramref name="raise"/> and a walk was active.</summary>
    public void EndWalk(bool raise)
    {
        if (Destination < 0) return;
        var map = _engine.Host?.Map;
        var dest = Destination;
        Destination = -1;
        SlowMapWalk = false;
        _atRoom = -1;
        _atRoomAction = null;
        WalkRooms = [];
        if (raise) _engine.Host?.RaiseEvent("onWalkEnd", map is null ? dest.ToString(CultureInfo.InvariantCulture) : Format(map, dest));
    }

    /// <summary>The room after <paramref name="room"/> on the walk's path, or -1.</summary>
    public int NextWalkRoom(int room)
    {
        if (Destination < 0) return -1;
        for (var i = 0; i < WalkRooms.Count - 1; i++)
            if (WalkRooms[i] == room) return WalkRooms[i + 1];
        return -1;
    }

    private void Watch(IMapService map)
    {
        if (ReferenceEquals(_watched, map)) return;
        if (_watched is not null) _watched.CurrentRoomChanged -= OnRoomChanged;
        _watched = map;
        map.CurrentRoomChanged += OnRoomChanged;
    }

    private void OnRoomChanged(object? sender, int room)
    {
        if (Destination < 0 || sender is not IMapService map || !ReferenceEquals(map, _engine.Host?.Map)) return;
        if (room == Destination)
        {
            WalkRoom = room;
            var slow = SlowMapWalk;
            EndWalk(raise: true);
            if (slow) _engine.Speedwalk.Finish();
            return;
        }
        if (WalkRooms.Contains(room))
        {
            WalkRoom = room;
            _engine.Host?.RaiseEvent("onRoomWalk", Format(map, room));
            if (room == _atRoom && _atRoomAction is { } reached)
            {
                _atRoom = -1;
                _atRoomAction = null;
                reached();
            }
            if (SlowMapWalk) _engine.Speedwalk.ConfirmFromMapper();
            return;
        }
        // Left the path (teleported, lost): the walk is over.
        EndWalk(raise: false);
    }
}
