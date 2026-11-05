using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using Avalonia;

namespace AzMud.Mapper.UI;

/// <summary>The tools of the map's edit mode (cMUD's drawing toolbar).</summary>
public enum MapEditTool
{
    /// <summary>Select, drag rooms and labels, drag a stub to link it (Alt-drag from a room edge), rubber-band selection.</summary>
    Select,

    /// <summary>Click empty grid to add a room (cMUD's rectangle tool).</summary>
    AddRoom,

    /// <summary>Click to add a text label (cMUD's text tool).</summary>
    AddLabel,
}

/// <summary>The door state of a link (<c>ExitKindTbl</c> 0 normal, 1 door, 2 locked door).</summary>
public enum DoorKind
{
    None = 0,
    Door = 1,
    Locked = 2,
}

/// <summary>A drag in progress, drawn by the renderer: moved rooms/labels, a link being drawn, a selection box.</summary>
public sealed record MapInteraction
{
    /// <summary>How far the dragged rooms and labels move (map units, snapped for rooms).</summary>
    public Vector DragOffset { get; init; }

    public IReadOnlyCollection<int> DraggedRoomIds { get; init; } = [];
    public IReadOnlyCollection<int> DraggedLabelIds { get; init; } = [];

    /// <summary>A link being drawn from a room edge, in map units.</summary>
    public (Point From, Point To)? LinkPreview { get; init; }

    /// <summary>A rubber-band selection box, in map units.</summary>
    public Rect? SelectionBox { get; init; }

    /// <summary>A link being reshaped (a bend or an end dragged): its new polyline, in map units.</summary>
    public IReadOnlyList<Point>? LinkPath { get; init; }
}

public sealed partial class MapViewModel
{
    private MapEditor? _editor;
    private bool _editMode;
    private MapEditTool _tool;
    private readonly HashSet<int> _selectedExits = new();
    private readonly HashSet<int> _selectedLabels = new();
    private MapInteraction? _interaction;
    private int _hoverExitId = -1;
    private (int ExitId, int Index)? _selectedBend;

