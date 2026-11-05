using System.Collections.Specialized;
using AzMud.App.Docking;
using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AzMud.App.Views;

/// <summary>
/// The sessions' views and their windows: every session has one <see cref="SessionView"/>, made here, in the main window
/// while it is a tab there and in its own <see cref="SessionWindow"/> while it is torn off; the same view moves between
/// them (its scrollback position, command line, dock layout and floating panels go with it). Tabs are torn off by dragging
/// them off the tab strip or double-clicking them (cMUD undocks a window on a double-click on its caption), and a session
/// window's caption dropped on the tab strip merges it back.
/// </summary>
public partial class MainWindow
{
    private readonly Dictionary<SessionViewModel, SessionView> _views = [];
    private readonly Dictionary<SessionViewModel, SessionWindow> _sessionWindows = [];
    private MainWindowViewModel? _viewsOf;

    /// <summary>How far (DIPs) a tab must be dragged beyond the tab strip to be torn off.</summary>
    private const double TearOffDistance = 24;

    /// <summary>The main window of <paramref name="window"/>: itself, or a session window's.</summary>
    internal static MainWindow? Of(Window? window) => window as MainWindow ?? (window as SessionWindow)?.Main;

    /// <summary>The sessions' own windows (tests, the screenshot tour).</summary>
    public IReadOnlyCollection<SessionWindow> SessionWindows => _sessionWindows.Values;

    /// <summary>The window of <paramref name="session"/> when it is torn off, else null.</summary>
    public SessionWindow? SessionWindowOf(SessionViewModel session) => _sessionWindows.GetValueOrDefault(session);

    /// <summary>The view of <paramref name="session"/>, wherever it is.</summary>
    public SessionView? ViewOf(SessionViewModel? session) => session is not null ? _views.GetValueOrDefault(session) : null;

    /// <summary>The session window of the active session when it is torn off (dialogs are owned by it), else null.</summary>
    internal Window? ActiveSessionWindow => ViewModel is { } vm ? SessionWindowOf(vm.Active) : null;

    /// <summary>The window <paramref name="session"/>'s view is in: its own, or this one.</summary>
    private Window WindowOf(SessionViewModel session) => (Window?)SessionWindowOf(session) ?? this;

    private void AttachViews(MainWindowViewModel? vm)
    {
        if (_viewsOf is { } old)
        {
            old.Sessions.CollectionChanged -= OnSessionsChanged;
            old.SessionPlacementChanged -= OnSessionPlacementChanged;
            foreach (var session in _views.Keys.ToList()) RemoveView(session);
        }
        _viewsOf = vm;
        if (vm is null) return;
        vm.Sessions.CollectionChanged += OnSessionsChanged;
        vm.SessionPlacementChanged += OnSessionPlacementChanged;
        SyncViews();
    }

    private void OnSessionsChanged(object? sender, NotifyCollectionChangedEventArgs e) => SyncViews();

    /// <summary>A view for each session, placed where the session is; the views of closed sessions go.</summary>
    private void SyncViews()
    {
        if (_viewsOf is not { } vm) return;
        foreach (var session in _views.Keys.Where(s => !vm.Sessions.Contains(s)).ToList()) RemoveView(session);
        foreach (var session in vm.Sessions)
            if (!_views.ContainsKey(session))
            {
                var view = new SessionView { DataContext = session }; // visible while the session IsShown
                _views[session] = view;
                Place(session);
            }
    }

    private void RemoveView(SessionViewModel session)
    {
        if (!_views.Remove(session, out var view)) return;
        Detach(view);
        view.DataContext = null;
        if (_sessionWindows.Remove(session, out var window)) window.CloseForGood();
    }

    private void OnSessionPlacementChanged(object? sender, SessionViewModel session) => Place(session);

    /// <summary>Puts the session's view in its own window (made and shown the first time) or back in this one.</summary>
    private void Place(SessionViewModel session)
    {
        if (!_views.TryGetValue(session, out var view) || ViewModel is not { } vm) return;
        if (session.IsDetached)
        {
            if (!_sessionWindows.TryGetValue(session, out var window))
            {
                Detach(view);
                window = new SessionWindow(this, vm, session);
                _sessionWindows[session] = window;
                PlaceNew(window, session);
                window.Host(view);
                window.Show();
            }
        }
        else
        {
            if (_sessionWindows.Remove(session, out var window))
            {
                window.Release();
                window.CloseForGood();
            }
            if (!ReferenceEquals(view.Parent, SessionsHost))
            {
                Detach(view);
                SessionsHost.Children.Add(view);
            }
        }
    }

