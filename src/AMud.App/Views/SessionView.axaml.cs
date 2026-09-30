using System.ComponentModel;
using AMud.App.Controls;
using AMud.App.Docking;
using AMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Recycling;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;

namespace AMud.App.Views;

/// <summary>
/// View glue of one session tab: shows the tab's <see cref="SessionLayout"/> in a <c>DockControl</c>, creates the
/// floating windows (<see cref="ToolHostWindow"/>, owned by the main window), hides them while another tab is active
/// and shows them again when this one is, and keeps each dockable's view while it moves (one view cache per tab).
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

    /// <summary>The output document, once the dock has shown it.</summary>
    public OutputDocumentView? Document { get; internal set; }

    /// <summary>The dock control.</summary>
    public DockControl Dock => DockHost;

    /// <summary>The main output.</summary>
    public MudOutputView Output => RequireDocument().Output;

    /// <summary>The command line.</summary>
    public CommandTextBox CommandInput => RequireDocument().CommandInput;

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

    /// <summary>Lets the layout create floating windows owned by the main window, and shows the ones it has.</summary>
    private void AttachWindows()
    {
        if (ViewModel is not { } vm || TopLevel.GetTopLevel(this) is not Window owner) return;
        _owner = owner;
        vm.Layout.Factory.HostWindowFactory = () => CreateHostWindow(owner);
        if (vm.IsActive) ShowWindows(vm);
    }

    private ToolHostWindow CreateHostWindow(Window owner)
    {
        var host = new ToolHostWindow(owner, _recycling);
        if (owner.DataContext is MainWindowViewModel shell && owner is IEditActions edit)
            NativeMenu.SetMenu(host, MainMenu.BuildWindowMenu(shell, edit, host));
        return host;
    }

    private void OnLayoutPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionLayout.Root) && sender is SessionLayout layout) DockHost.Layout = layout.Root;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SessionViewModel.IsActive) || ViewModel is not { } vm) return;
        if (vm.IsActive) ShowWindows(vm);
        else HideWindows(vm);
    }

    /// <summary>A floating window of an inactive tab stays hidden until its tab is shown.</summary>
    private void OnWindowOpened(object? sender, Dock.Model.Core.Events.WindowOpenedEventArgs e)
    {
        if (ViewModel is { IsActive: false } && e.Window?.Host is Window window)
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (ViewModel is { IsActive: false }) window.Hide();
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