    /// <summary>The editor used by the edit operations (the map service's, so edits share the undo stack).</summary>
    public MapEditor? Editor
    {
        get => _editor;
        set
        {
            if (ReferenceEquals(_editor, value)) return;
            _editor = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanEdit));
        }
    }

    /// <summary>Edit mode (cMUD's unlocked map with the drawing tools): dragging moves rooms instead of panning.</summary>
    public bool EditMode
    {
        get => _editMode;
        set
        {
            if (_editMode == value) return;
            _editMode = value;
            _interaction = null;
            OnPropertyChanged();
            Invalidate();
        }
    }

    /// <summary>The current edit tool.</summary>
    public MapEditTool Tool
    {
        get => _tool;
        set
        {
            if (_tool == value) return;
            _tool = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Snap to Grid (cMUD's View › Grid › Snap to Grid, the map's <c>Snap</c> preference): new and dragged rooms and link
    /// bends snap to the zone's grid; off, they go where they are put (whole map units).
    /// </summary>
    public bool SnapToGrid
    {
        get => _snapToGrid;
        set
        {
            if (_snapToGrid == value) return;
            _snapToGrid = value;
            OnPropertyChanged();
        }
    }

    private bool _snapToGrid = true;

    /// <summary>
    /// Drag to Select rooms (cMUD's View menu, the map's <c>DragSelect</c> preference): in edit mode, dragging on empty
    /// space draws a selection box; off, it scrolls the map as it does outside edit mode.
    /// </summary>
    public bool DragSelect
    {
        get => _dragSelect;
        set
        {
            if (_dragSelect == value) return;
            _dragSelect = value;
            OnPropertyChanged();
        }
    }

    private bool _dragSelect = true;

    /// <summary>
    /// The room tooltip (cMUD's Map Preferences › Interface › Hint, the map's <c>RoomHint</c> template, see
    /// <see cref="AzMud.Mapper.Model.RoomHintTemplate"/>); null, or a null result, shows azMUD's own (<see cref="MapView.Describe"/>).
    /// </summary>
    public Func<MapRoom, string?>? RoomHint { get; set; }

    /// <summary>
    /// Speedwalk when double-click on room (cMUD's Map Preferences › Speedwalking, the map's <c>DoubleSpeed</c>): outside
    /// edit mode a double-click on a room walks there; off, it does nothing.
    /// </summary>
    public bool WalkOnDoubleClick
    {
        get => _walkOnDoubleClick;
        set
        {
            if (_walkOnDoubleClick == value) return;
            _walkOnDoubleClick = value;
            OnPropertyChanged();
        }
    }

    private bool _walkOnDoubleClick = true;

    /// <summary>
    /// True when editing is possible: an editor whose map is writable (the App's Edit map switch, the master switch for
    /// every change), a map and a displayed zone.
    /// </summary>
    public bool CanEdit => _editor is { CanWrite: true } && _database is not null && Zone is not null;

    /// <summary>Selected links (exit ids).</summary>
    public IReadOnlyCollection<int> SelectedExitIds => _selectedExits;

    /// <summary>Selected labels (DrawTbl ids).</summary>
    public IReadOnlyCollection<int> SelectedLabelIds => _selectedLabels;

    /// <summary>The drag in progress (drawn as a preview), or null.</summary>
    public MapInteraction? Interaction
    {
        get => _interaction;
        set
        {
            _interaction = value;
            Invalidate();
        }
    }

    /// <summary>The link under the mouse in edit mode (its bend handles are drawn), or -1.</summary>
    public int HoverExitId
    {
        get => _hoverExitId;
        set
        {
            if (_hoverExitId == value) return;
            _hoverExitId = value;
            OnPropertyChanged();
            Invalidate();
        }
    }

    /// <summary>
    /// The selected bend: the drawn exit of the link (<see cref="LinkVisual.Exit"/>) and the bend's index in
    /// <see cref="MapExit.Bends"/> of that exit. Delete removes it. Null when no bend is selected.
    /// </summary>
    public (int ExitId, int Index)? SelectedBend => _selectedBend is { } b && _database?.Exits.Get(b.ExitId)?.Bends.Count > b.Index ? b : null;

    /// <summary>Raised before rooms are deleted from the map view (the App moves the location marker off them).</summary>
    public event EventHandler<IReadOnlyCollection<int>>? RoomsDeleting;

    // ------------------------------------------------------------------ selection

    /// <summary>Selects a link (clearing other selections unless <paramref name="toggle"/>).</summary>
    public void SelectExit(int exitId, bool toggle = false)
    {
        if (!toggle) ClearSelection(notify: false);
        if (!toggle || !_selectedExits.Remove(exitId)) _selectedExits.Add(exitId);
        OnSelectionChanged();
    }

    /// <summary>Selects a link and one of its bends (<see cref="SelectedBend"/>).</summary>
    public void SelectBend(int exitId, int index)
    {
        SelectExit(exitId);
        _selectedBend = (exitId, index);
        Invalidate();
    }

    /// <summary>Selects a label (clearing other selections unless <paramref name="toggle"/>).</summary>
    public void SelectLabel(int labelId, bool toggle = false)
    {
        if (!toggle) ClearSelection(notify: false);
        if (!toggle || !_selectedLabels.Remove(labelId)) _selectedLabels.Add(labelId);
        OnSelectionChanged();
    }

    /// <summary>Clears the room, link and label selection.</summary>
    public void ClearSelection() => ClearSelection(notify: true);

    private void ClearSelection(bool notify)
    {
        if (_selected.Count == 0 && _selectedExits.Count == 0 && _selectedLabels.Count == 0) return;
        _selected.Clear();
        _selectedExits.Clear();
        _selectedLabels.Clear();
        if (notify) OnSelectionChanged();
    }

    /// <summary>Selects the rooms and labels of the displayed level inside a rectangle (map units).</summary>
    public void SelectInRect(Rect mapRect, bool add = false)
    {
        var level = Geometry?.GetLevel(_level);
        if (!add) ClearSelection(notify: false);
        if (level is not null)
        {
            foreach (var r in level.Rooms)
                if (mapRect.Intersects(r.Bounds)) _selected.Add(r.Room.Id);
            foreach (var l in level.Labels)
                if (mapRect.Intersects(LabelBounds(l))) _selectedLabels.Add(l.Label.Id);
        }
        OnSelectionChanged();
    }

    // ------------------------------------------------------------------ hit testing

    /// <summary>The link (or stub) drawn nearest to a viewport point on the displayed level, within a few pixels.</summary>
    public LinkVisual? HitTestLink(Point viewportPoint, Size viewport, double radiusPixels = 5)
    {
        var s = State(viewport);
        var level = s?.Geometry.GetLevel(_level);
        if (s is null || level is null) return null;
        var p = MapRenderer.ToMap(viewportPoint, s, viewport);
        var best = radiusPixels / _scale;
        LinkVisual? found = null;
        foreach (var link in level.Links)
        {
            if (!link.Bounds.Inflate(best).Contains(p)) continue;
            for (var i = 0; i + 1 < link.Points.Length; i++)
            {
                var d = DistanceToSegment(p, link.Points[i], link.Points[i + 1]);
                if (d > best) continue;
                best = d;
                found = link;
            }
        }
        return found;
    }

    /// <summary>The label at a viewport point on the displayed level, or null.</summary>
    public MapLabel? HitTestLabel(Point viewportPoint, Size viewport)
    {
        var s = State(viewport);
        var level = s?.Geometry.GetLevel(_level);
        if (s is null || level is null) return null;
        var p = MapRenderer.ToMap(viewportPoint, s, viewport);
        for (var i = level.Labels.Count - 1; i >= 0; i--)
            if (LabelBounds(level.Labels[i]).Contains(p)) return level.Labels[i].Label;
        return null;
    }

    /// <summary>
    /// The room whose <b>edge</b> is at a viewport point (the outer band of the box, where cMUD's link tool starts a
    /// link), and the direction of that edge (top = north, corners = diagonals). Null inside the room or off it.
    /// </summary>
    public (MapRoom Room, MapDir Direction)? HitTestRoomEdge(Point viewportPoint, Size viewport)
    {
        var s = State(viewport);
        var level = s?.Geometry.GetLevel(_level);
        if (s is null || level is null) return null;
        var p = MapRenderer.ToMap(viewportPoint, s, viewport);
        var outside = 4 / _scale;
        for (var i = level.Rooms.Count - 1; i >= 0; i--)
        {
            var r = level.Rooms[i];
            if (!r.Bounds.Inflate(outside).Contains(p)) continue;
            var inset = Math.Max(2 / _scale, Math.Min(r.Bounds.Width, r.Bounds.Height) * 0.25);
            if (r.Bounds.Deflate(inset).Contains(p)) return null;
            return (r.Room, DirectionAt(r, p));
        }
        return null;
    }

    /// <summary>True when the link (either half) is selected.</summary>
    public bool IsLinkSelected(LinkVisual link) =>
        _selectedExits.Contains(link.Exit.Id) || link.Exit.ReverseId >= 0 && _selectedExits.Contains(link.Exit.ReverseId);

    /// <summary>The full link (not a stub) drawn for an exit, either half, on the displayed level; null when none is.</summary>
    public LinkVisual? LinkVisualOf(int exitId)
    {
        var level = Geometry?.GetLevel(_level);
        if (level is null) return null;
        var reverse = _database?.Exits.Get(exitId)?.ReverseId ?? -1;
        return level.Links.FirstOrDefault(l => !l.IsStub && (l.Exit.Id == exitId || l.Exit.Id == reverse && l.Exit.ReverseId == exitId));
    }

    /// <summary>
    /// The bend handle at a viewport point (edit mode): the bends of selected links and of the hovered link. Returns the
    /// link and the bend's index in <see cref="MapExit.Bends"/> of <see cref="LinkVisual.Exit"/>.
    /// </summary>
    public (LinkVisual Link, int Index)? HitTestBend(Point viewportPoint, Size viewport, double radiusPixels = 6)
    {
        var s = State(viewport);
        var level = s?.Geometry.GetLevel(_level);
        if (s is null || level is null || !_editMode) return null;
        var p = MapRenderer.ToMap(viewportPoint, s, viewport);
        var best = radiusPixels / _scale;
        (LinkVisual, int)? found = null;
        foreach (var link in level.Links)
        {
            if (link.IsStub || link.Points.Length < 3 || !(IsLinkSelected(link) || link.Exit.Id == _hoverExitId)) continue;
            for (var i = 1; i < link.Points.Length - 1; i++)
            {
                var d = Distance(p, link.Points[i]);
                if (d > best) continue;
                best = d;
                found = (link, i - 1);
            }
        }
        return found;
    }

    /// <summary>
    /// The end handle of a selected link at a viewport point (edit mode): where the link attaches to a room edge.
    /// <c>AtTarget</c> is true for the end at <see cref="LinkVisual.Exit"/>'s <c>ToID</c>.
    /// </summary>
    public (LinkVisual Link, bool AtTarget)? HitTestLinkEnd(Point viewportPoint, Size viewport, double radiusPixels = 4)
    {
        var s = State(viewport);
        var level = s?.Geometry.GetLevel(_level);
        if (s is null || level is null || !_editMode || _selectedExits.Count == 0) return null;
        var p = MapRenderer.ToMap(viewportPoint, s, viewport);
        var best = radiusPixels / _scale;
        (LinkVisual, bool)? found = null;
        foreach (var link in level.Links)
        {
            if (link.IsStub || !IsLinkSelected(link)) continue;
            foreach (var atTarget in new[] { false, true })
            {
                var d = Distance(p, atTarget ? link.Points[^1] : link.Points[0]);
                if (d > best) continue;
                best = d;
                found = (link, atTarget);
            }
        }
        return found;
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>The estimated box of a label in map units (text width × font height at the map's font size).</summary>
    public Rect LabelBounds(LabelVisual label)
    {
        var points = label.Style?.FontSize > 0 ? label.Style.FontSize : _settings.FontSize;
        var height = points * 96.0 / 72.0 / _settings.ReferenceScale * 1.3;
        var width = Math.Max(1, label.Label.Text.Length) * height * 0.45;
        if (label.Label.Width > 0) width = Math.Max(width, label.Label.Width);
        if (label.Label.Height > 0) height = Math.Max(height, label.Label.Height);
        return new Rect(label.Position, new Size(width, height));
    }

    /// <summary>The compass direction of a point relative to a room's box (its edges and corners).</summary>
    public static MapDir DirectionAt(RoomVisual room, Point mapPoint)
    {
        var b = room.Bounds;
        return DirectionFromVector((mapPoint.X - b.Center.X) / Math.Max(1, b.Width), (mapPoint.Y - b.Center.Y) / Math.Max(1, b.Height));
    }

    /// <summary>The compass direction closest to a vector (map/screen coordinates: X east, Y south).</summary>
    public static MapDir DirectionFromVector(double dx, double dy)
    {
        if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9) return MapDir.North;
        var sector = (int)Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4));
        return (((sector % 8) + 8) % 8) switch
        {
            0 => MapDir.East,
            1 => MapDir.SouthEast,
            2 => MapDir.South,
            3 => MapDir.SouthWest,
            4 => MapDir.West,
            5 => MapDir.NorthWest,
            6 => MapDir.North,
            _ => MapDir.NorthEast,
        };
    }

    /// <summary>The direction from one room to another on the map (for links made from the context menu).</summary>
    public static MapDir DirectionBetween(MapRoom from, MapRoom to) => DirectionFromVector(to.X - from.X, to.Y - from.Y);

    private static double DistanceToSegment(Point p, Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        var len = dx * dx + dy * dy;
        var t = len <= 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len, 0, 1);
        double x = a.X + t * dx - p.X, y = a.Y + t * dy - p.Y;
        return Math.Sqrt(x * x + y * y);
    }

    // ------------------------------------------------------------------ grid

    /// <summary>
    /// Snaps a map point to the displayed zone's grid (room centres sit on grid points); with <see cref="SnapToGrid"/>
    /// off, rounds it to whole map units.
    /// </summary>
    public (int X, int Y) Snap(Point map)
    {
        if (!_snapToGrid) return ((int)Math.Round(map.X), (int)Math.Round(map.Y));
        var zone = Zone;
        var gx = zone?.GridXInc > 0 ? zone.GridXInc : MapZone.DefaultRoomSize;
        var gy = zone?.GridYInc > 0 ? zone.GridYInc : MapZone.DefaultRoomSize;
        var ox = zone?.GridXOff ?? 0;
        var oy = zone?.GridYOff ?? 0;
        return ((int)(Math.Round((map.X - ox) / gx) * gx + ox), (int)(Math.Round((map.Y - oy) / gy) * gy + oy));
    }

    /// <summary>
    /// Snaps a bend point to half the zone's grid: room centres and the grid lines between them (the bends of the
    /// cMUD 3 sample map all sit on that 60-unit raster of the 120 grid).
    /// </summary>
    public (int X, int Y) SnapBend(Point map)
    {
        if (!_snapToGrid) return ((int)Math.Round(map.X), (int)Math.Round(map.Y));
        var zone = Zone;
        var gx = (zone?.GridXInc > 0 ? zone.GridXInc : MapZone.DefaultRoomSize) / 2.0;
        var gy = (zone?.GridYInc > 0 ? zone.GridYInc : MapZone.DefaultRoomSize) / 2.0;
        var ox = zone?.GridXOff ?? 0;
        var oy = zone?.GridYOff ?? 0;
        return ((int)Math.Round(Math.Round((map.X - ox) / gx) * gx + ox), (int)Math.Round(Math.Round((map.Y - oy) / gy) * gy + oy));
    }

    /// <summary>The snapped offset that moves <paramref name="anchor"/>'s centre to (near) <paramref name="target"/>.</summary>
    public Vector SnappedOffset(MapRoom anchor, Point target)
    {
        var (x, y) = Snap(target);
        return new Vector(x - anchor.X, y - anchor.Y);
    }

    // ------------------------------------------------------------------ editing (all undoable through MapEditor)

    /// <summary>Adds a room at the grid point nearest to <paramref name="map"/> on the displayed level, and selects it.</summary>
    public MapRoom? CreateRoomAt(Point map)
    {
        if (!CanEdit) return null;
        var (x, y) = Snap(map);
        var room = _editor!.AddRoom(_zoneId, x, y, _level);
        Select(room.Id);
        return room;
    }

    /// <summary>
    /// Moves rooms and labels by a delta (one undo step). Returns false when nothing moved.
    /// </summary>
    public bool MoveBy(IEnumerable<int> roomIds, IEnumerable<int> labelIds, int dx, int dy)
    {
        if (!CanEdit || dx == 0 && dy == 0) return false;
        _editor!.MoveObjects(roomIds.ToList(), labelIds.ToList(), dx, dy);
        return true;
    }

    /// <summary>
    /// Drags a room to <paramref name="target"/> (map units, snapped to the grid). When the room is selected the whole
    /// selection (rooms and labels) moves with it. Returns the snapped offset applied.
    /// </summary>
    public Vector DragRoom(int roomId, Point target)
    {
        if (_database?.GetRoom(roomId) is not { } room || !CanEdit) return default;
        var offset = SnappedOffset(room, target);
        var (rooms, labels) = DragSet(roomId);
        MoveBy(rooms, labels, (int)offset.X, (int)offset.Y);
        return offset;
    }

    /// <summary>The rooms and labels that move when <paramref name="roomId"/> is dragged.</summary>
    public (IReadOnlyCollection<int> Rooms, IReadOnlyCollection<int> Labels) DragSet(int roomId) =>
        _selected.Contains(roomId) ? (_selected.ToList(), _selectedLabels.ToList()) : ([roomId], []);

    /// <summary>
    /// Links two rooms: the link leaves <paramref name="fromId"/> in <paramref name="fromDir"/> and arrives at
    /// <paramref name="toId"/> on its <paramref name="toDir"/> side; two-way unless <paramref name="twoWay"/> is false.
    /// </summary>
    public MapExit? LinkRooms(int fromId, MapDir fromDir, int toId, MapDir toDir, bool twoWay = true)
    {
        if (!CanEdit || _database?.GetRoom(fromId) is null || _database.GetRoom(toId) is null) return null;
        var (forward, _) = _editor!.LinkRooms(fromId, fromDir, toId, toDir, twoWay);
        SelectExit(forward.Id);
        return forward;
    }

    /// <summary>
    /// Links two rooms from the points where a link drag started and ended (cMUD's link tool): each end uses the edge
    /// under the point, or the direction towards the other room when the point is inside the room.
    /// </summary>
    public MapExit? LinkRoomsAt(int fromId, Point fromMap, int toId, Point toMap)
    {
        var g = Geometry;
        if (g?.GetRoom(fromId) is not { } from || g.GetRoom(toId) is not { } to || fromId == toId) return null;
        var fromDir = EdgeOrToward(from, fromMap, to);
        var toDir = EdgeOrToward(to, toMap, from);
        return LinkRooms(fromId, fromDir, toId, toDir);
    }

    private static MapDir EdgeOrToward(RoomVisual room, Point p, RoomVisual other)
    {
        var inset = Math.Min(room.Bounds.Width, room.Bounds.Height) * 0.25;
        return room.Bounds.Deflate(inset).Contains(p)
            ? DirectionFromVector(other.Bounds.Center.X - room.Bounds.Center.X, other.Bounds.Center.Y - room.Bounds.Center.Y)
            : DirectionAt(room, p);
    }

    /// <summary>Deletes a link (both halves).</summary>
    public void DeleteLink(int exitId)
    {
        if (!CanEdit) return;
        _selectedExits.Remove(exitId);
        _editor!.Unlink(exitId);
    }

    /// <summary>Makes a link one-way in the direction of <paramref name="exitId"/> (the reverse half is removed).</summary>
    public void SetOneWay(int exitId)
    {
        if (CanEdit) _editor!.MakeOneWay(exitId);
    }

    /// <summary>Makes a one-way link two-way.</summary>
    public void SetTwoWay(int exitId)
    {
        if (CanEdit) _editor!.MakeTwoWay(exitId);
    }

    /// <summary>Sets the door state of a link, on both halves (cMUD: only two-sided doors can be locked).</summary>
    public void SetDoor(int exitId, DoorKind kind)
    {
        if (!CanEdit || _database!.Exits.Get(exitId) is not { } exit) return;
        using var g = _editor!.Group(kind == DoorKind.None ? "Remove door" : "Set door");
        foreach (var e in Halves(exit)) _editor.SetDoor(e.Id, (int)kind);
    }

    /// <summary>Names the door of a link (<c>%1</c> in the open-door command), on both halves.</summary>
    public void SetDoorName(int exitId, string name)
    {
        if (!CanEdit || _database!.Exits.Get(exitId) is not { } exit) return;
        using var g = _editor!.Group("Door name");
        foreach (var e in Halves(exit))
        {
            if (e.KindId == 0 && name.Trim().Length > 0) _editor.SetProperty(e, nameof(MapExit.KindId), 1);
            _editor.SetProperty(e, nameof(MapExit.DoorName), name.Trim());
        }
    }

    private IEnumerable<MapExit> Halves(MapExit exit)
    {
        yield return exit;
        if (_database!.Exits.Get(exit.ReverseId) is { } rev && rev.FromId == exit.ToId) yield return rev;
    }

    /// <summary>Adds a text label with its top-left corner at <paramref name="map"/> on the displayed level.</summary>
    public MapLabel? AddLabel(Point map, string text)
    {
        if (!CanEdit || text.Trim().Length == 0) return null;
        var label = _editor!.AddLabel(_zoneId, (int)Math.Round(map.X), (int)Math.Round(map.Y), _level, text.Trim());
        SelectLabel(label.Id);
        return label;
    }

    /// <summary>Changes a label's text (empty text deletes the label).</summary>
    public void SetLabelText(int labelId, string text)
    {
        if (!CanEdit || _database!.Labels.Get(labelId) is not { } label) return;
        if (text.Trim().Length == 0)
        {
            _selectedLabels.Remove(labelId);
            _editor!.DeleteLabel(labelId);
        }
        else _editor!.SetProperty(label, nameof(MapLabel.Text), text.Trim());
    }

    /// <summary>Moves a label's top-left corner to <paramref name="map"/>.</summary>
    public void MoveLabelTo(int labelId, Point map)
    {
        if (!CanEdit || _database!.Labels.Get(labelId) is not { } label) return;
        MoveBy([], [labelId], (int)Math.Round(map.X) - label.X, (int)Math.Round(map.Y) - label.Y);
    }

    /// <summary>
    /// Deletes the selected rooms, links and labels (one undo step); with a bend selected, only that bend is removed.
    /// Returns false when nothing was selected.
    /// </summary>
    public bool DeleteSelection()
    {
        if (CanEdit && SelectedBend is { } bend) return RemoveBend(bend.ExitId, bend.Index);
        if (!CanEdit || _selected.Count + _selectedExits.Count + _selectedLabels.Count == 0) return false;
        var rooms = _selected.ToList();
        var exits = _selectedExits.ToList();
        var labels = _selectedLabels.ToList();
        if (rooms.Count > 0) RoomsDeleting?.Invoke(this, rooms);
        using (_editor!.Group("Delete"))
        {
            foreach (var id in exits)
                if (_database!.Exits.Get(id) is not null) _editor.Unlink(id);
            foreach (var id in labels) _editor.DeleteLabel(id);
            foreach (var id in rooms) _editor.DeleteRoom(id);
        }
        ClearSelection();
        return true;
    }

    /// <summary>Sets the fill colour of rooms (<see cref="CmudColor.None"/> = the kind's / default colour).</summary>
    public void SetRoomColor(IEnumerable<int> roomIds, CmudColor color)
    {
        if (!CanEdit) return;
        using var g = _editor!.Group("Room colour");
        foreach (var id in roomIds) _editor.SetRoomColor(id, color);
    }

    /// <summary>Sets the kind of rooms.</summary>
    public void SetRoomKind(IEnumerable<int> roomIds, int kindId)
    {
        if (!CanEdit) return;
        using var g = _editor!.Group("Room kind");
        foreach (var id in roomIds) _editor.SetRoomKind(id, kindId);
    }

    /// <summary>"Move Rooms to Zone": links to rooms left behind become zone links.</summary>
    public void MoveRoomsToZone(IEnumerable<int> roomIds, int zoneId)
    {
        if (!CanEdit || _database!.Zones.Get(zoneId) is null) return;
        _editor!.MoveRoomsToZone(roomIds.ToList(), zoneId);
        ClearSelection();
    }

    // ------------------------------------------------------------------ bends, link ends, levels

    /// <summary>
    /// Adds a bend to a link at <paramref name="map"/> (snapped, see <see cref="SnapBend"/>), in the segment nearest to it,
    /// and selects it. Returns the bend's index in the drawn exit's <see cref="MapExit.Bends"/>, or -1.
    /// </summary>
    public int AddBendAt(int exitId, Point map)
    {
        if (!CanEdit || LinkVisualOf(exitId) is not { } link) return -1;
        var segment = 0;
        var best = double.MaxValue;
        for (var i = 0; i + 1 < link.Points.Length; i++)
        {
            var d = DistanceToSegment(map, link.Points[i], link.Points[i + 1]);
            if (d >= best) continue;
            best = d;
            segment = i;
        }
        var (x, y) = SnapBend(map);
        var drawn = link.Exit.Id;
        var index = _editor!.AddBend(drawn, segment, x, y);
        if (index >= 0) SelectBend(drawn, index);
        return index;
    }

    /// <summary>Moves a bend (index in <paramref name="exitId"/>'s <see cref="MapExit.Bends"/>) to <paramref name="map"/>, snapped.</summary>
    public bool MoveBend(int exitId, int index, Point map)
    {
        if (!CanEdit) return false;
        var (x, y) = SnapBend(map);
        var moved = _editor!.MoveBend(exitId, index, x, y);
        if (moved && _selectedExits.Contains(exitId)) _selectedBend = (exitId, index);
        return moved;
    }

    /// <summary>Removes a bend (index in <paramref name="exitId"/>'s <see cref="MapExit.Bends"/>).</summary>
    public bool RemoveBend(int exitId, int index)
    {
        if (!CanEdit) return false;
        _selectedBend = null;
        return _editor!.RemoveBend(exitId, index);
    }

    /// <summary>Removes every bend of a link ("Straighten Link").</summary>
    public bool StraightenLink(int exitId)
    {
        if (!CanEdit) return false;
        _selectedBend = null;
        return _editor!.StraightenLink(exitId);
    }

    /// <summary>
    /// Drops an end of a link on a room (dragging the end handle of a selected link): the end at the drawn exit's
    /// <c>ToID</c> when <paramref name="atTarget"/>, else at its <c>FromID</c>, moves to <paramref name="roomId"/>. It
    /// attaches on the edge under <paramref name="map"/>, or keeps its side when dropped inside the room. False (nothing
    /// changes) when dropped on the room at the link's other end or where it already is.
    /// </summary>
    public bool MoveLinkEndTo(int exitId, bool atTarget, int roomId, Point map)
    {
        if (!CanEdit || _database!.Exits.Get(exitId) is not { } exit || Geometry?.GetRoom(roomId) is not { } room) return false;
        var inset = Math.Min(room.Bounds.Width, room.Bounds.Height) * 0.25;
        MapDir? side = room.Bounds.Deflate(inset).Contains(map) ? null : DirectionAt(room, map);
        if (!_editor!.MoveLinkEnd(exitId, atTarget ? exit.ToId : exit.FromId, roomId, side)) return false;
        SelectExit(exitId);
        return true;
    }

    /// <summary>
    /// Moves rooms and labels to another level, shifted by <paramref name="dx"/>/<paramref name="dy"/> map units (the
    /// Move dialog; one undo step), and shows that level with them still selected.
    /// </summary>
    public void MoveToLevel(IEnumerable<int> roomIds, IEnumerable<int> labelIds, int level, int dx = 0, int dy = 0)
    {
        if (!CanEdit) return;
        _editor!.MoveObjectsToLevel(roomIds.ToList(), labelIds.ToList(), level, dx, dy);
        Level = level;
    }

    /// <summary>Undoes the last map edit (Cmd+Z).</summary>
    public bool Undo() => _editor?.Undo() ?? false;

    /// <summary>Redoes the last undone map edit (Shift+Cmd+Z).</summary>
    public bool Redo() => _editor?.Redo() ?? false;
}
