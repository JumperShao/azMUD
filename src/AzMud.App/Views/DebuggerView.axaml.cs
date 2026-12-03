using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace AzMud.App.Views;

/// <summary>The script debugger (a dock tool); it follows the newest entry.</summary>
public partial class DebuggerView : UserControl
{
    private DebuggerViewModel? _subscribed;

    public DebuggerView()
    {
        InitializeComponent();
        // handledEventsToo: the entry text is a SelectableTextBlock, which uses double-taps to select words.
        EntryList.AddHandler(InputElement.DoubleTappedEvent, OnEntryDoubleTapped, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>The entry list (tests, screenshot tour).</summary>
    public ListBox Entries => EntryList;

    /// <summary>Double-clicking a trigger entry opens that trigger in the package editor (like F12 in a script).</summary>
    private void OnEntryDoubleTapped(object? sender, TappedEventArgs e)
    {
        var entry = (e.Source as Control)?.DataContext as DebugEntry ?? EntryList.SelectedItem as DebugEntry;
        if (entry?.Setting is not { } setting) return;
        if (DataContext is DebuggerViewModel { Session: { } session }) session.OpenSettingLink(setting);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is { } old) old.EntryAdded -= OnEntryAdded;
        _subscribed = DataContext as DebuggerViewModel;
        if (_subscribed is { } vm) vm.EntryAdded += OnEntryAdded;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        // Re-subscribed when shown again (the tool's view is reused when it moves between windows).
        if (_subscribed is { } vm) vm.EntryAdded -= OnEntryAdded;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_subscribed is { } vm)
        {
            vm.EntryAdded -= OnEntryAdded;
            vm.EntryAdded += OnEntryAdded;
        }
    }

    private void OnEntryAdded(DebugEntry entry) =>
        Dispatcher.UIThread.Post(() => EntryList.ScrollIntoView(entry), DispatcherPriority.Background);
}
