using AMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AMud.App.Views;

/// <summary>The script debugger window; it follows the newest entry.</summary>
public partial class DebuggerWindow : Window
{
    private DebuggerViewModel? _subscribed;

    public DebuggerWindow()
    {
        InitializeComponent();
        Closed += (_, _) =>
        {
            if (_subscribed is { } vm)
            {
                vm.EntryAdded -= OnEntryAdded;
                vm.IsVisible = false;
            }
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is { } old) old.EntryAdded -= OnEntryAdded;
        _subscribed = DataContext as DebuggerViewModel;
        if (_subscribed is { } vm)
        {
            vm.EntryAdded += OnEntryAdded;
            vm.IsVisible = true;
        }
    }

    private void OnEntryAdded(DebugEntry entry) =>
        Dispatcher.UIThread.Post(() => EntryList.ScrollIntoView(entry), DispatcherPriority.Background);
}
