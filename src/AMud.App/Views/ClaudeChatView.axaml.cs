using AMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace AMud.App.Views;

/// <summary>
/// The Claude pane's view glue: Enter sends (⇧Enter is a new line), the conversation scrolls to its newest item, and
/// the message box takes the keyboard when asked (<see cref="ClaudeChatViewModel.FocusInputRequested"/>: Ask Claude,
/// #CLAUDE, after each answer).
/// </summary>
public partial class ClaudeChatView : UserControl
{
    private ClaudeChatViewModel? _vm;

    public ClaudeChatView()
    {
        InitializeComponent();
        InputBox.AddHandler(KeyDownEvent, OnInputKeyDown, RoutingStrategies.Tunnel);
        AttachedToVisualTree += (_, _) => FocusIfRequested();
        LayoutUpdated += (_, _) => FocusIfRequested();
    }

    /// <summary>A focus asked for before this view existed or could take it (the pane was just opened).</summary>
    private void FocusIfRequested()
    {
        if (_vm is { IsFocusRequested: true }) FocusInput();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.FocusInputRequested -= OnFocusRequested;
            _vm.Items.CollectionChanged -= OnItemsChanged;
        }
        _vm = DataContext as ClaudeChatViewModel;
        if (_vm is not null)
        {
            _vm.FocusInputRequested += OnFocusRequested;
            _vm.Items.CollectionChanged += OnItemsChanged;
            if (_vm.IsFocusRequested) Dispatcher.UIThread.Post(FocusIfRequested, DispatcherPriority.Loaded);
        }
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || _vm is null) return;
        e.Handled = true;
        if (_vm.SendCommand.CanExecute(null)) _vm.SendCommand.Execute(null);
    }

    private void OnItemsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) =>
        Dispatcher.UIThread.Post(() => Scroller.ScrollToEnd(), DispatcherPriority.Background);

    private void OnFocusRequested(object? sender, EventArgs e)
    {
        FocusInput();
        // Once more after layout: the pane may only just have been opened, flown out or floated.
        Dispatcher.UIThread.Post(FocusInput, DispatcherPriority.Loaded);
    }

    /// <summary>The keyboard in the message box, the caret at the end of what is there.</summary>
    internal void FocusInput()
    {
        if (!InputBox.IsEffectivelyVisible || TopLevel.GetTopLevel(this) is null) return;
        if (!InputBox.Focus(NavigationMethod.Tab)) return;
        InputBox.CaretIndex = InputBox.Text?.Length ?? 0;
        _vm?.FocusDone();
    }
}
