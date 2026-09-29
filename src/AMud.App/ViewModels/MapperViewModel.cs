using System.ComponentModel;
using System.Globalization;
using AMud.App.Mapping;
using AMud.Mapper.Model;
using AMud.Mapper.Services;
using AMud.Mapper.Tracking;
using AMud.Mapper.UI;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// The mapper panel (docked in the main window and/or in the detached mapper window): wraps the Mapper.UI
/// <see cref="MapViewModel"/> (what is drawn) and the session's <see cref="SessionMapper"/> (the open map, tracking,
/// walking), and exposes the toolbar, status line and context-menu actions.
/// </summary>
public sealed partial class MapperViewModel : ViewModelBase
{
    /// <summary><see cref="AMud.Core.Model.Profile.Options"/> key of the per-profile view state (zone, level, zoom, scroll, follow).</summary>
    public const string ViewStateOptionKey = "amud.mapper.view";

    private readonly Func<RoomPropertiesViewModel, Task<bool>>? _editRoom;
    private SessionMapper? _mapper;
    private MapService? _map;
    private IReadOnlyList<MapZone> _zones = [];

    public MapperViewModel(Func<RoomPropertiesViewModel, Task<bool>>? editRoom = null)
    {
        _editRoom = editRoom;
        View.PropertyChanged += OnViewPropertyChanged;
    }

    /// <summary>What the map view draws (zone, level, zoom, current room, path highlight).</summary>
    public MapViewModel View { get; } = new();

    /// <summary>The session's mapper, or null.</summary>
    public SessionMapper? Mapper => _mapper;

    /// <summary>The open map, or null.</summary>
    public MapService? Map => _map;

    public bool HasMap => _map is not null;

