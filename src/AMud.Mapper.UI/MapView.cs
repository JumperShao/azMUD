using AMud.Mapper.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.Media;

namespace AMud.Mapper.UI;

/// <summary>Event data for room interactions on a <see cref="MapView"/>.</summary>
public sealed class MapRoomEventArgs(MapRoom room, Point position, KeyModifiers modifiers) : EventArgs
{
    public MapRoom Room { get; } = room;

    /// <summary>Pointer position in view coordinates (for placing a context menu).</summary>
    public Point Position { get; } = position;

    public KeyModifiers Modifiers { get; } = modifiers;
}

/// <summary>Event data for a right-click on the map (room may be null for empty space).</summary>
public sealed class MapContextEventArgs(MapRoom? room, Point position, Point mapPosition) : EventArgs
{
    public MapRoom? Room { get; } = room;
    public Point Position { get; } = position;

    /// <summary>Map coordinates under the pointer (for "add room here").</summary>
    public Point MapPosition { get; } = mapPosition;
}

/// <summary>
/// An Avalonia control that draws a cMUD map (one zone and level of a <see cref="MapViewModel"/>) the way cMUD does,
/// with pan (drag), zoom (wheel / pinch / trackpad magnify), level switching (PageUp/PageDown), hover tooltips,
/// selection, double-click to walk and right-click for a context menu.
/// </summary>
public sealed class MapView : Control
{
    public static readonly StyledProperty<MapViewModel?> ViewModelProperty =
        AvaloniaProperty.Register<MapView, MapViewModel?>(nameof(ViewModel));

    /// <summary>Allow dragging rooms to move them (map editing); off = dragging always pans.</summary>
    public static readonly StyledProperty<bool> AllowRoomDragProperty =
        AvaloniaProperty.Register<MapView, bool>(nameof(AllowRoomDrag));

    private readonly MapRenderer _renderer = new();
    private Point? _dragStart;
    private Point _lastPointer;
    private bool _dragging;
    private MapRoom? _dragRoom;
    private Vector _dragRoomOffset;
    private double _pinchStartScale;

    static MapView()
    {
        ClipToBoundsProperty.OverrideDefaultValue<MapView>(true);
        FocusableProperty.OverrideDefaultValue<MapView>(true);
        AffectsRender<MapView>(ViewModelProperty);
    }

    public MapView()
    {
        GestureRecognizers.Add(new PinchGestureRecognizer());
        AddHandler(PinchEvent, OnPinch);
        AddHandler(PinchEndedEvent, (_, _) => _pinchStartScale = 0);
        AddHandler(PointerTouchPadGestureMagnifyEvent, OnMagnify);
    }

