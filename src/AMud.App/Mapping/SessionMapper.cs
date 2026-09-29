using System.Globalization;
using AMud.App.Session;
using AMud.Client;
using AMud.Client.Mxp;
using AMud.Client.Telnet;
using AMud.Client.Threading;
using AMud.Core.Model;
using AMud.Core.Text;
using AMud.Import.Cmud;
using AMud.Mapper.Directions;
using AMud.Mapper.Model;
using AMud.Mapper.Pathing;
using AMud.Mapper.Services;
using AMud.Mapper.Storage;
using AMud.Mapper.Tracking;
using MapperDirection = AMud.Mapper.Directions.DirectionDefinition;

namespace AMud.App.Mapping;

/// <summary>Outcome of a map walk request (double-click, "Walk here").</summary>
public enum WalkResult
{
    Started,
    AlreadyThere,
    NoMap,
    NotConnected,
    UnknownLocation,
    NoPath,
}

/// <summary>
/// Connects one session to its map: opens/creates/saves the profile's map (<see cref="MapService"/>), feeds GMCP
/// <c>Room.Info</c> and MXP room tags to the tracker, reports sent movement commands, raises the cMUD mapper events
/// (<c>onRoomEnter</c>, <c>onRoomCreate</c>, <c>onRoomWalk</c>, <c>onWalkEnd</c>) and walks to rooms.
/// </summary>
/// <remarks>
/// <para><b>Threading.</b> Everything here runs on the session's script thread, which in the App is the UI thread
/// (<see cref="AvaloniaScriptDispatcher"/>), so the single-threaded map model can be rendered directly. Only
/// <see cref="OpenAsync"/> loads the file on a worker thread; the loaded map is handed over on the caller's thread.</para>
/// <para><b>Movement.</b> The zScript command processor reports sent commands to <see cref="IMapService.NotifyMove"/>
/// itself. Until a session has one (<see cref="ClientSession.CommandProcessor"/> is null), <see cref="OnInputSubmitted"/>
/// reports every line typed, so the mapper follows plain movement commands. Set <see cref="AutoNotifyMoves"/> to false
/// to switch this off entirely.</para>
/// <para>Works without a client session too (a map opened for the demo or with no session): tracking and walking are
/// then unavailable, viewing and editing work.</para>
/// </remarks>
public sealed class SessionMapper : IDisposable
{
    /// <summary><see cref="Profile.Options"/> key holding the last known room key.</summary>
    public const string RoomOptionKey = "amud.mapper.room";

    /// <summary><see cref="Profile.Options"/> key holding the mapper mode (Follow / Map / Off).</summary>
    public const string ModeOptionKey = "amud.mapper.mode";

    private readonly IScriptDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly RoomTagAccumulator _tags = new();
    private ITimer? _autoSave;
    private bool _gmcpRooms;
    private bool _disposed;
    private MapperMode _mode = MapperMode.Follow;

    public SessionMapper(Profile profile, ClientSession? client = null, TimeProvider? timeProvider = null, IScriptDispatcher? dispatcher = null)
    {
        Profile = profile;
        Client = client;
        _time = timeProvider ?? client?.TimeProvider ?? TimeProvider.System;
        _dispatcher = dispatcher ?? client?.Dispatcher ?? AvaloniaScriptDispatcher.Shared;
        if (profile.Options.TryGetValue(ModeOptionKey, out var m) && Enum.TryParse<MapperMode>(m, true, out var mode)) _mode = mode;

        if (client is null) return;
        client.GmcpReceived += OnGmcp;
        client.MxpRoomInfo += OnMxpRoomInfo;
        client.PromptUpdated += OnPrompt;
        client.Connected += OnConnected;
        client.Disconnected += OnDisconnected;
    }

    public Profile Profile { get; }

    /// <summary>The client session, or null for a map shown without a live session.</summary>
    public ClientSession? Client { get; }

