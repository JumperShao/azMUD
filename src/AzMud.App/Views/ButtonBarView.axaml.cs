using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AzMud.App.Views;

/// <summary>
/// A button bar (a dock tool, or fixed on the output's edge), or the buttons floating over the output. A click on a bar
/// gauge runs its command. With the buttons unlocked (Layout › Lock Buttons off) a button is dragged instead of clicked:
/// a copy of it follows the mouse, and dropping it on one of the session's bars, or over the output, gives the button
/// that place (<see cref="ButtonBarViewModel.RequestMove"/>, saved in the setting); Esc, or a drop anywhere else, leaves
/// it where it was.
/// </summary>
public partial class ButtonBarView : UserControl
{
    private const double DragThreshold = 4;

    private ButtonBarItemViewModel? _pressed;
    private Control? _pressedContainer;
    private Point _pressPoint;
    private Point _grab;
    private bool _dragging;
    private Border? _ghost;
    private OverlayLayer? _overlay;
    private TopLevel? _dragTop;
    private IPointer? _pointer;

    public ButtonBarView()
    {
        InitializeComponent();
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left && (e.Source as Control)?.DataContext is ButtonBarGaugeViewModel { Gauge.HasCommand: true } bar)
            {
                bar.Gauge.ClickCommand.Execute(null);
                e.Handled = true;
            }
        }, handledEventsToo: false);
        AddHandler(PointerPressedEvent, OnDragPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnDragMoved, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnDragReleased, RoutingStrategies.Tunnel);
        AddHandler(PointerCaptureLostEvent, (_, _) => EndDrag());
    }

    private ButtonBarViewModel? Bar => DataContext as ButtonBarViewModel;

    /// <summary>Where the bar's buttons with Auto Position off are placed: Left and Top are from its top left.</summary>
    internal Control PositionSurface => PositionedItems;

    // ------------------------------------------------------------------ dragging (unlocked)

    private void OnDragPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Bar is not { IsUnlocked: true } || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        // The button under the press; or, on the bar's background, the button whose box holds it (a button without a
        // colour of its own takes the mouse on its caption only).
        var (found, box) = ItemAt(e.Source as Visual);
        if (found is null) (found, box) = ItemUnder(e);
        if (found is not { } item || box is not { } container || TopLevel.GetTopLevel(this) is not { } top) return;
        _pressed = item;
        _pressedContainer = container;
        _dragTop = top;
        _pressPoint = e.GetPosition(top);
        _grab = e.GetPosition(container);
        _pointer = e.Pointer;
        e.Pointer.Capture(this);
        e.Handled = true; // unlocked, a button is moved, not clicked
    }

    private void OnDragMoved(object? sender, PointerEventArgs e)
    {
        if (_pressed is null || _dragTop is not { } top) return;
        var point = e.GetPosition(top);
        if (!_dragging)
        {
            if (Math.Abs(point.X - _pressPoint.X) < DragThreshold && Math.Abs(point.Y - _pressPoint.Y) < DragThreshold) return;
            _dragging = true;
            ShowGhost(top);
            top.AddHandler(KeyDownEvent, OnDragKeyDown, RoutingStrategies.Tunnel);
        }
        MoveGhost(point);
        e.Handled = true;
    }

    private void OnDragReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressed is null) return;
        if (_dragging && _dragTop is { } top) Drop(_pressed, e.GetPosition(top), top);
        e.Handled = true;
        EndDrag();
    }

    private void OnDragKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        EndDrag();
    }

    /// <summary>
    /// Gives <paramref name="item"/> the place under <paramref name="point"/> (in <paramref name="top"/>'s coordinates): a
    /// bar of the same session there, else the output's floating buttons; nothing when the point is on neither.
    /// </summary>
    internal bool Drop(ButtonBarItemViewModel item, Point point, TopLevel top)
    {
        if (Bar is not { } source) return false;
        var target = top.GetVisualDescendants().OfType<ButtonBarView>()
            .Where(v => v.IsEffectivelyVisible && v.Bar is { } b && ReferenceEquals(b.Owner, source.Owner) && v.Contains(point, top))
            .OrderBy(v => v.Bar!.IsFloating ? 1 : 0)
            .FirstOrDefault();
        if (target?.Bar is not { } bar || top.TranslatePoint(point, target.PositionSurface) is not { } local) return false;
        var size = _pressedContainer?.Bounds.Size ?? default;
        var left = local.X - _grab.X;
        var topEdge = local.Y - _grab.Y;
        if (bar.IsFloating)
        {
            // Over the output: kept inside it.
            left = Math.Min(left, target.PositionSurface.Bounds.Width - size.Width);
            topEdge = Math.Min(topEdge, target.PositionSurface.Bounds.Height - size.Height);
        }
        source.RequestMove(item, bar, Math.Max(0, Math.Round(left)), Math.Max(0, Math.Round(topEdge)));
        return true;
    }

    private bool Contains(Point point, TopLevel top) =>
        top.TranslatePoint(point, this) is { } p && p.X >= 0 && p.Y >= 0 && p.X <= Bounds.Width && p.Y <= Bounds.Height;

    private void EndDrag()
    {
        if (_ghost is not null) _overlay?.Children.Remove(_ghost);
        _dragTop?.RemoveHandler(KeyDownEvent, OnDragKeyDown);
        _ghost = null;
        _overlay = null;
        var pointer = _pointer;
        _pointer = null;
        _pressed = null;
        _pressedContainer = null;
        _dragging = false;
        _dragTop = null;
        if (pointer?.Captured == this) pointer.Capture(null);
    }

    /// <summary>A picture of the button that follows the mouse (on the window's overlay layer).</summary>
    private void ShowGhost(TopLevel top)
    {
        if (_pressedContainer is not { } container || OverlayLayer.GetOverlayLayer(top) is not { } overlay) return;
        _overlay = overlay;
        _ghost = new Border
        {
            Width = container.Bounds.Width, Height = container.Bounds.Height,
            Background = new VisualBrush(container) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top },
        };
        _ghost.Classes.Add("buttonDragGhost");
        overlay.Children.Add(_ghost);
    }

    private void MoveGhost(Point point)
    {
        if (_ghost is null || _dragTop is not { } top || _overlay is null || top.TranslatePoint(point, _overlay) is not { } p) return;
        Canvas.SetLeft(_ghost, p.X - _grab.X);
        Canvas.SetTop(_ghost, p.Y - _grab.Y);
    }

    /// <summary>The button under <paramref name="source"/> and its item container (the control the bar placed).</summary>
    private static (ButtonBarItemViewModel? Item, Control? Container) ItemAt(Visual? source)
    {
        for (var v = source; v is not null; v = v.GetVisualParent())
            if (v is Control { DataContext: ButtonBarItemViewModel item } c && (c.GetVisualParent() as Control)?.DataContext != item)
                return (item, c);
        return (null, null);
    }

    private (ButtonBarItemViewModel? Item, Control? Container) ItemUnder(PointerEventArgs e)
    {
        foreach (var c in this.GetVisualDescendants().OfType<Control>())
        {
            if (c.DataContext is not ButtonBarItemViewModel item || (c.GetVisualParent() as Control)?.DataContext == item || !c.IsEffectivelyVisible) continue;
            var p = e.GetPosition(c);
            if (p.X >= 0 && p.Y >= 0 && p.X < c.Bounds.Width && p.Y < c.Bounds.Height) return (item, c);
        }
        return (null, null);
    }
}
