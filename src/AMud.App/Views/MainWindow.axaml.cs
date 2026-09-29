using AMud.App.Input;
using AMud.App.Services;
using System.ComponentModel;
using AMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace AMud.App.Views;

/// <summary>View glue only: key routing to macros, focus management and clipboard/edit actions.</summary>
public partial class MainWindow : Window, IEditActions
{
    private static readonly KeyModifiers Primary = PlatformInfo.IsMacOS ? KeyModifiers.Meta : KeyModifiers.Control;

    public MainWindow()
    {
        InitializeComponent();
        if (PlatformInfo.IsMacOS) Classes.Add("mac");

        // Tunnel so macros see keys before the command line does (zMUD semantics).
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        OutputView.SelectionCompleted += (_, _) => CommandLine.Focus();
        MapSplitter.DragCompleted += (_, _) => ViewModel?.CommitMapperPanelWidth(ContentGrid.ColumnDefinitions[2].ActualWidth);
        Opened += (_, _) => CommandLine.Focus();
        Activated += (_, _) => CommandLine.Focus();
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    private MainWindowViewModel? _subscribed;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is not null) _subscribed.PropertyChanged -= OnViewModelPropertyChanged;
        _subscribed = ViewModel;
        if (ViewModel is not { } vm) return;
        NativeMenu.SetMenu(this, MainMenu.BuildWindowMenu(vm, this));
        vm.PropertyChanged += OnViewModelPropertyChanged;
        UpdateMapperColumn();
        UpdateWindowRow();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.IsMapperDocked) or nameof(MainWindowViewModel.MapperPanelWidth))
            UpdateMapperColumn();
        else if (e.PropertyName == nameof(MainWindowViewModel.HasNamedWindows))
            UpdateWindowRow();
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

    private double _windowPaneHeight = 190;

    /// <summary>The named-window tabs (tests, screenshot tour).</summary>
    public TabControl NamedWindowsTabs => NamedWindowTabs;

    /// <summary>The gauge/status strip (tests, screenshot tour).</summary>
    public Border ScriptStatusStrip => ScriptStrip;

    /// <summary>Shows or hides the docked mapper column (the splitter then resizes it).</summary>
    private void UpdateMapperColumn()
    {
        if (ViewModel is not { } vm) return;
        var column = ContentGrid.ColumnDefinitions[2];
        if (vm.IsMapperDocked)
        {
            column.MinWidth = 200;
            column.Width = new GridLength(Math.Max(200, vm.MapperPanelWidth));
        }
        else
        {
            if (column.ActualWidth > 0) vm.CommitMapperPanelWidth(column.ActualWidth);
            column.MinWidth = 0;
            column.Width = new GridLength(0);
        }
    }

    /// <summary>The docked mapper panel (tests, screenshot tour).</summary>
    public MapPanel DockedMapPanel => MapPanel;

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm) return;

        // ESC aborts running scripts (cMUD); the key still reaches the command line (which clears its text).
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None) vm.AbortScripts();

        // Copy from the output when the command line has no selection of its own.
        if (e.Key == Key.C && e.KeyModifiers == Primary && OutputView.HasSelection && string.IsNullOrEmpty(CommandLine.SelectedText))
        {
            _ = OutputView.CopySelectionAsync();
            e.Handled = true;
            return;
        }

        if (KeyNames.FromKeyEvent(e) is { } keyName && vm.MacroHandler.HandleKey(keyName))
        {
            e.Handled = true;
            return;
        }

        // The docked map has keyboard focus: let it handle its keys (levels, zoom, panning).
        if (MapPanel.IsKeyboardFocusWithin) return;

        switch (e.Key)
        {
            case Key.PageUp when e.KeyModifiers == KeyModifiers.None:
                OutputView.PageUp();
                e.Handled = true;
                return;
            case Key.PageDown when e.KeyModifiers == KeyModifiers.None:
                OutputView.PageDown();
                e.Handled = true;
                return;
            case Key.End when e.KeyModifiers == Primary:
                OutputView.ScrollToEnd();
                e.Handled = true;
                return;
            case Key.Home when e.KeyModifiers == Primary:
                OutputView.ScrollToHome();
                e.Handled = true;
                return;
        }

        // Typing anywhere in the window goes to the command line.
        if (!CommandLine.IsFocused && KeyNames.IsEditingKey(e.Key) && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Alt)) == 0)
            CommandLine.Focus();
    }

    public void Cut() => CommandLine.Cut();

    public async Task CopyAsync()
    {
        if (!string.IsNullOrEmpty(CommandLine.SelectedText)) CommandLine.Copy();
        else await OutputView.CopySelectionAsync();
    }

    public void Paste()
    {
        CommandLine.Focus();
        CommandLine.Paste();
    }

    public void SelectAll()
    {
        if (CommandLine.IsFocused && !string.IsNullOrEmpty(CommandLine.Text)) CommandLine.SelectAll();
        else OutputView.SelectAll();
    }

    public void Minimize() => WindowState = WindowState.Minimized;

    public void Zoom() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