    public MapViewModel? ViewModel
    {
        get => GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public bool AllowRoomDrag
    {
        get => GetValue(AllowRoomDragProperty);
        set => SetValue(AllowRoomDragProperty, value);
    }

    /// <summary>A room was clicked (selected).</summary>
    public event EventHandler<MapRoomEventArgs>? RoomClicked;

    /// <summary>A room was double-clicked: the App should walk there (cMUD's double-click speedwalk).</summary>
    public event EventHandler<MapRoomEventArgs>? WalkToRequested;

    /// <summary>Right-click: show a context menu.</summary>
    public event EventHandler<MapContextEventArgs>? MapContextRequested;

    /// <summary>A zone-link stub was double-clicked; the view switched to that zone.</summary>
    public event EventHandler<int>? ZoneLinkActivated;

    /// <summary>A room was dragged to a new position (map units, snapped to the zone grid). The App applies it via the editor.</summary>
    public event EventHandler<(MapRoom Room, int X, int Y)>? RoomDragged;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ViewModelProperty) return;
        if (change.OldValue is MapViewModel old) old.Invalidated -= OnInvalidated;
        if (change.NewValue is MapViewModel vm) vm.Invalidated += OnInvalidated;
    }

    private void OnInvalidated(object? sender, EventArgs e) => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        var state = ViewModel?.State(size);
        if (state is null)
        {
            context.FillRectangle(Brushes.White, new Rect(size));
            return;
        }
        _renderer.Render(context, state, size);
    }

    // ------------------------------------------------------------------ input

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var vm = ViewModel;
        if (vm is null) return;
        var p = e.GetPosition(this);
        var point = e.GetCurrentPoint(this);
        var room = vm.HitTestRoom(p, Bounds.Size);

        if (point.Properties.IsRightButtonPressed)
        {
            var map = vm.State(Bounds.Size) is { } s ? MapRenderer.ToMap(p, s, Bounds.Size) : default;
            MapContextRequested?.Invoke(this, new MapContextEventArgs(room, p, map));
            e.Handled = true;
            return;
        }
        if (!point.Properties.IsLeftButtonPressed && !point.Properties.IsMiddleButtonPressed) return;

        if (e.ClickCount >= 2 && point.Properties.IsLeftButtonPressed)
        {
            if (room is not null) WalkToRequested?.Invoke(this, new MapRoomEventArgs(room, p, e.KeyModifiers));
            else if (vm.HitTestZoneLink(p, Bounds.Size) is { TargetZoneId: { } zone })
            {
                vm.ShowZone(zone);
                ZoneLinkActivated?.Invoke(this, zone);
            }
            e.Handled = true;
            return;
        }

        _dragStart = p;
        _lastPointer = p;
        _dragging = false;
        _dragRoom = AllowRoomDrag && point.Properties.IsLeftButtonPressed ? room : null;
        if (_dragRoom is not null && vm.Geometry?.GetRoom(_dragRoom.Id) is { } rv && vm.State(Bounds.Size) is { } st)
        {
            var m = MapRenderer.ToMap(p, st, Bounds.Size);
            _dragRoomOffset = new Vector(rv.Bounds.Center.X - m.X, rv.Bounds.Center.Y - m.Y);
        }
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var vm = ViewModel;
        if (vm is null) return;
        var p = e.GetPosition(this);
        if (_dragStart is { } start)
        {
            if (!_dragging && Math.Abs(p.X - start.X) + Math.Abs(p.Y - start.Y) > 4) _dragging = true;
            if (_dragging && _dragRoom is null) vm.PanBy(new Vector(p.X - _lastPointer.X, p.Y - _lastPointer.Y));
            _lastPointer = p;
            if (_dragging && _dragRoom is not null) InvalidateVisual();
            return;
        }
        var room = vm.HitTestRoom(p, Bounds.Size);
        var id = room?.Id ?? -1;
        if (id != vm.HoverRoomId)
        {
            vm.HoverRoomId = id;
            ToolTip.SetTip(this, room is null ? null : Describe(room, vm.Database));
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var vm = ViewModel;
        var p = e.GetPosition(this);
        if (vm is not null && _dragStart is not null)
        {
            if (!_dragging && e.InitialPressMouseButton == MouseButton.Left)
            {
                var room = vm.HitTestRoom(p, Bounds.Size);
                vm.Select(room?.Id ?? -1, toggle: (e.KeyModifiers & KeyModifiers.Shift) != 0);
                if (room is not null) RoomClicked?.Invoke(this, new MapRoomEventArgs(room, p, e.KeyModifiers));
            }
            else if (_dragging && _dragRoom is not null && vm.State(Bounds.Size) is { } s)
            {
                var target = MapRenderer.ToMap(p, s, Bounds.Size) + _dragRoomOffset;
                var zone = vm.Zone;
                var gx = zone?.GridXInc > 0 ? zone.GridXInc : 120;
                var gy = zone?.GridYInc > 0 ? zone.GridYInc : 120;
                var x = (int)(Math.Round(target.X / gx) * gx);
                var y = (int)(Math.Round(target.Y / gy) * gy);
                RoomDragged?.Invoke(this, (_dragRoom, x, y));
            }
        }
        _dragStart = null;
        _dragging = false;
        _dragRoom = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (ViewModel is { } vm) vm.HoverRoomId = -1;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var vm = ViewModel;
        if (vm is null) return;
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0 || Math.Abs(e.Delta.X) < 0.01)
            vm.ZoomAt(Math.Pow(1.15, e.Delta.Y), e.GetPosition(this), Bounds.Size);
        else
            vm.PanBy(new Vector(e.Delta.X * 40, e.Delta.Y * 40));
        e.Handled = true;
    }

    private void OnPinch(object? sender, PinchEventArgs e)
    {
        var vm = ViewModel;
        if (vm is null) return;
        if (_pinchStartScale <= 0) _pinchStartScale = vm.Scale;
        var anchor = e.ScaleOrigin;
        var target = _pinchStartScale * e.Scale;
        vm.ZoomAt(target / vm.Scale, new Point(anchor.X * Bounds.Width, anchor.Y * Bounds.Height), Bounds.Size);
        e.Handled = true;
    }

    private void OnMagnify(object? sender, PointerDeltaEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        vm.ZoomAt(1 + e.Delta.X, e.GetPosition(this), Bounds.Size);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var vm = ViewModel;
        if (vm is null) return;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        switch (e.Key)
        {
            case Key.PageUp: vm.LevelUp(); break;
            case Key.PageDown: vm.LevelDown(); break;
            case Key.Add or Key.OemPlus: vm.ZoomAt(1.25, center, Bounds.Size); break;
            case Key.Subtract or Key.OemMinus: vm.ZoomAt(0.8, center, Bounds.Size); break;
            case Key.Home: vm.CenterOnCurrentRoom(); break;
            case Key.Left: vm.PanBy(new Vector(60, 0)); break;
            case Key.Right: vm.PanBy(new Vector(-60, 0)); break;
            case Key.Up: vm.PanBy(new Vector(0, 60)); break;
            case Key.Down: vm.PanBy(new Vector(0, -60)); break;
            default: return;
        }
        e.Handled = true;
    }

    /// <summary>Tooltip text for a room: name, key and vnum (and short name / zone).</summary>
    public static string Describe(MapRoom room, MapDatabase? db)
    {
        var zone = db?.Zones.Get(room.ZoneId)?.Name;
        var name = room.Name.Length > 0 ? room.Name : "(unnamed room)";
        var id = room.ShortName.Length > 0 ? $" [{room.ShortName}]" : "";
        return $"{name}{id}\nKey {room.Id}, vnum {room.Vnum}" + (zone is null ? "" : $"\n{zone}");
    }
}
