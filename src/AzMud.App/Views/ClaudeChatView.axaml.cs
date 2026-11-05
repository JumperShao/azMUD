using System.Collections.ObjectModel;
using AzMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace AzMud.App.Views;

/// <summary>
/// The Claude pane's view glue: Enter sends (⇧Enter is a new line), the conversation scrolls to its newest item, the
/// header's menus (the conversations; the model and effort) are made as they open, and the message box takes the keyboard
/// when asked (<see cref="ClaudeChatViewModel.FocusInputRequested"/>: Ask Claude, #CLAUDE, after each answer).
/// </summary>
public partial class ClaudeChatView : UserControl
{
    private ClaudeChatViewModel? _vm;
    private ObservableCollection<ChatItemViewModel>? _items;

    public ClaudeChatView()
    {
        InitializeComponent();
        // A floating pane's header row is its window's title bar on macOS.
        ToolHeader.SetHeader(this, HeaderBar);
        InputBox.AddHandler(KeyDownEvent, OnInputKeyDown, RoutingStrategies.Tunnel);
        AttachedToVisualTree += (_, _) => FocusIfRequested();
        LayoutUpdated += (_, _) => FocusIfRequested();
        ((MenuFlyout)ConversationsButton.Flyout!).Opening += (_, _) => BuildConversationsMenu();
        ((MenuFlyout)MoreButton.Flyout!).Opening += (_, _) => BuildMoreMenu();
        ((MenuFlyout)ModelButton.Flyout!).Opening += (_, _) => BuildModelMenu();
    }

    /// <summary>The header's conversations menu (tests read it).</summary>
    internal MenuFlyout ConversationsMenu => (MenuFlyout)ConversationsButton.Flyout!;

    /// <summary>The header's ⋯ menu (tests read it).</summary>
    internal MenuFlyout MoreMenu => (MenuFlyout)MoreButton.Flyout!;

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
            _vm.PropertyChanged -= OnViewModelChanged;
        }
        _vm = DataContext as ClaudeChatViewModel;
        WatchItems();
        if (_vm is not null)
        {
            _vm.FocusInputRequested += OnFocusRequested;
            _vm.PropertyChanged += OnViewModelChanged;
            if (_vm.IsFocusRequested) Dispatcher.UIThread.Post(FocusIfRequested, DispatcherPriority.Loaded);
        }
    }

    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ClaudeChatViewModel.Items)) return;
        WatchItems();
        ScrollToEnd();
    }

    /// <summary>The conversation shown changed: its items are the ones to follow.</summary>
    private void WatchItems()
    {
        if (_items is not null) _items.CollectionChanged -= OnItemsChanged;
        _items = _vm?.Items;
        if (_items is not null) _items.CollectionChanged += OnItemsChanged;
    }

    /// <summary>
    /// The conversations, the current one ticked, each with when it was last used; then New conversation and Delete this
    /// conversation. Going to another one waits while Claude is answering.
    /// </summary>
    internal void BuildConversationsMenu()
    {
        if (_vm is not { } vm) return;
        var items = ConversationsMenu.Items;
        items.Clear();
        foreach (var conversation in vm.Conversations)
            items.Add(new MenuItem
            {
                Header = $"{conversation.Title}  ·  {conversation.WhenText}",
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = ReferenceEquals(conversation, vm.Current),
                Command = vm.OpenConversationCommand,
                CommandParameter = conversation,
            });
        items.Add(new Separator());
        items.Add(new MenuItem { Header = "New conversation", Command = vm.NewChatCommand });
        items.Add(new MenuItem { Header = "Delete this conversation", Command = vm.DeleteConversationCommand, CommandParameter = vm.Current });
    }

    /// <summary>⋯: the model and the effort for this chat, as radio items (Preferences › Agents sets the defaults).</summary>
    /// <summary>The model drop-down under the message box: the same Model and Effort submenus as ⋯.</summary>
    internal MenuFlyout ModelMenu => (MenuFlyout)ModelButton.Flyout!;

    internal void BuildModelMenu() => FillChoices(ModelMenu.Items);

    internal void BuildMoreMenu() => FillChoices(MoreMenu.Items);

    private void FillChoices(ItemCollection items)
    {
        if (_vm is not { } vm) return;
        items.Clear();
        var model = new MenuItem { Header = "Model" };
        foreach (var choice in vm.ModelChoices)
            model.Items.Add(new MenuItem
            {
                Header = choice.Caption, ToggleType = MenuItemToggleType.Radio, IsChecked = Equals(choice, vm.SelectedModel),
                Command = vm.ChooseModelCommand, CommandParameter = choice,
            });
        var effort = new MenuItem { Header = "Effort" };
        foreach (var choice in ClaudeChatViewModel.EffortLevels)
            effort.Items.Add(new MenuItem
            {
                Header = choice.Caption, ToggleType = MenuItemToggleType.Radio, IsChecked = Equals(choice, vm.SelectedEffort),
                Command = vm.ChooseEffortCommand, CommandParameter = choice,
            });
        items.Add(model);
        items.Add(effort);
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || _vm is null) return;
        e.Handled = true;
        if (_vm.SendCommand.CanExecute(null)) _vm.SendCommand.Execute(null);
    }

    private void OnItemsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => ScrollToEnd();

    private void ScrollToEnd() => Dispatcher.UIThread.Post(() => Scroller.ScrollToEnd(), DispatcherPriority.Background);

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
