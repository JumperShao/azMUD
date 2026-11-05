using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AzMud.App.Views;

/// <summary>The script debugger (a dock tool); it follows the newest entry.</summary>
public partial class DebuggerView : UserControl
{
    private DebuggerViewModel? _subscribed;

    public DebuggerView()
    {
        InitializeComponent();
    }

    /// <summary>The entry list (tests, screenshot tour).</summary>
    public ListBox Entries => EntryList;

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
