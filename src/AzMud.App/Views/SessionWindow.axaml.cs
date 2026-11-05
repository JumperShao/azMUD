using AzMud.App.Docking;
using AzMud.App.Output;
using AzMud.App.Services;
using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AzMud.App.Views;

/// <summary>
/// A session in a window of its own (cMUD's floating session window): a tab torn off the main window. It shows the
/// session's view (<see cref="SessionView"/>: the output, the command line and its dock layout; its floating panels are
/// owned by this window), its caption and its status bar, and has the app's menu bar, which acts on this session while
/// this window is the active one (activating it makes the session <see cref="MainWindowViewModel.Active"/>). Keys typed
/// here go to its macros and command line as in the main window.
/// </summary>
/// <remarks>
/// Its caption (the session's tab) dragged onto the main window's tab strip, double-clicked, or its Merge button puts the
/// session back into the main window; the window's close button closes the session, as a tab's ×. Where it is (and whether
/// it is maximised) is kept with the session (<see cref="SessionViewModel.OwnWindowBounds"/>) and saved in its layout. It is
/// not owned by the main window, so either can be in front; it closes when the main window does. Window › Stay on Top and
/// Transparency are the main window's only.
/// </remarks>
public partial class SessionWindow : Window, IEditActions
{
    private bool _closing;

    /// <summary>For the designer only.</summary>
    public SessionWindow()
    {
        InitializeComponent();
        Main = null!;
        Shell = null!;
        Session = null!;
    }

    public SessionWindow(MainWindow main, MainWindowViewModel shell, SessionViewModel session)
    {
        InitializeComponent();
        Main = main;
        Shell = shell;
        Session = session;
        DataContext = session;
        StatusBar.DataContext = session;
        Icon = main.Icon;
        if (PlatformInfo.IsMacOS)
        {
            Classes.Add("mac");
            CaptionBar.PointerPressed += OnCaptionBarPressed;
        }
        AddHandler(KeyDownEvent, (_, e) => Main.RouteSessionKey(e, this), RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, (_, e) => Main.RouteSessionText(e, this), RoutingStrategies.Tunnel);
        Activated += (_, _) =>
        {
            if (!ReferenceEquals(Shell.Active, Session)) Shell.Activate(Session);
            Main.FocusSessionTypingTarget(Session);
        };
        PositionChanged += (_, _) => RememberBounds();
        SizeChanged += (_, _) => RememberBounds();
        CaptionTab.AddHandler(PointerPressedEvent, OnCaptionPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        CaptionTab.AddHandler(PointerMovedEvent, OnCaptionMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        CaptionTab.AddHandler(PointerReleasedEvent, OnCaptionReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        CaptionTab.AddHandler(PointerCaptureLostEvent, (_, _) => EndCaptionDrag(), RoutingStrategies.Bubble, handledEventsToo: true);
        NativeMenu.SetMenu(this, MainMenu.BuildWindowMenu(shell, this, this));
        FocusedPaneMenuBar.Attach(this); // macOS: the docked package editor's menus while it has the keyboard
    }

    /// <summary>The main window.</summary>
    public MainWindow Main { get; }

    public MainWindowViewModel Shell { get; }

    /// <summary>The session this window shows.</summary>
    public SessionViewModel Session { get; }

    /// <summary>The session's view, while it is here.</summary>
    public SessionView? View => ViewHost.Child as SessionView;

    /// <summary>The caption (the session's tab).</summary>
    public Button Caption => CaptionTab;

    /// <summary>Shows <paramref name="view"/> (the session's view, moved here from the main window).</summary>
    internal void Host(SessionView view) => ViewHost.Child = view;

    /// <summary>Gives the session's view up (it goes back to the main window, or the session closed).</summary>
    internal void Release()
    {
        RememberBounds();
        ViewHost.Child = null;
    }

    /// <summary>Closes the window without closing the session (merged back, closed, or the app quits).</summary>
    internal void CloseForGood()
    {
        _closing = true;
        Close();
    }

    /// <summary>The window's close button closes the session (its tab's ×); the app quitting closes the window only.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closing || e.Cancel || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return;
        e.Cancel = true;
        Shell.CloseSessionCommand.Execute(Session);
    }

    /// <summary>Keeps the window's place with the session, for its layout and the next time it is torn off.</summary>
    private void RememberBounds()
    {
        if (!IsVisible) return;
        Session.OwnWindowMaximized = WindowState == WindowState.Maximized;
        if (WindowState != WindowState.Normal) return;
        Session.OwnWindowBounds = new WindowBounds
        {
            X = Position.X, Y = Position.Y, Width = double.IsFinite(Width) ? Width : Bounds.Width, Height = double.IsFinite(Height) ? Height : Bounds.Height,
        };
    }

    // ------------------------------------------------------------------ the caption: moving the window, merging it back

    private Point? _captionFrom;
    private PixelPoint _windowFrom;
    private bool _captionMoved;

    private void OnCaptionPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || IsOnCaptionButton(e.Source)) return;
        // cMUD: a double-click on the caption docks the window again.
        if (e.ClickCount == 2)
        {
            Shell.MergeIntoMainWindow(Session);
            e.Handled = true;
            return;
        }
        _captionFrom = ToScreen(e.GetPosition(this));
        _windowFrom = Position;
        _captionMoved = false;
        e.Pointer.Capture(CaptionTab);
        e.Handled = true;
    }

