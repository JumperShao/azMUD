using System.Globalization;
using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.Client;
using AzMud.Client.Ansi;
using AzMud.Client.Mxp;
using AzMud.Client.Telnet;
using AzMud.Client.Threading;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Text;
using AzMud.Import.Cmud;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.Pathing;
using AzMud.Mapper.Services;
using AzMud.Mapper.Storage;
using AzMud.Mapper.Tracking;
using AzMud.Mapper.Walking;

namespace AzMud.App.Mapping;

/// <summary>Outcome of a map walk request (double-click, "Walk here").</summary>
public enum WalkResult
{
    Started,
    AlreadyThere,
    NoMap,
    NotConnected,
    UnknownLocation,
    NoPath,

    /// <summary>A long walk waits for the user to confirm it (Map Preferences › Speedwalking › Warn about long speedwalks).</summary>
    Confirming,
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
    public const string RoomOptionKey = "azmud.mapper.room";

    /// <summary><see cref="Profile.Options"/> key holding the mapper mode (Follow / Map / Off).</summary>
    public const string ModeOptionKey = "azmud.mapper.mode";

    /// <summary><see cref="Profile.Options"/> key holding the vnum of the last known room (a fallback when its key is gone).</summary>
    public const string RoomVnumOptionKey = "azmud.mapper.roomVnum";

    /// <summary>
    /// Name of the session's location marker (<see cref="LocationSetting"/>, cMUD's kind 14): the last known room of
    /// this session, with the map it belongs to in <see cref="LocationSetting.MapGuid"/> (see <see cref="MapIdentity"/>).
    /// It lives in the profile, not in the map, so sessions sharing one map each keep their own position.
    /// </summary>
    public const string LocationName = "lastroom";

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
    private MapLease? _lease;
    private IDisposable? _folderUse;
    private RoomFolders? _roomFolders;
    private ZoneFolders? _zoneFolders;
    private int _zoneId = -1;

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

    /// <summary>The maps shared between sessions of this process (<see cref="SharedMapRegistry.Shared"/> by default).</summary>
    public SharedMapRegistry Registry { get; init; } = SharedMapRegistry.Shared;

    /// <summary>The open map's lease in <see cref="Registry"/>, or null for a map attached directly (<see cref="Attach"/>).</summary>
    public MapLease? Lease => _lease;

    /// <summary>
    /// The session folder: New Map creates the map here, and imported maps are copied here
    /// (<see cref="ImportAsync"/>). Null for a map shown without a session (maps are then used in place).
    /// </summary>
    public string? SessionDirectory { get; set; }

    /// <summary>
    /// The session's location marker changed (a room change, a disconnect, the map closing): the profile has unsaved
    /// changes. The App saves it in the background (<see cref="AzMud.App.Services.ProfileLibrary.MarkDirty"/>).
    /// </summary>
    public event EventHandler? LocationChanged;

