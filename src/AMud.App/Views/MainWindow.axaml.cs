using AMud.App.Input;
using AMud.App.Services;
using AMud.App.ViewModels;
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
        Opened += (_, _) => CommandLine.Focus();
        Activated += (_, _) => CommandLine.Focus();
    }

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { } vm) NativeMenu.SetMenu(this, MainMenu.BuildWindowMenu(vm, this));
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm) return;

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