    private static void Detach(SessionView view)
    {
        switch (view.Parent)
        {
            case Panel panel:
                panel.Children.Remove(view);
                break;
            case Decorator decorator:
                decorator.Child = null;
                break;
        }
    }

    /// <summary>A new session window: where it was last (the saved layout, or where it last closed), else beside this window, as large as the session area.</summary>
    private void PlaceNew(SessionWindow window, SessionViewModel session)
    {
        var bounds = session.OwnWindowBounds;
        var width = bounds is { HasSize: true } ? bounds.Width : Math.Max(window.MinWidth, SessionsHost.Bounds.Width > 0 ? SessionsHost.Bounds.Width : 900);
        var height = bounds is { HasSize: true } ? bounds.Height : Math.Max(window.MinHeight, SessionsHost.Bounds.Height > 0 ? SessionsHost.Bounds.Height + 60 : 640);
        window.Width = width;
        window.Height = height;
        PixelPoint position;
        if (bounds is { HasPosition: true }) position = new PixelPoint((int)bounds.X, (int)bounds.Y);
        else
        {
            var offset = (int)(40 * RenderScaling);
            position = new PixelPoint(Position.X + offset, Position.Y + offset);
        }
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Position = WindowPlacementOnScreen(position, width);
        if (session.OwnWindowMaximized) window.WindowState = WindowState.Maximized;
        session.OwnWindowBounds = new WindowBounds { X = window.Position.X, Y = window.Position.Y, Width = width, Height = height };
    }

    /// <summary>A position whose title bar is on a screen (a saved one may be on a monitor that is gone): else beside this window.</summary>
    private PixelPoint WindowPlacementOnScreen(PixelPoint position, double width)
    {
        var screens = Screens?.All;
        if (screens is not { Count: > 0 }) return position; // headless: nothing to check against
        var probe = new PixelPoint(position.X + (int)Math.Max(40, width * RenderScaling / 2), position.Y + (int)(10 * RenderScaling));
        if (screens.Any(s => s.WorkingArea.Contains(probe))) return position;
        var offset = (int)(40 * RenderScaling);
        return new PixelPoint(Position.X + offset, Position.Y + offset);
    }

    /// <summary>Closes the sessions' own windows (this window is closing: the app quits).</summary>
    private void CloseSessionWindows()
    {
        foreach (var window in _sessionWindows.Values.ToList())
        {
            window.Release();
            window.CloseForGood();
        }
        _sessionWindows.Clear();
    }

    // ------------------------------------------------------------------ the active session follows the windows

    /// <summary>This window activated: the session it shows is the active one (the menus act on it).</summary>
    private void OnMainActivated()
    {
        if (ViewModel is { } vm && !ReferenceEquals(vm.Active, vm.MainTab)) vm.Activate(vm.MainTab);
        FocusTypingTarget();
    }

    /// <summary>
    /// The active session changed (a tab clicked, Ctrl+Tab, the Window menu, <c>name:command</c>): its window comes to the
    /// front, unless one of its windows (its own, or one of its floating panels) is the active one already.
    /// </summary>
    private void BringActiveSessionForward()
    {
        if (ViewModel is not { } vm || !_views.ContainsKey(vm.Active)) return;
        var session = vm.Active;
        var window = WindowOf(session);
        if (window.IsActive || !window.IsVisible) return;
        if (ViewOf(session)?.FloatingWindows.Any(w => w.IsActive) == true) return;
        // Only while azMUD is the active application: a script switching sessions does not pull azMUD in front.
        if (!IsAnyWindowActive()) return;
        window.Activate();
    }

    private bool IsAnyWindowActive() =>
        IsActive || _sessionWindows.Values.Any(w => w.IsActive) || OwnedWindows.Any(w => w.IsActive)
        || ToolHostWindow.Open.Any(w => w.IsActive) || _sessionWindows.Values.Any(w => w.OwnedWindows.Any(o => o.IsActive));

    // ------------------------------------------------------------------ tearing tabs off, and merging them back

    private SessionViewModel? _dragTab;
    private Point _dragFrom;
    private Button? _dragButton;