    /// <summary>True when the profile names a map file that does not exist (offer Tools › Map › Open Map / New Map).</summary>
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
    /// Reads the settings again from the profile's options (the Preferences window or <c>%pref</c> changed them) and
    /// applies them, without writing them back.
    /// </summary>
    public void ReloadSettings()
    {
        _settings = MapperSettings.Load(Profile.Options);
        ApplySettings();
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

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

    /// <summary>True while plain-text room detection is used (the method is Text, or Auto without MXP room tags).</summary>
    public bool TextCaptureActive => _capture is not null && _settings.CaptureMethod switch
    {
        RoomCaptureMethod.Text => true,
        RoomCaptureMethod.Auto => !_mxpRooms, // with GMCP, the fallback for rooms without Room.Info
        _ => false,
    };

    /// <summary>The MUD sends GMCP room data on this connection (in Auto, the text capture is then the fallback for rooms without it).</summary>
    public bool HasGmcpRoomData => _gmcpRooms;

    /// <summary>The last GMCP room (Room.Info) received on this connection (the configuration wizard shows it).</summary>
    public RoomObservation? LastGmcpRoom { get; private set; }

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
            Status($"Map file not found: {path}. Use Tools › Map › Open Map… or New Map….");
            MapChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }
        return await OpenAsync(path);
    }

    /// <summary>
    /// Opens the map file <paramref name="path"/> in place (Tools › Map › Open Map: several sessions may deliberately share one
    /// map) and attaches it, closing the current one. A map another session of this process has open is shared
    /// (<see cref="Registry"/>); otherwise it is loaded on a worker thread.
    /// </summary>
    public async Task<bool> OpenAsync(string path)
    {
        MapLease lease;
        try
        {
            lease = await Registry.AcquireAsync(path);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status($"Could not open map {Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
        if (_disposed)
        {
            lease.Release(save: false);
            return false;
        }
        var map = Attach(lease);
        Status(lease.Warning ?? $"Map {Path.GetFileName(path)} opened: {map.NumRooms} rooms, {map.NumZones} zones.");
        return true;
    }

    /// <summary>Opens and attaches a map synchronously, in place (tests, small maps).</summary>
    public bool Open(string path)
    {
        try
        {
            var lease = Registry.Acquire(path);
            Attach(lease);
            if (lease.Warning is { } warning) Status(warning);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status($"Could not open map {Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Imports a map for the session: copies it into <see cref="SessionDirectory"/> (unless <paramref name="inPlace"/>, or
    /// the map is already there, or there is no session folder) and opens the copy, so saves never touch the original
    /// (a cMUD map). Returns the file opened, or null.
    /// </summary>
    public async Task<string?> ImportAsync(string path, bool inPlace = false)
    {
        var source = Path.GetFullPath(path);
        var target = source;
        if (!inPlace && SessionDirectory is { } dir && !AppPaths.IsInside(source, dir))
        {
            try { target = SessionMaps.CopyIntoSession(source, dir); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Status($"Could not copy {Path.GetFileName(source)} into the session folder: {ex.Message}");
                return null;
            }
        }
        if (!await OpenAsync(target)) return null;
        if (!string.Equals(source, target, StringComparison.Ordinal) && Lease?.Warning is null)
            Status($"Map {Path.GetFileName(source)} copied into the session folder ({target}) and opened: {Map!.NumRooms} rooms. " +
                   $"The original is not changed.");
        return target;
    }

    /// <summary>Creates an empty cMUD map at <paramref name="path"/> with one zone, and attaches it.</summary>
    public bool CreateNew(string path, string? zoneName = null)
    {
        try
        {
            if (Registry.IsOpen(path)) throw new IOException("the map is open in another session");
            var db = CmudMapStore.CreateFile(path);
            var editor = new MapEditor(db);
            editor.AddZone(zoneName is { Length: > 0 } ? zoneName : Profile.Name);
            db.Save();
            Attach(Registry.Adopt(path, db));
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
    /// New Map: creates the map in the session folder (<c>map.dbm</c>, or <c>map (2).dbm</c>... when taken) and attaches
    /// it. Returns the file, or null. Without a session folder there is nowhere to put it: null.
    /// </summary>
    public string? CreateNewInSession(string? zoneName = null)
    {
        if (SessionDirectory is not { } dir) return null;
        string path;
        try
        {
            Directory.CreateDirectory(dir);
            path = SessionMaps.NewMapPath(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status($"Could not create the session folder {dir}: {ex.Message}");
            return null;
        }
        return CreateNew(path, zoneName) ? path : null;
    }

    /// <summary>
    /// The identity of the map a location belongs to (<see cref="LocationSetting.MapGuid"/>): cMUD <c>.dbm</c> files have
    /// no GUID, so it is the map's canonical full path.
    /// </summary>
    public static string? MapIdentity(MapService map) =>
        map.Database.FilePath is { } file ? SharedMapRegistry.KeyOf(file) : null;

    /// <summary>The session's location marker (<see cref="LocationName"/>), or null.</summary>
    public LocationSetting? SessionLocation =>
        Profile.Root.Children.OfType<LocationSetting>().FirstOrDefault(l => string.Equals(l.Name, LocationName, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Makes <paramref name="map"/> the session's map: sets <see cref="ClientSession.Map"/>, merges the profile's
    /// direction settings over the map's DirTbl, loads the location markers and restores the last known room.
    /// </summary>
    public void Attach(MapService map) => Attach(map, null);

    /// <summary>Attaches a map shared through <see cref="Registry"/>: a map service of this session's own on the shared database.</summary>
    private MapService Attach(MapLease lease)
    {
        MapService map;
        try
        {
            map = new MapService(lease.Database);
            map.ApplyPreferences(MapPreferences.ForMap(lease.Path));
        }
        catch
        {
            lease.Release(save: false);
            throw;
        }
        Attach(map, lease);
        return map;
    }

    private void Attach(MapService map, MapLease? lease)
    {
        Close();
        Map = map;
        _lease = lease;
        if (Client is not null) Client.Map = map;
        if (map.Database.FilePath is { } file)
        {
            Profile.MapFile = file;
            _folderUse = SessionFolders.Use(Path.GetDirectoryName(Path.GetFullPath(file))!);
        }

        // Direction settings (Profile.Active<DirectionSetting>) over the map's DirTbl, and the location markers; cMUD keeps
        // the character's location marker on the current room.
        // Edit map (the map unlocked) is the master switch for every change to the map, whatever makes it.
        map.EnforceLock = true;
        var markers = map.ApplyProfile(Profile);
        map.RemoveLocation(LocationName); // the session's own marker is the current room, not a marker
        map.Tracker.Mode = _mode;

        var start = RestoreRoom(map, markers);
        if (start >= 0) map.Tracker.SetCurrentRoom(start);

        // cMUD 3 room scripts are class folders in the map object; the scripts of older maps are converted to them.
        if (Client is { } session)
        {
            _roomFolders = new RoomFolders(Profile, session.NotifySettingsChanged);
            if (_roomFolders.ConvertLegacyScripts(map.Database) > 0) LocationChanged?.Invoke(this, EventArgs.Empty); // the profile changed
            _roomFolders.Reset(map.CurrentRoomId);
            // Zone scripts (cMUD 3.10): a folder per zone in the map object, enabled while the character is in the zone.
            _zoneFolders = new ZoneFolders(Profile, session.NotifySettingsChanged, map.Database);
            if (_zoneFolders.ConvertLegacyScripts(map.Database) > 0) LocationChanged?.Invoke(this, EventArgs.Empty);
            _zoneId = map.Database.GetRoom(map.CurrentRoomId)?.ZoneId ?? -1;
            _zoneFolders.Reset(_zoneId);
            if (_zoneId >= 0) _zoneFolders.OnZoneChanged(-1, _zoneId);
        }

        map.Tracker.CurrentRoomChanged += OnRoomChanged;
        map.WalkWaitChanged += OnWalkerChanged; // a walk waiting in a Pause room shows as paused
        map.Tracker.RoomCreated += OnRoomCreated;
        _walker = new MapWalker(map.Tracker, _time, _dispatcher.Post);
        _walker.Changed += OnWalkerChanged;
        _walker.RoomReached += OnWalkRoomReached;
        _walker.Ended += OnWalkEnded;
        ApplySettings();
        // Opened mid-session (maps load in the background while the MUD is already talking): locate the player from
        // the last GMCP Room.Info the session received.
        var roomMapping = GmcpRoomMapping.Load(Profile.Options);
        if (Client is { IsConnected: true } client && client.GmcpData.TryGetValue(roomMapping.Package, out var roomInfo) &&
            roomInfo.Length > 0 && roomMapping.Parse(roomInfo) is { } obs)
        {
            _gmcpRooms = true;
            map.OnRoomInfo(obs);
        }
        StartAutoSave();
        if (lease is not null)
        {
            // A shared map: the map's .ini preferences are the same for every session on it, and the other sessions'
            // map panels list and draw this session's location.
            map.PreferencesChanged += OnMapPreferencesChanged;
            Registry.PreferencesApplied += OnSharedPreferencesApplied;
        }
        MapChanged?.Invoke(this, EventArgs.Empty);
        if (lease is not null) Registry.NotifySessionsChanged(lease.Path);
    }

    /// <summary>This session applied new <c>.ini</c> preferences to the shared map: the other sessions on it apply them too.</summary>
    private void OnMapPreferencesChanged(object? sender, EventArgs e)
    {
        if (_lease is { } lease && Map is { } map) Registry.NotifyPreferencesApplied(lease.Path, map.Preferences, this);
    }

    /// <summary>Another session on the same map applied new <c>.ini</c> preferences (Map Preferences, <c>#CONFIG</c>).</summary>
    private void OnSharedPreferencesApplied(string path, MapPreferences preferences, object source)
    {
        if (ReferenceEquals(source, this) || _lease is not { } lease || Map is not { } map ||
            !string.Equals(lease.Path, path, AppPaths.PathComparison)) return;
        var walkMode = map.WalkMode; // %walkmode is the session's
        map.ApplyPreferences(preferences.Clone());
        map.WalkMode = walkMode;
    }

    /// <summary>
    /// The room this session was last in on <paramref name="map"/>: its location marker when it belongs to this map and
    /// the room still exists, else the room with the remembered vnum, else the room key saved by older versions, else
    /// the first location marker of the profile (<paramref name="markers"/>). -1 when none fits.
    /// </summary>
    private int RestoreRoom(MapService map, int markers)
    {
        // cMUD's [Startup] DoStart: a map with a start location (Actions › Set start location) starts there, where cMUD
        // would otherwise use the previous room (here: the session's own remembered location, below).
        if (map.StartRoomId >= 0) return map.StartRoomId;
        var identity = MapIdentity(map);
        var location = SessionLocation;
        var sameMap = location?.MapGuid is not { Length: > 0 } guid || identity is null || string.Equals(guid, identity, AppPaths.PathComparison);
        if (location?.RoomId is { } id && sameMap && map.Database.GetRoom(id) is { IsDeleted: false }) return id;
        if (Profile.Options.TryGetValue(RoomVnumOptionKey, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var vnum) &&
            map.Database.RoomsByVnum(vnum).Where(r => !r.IsDeleted).ToList() is [var byVnum])
            return byVnum.Id;
        if (sameMap && Profile.Options.TryGetValue(RoomOptionKey, out var saved) &&
            int.TryParse(saved, NumberStyles.Integer, CultureInfo.InvariantCulture, out var last) && map.Database.GetRoom(last) is { IsDeleted: false })
            return last;
        if (location is not null && markers >= 0 && ReferenceEquals(Profile.Active<LocationSetting>().FirstOrDefault(), location))
        {
            // The first marker is the session's own, for another map: use the next one that fits.
            foreach (var l in Profile.Active<LocationSetting>().Skip(1))
                if (l.RoomId is { } r && map.Database.GetRoom(r) is not null) return r;
            return -1;
        }
        return markers;
    }

    /// <summary>Stores the current room in the session's location marker and options, and raises <see cref="LocationChanged"/>.</summary>
    private void RememberLocation(MapService map, int roomId)
    {
        if (roomId < 0) return;
        Profile.Options[RoomOptionKey] = roomId.ToString(CultureInfo.InvariantCulture);
        if (map.Database.GetRoom(roomId) is { Vnum: > 0 and var vnum }) Profile.Options[RoomVnumOptionKey] = vnum.ToString(CultureInfo.InvariantCulture);
        else Profile.Options.Remove(RoomVnumOptionKey);
        var location = SessionLocation;
        if (location is null)
        {
            location = new LocationSetting { Name = LocationName };
            Profile.Root.Add(location);
        }
        location.RoomId = roomId;
        location.MapGuid = MapIdentity(map);
        LocationChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Saves pending changes (of every session sharing the map). Returns false (and reports why) if saving failed.</summary>
    public bool Save()
    {
        var map = Map;
        if (map is null || !map.Database.HasChanges) return true;
        try
        {
            if (_lease is { } lease) lease.Save();
            else map.Save();
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status($"Could not save the map: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// File › Save As: saves the map's pending changes, copies it (with its <c>.ini</c>) to <paramref name="path"/> and
    /// switches this session to the copy (other sessions sharing the old map keep it). Returns false, with the reason in
    /// the status, when the copy could not be made: no map, the target is open in a session, or the changes could not be
    /// saved first (a map another azMUD holds is read-only here).
    /// </summary>
    public async Task<bool> SaveAsAsync(string path)
    {
        if (Map is not { Database.FilePath: { } source } map)
        {
            Status("No map is open.");
            return false;
        }
        var target = Path.GetFullPath(path);
        var from = Path.GetFullPath(source);
        if (string.Equals(from, target, AppPaths.PathComparison)) return Save();
        if (Registry.IsOpen(target))
        {
            Status($"Could not save the map as {Path.GetFileName(target)}: that map is open in a session.");
            return false;
        }
        if (!Save() || map.Database.HasChanges)
        {
            Status("Could not save the map as a new file: its changes could not be saved first.");
            return false;
        }
        try
        {
            File.Copy(from, target, overwrite: true);
            var ini = Path.ChangeExtension(from, ".ini");
            var iniTarget = Path.ChangeExtension(target, ".ini");
            if (File.Exists(ini)) File.Copy(ini, iniTarget, overwrite: true);
            else if (File.Exists(iniTarget)) File.Delete(iniTarget);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status($"Could not save the map as {Path.GetFileName(target)}: {ex.Message}");
            return false;
        }
        if (!await OpenAsync(target)) return false;
        Status($"Map saved as {target}.");
        return true;
    }

    /// <summary>
    /// Actions › Look (<see cref="MapLookMode.Reload"/>: re-read the current room, cMUD's <c>#LOOK</c>) and Find location on
    /// MUD (<see cref="MapLookMode.Find"/>: locate the room on the map, <c>#FIND</c>): sends the map's look command
    /// (<c>%look</c>, <c>look</c> by default) and handles the room text that answers it. False when not connected.
    /// </summary>
    public bool Look(MapLookMode mode)
    {
        if (Map is not { } map || Client is not { IsConnected: true } client)
        {
            Status(Map is null ? "No map is open." : "Not connected.");
            return false;
        }
        map.ExpectLook(mode);
        client.SubmitInput(map.LookCommand);
        return true;
    }

    /// <summary>Saves (unless <paramref name="save"/> is false) and detaches the map.</summary>
    public void Close(bool save = true)
    {
        var map = Map;
        if (map is null) return;
        StopAutoSave();
        if (save && _lease is null) Save();
        map.PreferencesChanged -= OnMapPreferencesChanged;
        Registry.PreferencesApplied -= OnSharedPreferencesApplied;
        map.Tracker.CurrentRoomChanged -= OnRoomChanged;
        map.WalkWaitChanged -= OnWalkerChanged;
        map.Tracker.RoomCreated -= OnRoomCreated;
        RememberLocation(map, map.CurrentRoomId);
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
        _roomFolders = null;
        _zoneFolders = null;
        _zoneId = -1;
        Map = null;
        // A shared map is saved when the last session sharing it lets go.
        var lease = _lease;
        _lease = null;
        try
        {
            lease?.Release(save);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status($"Could not save the map: {ex.Message}");
        }
        _folderUse?.Dispose();
        _folderUse = null;
        _tags.Complete();
        MapChanged?.Invoke(this, EventArgs.Empty);
        if (lease is not null) Registry.NotifySessionsChanged(lease.Path);
    }

    /// <summary>Rebuilds the failure detector and the text capture from <see cref="Settings"/>.</summary>
    private void ApplySettings()
    {
        _failures = _settings.ToFailureDetector();
        DetachCapture();
        if (Map is not { } map) return;
        if (_settings.WalkMode is { } walkMode) map.WalkMode = (int)walkMode;
        map.StopBeforeMaze = _settings.StopBeforeMaze;
        map.Tracker.Options.UseVnumMatching = _settings.UseVnumMatching;
        map.Tracker.Options.StepConfirmation = _settings.StepConfirmation;
        map.Tracker.Options.UpdateVnumsWhileFollowing = _settings.RecordVnumsWhileFollowing;
        var options = _settings.ToTextCaptureOptions(ResolveColor);
        // Report rooms even without a queued move: "look" and the first room after connecting locate the player
        // (the tracker only relocates on an exact name and description match, and never creates rooms without a move).
        options.IsExpectingRoom = () => true;
        _capture = new ParagraphRoomCapture(options);
        _captureLink = map.Tracker.Attach(_capture, AcceptTextRoom); // also receives #NOMAP lines (IMapService.IgnoreLine)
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

    /// <summary>A GMCP room (Room.Info that parsed) arrived since the last prompt.</summary>
    private bool _gmcpSincePrompt;

    /// <summary>A room the text capture found on a GMCP connection, held until the prompt.</summary>
    private RoomObservation? _pendingTextRoom;

    /// <summary>
    /// Auto on a connection with GMCP room data: the room text is the fallback for rooms that come without Room.Info
    /// (or with one that cannot be read). The MUD sends Room.Info with the room, before the prompt (Aardwolf: just before
    /// the room text), so a text room is held until the prompt and used only if no Room.Info came for it.
    /// </summary>
    private bool AcceptTextRoom(RoomObservation obs)
    {
        if (!_gmcpRooms || _settings.CaptureMethod == RoomCaptureMethod.Text) return true;
        _pendingTextRoom = _gmcpSincePrompt ? null : obs;
        return false;
    }

    /// <summary>GMCP rooms received on this connection (a held text room is dropped when one arrives after it).</summary>
    private int _gmcpRoomCount;

    /// <summary>How long after the prompt a held text room waits for a late Room.Info.</summary>
    internal static readonly TimeSpan TextFallbackDelay = TimeSpan.FromMilliseconds(150);

    /// <summary>
    /// The prompt: a held text room is used when no Room.Info came with it, after a short wait (the MUD's GMCP and its
    /// text can reach the session in either order).
    /// </summary>
    private void ResolveTextFallback()
    {
        var pending = _pendingTextRoom;
        _pendingTextRoom = null;
        var gmcp = _gmcpSincePrompt;
        _gmcpSincePrompt = false;
        if (pending is null || gmcp) return;
        var count = _gmcpRoomCount;
        ITimer? timer = null;
        timer = _time.CreateTimer(_ => _dispatcher.Post(() =>
        {
            timer?.Dispose();
            if (_gmcpRoomCount == count) Track(pending); // still no Room.Info for it
        }), null, TextFallbackDelay, Timeout.InfiniteTimeSpan);
    }

    private void OnTextRoom(object? sender, RoomObservation obs)
    {
        if (_gmcpRooms && _settings.CaptureMethod != RoomCaptureMethod.Text) return; // held for the prompt (AcceptTextRoom)
        // The tracker already has the room (Attach); in an empty map in Map mode, the first room is created here.
        if (Map is { } map && map.Tracker.Mode == MapperMode.Map && map.Editor.CanWrite && map.NumRooms == 0) CreateFirstRoom(map, obs);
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
        LastGmcpRoom = null;
        _gmcpSincePrompt = false;
        _pendingTextRoom = null;
        _lastPrompt = null;
        _tags.Complete();
        _capture?.Reset();
        Map?.Tracker.ClearQueue();
    }

    private void OnDisconnected(object? sender, AzMud.Client.Net.DisconnectedEventArgs e)
    {
        Map?.Tracker.ClearQueue();
        EndWalk();
        Save();
        if (Map is { } map) RememberLocation(map, map.CurrentRoomId);
    }

    private void OnGmcp(object? sender, GmcpMessage message)
    {
        if (_settings.CaptureMethod is not (RoomCaptureMethod.Auto or RoomCaptureMethod.Gmcp)) return;
        // Standard Room.WrongDir: the direction leads nowhere, like a failure message.
        if (message.Package.Trim().Equals("Room.WrongDir", StringComparison.OrdinalIgnoreCase))
        {
            Map?.CancelMove();
            return;
        }
        var mapping = GmcpRoomMapping.Load(Profile.Options); // the profile's Room.Info field names (standard by default)
        if (!mapping.Matches(message.Package)) return;
        _gmcpRooms = true; // GMCP room data supersedes MXP tags; in Auto the text is the fallback for rooms without it
        if (Map is null || message.Json is null) return;
        var obs = mapping.Parse(message.Json);
        if (obs is not null)
        {
            LastGmcpRoom = obs;
            _gmcpSincePrompt = true;
            _gmcpRoomCount++;
            _pendingTextRoom = null; // the MUD's own room data, not the text
        }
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
        if (!_gmcpRooms && _tags.HasData && _tags.Complete() is { } obs) Track(obs);
        ResolveTextFallback();
        // A walk waiting for the prompt after a confirmed step goes on (after the room the prompt completed).
        _walker?.OnPrompt();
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
        var isPrompt = _lastPrompt is not null && text == _lastPrompt;
        var capturing = TextCaptureActive;
        if (capturing)
        {
            if (isPrompt || _capture!.IsPromptLine(text)) map.CompleteTaggedRoom();
            _capture!.ProcessLine(line, isPrompt);
            if (isPrompt || _capture.IsPromptLine(text)) ResolveTextFallback();
        }
        // The prompt waits of Safe and Slow walks: a prompt that arrives as a line (or the capture's prompt line), and with
        // cMUD's BlankPrompt a blank line.
        if (isPrompt || capturing && _capture!.IsPromptLine(text) || map.Preferences.BlankPrompt && text.Trim().Length == 0)
            _walker?.OnPrompt();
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
        RememberLocation(map, e.CurrentRoomId);
        if (Client is not { } client) return;
        var room = map.Database.GetRoom(e.CurrentRoomId);
        // Another zone: leave the room, leave the zone and enter the new one (its zone folder), onZoneEnter (%1 the new
        // zone, %2 the previous one, cMUD 3.10), then the room.
        if (room is not null && room.ZoneId != _zoneId)
        {
            var previousZone = _zoneId;
            _roomFolders?.Leave(e.PreviousRoomId, e.CurrentRoomId);
            _zoneFolders?.OnZoneChanged(previousZone, room.ZoneId);
            _zoneId = room.ZoneId;
            client.RaiseEvent("onZoneEnter", map.Database.Zones.Get(room.ZoneId)?.Name ?? "", map.Database.Zones.Get(previousZone)?.Name ?? "");
        }
        // cMUD 3: the room left has its folder disabled (OnDisable), the room entered its folder enabled (OnEnable), before
        // onRoomEnter (zMUD: "onroomenter is executed immediately after room scripts").
        var hasFolder = _roomFolders?.Enter(e.PreviousRoomId, e.CurrentRoomId) == true;
        if (e.CurrentRoomId < 0) return;

        var key = map.FormatRoom(e.CurrentRoomId);
        // A legacy script the map gained after it was opened (no room folder yet) still runs on entry.
        if (!hasFolder && room is not null && MapScripts.EntryScript(room.Script) is { Length: > 0 } script && client.GetEngine(ScriptLanguage.ZScript) is not null)
            client.RunScript(script, ScriptLanguage.ZScript, new AzMud.Core.Scripting.ScriptContext { Args = [key, key] });
        client.RaiseEvent("onRoomEnter", key);
        // Map Preferences › Interface › Output room info when offline (ShowOutput): moving on the map without a
        // connection shows the room as the MUD would, after its scripts ran.
        if (!client.IsConnected && map.Preferences.ShowOutput && room is not null && e.CurrentRoomId != e.PreviousRoomId)
            ShowRoomOffline(client, map, room);
    }

    /// <summary>The room's name (bold), description and exits as local lines in the session window (the mapper ignores them).</summary>
    public static void ShowRoomOffline(ClientSession client, MapService map, MapRoom room)
    {
        client.Echo(new StyledLine(room.Name.Length > 0 ? room.Name : "(unnamed room)",
            TextStyle.Default with { Attributes = TextAttributes.Bold }) { IsLocal = true });
        foreach (var line in room.Description.Replace("\r\n", "\n").Split('\n'))
            if (line.Trim().Length > 0) client.Echo(new StyledLine(line.TrimEnd('\r')) { IsLocal = true });
        var exits = map.Database.ExitsFrom(room.Id)
            .Select(x => x.Command.Length > 0 ? x.Command : x.Direction.IsStandard() ? map.Directions.LongCommandFor(x.Direction) : "")
            .Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        client.Echo(new StyledLine("Exits: " + (exits.Count > 0 ? string.Join(", ", exits) : "none") + ".") { IsLocal = true });
    }

    /// <summary>
    /// Execute Room Script (room context menu): the room's folder is disabled and enabled again, so its OnEnable script
    /// runs; a room with only a legacy script runs that. Returns false when the room has no script.
    /// </summary>
    public bool ExecuteRoomScript(int roomId)
    {
        if (Map is not { } map || Client is not { } client) return false;
        if (_roomFolders?.Execute(roomId) == true) return true;
        if (map.Database.GetRoom(roomId) is not { } room || MapScripts.EntryScript(room.Script) is not { Length: > 0 } script) return false;
        var key = map.FormatRoom(roomId);
        client.RunScript(script, ScriptLanguage.ZScript, new AzMud.Core.Scripting.ScriptContext { Args = [key, key] });
        return true;
    }

    // ------------------------------------------------------------------ room and zone scripts (the map object's folders)

    /// <summary>The zone the character is in (its zone folder is enabled), or -1.</summary>
    public int CurrentZoneId => _zoneId;

    /// <summary>
    /// The room's script as Room Properties edits it: the OnEnable script of its room folder (cMUD 3), else its legacy
    /// entry script; "" when it has none.
    /// </summary>
    public string GetRoomScript(int roomId)
    {
        if (RoomFolders.Find(Profile, roomId) is { } folder) return folder.OnEnableScript;
        return Map?.Database.GetRoom(roomId) is { } room ? MapScripts.EntryScript(room.Script) ?? "" : "";
    }

    /// <summary>
    /// Sets the room's script (Room Properties): the OnEnable script of its room folder, created in the map object when the
    /// room has none (a blank script creates nothing). The settings tree changed, so the session is told and the profile saved.
    /// </summary>
    public bool SetRoomScript(int roomId, string script)
    {
        if (Map is not { } map || map.Database.GetRoom(roomId) is not { } room) return false;
        var existing = RoomFolders.Find(Profile, roomId);
        if (existing is null && script.Trim().Length == 0) return false;
        var folder = existing ?? RoomFolders.GetOrCreate(Profile, map.Database, room);
        if (existing is not null && folder.OnEnableScript == script) return false;
        folder.OnEnableScript = script;
        Client?.NotifySettingsChanged(existing is null ? null : folder);
        LocationChanged?.Invoke(this, EventArgs.Empty); // the profile changed: saved in the background
        return true;
    }

    /// <summary>
    /// The room folder of <paramref name="roomId"/> for the settings editor (Edit Room Script), created when missing.
    /// </summary>
    public ClassFolder? RoomScriptFolder(int roomId)
    {
        if (Map is not { } map || map.Database.GetRoom(roomId) is not { } room) return null;
        var existing = RoomFolders.Find(Profile, roomId);
        var folder = existing ?? RoomFolders.GetOrCreate(Profile, map.Database, room);
        if (existing is null)
        {
            Client?.NotifySettingsChanged(null);
            LocationChanged?.Invoke(this, EventArgs.Empty);
        }
        return folder;
    }

    /// <summary>
    /// The Zone menu's Zone Script (cMUD 3.10: "open Settings editor to edit/create scripts for the current zone"): the
    /// zone's folder in the map object, created (disabled) when missing.
    /// </summary>
    public ClassFolder? ZoneScriptFolder(int zoneId)
    {
        if (Map is not { } map || map.Database.Zones.Get(zoneId) is not { } zone) return null;
        var existing = ZoneFolders.Find(Profile, zoneId, map.Database);
        var folder = existing ?? ZoneFolders.GetOrCreate(Profile, map.Database, zone);
        if (existing is null)
        {
            if (zoneId == _zoneId) folder.SetEnabledTree(true); // the character is in the zone already
            Client?.NotifySettingsChanged(null);
            LocationChanged?.Invoke(this, EventArgs.Empty);
        }
        return folder;
    }

    private void OnWalkerChanged(object? sender, EventArgs e) => WalkChanged?.Invoke(this, EventArgs.Empty);

    private void OnWalkRoomReached(object? sender, int roomId) =>
        Client?.RaiseEvent("onRoomWalk", Map?.FormatRoom(roomId) ?? roomId.ToString(CultureInfo.InvariantCulture));

    /// <summary>The last room of a walk cut short at a maze (its arrival is not the walk's end), or -1.</summary>
    private int _mazeStop = -1;

    /// <summary>What to say when the walk cut short at a maze gets there.</summary>
    private string? _mazeMessage;

    /// <summary>Why the walk in progress stops short (<see cref="_mazeStop"/>).</summary>
    private WalkStop _stopKind;

    /// <summary>A walk to a Pause room: starts the wait for Resume when it gets there.</summary>
    private Action? _pauseResume;

    private void OnWalkEnded(object? sender, WalkEndedEventArgs e)
    {
        var target = e.Path.Rooms[^1];
        switch (e.Reason)
        {
            case WalkEndReason.Arrived when target == _mazeStop:
                // At the maze or the Pause room, not the destination: onWalkMaze was raised when the walk started.
                _mazeStop = -1;
                if (_stopKind == WalkStop.Pause) _pauseResume?.Invoke();
                _pauseResume = null;
                if (_mazeMessage is { } message) Status(message);
                _mazeMessage = null;
                break;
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
    public WalkResult WalkTo(int roomId) => WalkTo(roomId, confirmed: false);

    /// <summary>
    /// Asks whether to walk a long path (<see cref="WalkResult.Confirming"/>): Map Preferences › Speedwalking › Warn about long
    /// speedwalks, for walks longer than the map's <c>WarnWalkSteps</c>. Null: no warning. Set by the map panel.
    /// </summary>
    public Func<string, Task<bool>>? ConfirmLongWalk { get; set; }

    private WalkResult WalkTo(int roomId, bool confirmed)
    {
        if (Map is not { } map) return Report(WalkResult.NoMap, "No map is open.");
        if (Client is not { IsConnected: true } client) return Report(WalkResult.NotConnected, "Not connected.");
        var current = map.CurrentRoomId;
        if (current < 0) return Report(WalkResult.UnknownLocation, "Your location on the map is unknown: right-click a room and choose Set Current Position.");
        if (current == roomId) return WalkResult.AlreadyThere;

        var options = map.PathOptions with { DoorCommandsInSpeedwalk = map.PathOptions.SendDoorCommands };
        var path = map.PathFinder.FindPath(current, roomId, options);
        var target = map.Database.GetRoom(roomId);
        if (path is null || path.Steps.Count == 0)
            return Report(WalkResult.NoPath, $"No path to {target?.Name ?? "room " + roomId}.");

        if (!confirmed && map.Preferences.WarnWalk && path.Steps.Count > map.Preferences.WarnWalkSteps && ConfirmLongWalk is { } ask)
        {
            _ = ConfirmThenWalkAsync(ask, roomId, $"The walk to {target?.Name ?? "room " + roomId} is {path.Steps.Count} steps long. Walk there?");
            return WalkResult.Confirming;
        }

        // A maze on the way: walk to it, then on from wherever the player comes out. A Pause room ("Pause when
        // speedwalking"): walk to it, then on with Resume or #STEP (MapService.PlanWalk).
        map.CancelMazeWait();
        _mazeStop = -1;
        _stopKind = WalkStop.None;
        var full = path;
        path = map.PlanWalk(full, out var stop, out var resumes);
        var name = target?.Name ?? "room " + roomId;
        // Resumed after the move that ended the wait has been handled (not inside the tracker's room-changed event),
        // unless another walk has started meanwhile.
        void Resume() => _dispatcher.Post(() =>
        {
            if (_walker?.IsWalking == true || !ReferenceEquals(Map, map)) return;
            Client?.RaiseEvent("onWalkResume", map.FormatRoom(roomId));
            WalkTo(roomId, confirmed: true);
        });
        if (stop == WalkStop.Maze)
        {
            _mazeStop = path.Rooms[^1];
            _stopKind = stop;
            if (resumes) map.WaitOutMaze(roomId, Resume);
            Client?.RaiseEvent("onWalkMaze", map.FormatRoom(roomId));
            var message = resumes
                ? $"The walk to {name} stops at a maze: find your way through it, and the walk goes on once you are out."
                : $"The walk stops at a maze: {name} is inside it.";
            if (path.Steps.Count == 0) return Report(WalkResult.Started, message);
            _mazeMessage = message;
        }
        else if (stop == WalkStop.Pause)
        {
            // The wait starts when the walk gets there (OnWalkEnded), so Resume until then is the walker's.
            _mazeStop = path.Rooms[^1];
            _stopKind = stop;
            var pauseRoom = path.Rooms[^1];
            _pauseResume = () =>
            {
                map.WaitForStep(roomId, Resume);
                Client?.RaiseEvent("onWalkPause", map.FormatRoom(pauseRoom), map.FormatRoom(roomId));
            };
            _mazeMessage = $"The walk to {name} pauses here (Pause when speedwalking): Resume or #STEP goes on.";
        }

        var mode = WalkMode;
        var walker = _walker!;
        walker.SlowTimeout = TimeSpan.FromMilliseconds(_settings.SlowWalkTimeoutMs);
        walker.TimeoutAbortsWalk = _settings.TimeoutAbortsWalk;
        walker.SafeBurst = _settings.SafeWalkBurst ?? map.Preferences.MaxSteps; // the session's burst, else the map's MaxSteps
        walker.WaitForPromptSafe = map.Preferences.PromptStepSafe;
        walker.WaitForPromptSlow = map.Preferences.PromptStepSlow;
        Status(stop != WalkStop.None
            ? $"Walking to the {(stop == WalkStop.Maze ? "maze" : "Pause room")} on the way to {target?.Name ?? "room " + roomId} ({path.Steps.Count} of {full.Steps.Count} steps, {mode.ToString().ToLowerInvariant()})."
            : $"Walking to {target?.Name ?? "room " + roomId} ({path.Steps.Count} steps, {mode.ToString().ToLowerInvariant()}).");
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

    /// <summary>Walks once the user agrees (the path is found again: the character may have moved meanwhile).</summary>
    private async Task ConfirmThenWalkAsync(Func<string, Task<bool>> ask, int roomId, string question)
    {
        if (await ask(question)) WalkTo(roomId, confirmed: true);
        else Status("Walk cancelled.");
    }

    /// <summary>Pauses a Slow walk (cMUD <c>#PAUSE</c>).</summary>
    public void PauseWalk() => _walker?.Pause("paused");

    /// <summary>Resumes a paused Slow walk, repeating a step that was not confirmed (cMUD <c>#STEP</c>).</summary>
    public void ResumeWalk()
    {
        if (_walker is { IsWalking: true }) _walker.Resume();
        else Map?.ResumeWaitingWalk(); // a walk paused in a Pause room
    }

    /// <summary>Clears the direction queue and stops the walk (the queue indicator's clear button), and any walk waiting at a maze.</summary>
    public void ClearQueue()
    {
        Map?.CancelMazeWait();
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

    /// <summary>
    /// The Room Properties pane's compass (cMUD 3: "a graphical compass that can be clicked on to move around the game"):
    /// connected, the move is sent to the MUD as if typed (aliases apply; the link's own command when it has one, else the
    /// direction's), and the tracker follows it as it follows any move. Offline, the current room moves along the map's
    /// link that way (nothing is made, whatever the mode). False when there is no map, or offline with no link.
    /// </summary>
    public bool SendMove(MapDir direction)
    {
        if (Map is not { } map) return false;
        var exit = map.CurrentRoomId >= 0 ? map.Database.FindExit(map.CurrentRoomId, direction) : null;
        var command = exit is { Command.Length: > 0 } ? exit.Command : map.Directions.CommandFor(direction);
        if (Client is { IsConnected: true } client)
        {
            client.SubmitInput(command);
            if (AutoNotifyMoves && client.CommandProcessor is null) map.NotifyMove(command); // as a typed line is reported
            return true;
        }
        if (exit is { IsStub: false } && map.Database.GetRoom(exit.ToId) is { } to) return Teleport(to.Id);
        Status($"No link {direction.LongName()} from here on the map.");
        return false;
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
