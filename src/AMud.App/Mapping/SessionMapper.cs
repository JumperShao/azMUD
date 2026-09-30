using System.Globalization;
using AMud.App.Session;
using AMud.Client;
using AMud.Client.Ansi;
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
using AMud.Mapper.Walking;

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
/// <c>Room.Info</c>, MXP room tags and plain-text rooms (<see cref="ParagraphRoomCapture"/>, configured by
/// <see cref="Settings"/>) to the tracker, cancels moves on "you can't go that way" messages, reports sent movement
/// commands, raises the cMUD mapper events (<c>onRoomEnter</c>, <c>onRoomCreate</c>, <c>onRoomWalk</c>,
/// <c>onWalkEnd</c>) and walks to rooms in Fast, Safe or Slow mode (<see cref="MapWalker"/>).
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
    private bool _mxpRooms;
    private bool _disposed;
    private MapperMode _mode = MapperMode.Follow;
    private MapperSettings _settings;
    private MoveFailureDetector _failures;
    private ParagraphRoomCapture? _capture;
    private IDisposable? _captureLink;
    private MapWalker? _walker;
    private string? _lastPrompt;

    public SessionMapper(Profile profile, ClientSession? client = null, TimeProvider? timeProvider = null, IScriptDispatcher? dispatcher = null)
    {
        Profile = profile;
        Client = client;
        _time = timeProvider ?? client?.TimeProvider ?? TimeProvider.System;
        _dispatcher = dispatcher ?? client?.Dispatcher ?? AvaloniaScriptDispatcher.Shared;
        if (profile.Options.TryGetValue(ModeOptionKey, out var m) && Enum.TryParse<MapperMode>(m, true, out var mode)) _mode = mode;
        _settings = MapperSettings.Load(profile.Options);
        _failures = _settings.ToFailureDetector();

        if (client is null) return;
        client.GmcpReceived += OnGmcp;
        client.MxpRoomInfo += OnMxpRoomInfo;
        client.PromptUpdated += OnPrompt;
        client.LineAdded += OnLine;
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
    public MapPath? ActiveWalk => _walker?.Path;

    /// <summary>The walker of the open map (Fast/Safe/Slow walks, pause/resume), or null.</summary>
    public MapWalker? Walker => _walker;

    /// <summary>The text capture of the open map (plain-text room detection), or null.</summary>
    public ParagraphRoomCapture? TextCapture => _capture;

    /// <summary>
    /// The profile's mapper settings (room capture, failure messages, walking, colours). Setting them stores them in the
    /// profile's options and applies them at once.
    /// </summary>
    public MapperSettings Settings
    {
        get => _settings;
        set
        {
            _settings = value.Clone();
            _settings.Save(Profile.Options);
            ApplySettings();
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised when <see cref="Settings"/> change.</summary>
    public event EventHandler? SettingsChanged;

    /// <summary>
    /// The walk mode used by map walks (<c>%walkmode</c>): the profile's setting, else the map's <c>MapSpeed</c>.
    /// Setting it updates both.
    /// </summary>
    public WalkMode WalkMode
    {
        // The map holds the mode in effect (scripts change it with %walkmode); the profile's setting is applied to it.
        get => Map is { } map ? (WalkMode)Math.Clamp(map.WalkMode, 0, 2) : _settings.WalkMode ?? WalkMode.Safe;
        set
        {
            if (Map is { } map) map.WalkMode = (int)value;
            if (_settings.WalkMode == value) return;
            var s = _settings.Clone();
            s.WalkMode = value;
            Settings = s;
        }
    }

    /// <summary>True while plain-text room detection is used (the method is Text, or Auto without GMCP/MXP room data).</summary>
    public bool TextCaptureActive => _capture is not null && _settings.CaptureMethod switch
    {
        RoomCaptureMethod.Text => true,
        RoomCaptureMethod.Auto => !_gmcpRooms && !_mxpRooms,
        _ => false,
    };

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
    /// Makes <paramref name="map"/> the session's map: sets <see cref="ClientSession.Map"/>, merges the profile's
    /// direction settings over the map's DirTbl, loads the location markers and restores the last known room.
    /// </summary>
    public void Attach(MapService map)
    {
        Close();
        Map = map;
        if (Client is not null) Client.Map = map;
        if (map.Database.FilePath is { } file) Profile.MapFile = file;

        // Direction settings (Profile.Active<DirectionSetting>) over the map's DirTbl, and the location markers; cMUD keeps
        // the character's location marker on the current room.
        var start = map.ApplyProfile(Profile);
        map.Tracker.Mode = _mode;

        if (Profile.Options.TryGetValue(RoomOptionKey, out var saved) &&
            int.TryParse(saved, NumberStyles.Integer, CultureInfo.InvariantCulture, out var last) && map.Database.GetRoom(last) is not null)
            start = last;
        if (start >= 0) map.Tracker.SetCurrentRoom(start);

        map.Tracker.CurrentRoomChanged += OnRoomChanged;
        map.Tracker.RoomCreated += OnRoomCreated;
        _walker = new MapWalker(map.Tracker, _time, _dispatcher.Post);
        _walker.Changed += OnWalkerChanged;
        _walker.RoomReached += OnWalkRoomReached;
        _walker.Ended += OnWalkEnded;
        ApplySettings();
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
        if (_walker is { } walker)
        {
            walker.Changed -= OnWalkerChanged;
            walker.RoomReached -= OnWalkRoomReached;
            walker.Ended -= OnWalkEnded;
            walker.Dispose();
            _walker = null;
            WalkChanged?.Invoke(this, EventArgs.Empty);
        }
        DetachCapture();
        Map = null;
        _tags.Complete();
        MapChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Rebuilds the failure detector and the text capture from <see cref="Settings"/>.</summary>
    private void ApplySettings()
    {
        _failures = _settings.ToFailureDetector();
        DetachCapture();
        if (Map is not { } map) return;
        if (_settings.WalkMode is { } walkMode) map.WalkMode = (int)walkMode;
        var options = _settings.ToTextCaptureOptions(ResolveColor);
        // Report rooms even without a queued move: "look" and the first room after connecting locate the player
        // (the tracker only relocates on an exact name and description match, and never creates rooms without a move).
        options.IsExpectingRoom = () => true;
        _capture = new ParagraphRoomCapture(options);
        _captureLink = map.Tracker.Attach(_capture); // also receives #NOMAP lines (IMapService.IgnoreLine)
        _capture.RoomDetected += OnTextRoom;
    }

    private void DetachCapture()
    {
        if (_capture is not null) _capture.RoomDetected -= OnTextRoom;
        _captureLink?.Dispose();
        _captureLink = null;
        _capture = null;
    }

    /// <summary>Resolves a room-name colour (<c>#RRGGBB</c>, <c>bold yellow</c>, a zMUD colour number) with the session's palette.</summary>
    private RgbColor? ResolveColor(string spec) =>
        CmudColors.TryParse(spec, Client?.Options.Ansi.Palette ?? AnsiPalette.ZMud, out var c) ? c : MapperSettings.ParseHex(spec);

    private void OnTextRoom(object? sender, RoomObservation obs)
    {
        // The tracker already has the room (Attach); in an empty map in Map mode, the first room is created here.
        if (Map is { } map && map.Tracker.Mode == MapperMode.Map && map.NumRooms == 0) CreateFirstRoom(map, obs);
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
        _mxpRooms = false;
        _lastPrompt = null;
        _tags.Complete();
        _capture?.Reset();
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
        if (_settings.CaptureMethod is not (RoomCaptureMethod.Auto or RoomCaptureMethod.Gmcp)) return;
        _gmcpRooms = true; // GMCP room data supersedes MXP tags and text for this connection
        if (Map is null || message.Json is null) return;
        var obs = RoomObservation.FromGmcpRoomInfo(message.Json);
        if (obs is not null) Track(obs);
    }

    private void OnMxpRoomInfo(object? sender, MxpRoomInfoEventArgs e)
    {
        if (_gmcpRooms || _settings.CaptureMethod is not (RoomCaptureMethod.Auto or RoomCaptureMethod.Mxp)) return;
        _mxpRooms = true; // MXP room tags supersede the text capture for this connection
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
        if (prompt is null) return;
        _lastPrompt = prompt.Text;
        // #TAG room data is complete on the prompt.
        Map?.CompleteTaggedRoom();
        if (TextCaptureActive) _capture!.ProcessLine(prompt, isPrompt: true);
        if (_gmcpRooms || !_tags.HasData) return;
        if (_tags.Complete() is { } obs) Track(obs);
    }

    /// <summary>
    /// A line from the MUD (after triggers; gagged lines never arrive): failure messages cancel the last queued move
    /// (cMUD's <c>#NODIR</c> trigger), and the text capture reads rooms from the rest.
    /// </summary>
    private void OnLine(object? sender, StyledLine line)
    {
        if (line.IsLocal || Map is not { } map) return;
        var text = line.Text;
        if (_failures.Process(text, map.Tracker))
        {
            _capture?.Reset();
            return;
        }
        if (!TextCaptureActive) return;
        var isPrompt = _lastPrompt is not null && text == _lastPrompt;
        if (isPrompt || _capture!.IsPromptLine(text)) map.CompleteTaggedRoom();
        _capture!.ProcessLine(line, isPrompt);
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
        if (e.CurrentRoomId < 0 || Client is not { } client) return;

        var room = map.Database.GetRoom(e.CurrentRoomId);
        var key = map.FormatRoom(e.CurrentRoomId);
        // Legacy room scripts run on entry, before onRoomEnter (zMUD: "onroomenter is executed immediately after room scripts").
        if (room is not null && MapScripts.EntryScript(room.Script) is { Length: > 0 } script && client.GetEngine(ScriptLanguage.ZScript) is not null)
            client.RunScript(script, ScriptLanguage.ZScript, new AMud.Core.Scripting.ScriptContext { Args = [key, key] });
        client.RaiseEvent("onRoomEnter", key);
    }

    private void OnWalkerChanged(object? sender, EventArgs e) => WalkChanged?.Invoke(this, EventArgs.Empty);

    private void OnWalkRoomReached(object? sender, int roomId) =>
        Client?.RaiseEvent("onRoomWalk", Map?.FormatRoom(roomId) ?? roomId.ToString(CultureInfo.InvariantCulture));

    private void OnWalkEnded(object? sender, WalkEndedEventArgs e)
    {
        var target = e.Path.Rooms[^1];
        switch (e.Reason)
        {
            case WalkEndReason.Arrived:
                Client?.RaiseEvent("onWalkEnd", Map?.FormatRoom(target) ?? target.ToString(CultureInfo.InvariantCulture));
                break;
            case WalkEndReason.Failed:
                Status("Walk stopped: a move failed.");
                break;
            case WalkEndReason.LeftPath:
                Status("Walk stopped: you left the path.");
                break;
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

        var mode = WalkMode;
        var walker = _walker!;
        walker.SlowTimeout = TimeSpan.FromMilliseconds(_settings.SlowWalkTimeoutMs);
        walker.TimeoutAbortsWalk = _settings.TimeoutAbortsWalk;
        Status($"Walking to {target?.Name ?? "room " + roomId} ({path.Steps.Count} steps, {mode.ToString().ToLowerInvariant()}).");
        walker.Start(path, mode, steps => SendSteps(map, client, path, steps, mode));
        return WalkResult.Started;
    }

    /// <summary>
    /// Sends walk steps. With a command processor a whole Fast/Safe walk goes through the session input as one
    /// speedwalk string (so aliases and speedwalk processing apply) and single steps as their commands; without one each
    /// command is reported to the tracker and sent in turn.
    /// </summary>
    private static void SendSteps(MapService map, ClientSession client, MapPath path, IReadOnlyList<PathStep> steps, WalkMode mode)
    {
        if (client.CommandProcessor is not null)
        {
            if (mode != WalkMode.Slow && steps.Count == path.Steps.Count)
                client.SubmitInput(path.ToSpeedwalk(map.Directions, map.SpeedwalkChar));
            else
                foreach (var step in steps) client.SubmitInput(string.Join(";", path.CommandsFor(step)));
            return;
        }
        foreach (var step in steps)
            foreach (var command in path.CommandsFor(step))
            {
                map.NotifyMove(command);
                client.SubmitInput(command.Replace(';', '\n'));
            }
    }

    /// <summary>Pauses a Slow walk (cMUD <c>#PAUSE</c>).</summary>
    public void PauseWalk() => _walker?.Pause("paused");

    /// <summary>Resumes a paused Slow walk, repeating a step that was not confirmed (cMUD <c>#STEP</c>).</summary>
    public void ResumeWalk() => _walker?.Resume();

    /// <summary>Clears the direction queue and stops the walk (the queue indicator's clear button).</summary>
    public void ClearQueue()
    {
        _walker?.Stop();
        Map?.Tracker.ClearQueue();
    }

    /// <summary>Sets the current room (#TELEPORT): clears the direction queue and any walk.</summary>
    public bool Teleport(int roomId)
    {
        if (Map is null) return false;
        EndWalk();
        return Map.SetCurrentRoom(roomId);
    }

    /// <summary>Stops the walk and its highlight (the commands already sent are not recalled).</summary>
    public void EndWalk() => _walker?.Stop();

    private WalkResult Report(WalkResult result, string message)
    {
        Status(message);
        return result;
    }

    private void Status(string message) => StatusChanged?.Invoke(this, message);

    // ------------------------------------------------------------------ helpers

    public void Dispose()
    {
        if (_disposed) return;
        Close();
        _disposed = true;
        if (Client is not { } client) return;
        client.GmcpReceived -= OnGmcp;
        client.MxpRoomInfo -= OnMxpRoomInfo;
        client.PromptUpdated -= OnPrompt;
        client.LineAdded -= OnLine;
        client.Connected -= OnConnected;
        client.Disconnected -= OnDisconnected;
    }
}
