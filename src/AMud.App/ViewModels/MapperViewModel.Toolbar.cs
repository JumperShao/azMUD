using System.Globalization;
using AMud.App.Mapping;
using AMud.Core.Model;
using AMud.Mapper.Model;
using AMud.Mapper.Tracking;
using AMud.ZScript;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapWalkMode = AMud.Mapper.Walking.WalkMode;

namespace AMud.App.ViewModels;

/// <summary>A size of the Zoom Out drop-down: a standard size, or the current zoom when it is none of them.</summary>
public sealed record ZoomChoice(double Percent, bool IsCurrent, bool IsStandard)
{
    public string Text => Percent.ToString("0", CultureInfo.InvariantCulture) + "%";

    public override string ToString() => Text;
}

/// <summary>What a tracker is: this session, another session on the same map, or a <c>#LOCATION</c> marker.</summary>
public enum MapTrackerKind
{
    Session,
    OtherSession,
    Marker,
}

/// <summary>
/// A location the map tracks (cMUD's location objects: "Select tracking location" in the status bar, and the drop-down
/// of Set current location): this session's current room, another session's on the same shared map, or a location marker.
/// </summary>
public sealed record MapTracker(MapTrackerKind Kind, string Name, SessionMapper? Session = null)
{
    /// <summary>"Aardwolf", "Alt (other session)", "boat (marker)".</summary>
    public string Text => Kind switch
    {
        MapTrackerKind.OtherSession => Name + " (other session)",
        MapTrackerKind.Marker => Name + " (marker)",
        _ => Name,
    };

    public override string ToString() => Text;
}

/// <summary>A room of the Nearby tab: a room a few steps from the current room, with the moves that lead there.</summary>
public sealed record NearbyRoom(MapRoom Room, string Name, int Steps, string Moves, string Zone)
{
    public string Detail => (Steps == 1 ? "1 step" : $"{Steps} steps") + (Moves.Length > 0 ? " · " + Moves : "") + (Zone.Length > 0 ? " · " + Zone : "");
}

/// <summary>
/// The map panel's toolbars, laid out as cMUD's AutoMapper window (<c>Views/MapPanel.axaml</c>): the main toolbar (Mapper
/// off / follow / edit, Search, Refresh current room, Set current location with its tracker drop-down, Room properties,
/// the Fast / Safe / Slow speedwalk modes, Zoom In and Zoom Out with its drop-down of sizes), the zone row (zone, level,
/// ▲ ▼), the side pane (Nearby, Zones, Favorites) and the status bar (the pane toggle, the tracker, the hovered button's
/// hint and the direction queue).
/// </summary>
public sealed partial class MapperViewModel
{
    /// <summary>The Zoom Out drop-down's sizes (cMUD's), in percent of <see cref="AMud.Mapper.UI.MapRenderSettings.ReferenceScale"/>.</summary>
    public static IReadOnlyList<double> ZoomSizes { get; } =
        [16, 25, 33, 40, 50, 60, 75, 85, 100, 120, 150, 200, 300, 400, 600, 800, 1200, 1600, 2400, 4800];

    /// <summary>How far (steps) the Nearby tab looks from the current room, and how many rooms it lists at most.</summary>
    public const int NearbySteps = 6, NearbyLimit = 80;

    // ------------------------------------------------------------------ mapper mode and speedwalk mode (radio buttons)

    /// <summary>Mapper off (the toolbar's radio button and File › Off).</summary>
    public bool IsModeOff
    {
        get => Mode == MapperMode.Off;
        set { if (value) SetMode(nameof(MapperMode.Off)); }
    }

    /// <summary>Mapper follow mode.</summary>
    public bool IsModeFollow
    {
        get => Mode == MapperMode.Follow;
        set { if (value) SetMode(nameof(MapperMode.Follow)); }
    }

    /// <summary>
    /// Mapper edit mode: cMUD's Map mode (rooms are made as you explore, and the map is unlocked for editing: the map's
    /// <c>%maplocked</c> follows the mode).
    /// </summary>
    public bool IsModeMap
    {
        get => Mode == MapperMode.Map;
        set { if (value) SetMode(nameof(MapperMode.Map)); }
    }