    /// <summary>The open map, or null.</summary>
    public MapService? Map { get; private set; }

    /// <summary>True when the profile names a map file that does not exist (offer File › Open Map / New Map).</summary>
    public bool MapFileMissing => Map is null && Profile.MapFile is { Length: > 0 } f && !File.Exists(f);

    /// <summary>Report typed lines to the tracker while the session has no command processor (see remarks).</summary>
    public bool AutoNotifyMoves { get; set; } = true;

    /// <summary>How often a changed map is saved (zero disables periodic saving; it is still saved on disconnect and close).</summary>
    public TimeSpan AutoSaveInterval { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>The walk in progress (its rooms are highlighted), or null.</summary>
    public MapPath? ActiveWalk { get; private set; }

    /// <summary>Mapper mode; kept across map changes and stored in the profile.</summary>
    public MapperMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            if (Map is not null) Map.Tracker.Mode = value;
            Profile.Options[ModeOptionKey] = value.ToString();
            ModeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A map was opened, created or closed.</summary>
    public event EventHandler? MapChanged;

    /// <summary>The walk in progress started, advanced or ended.</summary>
    public event EventHandler? WalkChanged;

    public event EventHandler? ModeChanged;

    /// <summary>A message for the status bar (map opened, save failed, walk result...).</summary>
    public event EventHandler<string>? StatusChanged;

    // ------------------------------------------------------------------ open / create / save / close

    /// <summary>Opens the profile's map file if it is set and exists. Returns false otherwise (see <see cref="MapFileMissing"/>).</summary>
    public async Task<bool> OpenProfileMapAsync()
    {
        if (Profile.MapFile is not { Length: > 0 } path) return false;
        if (!File.Exists(path))
        {
            Status($"Map file not found: {path}. Use File › Open Map… or New Map….");
            MapChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }
        return await OpenAsync(path);
    }

    /// <summary>Loads a map on a worker thread and attaches it (closing and saving the current one).</summary>
    public async Task<bool> OpenAsync(string path)
    {
        MapService map;
        try
        {
            map = await Task.Run(() => MapService.Open(path));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status($"Could not open map {Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
        if (_disposed) return false;
        Attach(map);
        Status($"Map {Path.GetFileName(path)} opened: {map.NumRooms} rooms, {map.NumZones} zones.");
        return true;
    }

    /// <summary>Loads and attaches a map synchronously (tests, small maps).</summary>
    public bool Open(string path)
    {
        try
        {
            Attach(MapService.Open(path));
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status($"Could not open map {Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Creates an empty cMUD map at <paramref name="path"/> with one zone, and attaches it.</summary>
    public bool CreateNew(string path, string? zoneName = null)
    {
        try
        {
            var db = CmudMapStore.CreateFile(path);
            var map = new MapService(db);
            map.Editor.AddZone(zoneName is { Length: > 0 } ? zoneName : Profile.Name);
            map.Editor.ClearHistory();
            db.Save();
            Attach(map);
            Status($"New map {Path.GetFileName(path)} created. Switch the mapper to Map mode to record rooms.");
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status($"Could not create map {Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Makes <paramref name="map"/> the session's map: sets <see cref="ClientSession.Map"/>, merges the profile's cMUD
    /// directions over the map's DirTbl, loads location markers and restores the last known room.
    /// </summary>
    public void Attach(MapService map)
    {
        Close();
        Map = map;
        if (Client is not null) Client.Map = map;
        if (map.Database.FilePath is { } file) Profile.MapFile = file;

        var cmud = Profile.TryGetCmudData();
        var packageDirections = cmud?.ActiveDirections(Profile).Select(ToMapperDirection).OfType<MapperDirection>().ToList() ?? [];
        map.Directions = DirectionTable.FromMap(map.Database).With(packageDirections);
        map.SpeedwalkChar = Profile.Syntax.SpeedwalkChar;
        map.Tracker.Mode = _mode;

        var start = -1;
        if (cmud is not null)
            foreach (var loc in cmud.Locations.Where(l => l.Enabled && l.Name.Length > 0))
                if (int.TryParse(loc.RoomId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var key) && map.Database.GetRoom(key) is not null)
                {
                    map.SetLocation(loc.Name, key);
                    if (start < 0) start = key; // cMUD keeps the character's location marker here
                }
        if (Profile.Options.TryGetValue(RoomOptionKey, out var saved) &&
            int.TryParse(saved, NumberStyles.Integer, CultureInfo.InvariantCulture, out var last) && map.Database.GetRoom(last) is not null)
            start = last;
        if (start >= 0) map.Tracker.SetCurrentRoom(start);

        map.Tracker.CurrentRoomChanged += OnRoomChanged;
        map.Tracker.RoomCreated += OnRoomCreated;
        // Opened mid-session (maps load in the background while the MUD is already talking): locate the player from
        // the last GMCP Room.Info the session received.
        if (Client is { IsConnected: true } client && client.GmcpData.TryGetValue("Room.Info", out var roomInfo) &&
            roomInfo.Length > 0 && RoomObservation.FromGmcpRoomInfo(roomInfo) is { } obs)
        {
            _gmcpRooms = true;
            map.OnRoomInfo(obs);
        }
        StartAutoSave();
        MapChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Saves pending changes. Returns false (and reports why) if saving failed.</summary>
    public bool Save()
    {
        var map = Map;
        if (map is null || !map.Database.HasChanges) return true;
        try
        {
            map.Save();
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status($"Could not save the map: {ex.Message}");
            return false;
        }
    }

    /// <summary>Saves (unless <paramref name="save"/> is false) and detaches the map.</summary>
    public void Close(bool save = true)
    {
        var map = Map;
        if (map is null) return;
        StopAutoSave();
        if (save) Save();
        map.Tracker.CurrentRoomChanged -= OnRoomChanged;
        map.Tracker.RoomCreated -= OnRoomCreated;
        if (map.CurrentRoomId >= 0) Profile.Options[RoomOptionKey] = map.CurrentRoomId.ToString(CultureInfo.InvariantCulture);
        if (Client is not null && ReferenceEquals(Client.Map, map)) Client.Map = null;
        Map = null;
        EndWalk();
        _tags.Complete();
        MapChanged?.Invoke(this, EventArgs.Empty);
    }

    private void StartAutoSave()
    {
        StopAutoSave();
        if (AutoSaveInterval <= TimeSpan.Zero) return;
        _autoSave = _time.CreateTimer(_ => _dispatcher.Post(() => Save()), null, AutoSaveInterval, AutoSaveInterval);
    }

    private void StopAutoSave()
    {
        _autoSave?.Dispose();
        _autoSave = null;
    }

    // ------------------------------------------------------------------ session inputs

    /// <summary>
    /// The user submitted <paramref name="text"/> on the command line. While the session has no command processor, each
    /// line is sent verbatim, so each is reported to the tracker as a possible movement.
    /// </summary>
    public void OnInputSubmitted(string text)
    {
        if (!AutoNotifyMoves || Map is not { } map || Client is not { IsConnected: true, CommandProcessor: null }) return;
        foreach (var line in text.Split('\n')) map.NotifyMove(line.TrimEnd('\r'));
    }

    private void OnConnected(object? sender, EventArgs e)
    {
        _gmcpRooms = false;
        _tags.Complete();
        Map?.Tracker.ClearQueue();
    }

    private void OnDisconnected(object? sender, AMud.Client.Net.DisconnectedEventArgs e)
    {
        Map?.Tracker.ClearQueue();
        EndWalk();
        Save();
    }

    private void OnGmcp(object? sender, GmcpMessage message)
    {
        if (!message.Package.Trim().Equals("Room.Info", StringComparison.OrdinalIgnoreCase)) return;
        _gmcpRooms = true; // GMCP room data supersedes MXP tags for this connection
        if (Map is null || message.Json is null) return;
        var obs = RoomObservation.FromGmcpRoomInfo(message.Json);
        if (obs is not null) Track(obs);
    }

    private void OnMxpRoomInfo(object? sender, MxpRoomInfoEventArgs e)
    {
        if (_gmcpRooms) return;
        switch (e.Kind)
        {
            case MxpRoomInfoKind.Name:
                if (_tags.Name(e.Text) is { } previous) Track(previous);
                break;
            case MxpRoomInfoKind.Description:
                _tags.Description(e.Text);
                break;
            case MxpRoomInfoKind.Exits:
                _tags.Exits(e.Text);
                break;
            case MxpRoomInfoKind.Number:
                _tags.Vnum(e.Text);
                break;
        }
    }

    private void OnPrompt(object? sender, StyledLine? prompt)
    {
        if (prompt is null || _gmcpRooms || !_tags.HasData) return;
        if (_tags.Complete() is { } obs) Track(obs);
    }

    /// <summary>Feeds a room observation to the tracker (also used for a first room in an empty map in Map mode).</summary>
    public TrackResult? Track(RoomObservation observation)
    {
        if (Map is not { } map) return null;
        var result = map.OnRoomInfo(observation);
        if (result.Outcome == TrackOutcome.Lost && map.Tracker.Mode == MapperMode.Map && map.NumRooms == 0)
            CreateFirstRoom(map, observation);
        return result;
    }

    private void CreateFirstRoom(MapService map, RoomObservation obs)
    {
        var zone = map.Database.Zones.OrderBy(z => z.Id).FirstOrDefault() ?? map.Editor.AddZone(obs.Zone ?? Profile.Name);
        MapRoom room;
        using (map.Editor.Group("Map room"))
        {
            room = map.Editor.AddRoom(zone.Id, 0, 0, 0, obs.Name ?? "", obs.Description ?? "", obs.Vnum);
            if (obs.Vnum is not null) map.Editor.SetProperty(room, nameof(MapRoom.Flags), room.Flags | RoomFlags.RealVnum);
            if (obs.Exits is not null)
                foreach (var exit in obs.Exits)
                    if (map.Directions.TryGetDirection(exit.Direction, out var dir) || MapDirs.TryParse(exit.Direction, out dir))
                        map.Editor.AddStub(room.Id, dir);
        }
        OnRoomCreated(map.Tracker, room);
        map.Tracker.SetCurrentRoom(room.Id);
    }

    // ------------------------------------------------------------------ events

    private void OnRoomCreated(object? sender, MapRoom room) =>
        Client?.RaiseEvent("onRoomCreate", Map?.FormatRoom(room.Id) ?? room.Id.ToString(CultureInfo.InvariantCulture));

    private void OnRoomChanged(object? sender, RoomChangedEventArgs e)
    {
        var map = Map;
        if (map is null) return;
        if (e.CurrentRoomId >= 0) Profile.Options[RoomOptionKey] = e.CurrentRoomId.ToString(CultureInfo.InvariantCulture);
        if (e.CurrentRoomId < 0 || Client is not { } client)
        {
            if (e.Reason == RoomChangeReason.Teleported) EndWalk();
            return;
        }

        var room = map.Database.GetRoom(e.CurrentRoomId);
        var key = map.FormatRoom(e.CurrentRoomId);
        // Legacy room scripts run on entry, before onRoomEnter (zMUD: "onroomenter is executed immediately after room scripts").
        if (room is not null && MapScripts.EntryScript(room.Script) is { Length: > 0 } script && client.GetEngine(ScriptLanguage.ZScript) is not null)
            client.RunScript(script, ScriptLanguage.ZScript, new AMud.Core.Scripting.ScriptContext { Args = [key, key] });
        client.RaiseEvent("onRoomEnter", key);

        if (ActiveWalk is not { } walk) return;
        if (e.Reason == RoomChangeReason.Teleported)
        {
            EndWalk();
        }
        else if (e.CurrentRoomId == walk.Rooms[^1])
        {
            EndWalk();
            client.RaiseEvent("onWalkEnd", key);
        }
        else if (walk.Rooms.Contains(e.CurrentRoomId))
        {
            client.RaiseEvent("onRoomWalk", key);
            WalkChanged?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            EndWalk(); // left the path
        }
    }

    // ------------------------------------------------------------------ walking

    /// <summary>
    /// Walks to a room along the shortest map path (double-click on the map). With a command processor the speedwalk
    /// string goes through the session input (so aliases and speedwalk processing apply); without one each command is
    /// sent in turn and reported to the tracker.
    /// </summary>
    public WalkResult WalkTo(int roomId)
    {
        if (Map is not { } map) return Report(WalkResult.NoMap, "No map is open.");
        if (Client is not { IsConnected: true } client) return Report(WalkResult.NotConnected, "Not connected.");
        var current = map.CurrentRoomId;
        if (current < 0) return Report(WalkResult.UnknownLocation, "Your location on the map is unknown: right-click a room and choose Set as Current Room.");
        if (current == roomId) return WalkResult.AlreadyThere;

        var options = map.PathOptions with { DoorCommandsInSpeedwalk = map.PathOptions.SendDoorCommands };
        var path = map.PathFinder.FindPath(current, roomId, options);
        var target = map.Database.GetRoom(roomId);
        if (path is null || path.Steps.Count == 0)
            return Report(WalkResult.NoPath, $"No path to {target?.Name ?? "room " + roomId}.");

        ActiveWalk = path;
        WalkChanged?.Invoke(this, EventArgs.Empty);
        if (client.CommandProcessor is not null)
        {
            client.SubmitInput(path.ToSpeedwalk(map.Directions, map.SpeedwalkChar));
        }
        else
        {
            foreach (var command in path.Commands)
            {
                map.NotifyMove(command);
                client.SubmitInput(command.Replace(';', '\n'));
            }
        }
        Status($"Walking to {target?.Name ?? "room " + roomId} ({path.Steps.Count} steps).");
        return WalkResult.Started;
    }

    /// <summary>Sets the current room (#TELEPORT): clears the direction queue and any walk.</summary>
    public bool Teleport(int roomId)
    {
        if (Map is null) return false;
        EndWalk();
        return Map.SetCurrentRoom(roomId);
    }

    /// <summary>Stops highlighting the walk (the commands already sent are not recalled).</summary>
    public void EndWalk()
    {
        if (ActiveWalk is null) return;
        ActiveWalk = null;
        WalkChanged?.Invoke(this, EventArgs.Empty);
    }

    private WalkResult Report(WalkResult result, string message)
    {
        Status(message);
        return result;
    }

    private void Status(string message) => StatusChanged?.Invoke(this, message);

    // ------------------------------------------------------------------ helpers

    /// <summary>Converts an imported cMUD direction setting (package kind 8) to the mapper's definition.</summary>
    public static MapperDirection? ToMapperDirection(AMud.Import.Cmud.DirectionDefinition d)
    {
        if (d.Character.Length == 0 && d.Commands.Count == 0) return null;
        var dir = MapDirs.FromCode((int)d.MapDirection);
        return new MapperDirection(
            d.Character.Length > 0 ? d.Character[0] : '\0',
            d.Commands.Where(c => c.Length > 0).ToList(),
            dir,
            d.ReverseCharacter is { Length: > 0 } r ? r[0] : '\0');
    }

    public void Dispose()
    {
        if (_disposed) return;
        Close();
        _disposed = true;
        if (Client is not { } client) return;
        client.GmcpReceived -= OnGmcp;
        client.MxpRoomInfo -= OnMxpRoomInfo;
        client.PromptUpdated -= OnPrompt;
        client.Connected -= OnConnected;
        client.Disconnected -= OnDisconnected;
    }
}
