using System.ComponentModel;
using AzMud.App.Controls;
using AzMud.App.Docking;
using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Recycling;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;

namespace AzMud.App.Views;

/// <summary>
/// View glue of one session tab: shows the tab's <see cref="SessionLayout"/> in a <c>DockControl</c>, creates the
/// floating windows (<see cref="ToolHostWindow"/>, owned by the window the view is in: the main window, or the session's
/// own <see cref="SessionWindow"/>), hides them while the main window shows another tab and shows them again when it shows
/// this one, and keeps each dockable's view while it moves (one view cache per tab).
/// </summary>
public partial class SessionView : UserControl
{
    private readonly ControlRecycling _recycling = new();
    private SessionViewModel? _subscribed;
    private Window? _owner;

    public SessionView()
    {
        InitializeComponent();
        ControlRecyclingDataTemplate.SetControlRecycling(DockHost, _recycling);
    }

    private SessionViewModel? ViewModel => DataContext as SessionViewModel;

    /// <summary>The working area of the screen the tab's window is on (#MAKEWINDOW's coordinates).</summary>
    private (double X, double Y, double Width, double Height, double Scaling)? ScreenArea()
    {
        if (TopLevel.GetTopLevel(this) is not Window window) return null;
        var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
        if (screen is null) return null;
        var area = screen.WorkingArea;
        var scaling = screen.Scaling > 0 ? screen.Scaling : 1;
        return (area.X, area.Y, area.Width / scaling, area.Height / scaling, scaling);
    }

    /// <summary>
    /// The output document, once the dock has shown it. When the view moves to another window (a tab torn off or merged
    /// back), Dock builds the document again there: the new one takes the old one's command line over.
    /// </summary>
    public OutputDocumentView? Document
    {
        get => _document;
        internal set
        {
            if (ReferenceEquals(value, _document)) return;
            var old = _document;
            _document = value;
            if (old is not null && value is not null) value.TakeOver(old);
        }
    }

    private OutputDocumentView? _document;

    /// <summary>The dock control.</summary>
    public DockControl Dock => DockHost;

    /// <summary>The main output.</summary>
    public MudOutputView Output => RequireDocument().Output;

    /// <summary>The command line.</summary>
    public CommandTextBox CommandInput => RequireDocument().CommandInput;

    /// <summary>Copy takes the output's selection: it was made after the command line's (or the command line has none).</summary>
    public bool CopyFromOutput => Output.HasSelection && (RequireDocument().OutputSelectionIsLatest || string.IsNullOrEmpty(CommandInput.SelectedText));

    /// <summary>The find bar's text box.</summary>
    public TextBox FindTextBox => RequireDocument().FindTextBox;

    private OutputDocumentView RequireDocument() =>
        Document ?? throw new InvalidOperationException("The output document is not shown yet.");

    /// <summary>The view of <paramref name="tool"/> when it is shown (docked here or in a floating window), else null.</summary>
    public Control? ToolView(SessionTool tool) =>
        _recycling.TryGetValue(tool, out var view) && view is Control control && TopLevel.GetTopLevel(control) is not null ? control : null;

    /// <summary>The map panel when it is shown (docked or floating).</summary>
    public MapPanel? MapPanel => ViewModel is { } vm ? ToolView(vm.Layout.Map) as MapPanel : null;