    public bool IsWalkFast
    {
        get => WalkMode == MapWalkMode.Fast;
        set { if (value) SetWalkMode(nameof(MapWalkMode.Fast)); }
    }

    public bool IsWalkSafe
    {
        get => WalkMode == MapWalkMode.Safe;
        set { if (value) SetWalkMode(nameof(MapWalkMode.Safe)); }
    }

    public bool IsWalkSlow
    {
        get => WalkMode == MapWalkMode.Slow;
        set { if (value) SetWalkMode(nameof(MapWalkMode.Slow)); }
    }

    // ------------------------------------------------------------------ search

    /// <summary>The room search field over the map is open (Edit › Find Room, Ctrl-F, ⋯ › Find Room).</summary>
    [ObservableProperty] public partial bool IsSearchOpen { get; set; }

    // ------------------------------------------------------------------ up zone

    /// <summary>The displayed zone has a parent zone (Up zone is enabled).</summary>
    public bool HasParentZone => View.Zone is { ParentId: >= 0 } zone && _map?.Database.Zones.Get(zone.ParentId) is not null;

    /// <summary>Up zone (cMUD's <c>UpZone1</c>): shows the displayed zone's parent zone.</summary>
    [RelayCommand]
    private void UpZone()
    {
        if (HasParentZone) ShowZone(View.Zone!.ParentId);
    }

    // ------------------------------------------------------------------ room properties

    /// <summary>There is a room for Room properties: the selected room, else the current room.</summary>
    public bool HasTargetRoom => TargetRoomId >= 0;

    // ------------------------------------------------------------------ zoom

    /// <summary>
    /// The Zoom Out drop-down: cMUD's sizes with the current one checked. A current zoom that is none of them (after Zoom to
    /// Fit, the mouse wheel…) is put among them in order and checked, as cMUD's list shows it.
    /// </summary>
    public IReadOnlyList<ZoomChoice> ZoomChoices
    {
        get
        {
            var current = View.ZoomPercent;
            var list = ZoomSizes.Select(s => new ZoomChoice(s, IsZoom(current, s), true)).ToList();
            if (!list.Any(c => c.IsCurrent))
            {
                var at = list.FindIndex(c => c.Percent > current);
                list.Insert(at < 0 ? list.Count : at, new ZoomChoice(Math.Round(current), true, false));
            }
            return list;
        }
    }

    private static bool IsZoom(double current, double size) => Math.Abs(current - size) < 0.5;

    /// <summary>A size of the Zoom Out drop-down (percent).</summary>
    [RelayCommand]
    private void SetZoom(double percent)
    {
        if (percent > 0) View.Scale = View.Settings.ReferenceScale * percent / 100;
    }

    /// <summary>Zoom In: the next of cMUD's sizes.</summary>
    [RelayCommand]
    private void ZoomIn()
    {
        var current = View.ZoomPercent;
        var next = ZoomSizes.FirstOrDefault(s => s > current + 0.5);
        if (next > 0) SetZoom(next);
    }

    /// <summary>Zoom Out: the previous of cMUD's sizes.</summary>
    [RelayCommand]
    private void ZoomOut()
    {
        var current = View.ZoomPercent;
        var previous = ZoomSizes.LastOrDefault(s => s < current - 0.5);
        if (previous > 0) SetZoom(previous);
    }

    // ------------------------------------------------------------------ zone row

    /// <summary>The zone row's level ("Lvl 0").</summary>
    public string LevelCaption => "Lvl " + View.Level.ToString(CultureInfo.InvariantCulture);

    /// <summary>The zone drop-down's hint: the zone's parents and the zone, and its room count.</summary>
    public string ZoneTip => View.Zone is null ? "Currently visible zone"
        : string.Join(" › ", ZonePath.Select(z => z.Name.Length > 0 ? z.Name : "Zone " + z.Id)) + (ZoneDetail.Length > 0 ? " · " + ZoneDetail : "");

    // ------------------------------------------------------------------ trackers

    /// <summary>The sessions of the app (to find those sharing this map); set by the session tab.</summary>
    public Func<IEnumerable<SessionMapper>>? SessionMappers { get; set; }

    private IReadOnlyList<MapTracker> _trackers = [];

