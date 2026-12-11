using System.ComponentModel;
using AzMud.App.Docking;
using AzMud.App.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Recycling;
using Avalonia.Controls.Recycling.Model;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;

namespace AzMud.App.Views;

/// <summary>
/// The OS window of a floating dock tool (a Dock <see cref="HostWindow"/>): owned by the main window (so it stays in
/// front of it and closes with it), titled after its tool ("Map — Aardwolf"), with the app's menu (the mapper's or the
/// package editor's menus on macOS while it shows the map or the editor: <see cref="UpdateMenuBar"/>), sharing its
/// session's view cache, and kept on a screen when a saved position is no longer on one. Its tool headers get a Stay on
/// Top pin (<see cref="StayOnTopButton"/>): <see cref="IsStayOnTop"/> follows the layout's window
/// (<see cref="IDockWindow.Topmost"/>, saved with its bounds), and its opacity follows the window's Transparency
/// (<see cref="SessionDockWindow.Opacity"/>, the header's ▾ › Transparency).
/// </summary>
/// <remarks>
/// <para>
/// Stay on Top keeps the window above azMUD's own windows (the main window, the package editor, Preferences, other
/// floating panels), not above other applications': <see cref="Window.Topmost"/> is on while the window is pinned and
/// azMUD is the active application (<see cref="AppActivation"/>), and off while azMUD is in the background, where other
/// applications cover it as usual. An owned window is in front of the main window anyway.
/// </para>
/// <para>
/// Checked on macOS against Avalonia 12.1.3's native windows: an owned window is not an AppKit child window (Avalonia
/// keeps it in front of its owner itself); Topmost puts it at the floating window level (<c>NSFloatingWindowLevel</c>) and
/// a window owned by it (a mapper dialog) at the same level, so dialogs of the map stay above it; turning Topmost off
/// while another application is in front puts it back at the normal level behind that application's window, and turning
/// it on again when azMUD comes back puts it above azMUD's windows. On Windows and Linux the same rule applies (not checked
/// there: Win32's "not topmost" may place the window above the application just activated until that one is clicked).
/// </para>
/// On macOS the tool header is the window's title bar (the client area extends under it, the traffic lights at its left;
/// see <c>Styles/Dock.axaml</c>): Dock's <see cref="HostWindow"/> moves the window when the header is dragged (and docks
/// it when it is dropped on a dock target), and a double-click on the header zooms it. On Windows and Linux there is no
/// system title bar either: the same header moves the window and only a resize frame remains around it.
/// </remarks>
public class ToolHostWindow : HostWindow, IHostWindow, IRaisableWindow
{
    private IDockWindow? _model;

    /// <summary>The window is pinned (Stay on Top); it is topmost while azMUD is the active application.</summary>
    public static readonly StyledProperty<bool> IsStayOnTopProperty = AvaloniaProperty.Register<ToolHostWindow, bool>(nameof(IsStayOnTop));

    static ToolHostWindow()
    {
        // Every tool header gets the pin; it shows in floating windows only (ToolChromeControl.IsFloating). And the slot
        // for a pane's own header row (ToolHeader), used while the header is a macOS window's title bar.
        TemplateAppliedEvent.AddClassHandler<ToolChromeControl>((chrome, e) =>
        {
            StayOnTopButton.AddTo(chrome, e.NameScope);
            ToolHeader.AddSlot(chrome, e.NameScope);
        });
    }

    /// <summary>
    /// The floating tool windows that are open. They are not owned windows (an owned window is always in front of its
    /// owner, as if pinned), so they are listed here: <see cref="MainOwner"/> closing closes its own.
    /// </summary>
    public static IReadOnlyList<ToolHostWindow> Open => OpenWindows;

    private static readonly List<ToolHostWindow> OpenWindows = [];

    /// <summary>The floating tool windows of <paramref name="main"/> (the main window, or a session's own).</summary>
    public static IEnumerable<ToolHostWindow> Of(Window main) => OpenWindows.Where(w => ReferenceEquals(w.MainOwner, main)).ToList();

