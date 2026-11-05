using AzMud.App.Mapping;
using AzMud.App.Services;
using AzMud.Mapper.Tracking;
using AzMud.Mapper.UI;

namespace AzMud.App.ViewModels;

/// <summary>
/// The location the map view follows on a shared map (cMUD 3: "When you open a map window, you associate the window with
/// the database via the Tracking location"): this session's own, or another session's on the same map file
/// (<see cref="SharedMapRegistry"/>). The other sessions on the map are drawn as location markers, each in its session's
/// location colour, and Map Preferences › Appearance › Track session window changes makes the view follow the active
/// session.
/// </summary>
public sealed partial class MapperViewModel
{
    private SessionMapper? _viewed;
    private readonly List<RoomTracker> _watched = [];
    private SharedMapRegistry? _registry;

    /// <summary>
    /// The other session on the shared map whose location the view follows, or null for this session's own. Chosen with
    /// Select tracking location or Set current location's drop-down, or by Track session window changes
    /// (<see cref="OnActiveSessionChanged"/>). Walking (double-click, Walk To Room) is always this session's.
    /// </summary>
    public SessionMapper? ViewedSession => _viewed;

    /// <summary>The view follows another session's location (<see cref="ViewedSession"/>).</summary>
    public bool IsViewingOtherSession => _viewed is not null;

    /// <summary>The active session's mapper (for Track session window changes); set by the session tab.</summary>
    public Func<SessionMapper?>? ActiveSessionMapper { get; set; }

    /// <summary>
    /// The view follows <paramref name="session"/>'s location on the shared map; null, this session itself, or a session
    /// on another map: this session's own. With <paramref name="center"/> the view centres on it and keeps it in sight;
    /// without, the view stays where it is until the location moves. Returns true when the tracker changed.
    /// </summary>
    public bool ViewTracker(SessionMapper? session, bool center = true)
    {
        if (session is not null && (ReferenceEquals(session, _mapper) || !SharesMap(session))) session = null;
        var changed = !ReferenceEquals(session, _viewed);
        if (changed)
        {
            if (_viewed is not null) _viewed.MapChanged -= OnViewedMapChanged;
            _viewed = session;
            if (session is not null) session.MapChanged += OnViewedMapChanged;
            var follow = View.FollowCurrentRoom;
            if (!center) View.FollowCurrentRoom = false; // the room selected for Set current location stays in sight
            View.Attach((session?.Map ?? _map)?.Tracker);
            View.FollowCurrentRoom = follow;
            var chosen = session is null
                ? _trackers.FirstOrDefault(t => t.Kind == MapTrackerKind.Session)
                : _trackers.FirstOrDefault(t => t.Kind == MapTrackerKind.OtherSession && ReferenceEquals(t.Session, session));
            if (chosen is not null && SelectedTracker?.Kind is not MapTrackerKind.Marker) SelectedTracker = chosen;
            RefreshLocations();
            RefreshStatus();
            OnPropertyChanged(nameof(ViewedSession));
            OnPropertyChanged(nameof(IsViewingOtherSession));
        }
        if (center)
        {
            if (!FollowCurrentRoom) FollowCurrentRoom = true; // centres on it
            else View.CenterOnCurrentRoom();
        }
        return changed;
    }

    /// <summary><paramref name="other"/> has this session's map open (the same shared database).</summary>
    private bool SharesMap(SessionMapper other) => other.Map is { } m && _map is not null && ReferenceEquals(m.Database, _map.Database);

    private void OnViewedMapChanged(object? sender, EventArgs e)
    {
        if (_viewed is { } viewed && !SharesMap(viewed)) ViewTracker(null, center: false);
    }

    /// <summary>Stops following another session (this session's map changed; the caller attaches the view to its own tracker).</summary>
    private void DropViewedSession()
    {
        if (_viewed is null) return;
        _viewed.MapChanged -= OnViewedMapChanged;
        _viewed = null;
        OnPropertyChanged(nameof(ViewedSession));
        OnPropertyChanged(nameof(IsViewingOtherSession));
    }

    /// <summary>
    /// The active session changed (the main window's tabs, a session window brought to the front): with Map Preferences ›
    /// Appearance › Track session window changes (<c>TrackWindow</c>, on by default as in cMUD), the map follows the
    /// active session's location when that session is on the same map, and this session's own when this session is
    /// active again. A session on another map changes nothing.
    /// </summary>
    public void OnActiveSessionChanged()
    {
        if (_map is null || _mapper is null || !_map.Preferences.TrackWindow || ActiveSessionMapper?.Invoke() is not { } active) return;
        if (ReferenceEquals(active, _mapper))
        {
            if (_viewed is not null) ViewTracker(null);
            return;
        }
        if (!SharesMap(active)) return;
        RefreshTrackers();
        ViewTracker(active);
    }

    /// <summary>A session attached or let go of a map: when it is this one, the trackers and markers are read again.</summary>
    private void OnRegistrySessionsChanged(string path)
    {
        if (_map?.Database.FilePath is not { } file || !string.Equals(SharedMapRegistry.KeyOf(file), path, AppPaths.PathComparison)) return;
        RefreshTrackers();
        if (_viewed is { } viewed && !SharesMap(viewed)) ViewTracker(null, center: false);
    }

    /// <summary>Follows the registry of <paramref name="mapper"/> (null: none) for the other sessions on the map.</summary>
    private void WatchRegistry(SessionMapper? mapper)
    {
        if (_registry is not null) _registry.SessionsChanged -= OnRegistrySessionsChanged;
        _registry = mapper?.Registry;
        if (_registry is not null) _registry.SessionsChanged += OnRegistrySessionsChanged;
    }

    /// <summary>
    /// Redraws the markers when another session on the map moves (and this session, whose marker is drawn while the view
    /// follows another).
    /// </summary>
    private void WatchTrackers(IEnumerable<RoomTracker> trackers)
    {
        foreach (var t in _watched) t.CurrentRoomChanged -= OnOtherTrackerMoved;
        _watched.Clear();
        var list = trackers.ToList();
        if (list.Count > 0 && _map is not null) list.Add(_map.Tracker);
        foreach (var t in list)
        {
            t.CurrentRoomChanged += OnOtherTrackerMoved;
            _watched.Add(t);
        }
    }

    private void OnOtherTrackerMoved(object? sender, RoomChangedEventArgs e) => RefreshLocations();

    /// <summary>
    /// The markers of the sessions on the map other than the one the view follows: the other sessions, and this session
    /// while the view follows another, each in its session's location colour (cMUD's blue by default).
    /// </summary>
    private IEnumerable<MapLocationMarker> SessionMarkers()
    {
        if (_map is null || _mapper is null) yield break;
        foreach (var t in _trackers)
        {
            if (t.Kind != MapTrackerKind.OtherSession || t.Session is not { } other || ReferenceEquals(other, _viewed) || !SharesMap(other)) continue;
            if (other.Map!.CurrentRoomId is var room and >= 0 && _map.Database.GetRoom(room) is not null)
                yield return MapLocationMarker.FromRgb(t.Name, room, other.SessionLocation?.Color ?? AzMud.Core.Text.RgbColor.Default);
        }
        if (_viewed is not null && _map.CurrentRoomId is var own and >= 0 && _map.Database.GetRoom(own) is not null)
            yield return MapLocationMarker.FromRgb(TrackerName(_mapper), own, _mapper.SessionLocation?.Color ?? AzMud.Core.Text.RgbColor.Default);
    }
}