    /// <summary>
    /// The trackers of the map: this session first, then the other sessions on the same map (a shared map, see
    /// <see cref="SharedMapRegistry"/>), then this session's location markers (<c>#LOCATION</c>).
    /// </summary>
    public IReadOnlyList<MapTracker> Trackers => _trackers;

    /// <summary>
    /// The tracker of the status bar's "Select tracking location" and of the toolbar's Set current location; this session
    /// by default.
    /// </summary>
    [ObservableProperty] public partial MapTracker? SelectedTracker { get; set; }

    /// <summary>
    /// "Select tracking location" in the status bar: the map shows the chosen tracker's room. This session's, or another
    /// session's on the shared map, is then the map's tracked location: the view follows it (centred and kept in sight)
    /// until another is chosen (<see cref="ViewTracker"/>). A marker's room is shown once. Choosing one in Set current
    /// location's drop-down does not move the view (the selected room stays in sight).
    /// </summary>
    public void ShowTracker(MapTracker? value)
    {
        if (value is null) return;
        switch (value.Kind)
        {
            case MapTrackerKind.Session:
                ViewTracker(null);
                CenterOnMe();
                break;
            case MapTrackerKind.OtherSession:
                ViewTracker(value.Session);
                break;
            default:
                if (TrackerRoom(value) is var room and >= 0)
                {
                    FollowCurrentRoom = false;
                    View.CenterOnRoom(room);
                }
                break;
        }
    }

    /// <summary>Reads the trackers again (the drop-downs call it as they open), keeping the chosen one.</summary>
    public void RefreshTrackers()
    {
        var list = new List<MapTracker>();
        if (_mapper is { } mapper && _map is { } map)
        {
            list.Add(new MapTracker(MapTrackerKind.Session, TrackerName(mapper)));
            foreach (var other in SessionMappers?.Invoke() ?? [])
                if (!ReferenceEquals(other, mapper) && other.Map is { } m && ReferenceEquals(m.Database, map.Database))
                    list.Add(new MapTracker(MapTrackerKind.OtherSession, TrackerName(other), other));
            var tracked = (mapper.Client?.GetEngine(ScriptLanguage.ZScript) as ZScriptEngine)?.TrackedLocation;
            foreach (var loc in mapper.Profile.Active<LocationSetting>())
            {
                if (string.Equals(loc.Name, SessionMapper.LocationName, StringComparison.OrdinalIgnoreCase)) continue;
                if (tracked is not null && string.Equals(loc.Name, tracked, StringComparison.OrdinalIgnoreCase)) continue; // it is the current room
                list.Add(new MapTracker(MapTrackerKind.Marker, loc.Name));
            }
        }
        var selected = SelectedTracker;
        if (!list.SequenceEqual(_trackers))
        {
            _trackers = list;
            SelectedTracker = null; // the new list's instance below (the records are equal, so it would not be set)
            OnPropertyChanged(nameof(Trackers));
        }
        // The same tracker (records compare by value) from the list shown, else the one the view follows, else this session.
        SelectedTracker = _trackers.FirstOrDefault(t => t == selected)
                          ?? _trackers.FirstOrDefault(t => t.Kind == MapTrackerKind.OtherSession && ReferenceEquals(t.Session, _viewed))
                          ?? _trackers.FirstOrDefault();
        WatchTrackers(_trackers.Where(t => t.Kind == MapTrackerKind.OtherSession).Select(t => t.Session?.Map?.Tracker).OfType<RoomTracker>());
        RefreshLocations(); // the other sessions on the map are drawn as markers
    }

    private static string TrackerName(SessionMapper mapper) =>
        mapper.Profile.Character is { Length: > 0 } character ? character : mapper.Profile.Name;

    /// <summary>The room a tracker is in, or -1.</summary>
    public int TrackerRoom(MapTracker tracker) => tracker.Kind switch
    {
        MapTrackerKind.Session => _map?.CurrentRoomId ?? -1,
        MapTrackerKind.OtherSession => tracker.Session?.Map?.CurrentRoomId ?? -1,
        _ => _map is not null && _map.Locations.TryGetValue(tracker.Name, out var r) ? r
            : _mapper?.Profile.Active<LocationSetting>().FirstOrDefault(l => string.Equals(l.Name, tracker.Name, StringComparison.OrdinalIgnoreCase))?.RoomId ?? -1,
    };

