using System.ComponentModel;
using AMud.App.Controls;
using AMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace AMud.App.Views;

/// <summary>
/// View glue of one session tab: the docked mapper column and the named-window pane sizes, the find bar's keys, the
/// #STYLE colours on the output, and the output's mouse state for scripts (%selline, %selected).
/// </summary>
public partial class SessionView : UserControl
{
    private SessionViewModel? _subscribed;
    private double _windowPaneHeight = 190;

    public SessionView()
    {
        InitializeComponent();
        OutputView.SelectionCompleted += (_, _) => CommandLine.Focus();
        OutputView.Clicked += (_, click) =>
        {
            if (ViewModel is { } vm) vm.LastClick = click;
        };
        MapSplitter.DragCompleted += (_, _) => ViewModel?.Shell.CommitMapperPanelWidth(ContentGrid.ColumnDefinitions[2].ActualWidth);
        FindBox.KeyDown += OnFindKeyDown;
    }

    private SessionViewModel? ViewModel => DataContext as SessionViewModel;

    /// <summary>The main output.</summary>
    public MudOutputView Output => OutputView;

    /// <summary>The command line.</summary>
    public CommandTextBox CommandInput => CommandLine;

    /// <summary>The docked mapper panel.</summary>
    public MapPanel DockedMapPanel => MapPanel;

    /// <summary>The named-window tabs.</summary>
    public TabControl NamedWindowsTabs => NamedWindowTabs;

    /// <summary>The gauge/status strip.</summary>
    public Border ScriptStatusStrip => ScriptStrip;

    /// <summary>The find bar's text box.</summary>
    public TextBox FindTextBox => FindBox;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is { } old)
        {
            old.PropertyChanged -= OnViewModelPropertyChanged;
            old.Display.PropertyChanged -= OnDisplayPropertyChanged;
            old.Find.RevealRequested -= OnRevealRequested;
            old.Find.FocusRequested -= OnFindFocusRequested;
            old.SelectedTextProvider = null;
        }
        _subscribed = ViewModel;
        if (ViewModel is not { } vm) return;
        vm.PropertyChanged += OnViewModelPropertyChanged;
        vm.Display.PropertyChanged += OnDisplayPropertyChanged;
        vm.Find.RevealRequested += OnRevealRequested;
        vm.Find.FocusRequested += OnFindFocusRequested;
        vm.SelectedTextProvider = () => !string.IsNullOrEmpty(CommandLine.SelectedText) ? CommandLine.SelectedText : OutputView.SelectedText;
        UpdateMapperColumn();
        UpdateWindowRow();
        ApplyStyles();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SessionViewModel.HasNamedWindows):
                UpdateWindowRow();
                break;
            case nameof(SessionViewModel.OutputForeground) or nameof(SessionViewModel.OutputBackground) or nameof(SessionViewModel.LinkForeground):
                ApplyStyles();
                break;
            case nameof(SessionViewModel.IsActive) when ViewModel?.IsActive == true:
                Dispatcher.UIThread.Post(() => CommandLine.Focus(), DispatcherPriority.Input);
                break;
        }
    }

    private void OnDisplayPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DisplaySettings.IsMapperDocked) or nameof(DisplaySettings.MapperPanelWidth)) UpdateMapperColumn();
    }

    private void OnRevealRequested(OutputMatch match) => OutputView.Main.RevealLine(match.Line);

    private void OnFindFocusRequested() => Dispatcher.UIThread.Post(() =>
    {
        FindBox.Focus();
        FindBox.SelectAll();
    }, DispatcherPriority.Input);

    private void OnFindKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        switch (e.Key)
        {
            case Key.Enter:
                if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) vm.Find.Previous();
                else vm.Find.Next();
                e.Handled = true;
                break;
            case Key.Escape:
                vm.Find.Close();
                CommandLine.Focus();
                e.Handled = true;
                break;
        }
    }

    /// <summary>#STYLE 0/4: script-set colours of the output, else the theme's.</summary>
    private void ApplyStyles()
    {
        if (ViewModel is not { } vm) return;
        foreach (var view in new[] { OutputView.Main, OutputView.Live })
        {
            Set(view, MudTextView.ForegroundProperty, vm.OutputForeground);
            Set(view, MudTextView.LinkForegroundProperty, vm.LinkForeground);
        }
        Set(OutputView.Main, MudTextView.BackgroundProperty, vm.OutputBackground);
        Set(OutputView, BackgroundProperty, vm.OutputBackground);
    }

    private static void Set(AvaloniaObject target, StyledProperty<Avalonia.Media.IBrush?> property, Avalonia.Media.IBrush? value)
    {
        if (value is null) target.ClearValue(property);
        else target.SetValue(property, value);
    }

    /// <summary>Shows or hides the named-window pane below the output (the splitter then resizes it).</summary>
    private void UpdateWindowRow()
    {
        if (ViewModel is not { } vm) return;
        var row = OutputGrid.RowDefinitions[2];
        if (vm.HasNamedWindows)
        {
            if (row.Height.Value > 0) return;
            row.MinHeight = 60;
            row.Height = new GridLength(_windowPaneHeight);
        }
        else
        {
            if (row.ActualHeight > 0) _windowPaneHeight = row.ActualHeight;
            row.MinHeight = 0;
            row.Height = new GridLength(0);
        }
    }

    /// <summary>Shows or hides the docked mapper column (the splitter then resizes it).</summary>
    private void UpdateMapperColumn()
    {
        if (ViewModel is not { } vm) return;
        var column = ContentGrid.ColumnDefinitions[2];
        var docked = vm.Display.IsMapperDocked;
        MapPanel.IsVisible = docked;
        if (docked)
        {
            column.MinWidth = 200;
            column.Width = new GridLength(Math.Max(200, vm.Display.MapperPanelWidth));
        }
        else
        {
            if (column.ActualWidth > 0 && vm.IsActive) vm.Shell.CommitMapperPanelWidth(column.ActualWidth);
            column.MinWidth = 0;
            column.Width = new GridLength(0);
        }
    }
}