    private static bool IsOnCaptionButton(object? source) =>
        source is Visual v && v.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault() is { } b && b.Classes.Contains("tabClose");

    private Point ToScreen(Point client)
    {
        var p = this.PointToScreen(client);
        return new Point(p.X, p.Y);
    }

    /// <summary>Dragging the caption moves the window; over the main window's tab strip it shows it would merge.</summary>
    private void OnCaptionMoved(object? sender, PointerEventArgs e)
    {
        if (_captionFrom is not { } from) return;
        var now = ToScreen(e.GetPosition(this));
        var delta = now - from;
        if (!_captionMoved && Math.Abs(delta.X) + Math.Abs(delta.Y) < 4) return;
        _captionMoved = true;
        Position = new PixelPoint(_windowFrom.X + (int)delta.X, _windowFrom.Y + (int)delta.Y);
        Main.ShowTabStripDropTarget(Main.IsOverTabStrip(new PixelPoint((int)now.X, (int)now.Y)));
    }

    private void OnCaptionReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_captionFrom is null) return;
        var moved = _captionMoved;
        var at = ToScreen(e.GetPosition(this));
        EndCaptionDrag();
        e.Pointer.Capture(null);
        if (moved) DropCaptionAt(new PixelPoint((int)at.X, (int)at.Y));
        e.Handled = true;
    }

    private void EndCaptionDrag()
    {
        _captionFrom = null;
        _captionMoved = false;
        Main.ShowTabStripDropTarget(false);
    }

    /// <summary>The caption was dropped at <paramref name="screenPoint"/>: on the main window's tab strip it merges back.</summary>
    internal bool DropCaptionAt(PixelPoint screenPoint)
    {
        if (!Main.IsOverTabStrip(screenPoint)) return false;
        return Shell.MergeIntoMainWindow(Session);
    }

    /// <summary>macOS: the caption bar's empty part moves the window (it is the title bar); a double-click zooms it.</summary>
    private void OnCaptionBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || MainWindow.IsOnControl(e.Source)) return;
        if (e.ClickCount == 2) Zoom();
        else BeginMoveDrag(e);
        e.Handled = true;
    }

    // ------------------------------------------------------------------ edit actions (the main window's, on this session)

    public void Cut() => Main.Cut();
    public Task CopyAsync() => Main.CopyAsync();
    public Task CopyAsync(OutputCopyFormat format) => Main.CopyAsync(format);
    public Task CopyWithTimestampsAsync() => Main.CopyWithTimestampsAsync();
    public void Paste() => Main.Paste();
    public void PastePlain() => Main.PastePlain();
    public void SelectAll() => Main.SelectAll();
    public void Clear() => Main.Clear();
    public void ScrollOutput(int rowsUp) => Main.ScrollOutput(rowsUp);
    public void Minimize() => WindowState = WindowState.Minimized;
    public void Zoom() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