    /// <summary>
    /// The Set current location drop-down: chooses the tracker (the button then moves it). This session or another
    /// session on the map also becomes the map's tracked location: the view follows it from its next move on, without
    /// scrolling away from the room selected to move it to.
    /// </summary>
    [RelayCommand]
    private void SelectTracker(MapTracker? tracker)
    {
        if (tracker is null) return;
        SelectedTracker = tracker;
        if (tracker.Kind == MapTrackerKind.OtherSession) ViewTracker(tracker.Session, center: false);
        else if (tracker.Kind == MapTrackerKind.Session) ViewTracker(null, center: false);
    }

    /// <summary>
    /// Set current location: the chosen tracker (<see cref="SelectedTracker"/>, this session by default) is now in the
    /// selected room. For this session that is Set as Current Room (<c>#TELEPORT</c>); another session on the map moves
    /// in its own map; a marker moves as <c>#LOCATION name room</c> moves it.
    /// </summary>
    [RelayCommand]
    private void SetTrackerLocation() => MoveTrackerToSelectedRoom();

    /// <summary>Set current location (see <see cref="SetTrackerLocationCommand"/>); false when nothing was moved.</summary>
    public bool MoveTrackerToSelectedRoom()
    {
        if (!RequireMap()) return false;
        var room = View.SelectedRoomId >= 0 ? View.SelectedRoomId : View.SelectedRoomIds.FirstOrDefault(-1);
        if (room < 0 || _map!.Database.GetRoom(room) is null)
        {
            ActionText = "Select the room first, then Set current location.";
            return false;
        }
        var tracker = SelectedTracker ?? Trackers.FirstOrDefault() ?? new MapTracker(MapTrackerKind.Session, ProfileName ?? "");
        bool ok;
        switch (tracker.Kind)
        {
            case MapTrackerKind.OtherSession:
                ok = tracker.Session?.Teleport(room) == true;
                break;
            case MapTrackerKind.Marker:
                ok = MoveMarker(tracker.Name, room);
                break;
            default:
                ok = Teleport(room);
                break;
        }
        ActionText = ok ? $"{tracker.Name} is now in {RoomTitle(room)}." : $"{tracker.Name} could not be moved to {RoomTitle(room)}.";
        return ok;
    }

    private bool MoveMarker(string name, int room)
    {
        if (_mapper is null || _map is null) return false;
        var loc = _mapper.Profile.Active<LocationSetting>().FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
        if (loc is null) return false;
        loc.RoomId = room;
        loc.MapGuid ??= SessionMapper.MapIdentity(_map);
        _map.SetLocation(loc.Name, room);
        _mapper.Client?.NotifySettingsChanged(loc);
        RefreshLocations();
        return true;
    }

    // ------------------------------------------------------------------ status bar

    /// <summary>The hint of the control under the pointer (the toolbar buttons' tooltips), shown in the status bar as cMUD does.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLine))]
    public partial string HintText { get; set; } = "";

    /// <summary>The status bar's text: the hovered control's hint, else the current room (View › Toolbars › Room Name).</summary>
    public string StatusLine => HintText.Length > 0 ? HintText : ShowRoomNameBar ? StatusText : "";

    /// <summary>The direction queue is empty ("Dir: &lt;none&gt;").</summary>
    public bool HasNoQueue => QueueItems.Count == 0;

    // ------------------------------------------------------------------ side pane

    /// <summary>The side pane's tab: 0 Nearby, 1 Zones, 2 Favorites.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNearbyTab), nameof(IsZonesTab), nameof(IsFavoritesTab))]
    public partial int SidePaneTab { get; set; }

    public bool IsNearbyTab
    {
        get => SidePaneTab == 0;
        set { if (value) SidePaneTab = 0; }
    }

    public bool IsZonesTab
    {
        get => SidePaneTab == 1;
        set { if (value) SidePaneTab = 1; }
    }

    public bool IsFavoritesTab
    {
        get => SidePaneTab == 2;
        set { if (value) SidePaneTab = 2; }
    }

    partial void OnSidePaneTabChanged(int value) => RefreshNearby();