    public bool HasNoMap => _map is null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyText))]
    public partial string? ProfileName { get; set; }

    /// <summary>Last viewport size of the map view (for Zoom to Fit).</summary>
    public Size ViewportSize { get; set; } = new(600, 400);

    /// <summary>Opens the File › Open Map dialog (supplied by the main window).</summary>
    public IAsyncRelayCommand? OpenMapCommand { get; set; }

    /// <summary>Opens the File › New Map dialog (supplied by the main window).</summary>
    public IAsyncRelayCommand? NewMapCommand { get; set; }

    public string EmptyText => _mapper?.MapFileMissing == true
        ? $"The map file for {ProfileName} was not found:\n{_mapper.Profile.MapFile}"
        : ProfileName is null ? "No map loaded." : $"No map loaded for {ProfileName}.";

    // ------------------------------------------------------------------ toolbar

    public IReadOnlyList<MapZone> Zones => _zones;

    public MapZone? SelectedZone
    {
        get => View.Zone;
        set
        {
            if (value is not null && value.Id != View.ZoneId) View.ShowZone(value.Id);
        }
    }

    public string LevelText => View.Level.ToString("+0;-0;0", CultureInfo.InvariantCulture);

    public string ZoomText => $"{View.ZoomPercent:0}%";

    public bool FollowCurrentRoom
    {
        get => View.FollowCurrentRoom;
        set
        {
            if (View.FollowCurrentRoom == value) return;
            View.FollowCurrentRoom = value;
            if (value) View.CenterOnCurrentRoom();
            OnPropertyChanged();
        }
    }

    public static IReadOnlyList<MapperMode> Modes { get; } = [MapperMode.Follow, MapperMode.Map, MapperMode.Off];

    public MapperMode Mode
    {
        get => _mapper?.Mode ?? MapperMode.Follow;
        set
        {
            if (_mapper is null || _mapper.Mode == value) return;
            _mapper.Mode = value;
            OnPropertyChanged();
        }
    }

    // ------------------------------------------------------------------ status line

    public MapRoom? CurrentRoom => _map?.Database.GetRoom(View.CurrentRoomId);

    public string RoomName => CurrentRoom is { } r ? (r.Name.Length > 0 ? r.Name : "(unnamed room)") : _map is null ? "" : "Location unknown";

    public string RoomVnum => CurrentRoom is { } r ? r.Vnum.ToString(CultureInfo.InvariantCulture) : "";

    public string RoomZone => CurrentRoom?.Zone?.Name ?? "";

    public string StatusText
    {
        get
        {
            if (_map is null) return EmptyText.Split('\n')[0];
            if (CurrentRoom is not { } r) return "Location unknown";
            var queue = _map.Tracker.Queue.Count;
            return $"{RoomName} · vnum {r.Vnum} · {RoomZone}" + (queue > 0 ? $" · {queue} queued" : "");
        }
    }

    public string UndoText => _map?.Editor.UndoDescription is { } u ? $"Undo {u}" : "Undo";

    public string RedoText => _map?.Editor.RedoDescription is { } r ? $"Redo {r}" : "Redo";

    // ------------------------------------------------------------------ attach

    /// <summary>Shows <paramref name="mapper"/>'s map (and follows it as maps are opened or closed); null detaches.</summary>
    public void Attach(SessionMapper? mapper)
    {
        if (ReferenceEquals(mapper, _mapper)) return;
        if (_mapper is not null)
        {
            SaveViewState();
            _mapper.MapChanged -= OnMapChanged;
            _mapper.WalkChanged -= OnWalkChanged;
            _mapper.ModeChanged -= OnModeChanged;
        }
        _mapper = mapper;
        if (mapper is not null)
        {
            mapper.MapChanged += OnMapChanged;
            mapper.WalkChanged += OnWalkChanged;
            mapper.ModeChanged += OnModeChanged;
            ProfileName = mapper.Profile.Name;
        }
        SetMap(mapper?.Map);
        OnPropertyChanged(nameof(Mapper));
        OnPropertyChanged(nameof(Mode));
    }

    private void OnMapChanged(object? sender, EventArgs e)
    {
        if (!ReferenceEquals(_mapper?.Map, _map)) SetMap(_mapper?.Map);
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(StatusText));
    }

    private void OnModeChanged(object? sender, EventArgs e) => OnPropertyChanged(nameof(Mode));

    private void OnWalkChanged(object? sender, EventArgs e) =>
        View.PathRoomIds = _mapper?.ActiveWalk is { } walk ? walk.Rooms.ToHashSet() : [];

    private void SetMap(MapService? map)
    {
        if (_map is not null)
        {
            SaveViewState();
            _map.Database.Changed -= OnDatabaseChanged;
            _map.Editor.UndoStateChanged -= OnUndoStateChanged;
            _map.Tracker.QueueChanged -= OnQueueChanged;
        }
        _map = map;
        View.Attach(null);
        View.PathRoomIds = [];
        if (map is not null)
        {
            View.Settings = MapRenderSettings.FromPreferences(map.Preferences);
            View.Database = map.Database;
            View.Attach(map.Tracker);
            map.Database.Changed += OnDatabaseChanged;
            map.Editor.UndoStateChanged += OnUndoStateChanged;
            map.Tracker.QueueChanged += OnQueueChanged;
            RestoreViewState();
        }
        else
        {
            View.Database = null;
            View.CurrentRoomId = -1;
        }
        RefreshZones();
        OnPropertyChanged(nameof(Map));
        OnPropertyChanged(nameof(HasMap));
        OnPropertyChanged(nameof(HasNoMap));
        OnPropertyChanged(nameof(EmptyText));
        RefreshStatus();
        OnUndoStateChanged(null, EventArgs.Empty);
    }

    private void OnDatabaseChanged(object? sender, MapChangedEventArgs e)
    {
        if (e.Kind == MapChangeKind.Reset || e.Record is MapZone) RefreshZones();
        if (e.Record is null or MapRoom or MapZone or MapNote) RefreshStatus();
    }

    private void OnQueueChanged(object? sender, EventArgs e) => OnPropertyChanged(nameof(StatusText));

    private void OnUndoStateChanged(object? sender, EventArgs e)
    {
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(UndoText));
        OnPropertyChanged(nameof(RedoText));
    }

    private void OnViewPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MapViewModel.CurrentRoomId):
                RefreshStatus();
                break;
            case nameof(MapViewModel.ZoneId) or nameof(MapViewModel.Zone):
                OnPropertyChanged(nameof(SelectedZone));
                break;
            case nameof(MapViewModel.Zones):
                RefreshZones();
                break;
            case nameof(MapViewModel.Level):
                OnPropertyChanged(nameof(LevelText));
                break;
            case nameof(MapViewModel.Scale):
                OnPropertyChanged(nameof(ZoomText));
                break;
            case nameof(MapViewModel.FollowCurrentRoom):
                OnPropertyChanged(nameof(FollowCurrentRoom));
                break;
        }
    }

    private void RefreshZones()
    {
        _zones = View.Zones;
        OnPropertyChanged(nameof(Zones));
        OnPropertyChanged(nameof(SelectedZone));
    }

    private void RefreshStatus()
    {
        OnPropertyChanged(nameof(CurrentRoom));
        OnPropertyChanged(nameof(RoomName));
        OnPropertyChanged(nameof(RoomVnum));
        OnPropertyChanged(nameof(RoomZone));
        OnPropertyChanged(nameof(StatusText));
    }

    // ------------------------------------------------------------------ view state (per profile)

    /// <summary>Stores zone, level, zoom, scroll position and follow mode in the profile's options.</summary>
    public void SaveViewState()
    {
        if (_mapper is null || _map is null || View.ZoneId < 0) return;
        var c = View.Center;
        _mapper.Profile.Options[ViewStateOptionKey] = string.Create(CultureInfo.InvariantCulture,
            $"zone={View.ZoneId};level={View.Level};scale={View.Scale:R};x={c.X:R};y={c.Y:R};follow={(View.FollowCurrentRoom ? 1 : 0)}");
    }

    private void RestoreViewState()
    {
        if (_mapper?.Profile.Options.GetValueOrDefault(ViewStateOptionKey) is not { Length: > 0 } text) return;
        var values = text.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2)).Where(p => p.Length == 2)
            .ToDictionary(p => p[0].Trim(), p => p[1].Trim(), StringComparer.OrdinalIgnoreCase);
        double D(string k, double d) => values.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : d;
        int I(string k, int d) => values.TryGetValue(k, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var r) ? r : d;

        View.FollowCurrentRoom = I("follow", 1) != 0;
        if (View.FollowCurrentRoom && View.CurrentRoomId >= 0)
        {
            View.Scale = D("scale", View.Scale);
            View.CenterOnCurrentRoom();
        }
        else
        {
            var zone = I("zone", -1);
            if (_map?.Database.Zones.Get(zone) is not null) View.ShowZone(zone);
            View.Level = I("level", View.Level);
            View.Scale = D("scale", View.Scale);
            View.Center = new Point(D("x", View.Center.X), D("y", View.Center.Y));
        }
        OnPropertyChanged(nameof(FollowCurrentRoom));
    }

    // ------------------------------------------------------------------ commands

    [RelayCommand]
    private void LevelUp() => View.LevelUp();

    [RelayCommand]
    private void LevelDown() => View.LevelDown();

    [RelayCommand]
    private void ZoomIn() => View.Scale *= 1.25;

    [RelayCommand]
    private void ZoomOut() => View.Scale /= 1.25;

    [RelayCommand]
    private void ZoomToFit()
    {
        FollowCurrentRoom = false;
        View.ZoomToFit(ViewportSize);
    }

    [RelayCommand]
    private void CenterOnMe()
    {
        if (!View.CenterOnCurrentRoom()) return;
        if (!FollowCurrentRoom) OnPropertyChanged(nameof(FollowCurrentRoom));
    }

    private bool CanUndo() => _map?.Editor.CanUndo == true;

    private bool CanRedo() => _map?.Editor.CanRedo == true;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => _map?.Editor.Undo();

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => _map?.Editor.Redo();

    /// <summary>Double-click / "Walk here": walks to the room; the result is reported through the mapper's status.</summary>
    public WalkResult WalkTo(int roomId) => _mapper?.WalkTo(roomId) ?? WalkResult.NoMap;

    /// <summary>"Set as current room" (#TELEPORT).</summary>
    public bool Teleport(int roomId)
    {
        var ok = _mapper?.Teleport(roomId) ?? false;
        if (ok) RefreshStatus();
        return ok;
    }

    /// <summary>Deletes a room (undoable).</summary>
    public void DeleteRoom(int roomId)
    {
        if (_map?.Database.GetRoom(roomId) is null) return;
        if (_map.CurrentRoomId == roomId) _mapper?.Teleport(-1);
        View.Select(-1);
        _map.Editor.DeleteRoom(roomId);
    }

    /// <summary>Opens the Room Properties dialog; changes are applied as one undo step.</summary>
    public async Task<bool> EditRoomAsync(int roomId)
    {
        if (_map?.Database.GetRoom(roomId) is not { } room || _editRoom is null) return false;
        var vm = new RoomPropertiesViewModel(_map, room);
        if (!await _editRoom(vm)) return false;
        RefreshStatus();
        return true;
    }
}