    public ToolHostWindow(Window owner, IControlRecycling recycling)
    {
        AppActivation.Ensure();
        MainOwner = owner;
        Opened += (_, _) => { if (!OpenWindows.Contains(this)) OpenWindows.Add(this); };
        Closed += (_, _) =>
        {
            OpenWindows.Remove(this);
            _mainOwner.Closed -= OnOwnerClosed;
        };
        Icon = owner.Icon;
        MinWidth = 160;
        MinHeight = 60;
        ControlRecyclingDataTemplate.SetControlRecycling(this, recycling);
        if (Services.PlatformInfo.IsMacOS)
        {
            // The tool header is the title bar (Styles/Dock.axaml): mark the headers along the top edge as it changes,
            // and a double-click on one zooms the window, as a title bar's does.
            Classes.Add("mac");
            LayoutUpdated += (_, _) =>
            {
                MarkTitleBars();
                UpdateMenuBar();
            };
            // The keyboard moving between panes (the editor and the Claude pane side by side) changes the menu bar too.
            AddHandler(GotFocusEvent, (_, _) => UpdateMenuBar(), Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
            AddHandler(DoubleTappedEvent, OnHeaderDoubleTapped);
        }
        // Keys typed here reach the macros and the command line as in the main window (tunnelling, so macros come first);
        // the package editor's window keeps them for the editor while nothing in it has the keyboard yet.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (!GiveKeyToEditor(e)) MainWindow.Of(MainOwner)?.RouteFloatingKey(e, this);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, (_, e) =>
        {
            if (NothingFocused && ShownEditor() is not null) return;
            MainWindow.Of(MainOwner)?.RouteFloatingText(e, this);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // A floating panel activated: its session is the one the menus and the keys act on (not while its window is being
        // shown for a tab the main window does not show: it hides again at once).
        Activated += (_, _) =>
        {
            if (Session is { IsShown: true } session) session.Shell.Activate(session);
        };
    }

    protected override Type StyleKeyOverride => typeof(HostWindow);

    /// <summary>
    /// The owner: the main window, or the session's own window (<see cref="SessionWindow"/>) while the session is in one;
    /// changed while the window is hidden, as its session moves between them.
    /// </summary>
    public Window MainOwner
    {
        get => _mainOwner;
        internal set
        {
            // Its main window closing closes it too (it is not owned, so AppKit does not).
            if (_mainOwner is { } old) old.Closed -= OnOwnerClosed;
            _mainOwner = value;
            value.Closed += OnOwnerClosed;
        }
    }

    private Window _mainOwner = null!;

    private void OnOwnerClosed(object? sender, EventArgs e)
    {
        if (IsVisible) Close();
    }

    /// <summary>
    /// The menu bar of the window's session (the app's menus, acting on its session; <see cref="MainMenu"/>), which the
    /// window has unless it shows the map or the package editor on macOS (<see cref="UpdateMenuBar"/>).
    /// </summary>
    public NativeMenu? SessionMenu
    {
        get => _sessionMenu;
        set
        {
            _sessionMenu = value;
            if (!MenusInMenuBar)
            {
                NativeMenu.SetMenu(this, value);
                return;
            }
            // macOS: the window keeps one menu bar (_bar); the session's items move into it.
            foreach (var item in _sessionItems) Bar.Items.Remove(item);
            _sessionItems = value is null ? [] : value.Items.ToList();
            value?.Items.Clear();
            for (var i = 0; i < _sessionItems.Count; i++) Bar.Items.Insert(i, _sessionItems[i]);
            UpdateMenuBar();
        }
    }

    private NativeMenu? _sessionMenu;
    private List<NativeMenuItemBase> _sessionItems = [];

    /// <summary>
    /// The pane whose menus are the menu bar (macOS: the map panel or the package editor), what keeps its copy of them
    /// following it, and their items in the bar.
    /// </summary>
    private Control? _menuPane;
    private IDisposable? _paneMenus;
    private List<NativeMenuItemBase> _paneItems = [];

    /// <summary>
    /// The window's one menu bar (macOS). Avalonia's macOS menu exporter cannot give a window another
    /// <see cref="NativeMenu"/> once it has one ("The menu being updated does not match"), so the session's menus and
    /// the pane's (the mapper's, the package editor's) are all in this one and shown or hidden.
    /// </summary>
    private NativeMenu Bar
    {
        get
        {
            if (_bar is null)
            {
                _bar = new NativeMenu();
                NativeMenu.SetMenu(this, _bar);
            }
            return _bar;
        }
    }

    private NativeMenu? _bar;

    /// <summary>
    /// On macOS the menu bar at the top of the screen is the key window's, so a floating window showing the map has
    /// cMUD's mapper menus there (File, Edit, View, Zone, Actions, Config, Help, from the panel's own menu, which hides
    /// while the panel is in a floating window: <see cref="MapPanel"/>), one showing the package editor its menus (File,
    /// Edit, View, Editor, Help: <see cref="SettingsEditorView.CreateMenuBarItems"/>), and either a Window menu after them
    /// (Minimize, Zoom, the session's window). With both in the window, or another pane beside them, the pane with the
    /// keyboard decides (<see cref="MenuPane"/>): the Claude pane, the status window and the others have the session's
    /// menu bar (<see cref="SessionMenu"/>), as the window does when it shows another tool (another tab of a tabbed dock).
    /// The application menu (azMUD › About, Preferences, Quit) stays, as it is the application's. Windows and Linux: a
    /// floating window has no menu bar of its own, and the map and the editor keep their menus in the pane.
    /// </summary>
    internal void UpdateMenuBar()
    {
        if (!MenusInMenuBar) return;
        var pane = IsVisible ? MenuPane() : null;
        if (!ReferenceEquals(pane, _menuPane))
        {
            foreach (var item in _paneItems) Bar.Items.Remove(item);
            _paneItems = [];
            _paneMenus?.Dispose();
            _paneMenus = null;
            _menuPane = pane;
            switch (pane)
            {
                case MapPanel map:
                    var mirror = new NativeMenuMirror(map.Menu);
                    _paneMenus = mirror;
                    _paneItems = [.. mirror.Items, BuildWindowMenu()];
                    break;
                case SettingsEditorView editor when editor.CreateMenuBarItems() is { } menus:
                    _paneMenus = menus.Subscription;
                    _paneItems = [.. menus.Items, BuildWindowMenu()];
                    break;
            }
            if (_paneItems.Count == 0) _menuPane = null; // (an editor pane without its editor yet: asked again)
            foreach (var item in _paneItems) Bar.Items.Add(item);
        }
        var showPane = _paneItems.Count > 0;
        foreach (var item in _sessionItems.OfType<NativeMenuItem>()) item.IsVisible = !showPane;
        foreach (var item in _paneItems.OfType<NativeMenuItem>()) item.IsVisible = showPane;
    }

    /// <summary>
    /// The pane whose menus are the menu bar's: the map panel or the package editor that has the keyboard; none while
    /// another pane has it (the Claude pane beside the editor: the session's menus, whose Edit › Copy is its text's); with
    /// the keyboard in none, the first of them shown.
    /// </summary>
    private Control? MenuPane()
    {
        var panes = DockChrome().OfType<UserControl>().Where(p => !ReferenceEquals(p, this)).ToList();
        static bool HasMenus(Control pane) => pane is MapPanel or SettingsEditorView && pane.IsEffectivelyVisible;
        if (FocusManager?.GetFocusedElement() is Visual focused
            && focused.GetSelfAndVisualAncestors().OfType<UserControl>().FirstOrDefault(panes.Contains) is { } withKeyboard)
            return HasMenus(withKeyboard) ? withKeyboard : null;
        return panes.FirstOrDefault(HasMenus);
    }

    /// <summary>Nothing in the window has the keyboard.</summary>
    private bool NothingFocused => FocusManager?.GetFocusedElement() is null or ToolHostWindow;

    /// <summary>The package editor pane shown in this window, or null.</summary>
    private SettingsEditorView? ShownEditor() =>
        DockChrome().OfType<SettingsEditorView>().FirstOrDefault(p => p.IsEffectivelyVisible);

    /// <summary>
    /// A key pressed while nothing in the window has the keyboard (it was just shown or activated) in the package editor's
    /// window: the editor's (its shortcuts), and the editor takes the keyboard, rather than the session's command line
    /// getting it. True when the editor had it.
    /// </summary>
    private bool GiveKeyToEditor(Avalonia.Input.KeyEventArgs e)
    {
        if (!NothingFocused || ShownEditor() is not { } editor) return false;
        editor.TakeKeyboard(always: true);
        editor.HandleKey(e);
        return true;
    }

    /// <summary>
    /// The window's dock chrome (tool headers) and its panes' roots, without walking into the panes: this runs after every
    /// layout pass (a floating capture window lays out for each line of output), and a pane's own controls (the output's
    /// lines, the map, a script editor) are where the visual tree is large.
    /// </summary>
    private IEnumerable<Visual> DockChrome()
    {
        var stack = new Stack<Visual>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var visual = stack.Pop();
            yield return visual;
            if (!ReferenceEquals(visual, this) && visual is UserControl) continue; // a pane (MapPanel, the output, Claude…)
            foreach (var child in visual.GetVisualChildren()) stack.Push(child);
        }
    }

    /// <summary>
    /// A floating window's menu bar is the menus of the pane it shows (the map, the package editor) on macOS only: the
    /// menu bar at the top of the screen is the key window's there.
    /// </summary>
    internal static bool MenusInMenuBar => Services.PlatformInfo.IsMacOS;

    /// <summary>The map's menus are the menu bar's while the map is in a floating window (macOS only).</summary>
    internal static bool MapMenuInMenuBar => MenusInMenuBar;

    /// <summary>
    /// The Window menu after the pane's menus (the mapper's, the package editor's): this window's Minimize (⌘M, unless the session has a macro on it and
    /// macros override menu shortcuts, as in <see cref="MainMenu"/>) and Zoom, and back to the session's window.
    /// </summary>
    private NativeMenuItem BuildWindowMenu()
    {
        var minimize = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.M, Avalonia.Input.KeyModifiers.Meta);
        NativeMenu items =
        [
            new NativeMenuItem(UiLanguage.T("Minimize"))
            {
                Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => WindowState = WindowState.Minimized),
                Gesture = Session?.Shell.MacroTakesShortcut(minimize) == true ? null : minimize,
            },
            new NativeMenuItem(UiLanguage.T("Zoom"))
            {
                Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() =>
                    WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized),
            },
            new NativeMenuItemSeparator(),
            new NativeMenuItem(UiLanguage.T(MainOwner is SessionWindow ? "Session Window" : "Main Window"))
            {
                Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => MainOwner.Activate()),
            },
        ];
        UiLanguage.Localize(items);
        return new NativeMenuItem(UiLanguage.T("Window")) { Menu = items };
    }

    /// <summary>The session whose panel this window shows.</summary>
    public AzMud.App.ViewModels.SessionViewModel? Session { get; init; }

    /// <summary>Shows the window owned by the main window (Dock would pick the owner, and copy its title).</summary>
    void IHostWindow.Present(bool isDialog)
    {
        if (Window is { } model)
        {
            Track(model);
            IsStayOnTop = model.Topmost;
            WindowOpacity.Set(this, (model as SessionDockWindow)?.Opacity ?? 1);
        }
        if (IsVisible) return;
        if (Window is { } shown)
        {
            shown.Factory?.OnWindowOpened(shown);
            if (shown.Title is { Length: > 0 } title) Title = title;
        }
        // Not owned: it layers as any window (behind the main window when that is clicked); Stay on Top
        // (IsStayOnTop) keeps it in front of azMUD's windows.
        Show();
    }

    /// <inheritdoc cref="IsStayOnTopProperty"/>
    public bool IsStayOnTop
    {
        get => GetValue(IsStayOnTopProperty);
        set => SetValue(IsStayOnTopProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsStayOnTopProperty) ApplyTopmost();
    }

    /// <summary>Topmost while pinned and azMUD is in front.</summary>
    private void ApplyTopmost() => Topmost = IsStayOnTop && AppActivation.IsActive;

    private void OnAppActivationChanged(object? sender, EventArgs e) => ApplyTopmost();

    /// <summary>The pin: turns Stay on Top on or off through the layout (which remembers it), or on this window alone.</summary>
    public void SetStayOnTop(bool value)
    {
        if (Window is not { } model)
        {
            IsStayOnTop = value;
            return;
        }
        Track(model);
        if (model.Factory is SessionDockFactory { SetStayOnTop: { } set }) set(model, value);
        else model.Topmost = value;
    }

    /// <summary>Follows the layout's window: its Topmost is this window's.</summary>
    private void Track(IDockWindow? model)
    {
        if (ReferenceEquals(model, _model)) return;
        if (_model is INotifyPropertyChanged old) old.PropertyChanged -= OnModelPropertyChanged;
        if (_model is not null) AppActivation.Changed -= OnAppActivationChanged;
        _model = model;
        if (model is INotifyPropertyChanged observable) observable.PropertyChanged += OnModelPropertyChanged;
        if (model is not null) AppActivation.Changed += OnAppActivationChanged;
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, _model) || _model is not { } model) return;
        if (e.PropertyName == nameof(IDockWindow.Topmost)) IsStayOnTop = model.Topmost;
        else if (e.PropertyName == nameof(SessionDockWindow.Opacity) && model is SessionDockWindow window) WindowOpacity.Set(this, window.Opacity);
    }

    private long? _lastRaised;

    /// <summary>How many times AutoFront asked for the window to come to the front (tests).</summary>
    internal int RaiseRequests { get; private set; }

    /// <summary>
    /// AutoFront: brings the window in front of azMUD's other windows without making it the key window, so the command
    /// line keeps the keyboard (macOS's <c>orderFront:</c>; elsewhere an owned window is in front of the main window
    /// already). At most every quarter second, as text may arrive line by line.
    /// </summary>
    public void RaiseWithoutFocus()
    {
        RaiseRequests++;
        if (!IsVisible || IsActive || WindowState == WindowState.Minimized) return;
        var now = Environment.TickCount64;
        if (_lastRaised is { } last && now - last < 250) return;
        _lastRaised = now;
        MacWindows.OrderFront(this);
    }

    /// <summary>
    /// macOS: the tool headers along the window's top edge are its title bar (28 high, as the traffic lights need), the
    /// one at the left leaves room for the traffic lights; a title bar takes in its pane's own header row when the pane
    /// has one (<see cref="ToolHeader"/>: the Claude pane's), one row instead of two.
    /// </summary>
    internal void MarkTitleBars()
    {
        foreach (var chrome in DockChrome().OfType<ToolChromeControl>().ToList())
        {
            var at = chrome.TranslatePoint(default, this);
            var top = at is { } p && Math.Abs(p.Y) < 1;
            var left = top && Math.Abs(at!.Value.X) < 1;
            if (chrome.Classes.Contains("windowTitleBar") != top) chrome.Classes.Set("windowTitleBar", top);
            if (chrome.Classes.Contains("trafficLights") != left) chrome.Classes.Set("trafficLights", left);
            ToolHeader.Update(chrome, top);
        }
    }

    /// <summary>A double-click on a header's empty part (not its buttons) zooms the window (macOS's title bar action).</summary>
    private void OnHeaderDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (e.Source is not Visual source || source.FindAncestorOfType<Button>(includeSelf: true) is not null) return;
        if (source.FindAncestorOfType<ToolChromeControl>(includeSelf: true) is not { } chrome || !chrome.Classes.Contains("windowTitleBar")) return;
        // Only the header, not the tool's own content (the map handles its own double-clicks).
        if (!source.GetSelfAndVisualAncestors().OfType<Border>().Any(b => b.Name == "PART_Border" && ReferenceEquals(b.TemplatedParent, chrome))) return;
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        e.Handled = true;
    }

    /// <summary>A window without a saved position opens centred on the main window.</summary>
    void IHostWindow.SetPosition(double x, double y)
    {
        if (double.IsFinite(x) && double.IsFinite(y))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            SetPosition(x, y);
        }
        else WindowStartupLocation = WindowStartupLocation.CenterOwner;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (Window is { Title: { Length: > 0 } title }) Title = title;
        KeepOnScreen();
    }

    protected override void OnClosed(EventArgs e)
    {
        // The layout it showed lives on (its tools moved or closed): stop binding to it before Dock takes it apart.
        Track(null);
        DataContext = null;
        _paneMenus?.Dispose();
        _paneMenus = null;
        base.OnClosed(e);
    }

    void IHostWindow.Exit()
    {
        Track(null);
        Exit();
        DataContext = null;
    }

    /// <summary>Moves the window onto the owner's screen when its saved position is off every screen.</summary>
    private void KeepOnScreen()
    {
        if (Screens.All.Count == 0) return;
        var scale = RenderScaling;
        var width = double.IsFinite(Width) ? Width : Bounds.Width;
        var height = double.IsFinite(Height) ? Height : Bounds.Height;
        var size = new PixelSize((int)Math.Max(1, width * scale), (int)Math.Max(1, height * scale));
        var bounds = new PixelRect(Position, size);
        var titleBar = new PixelRect(Position, new PixelSize(size.Width, (int)Math.Min(size.Height, 40 * scale)));
        if (Screens.All.Any(s => s.WorkingArea.Intersects(titleBar) && s.WorkingArea.Intersect(titleBar).Width >= 80 * scale)) return;
        var screen = Screens.ScreenFromWindow(MainOwner) ?? Screens.Primary ?? Screens.All[0];
        var area = screen.WorkingArea;
        var x = area.X + Math.Max(0, (area.Width - bounds.Width) / 2);
        var y = area.Y + Math.Max(0, (area.Height - bounds.Height) / 3);
        Position = new PixelPoint(x, y);
    }
}