    partial void OnShowSidePaneChanged(bool value)
    {
        OnPropertyChanged(nameof(SidePaneTip));
        RefreshNearby();
    }

    /// <summary>The status bar's ◀ / ▶ hint (cMUD: "Show Nearby Pane").</summary>
    public string SidePaneTip => ShowSidePane ? "Hide nearby pane" : "Show nearby pane";

    /// <summary>The status bar's ◀ / ▶: shows or hides the side pane.</summary>
    [RelayCommand]
    private void ToggleSidePane() => ShowSidePane = !ShowSidePane;

    private IReadOnlyList<NearbyRoom> _nearby = [];

    /// <summary>
    /// The Nearby tab: the rooms up to <see cref="NearbySteps"/> steps from the current room (by the links, as the walker
    /// goes), nearest first, each with the moves that lead there.
    /// </summary>
    public IReadOnlyList<NearbyRoom> NearbyRooms => _nearby;

    public bool HasNoNearbyRooms => _nearby.Count == 0;

    /// <summary>Reads the Nearby tab again (while it is shown).</summary>
    public void RefreshNearby()
    {
        var list = ShowSidePane && SidePaneTab == 0 ? FindNearby() : [];
        if (list.Count == 0 && _nearby.Count == 0) return;
        _nearby = list;
        OnPropertyChanged(nameof(NearbyRooms));
        OnPropertyChanged(nameof(HasNoNearbyRooms));
    }

    private List<NearbyRoom> FindNearby()
    {
        var list = new List<NearbyRoom>();
        if (_map is null || _map.Database.GetRoom(_map.CurrentRoomId) is not { } start) return list;
        var db = _map.Database;
        var seen = new Dictionary<int, (int Steps, string Moves)> { [start.Id] = (0, "") };
        var queue = new Queue<int>();
        queue.Enqueue(start.Id);
        while (queue.Count > 0 && list.Count < NearbyLimit)
        {
            var id = queue.Dequeue();
            var (steps, moves) = seen[id];
            if (steps >= NearbySteps) continue;
            foreach (var exit in db.ExitsFrom(id))
            {
                if (exit.IsStub || seen.ContainsKey(exit.ToId) || db.GetRoom(exit.ToId) is not { IsDeleted: false } room) continue;
                var move = exit.Command.Length > 0 ? exit.Command : exit.Direction.ShortName();
                var path = moves.Length == 0 ? move : moves + " " + move;
                seen[room.Id] = (steps + 1, path);
                queue.Enqueue(room.Id);
                var zone = room.ZoneId != start.ZoneId ? room.Zone?.Name ?? "" : "";
                list.Add(new NearbyRoom(room, room.Name.Length > 0 ? room.Name : "Room " + room.Id, steps + 1, steps + 1 <= 4 ? path : "", zone));
                if (list.Count >= NearbyLimit) break;
            }
        }
        return list;
    }

    /// <summary>A room of the side pane's lists: selected on the map (and shown, when it is not on the displayed level).</summary>
    [RelayCommand]
    private void ShowNearby(NearbyRoom? room)
    {
        if (room is null) return;
        if (room.Room.ZoneId != View.ZoneId || room.Room.Z != View.Level)
        {
            FollowCurrentRoom = false;
            View.CenterOnRoom(room.Room.Id);
        }
        View.Select(room.Room.Id);
    }

    /// <summary>Double-click a Nearby room: walk there.</summary>
    [RelayCommand]
    private void WalkToNearby(NearbyRoom? room)
    {
        if (room is not null) WalkTo(room.Room.Id);
    }

    /// <summary>The Favorites tab's Add My Location.</summary>
    [RelayCommand]
    private Task AddCurrentToFavorites() => CurrentRoom is { } here ? AddToFavoritesAsync(here.Id) : Task.CompletedTask;

    /// <summary>The Favorites tab's New Folder.</summary>
    [RelayCommand]
    private Task NewFavoriteFolder() => AddFavoriteFolderAsync();

    /// <summary>The ⋯ menu's Keep My Location Centred (the view follows the current room across zones and levels).</summary>
    [RelayCommand]
    private void ToggleFollowCurrentRoom() => FollowCurrentRoom = !FollowCurrentRoom;
}
