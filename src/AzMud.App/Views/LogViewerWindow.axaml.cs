using AzMud.App.Services;
using AzMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace AzMud.App.Views;

/// <summary>Shows a <see cref="LogViewerViewModel"/>: the log in an output view, with ⌘F / Ctrl+F to find.</summary>
public partial class LogViewerWindow : Window
{
    public LogViewerWindow()
    {
        InitializeComponent();
        KeyDown += OnKeyDown;
        FindBox.KeyDown += OnFindKeyDown;
    }

    private LogViewerViewModel? ViewModel => DataContext as LogViewerViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is not { } vm) return;
        vm.Find.FocusRequested += () => Dispatcher.UIThread.Post(() => FindBox.Focus(), DispatcherPriority.Input);
        vm.Find.RevealRequested += match => OutputView.Main.RevealLine(match.Line);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        var primary = PlatformInfo.IsMacOS ? KeyModifiers.Meta : KeyModifiers.Control;
        if (e.Key == Key.F && e.KeyModifiers == primary && ViewModel is { } vm)
        {
            vm.Find.Open();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && ViewModel is { Find.IsOpen: true } open)
        {
            open.Find.Close();
            e.Handled = true;
        }
    }

    private void OnFindKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || ViewModel is not { } vm) return;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) vm.Find.Previous();
        else vm.Find.Next();
        e.Handled = true;
    }
}
