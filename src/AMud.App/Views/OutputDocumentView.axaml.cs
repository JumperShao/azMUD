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
/// View glue of a session's output document: the find bar's keys, the #STYLE colours on the output, the output's
/// mouse state for scripts (%selline, %selected), and character mode's typing target (the output or the command line). It registers with its <see cref="SessionView"/> when shown.
/// </summary>
public partial class OutputDocumentView : UserControl
{
    private SessionViewModel? _subscribed;

    public OutputDocumentView()
    {
        InitializeComponent();
        // After a click or a selection the command line has the keyboard again; in character mode the output keeps it.
        OutputView.SelectionCompleted += (_, _) =>
        {
            if (ViewModel is { CharMode: true }) OutputView.Focus();
            else CommandLine.Focus();
        };
        // Character mode: a click on the output (text or not) makes it the typing target.
        OutputView.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (ViewModel is { CharMode: true } && e.GetCurrentPoint(OutputView).Properties.IsLeftButtonPressed) OutputView.Focus();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        OutputView.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsKeyboardFocusWithinProperty) UpdateCharTyping();
        };
        CommandLine.GotFocus += (_, _) => _typingInOutput = false;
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

    private bool _typingInOutput;

    /// <summary>Character mode, and the output has the keyboard: keys go to the MUD as they are pressed.</summary>
    public bool IsCharTyping => ViewModel is { CharMode: true } && OutputView.IsKeyboardFocusWithin;

    /// <summary>Shift+Tab in character mode (TeSSH: "toggle between main session window and command line").</summary>
    public void ToggleCharTyping()
    {
        if (IsCharTyping) CommandLine.Focus();
        else if (ViewModel is { CharMode: true }) OutputView.Focus();
    }

    /// <summary>
    /// Focuses where typing went last: the command line, or in character mode the output when it had the keyboard last
    /// (cMUD "remembers if the command line last had focus or if the main window last had focus").
    /// </summary>
    public void FocusTypingTarget()
    {
        if (ViewModel is { CharMode: true } && _typingInOutput) OutputView.Focus();
        else CommandLine.Focus();
    }

    private void UpdateCharTyping()
    {
        if (ViewModel is not { } vm) return;
        var typing = IsCharTyping;
        if (typing) _typingInOutput = true;
        vm.IsCharTyping = typing;
    }

    private void ApplyCharMode()
    {
        if (ViewModel is not { } vm) return;
        OutputView.Focusable = vm.CharMode;
        if (!vm.CharMode)
        {
            _typingInOutput = false;
            if (OutputView.IsKeyboardFocusWithin) CommandLine.Focus();
        }
        UpdateCharTyping();
    }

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
            old.PrintLinesProvider = null;
        }
        _subscribed = ViewModel;
        if (ViewModel is not { } vm) return;
        vm.PropertyChanged += OnViewModelPropertyChanged;
        vm.Find.RevealRequested += OnRevealRequested;
        vm.Find.FocusRequested += OnFindFocusRequested;
        vm.SelectedTextProvider = () => !string.IsNullOrEmpty(CommandLine.SelectedText) ? CommandLine.SelectedText : OutputView.SelectedText;
        vm.OutputSelectionProvider = () => OutputView.SelectedText;
        vm.PrintLinesProvider = scope => scope == AMud.App.Output.PrintScope.Selection ? OutputView.GetSelectedLines() : OutputView.GetScreenLines();
        ApplyStyles();
        ApplyCharMode();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SessionViewModel.OutputForeground) or nameof(SessionViewModel.OutputBackground) or nameof(SessionViewModel.LinkForeground):
                ApplyStyles();
                break;
            case nameof(SessionViewModel.IsActive) when ViewModel?.IsActive == true:
                Dispatcher.UIThread.Post(FocusTypingTarget, DispatcherPriority.Input);
                break;
            case nameof(SessionViewModel.CharMode):
                ApplyCharMode();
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
