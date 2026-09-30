using System.ComponentModel;
using AMud.App.Controls;
using AMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AMud.App.Views;

/// <summary>
/// View glue of a session's output document: the find bar's keys, the #STYLE colours on the output, and the output's
/// mouse state for scripts (%selline, %selected). It registers with its <see cref="SessionView"/> when shown.
/// </summary>
public partial class OutputDocumentView : UserControl
{
    private SessionViewModel? _subscribed;

    public OutputDocumentView()
    {
        InitializeComponent();
        OutputView.SelectionCompleted += (_, _) => CommandLine.Focus();
        OutputView.Clicked += (_, click) =>
        {
            if (ViewModel is { } vm) vm.LastClick = click;
        };
        FindBox.KeyDown += OnFindKeyDown;
    }

    private SessionViewModel? ViewModel => DataContext as SessionViewModel;

    /// <summary>The main output.</summary>
    public MudOutputView Output => OutputView;

    /// <summary>The command line.</summary>
    public CommandTextBox CommandInput => CommandLine;

    /// <summary>The find bar's text box.</summary>
    public TextBox FindTextBox => FindBox;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (this.FindAncestorOfType<SessionView>() is { } host) host.Document = this;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is { } old)
        {
            old.PropertyChanged -= OnViewModelPropertyChanged;
            old.Find.RevealRequested -= OnRevealRequested;
            old.Find.FocusRequested -= OnFindFocusRequested;
            old.SelectedTextProvider = null;
            old.OutputSelectionProvider = null;
        }
        _subscribed = ViewModel;
        if (ViewModel is not { } vm) return;
        vm.PropertyChanged += OnViewModelPropertyChanged;
        vm.Find.RevealRequested += OnRevealRequested;
        vm.Find.FocusRequested += OnFindFocusRequested;
        vm.SelectedTextProvider = () => !string.IsNullOrEmpty(CommandLine.SelectedText) ? CommandLine.SelectedText : OutputView.SelectedText;
        vm.OutputSelectionProvider = () => OutputView.SelectedText;
        ApplyStyles();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SessionViewModel.OutputForeground) or nameof(SessionViewModel.OutputBackground) or nameof(SessionViewModel.LinkForeground):
                ApplyStyles();
                break;
            case nameof(SessionViewModel.IsActive) when ViewModel?.IsActive == true:
                Dispatcher.UIThread.Post(() => CommandLine.Focus(), DispatcherPriority.Input);
                break;
        }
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
}