    private void AttachTabDragging()
    {
        SessionTabs.AddHandler(PointerPressedEvent, OnTabPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        SessionTabs.AddHandler(PointerMovedEvent, OnTabMoved, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        SessionTabs.AddHandler(PointerReleasedEvent, OnTabReleased, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        SessionTabs.AddHandler(PointerCaptureLostEvent, (_, _) => EndTabDrag(), RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>The tab under <paramref name="source"/> (not its × button), or null.</summary>
    private static (Button Tab, SessionViewModel Session)? TabAt(object? source)
    {
        if (source is not Visual visual) return null;
        var buttons = visual.GetSelfAndVisualAncestors().OfType<Button>().ToList();
        if (buttons.FirstOrDefault() is { } first && first.Classes.Contains("tabClose")) return null;
        return buttons.FirstOrDefault(b => b.Classes.Contains("sessionTab")) is { DataContext: SessionViewModel session } tab ? (tab, session) : null;
    }

    private void OnTabPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || TabAt(e.Source) is not var (tab, session)) return;
        // cMUD: a double-click on a window's caption undocks it.
        if (e.ClickCount == 2)
        {
            if (ViewModel?.MoveToOwnWindow(session) == true) e.Handled = true;
            return;
        }
        _dragTab = session;
        _dragButton = tab;
        _dragFrom = e.GetPosition(this);
    }

    /// <summary>The point is far enough off the tab strip (above or below it, or out of the window) to tear the tab off.</summary>
    private bool IsOffTabStrip(Point point)
    {
        var strip = SessionTabsBar.TranslatePoint(default, this) is { } at ? new Rect(at, SessionTabsBar.Bounds.Size) : SessionTabsBar.Bounds;
        return point.Y < strip.Top - TearOffDistance || point.Y > strip.Bottom + TearOffDistance
               || point.X < -TearOffDistance || point.X > Bounds.Width + TearOffDistance;
    }

    private void OnTabMoved(object? sender, PointerEventArgs e)
    {
        if (_dragTab is null || _dragButton is null) return;
        var off = IsOffTabStrip(e.GetPosition(this)) && ViewModel?.CanMoveToNewWindow(_dragTab) == true;
        _dragButton.Classes.Set("dragging", off);
    }

    private void OnTabReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragTab is not { } session) return;
        var at = e.GetPosition(this);
        var moved = Math.Abs(at.X - _dragFrom.X) + Math.Abs(at.Y - _dragFrom.Y) > 4;
        EndTabDrag();
        if (!moved || !IsOffTabStrip(at)) return;
        if (TearOff(session, this.PointToScreen(at))) e.Handled = true;
    }

    private void EndTabDrag()
    {
        _dragButton?.Classes.Set("dragging", false);
        _dragTab = null;
        _dragButton = null;
    }

    /// <summary>Tears <paramref name="session"/>'s tab off into a window of its own, its caption under <paramref name="screenPoint"/>.</summary>
    internal bool TearOff(SessionViewModel session, PixelPoint screenPoint)
    {
        if (ViewModel is not { } vm || !vm.CanMoveToNewWindow(session)) return false;
        var scale = RenderScaling;
        var width = SessionsHost.Bounds.Width > 0 ? SessionsHost.Bounds.Width : 900;
        var height = SessionsHost.Bounds.Height > 0 ? SessionsHost.Bounds.Height + 60 : 640;
        var bounds = new WindowBounds
        {
            X = screenPoint.X - (int)(90 * scale), Y = screenPoint.Y - (int)(16 * scale), Width = width, Height = height,
        };
        return vm.MoveToOwnWindow(session, bounds);
    }

    /// <summary>A screen point is over this window's tab strip (a session window's caption dropped there merges it).</summary>
    internal bool IsOverTabStrip(PixelPoint screenPoint)
    {
        if (!IsVisible) return false;
        var point = this.PointToClient(screenPoint);
        var strip = SessionTabsBar.TranslatePoint(default, this) is { } at ? new Rect(at, SessionTabsBar.Bounds.Size) : SessionTabsBar.Bounds;
        // The toolbar above it counts too (on macOS the tabs are just under the title bar).
        return point.X >= 0 && point.X <= Bounds.Width && point.Y >= 0 && point.Y <= strip.Bottom + 8;
    }

    /// <summary>A session window's caption is being dragged over the tab strip (or not): the strip shows it is a drop target.</summary>
    internal void ShowTabStripDropTarget(bool show) => SessionTabsBar.Classes.Set("dropTarget", show);
}