    /// <summary>The floating windows of this tab.</summary>
    public IEnumerable<ToolHostWindow> FloatingWindows =>
        ViewModel?.Layout.Windows.Select(w => w.Host).OfType<ToolHostWindow>() ?? [];

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is { } old)
        {
            old.PropertyChanged -= OnViewModelPropertyChanged;
            old.Layout.PropertyChanged -= OnLayoutPropertyChanged;
            old.Layout.ToolRemoved -= OnToolRemoved;
            old.Layout.Factory.WindowOpened -= OnWindowOpened;
            old.Layout.Factory.HostWindowFactory = null;
        }
        _subscribed = ViewModel;
        if (ViewModel is not { } vm) return;
        vm.PropertyChanged += OnViewModelPropertyChanged;
        vm.Layout.PropertyChanged += OnLayoutPropertyChanged;
        vm.Layout.ToolRemoved += OnToolRemoved;
        vm.Layout.ScreenArea = ScreenArea;
        vm.Layout.MainArea = () => DockHost.Bounds is { Width: > 0, Height: > 0 } b ? (b.Width, b.Height) : null;
        IsVisible = vm.IsShown;
        DockHost.Layout = vm.Layout.Root;
        vm.Layout.Factory.WindowOpened += OnWindowOpened;
        AttachWindows();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AttachWindows();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        // The tab closed (its layout was saved and frozen): its floating windows close with it. Otherwise (the view
        // is only taken out for now) they hide.
        if (ViewModel is { } vm)
        {
            if (vm.Layout.IsFrozen)
            {
                vm.Layout.Factory.HostWindowFactory = null;
                foreach (var window in vm.Layout.Windows) window.Exit();
                _recycling.Clear();
            }
            else HideWindows(vm);
        }
        _owner = null;
    }

    /// <summary>
    /// Lets the layout create floating windows owned by the window this view is in (the main window, or the session's own
    /// window), and shows the ones it has. The view moves between those windows as the session is torn off or merged back:
    /// its floating windows (hidden while it moves) are then owned by the new one.
    /// </summary>
    private void AttachWindows()
    {
        if (ViewModel is not { } vm || TopLevel.GetTopLevel(this) is not Window owner) return;
        _owner = owner;
        vm.Layout.Factory.HostWindowFactory = () => CreateHostWindow(owner);
        foreach (var window in vm.Layout.Windows)
            if (window.Host is ToolHostWindow { IsVisible: false } host && !ReferenceEquals(host.MainOwner, owner))
            {
                host.MainOwner = owner;
                host.SessionMenu = BuildMenu(owner, host);
            }
        if (vm.IsShown) ShowWindows(vm);
    }

    private ToolHostWindow CreateHostWindow(Window owner)
    {
        var host = new ToolHostWindow(owner, _recycling) { Session = ViewModel };
        host.SessionMenu = BuildMenu(owner, host);
        return host;
    }

    /// <summary>
    /// The menu bar of a floating window (macOS shows the key window's): the app's, acting on its session (the mapper's
    /// while the window shows the map: <see cref="ToolHostWindow.UpdateMenuBar"/>).
    /// </summary>
    private NativeMenu? BuildMenu(Window owner, ToolHostWindow host) =>
        ViewModel?.Shell is { } shell && owner is IEditActions edit ? MainMenu.BuildWindowMenu(shell, edit, host) : null;

    private void OnLayoutPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionLayout.Root) && sender is SessionLayout layout) DockHost.Layout = layout.Root;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SessionViewModel.IsShown) || ViewModel is not { } vm) return;
        IsVisible = vm.IsShown; // the main window shows one tab's view; a session window its own
        if (vm.IsShown) ShowWindows(vm);
        else HideWindows(vm);
    }

    /// <summary>A floating window of a tab the main window does not show stays hidden until the tab is shown.</summary>
    private void OnWindowOpened(object? sender, Dock.Model.Core.Events.WindowOpenedEventArgs e)
    {
        if (ViewModel is { IsShown: false } && e.Window?.Host is Window window)
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (ViewModel is { IsShown: false }) window.Hide();
            });
    }

    /// <summary>Shows the tab's floating windows (creating their OS windows the first time) where the layout has them.</summary>
    private void ShowWindows(SessionViewModel vm)
    {
        if (_owner is null) return;
        foreach (var window in vm.Layout.Windows) window.Present(false);
    }

    private static void HideWindows(SessionViewModel vm)
    {
        foreach (var window in vm.Layout.Windows)
            if (window.Host is Window { IsVisible: true } host) host.Hide();
    }

    private void OnToolRemoved(SessionTool tool) => _recycling.Remove(tool);
}
