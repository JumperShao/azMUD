using AzMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace AzMud.App.Views;

/// <summary>The spreadsheet view: double-click a room for its Room Properties; closing with edits not saved asks first.</summary>
public partial class RoomListWindow : Window
{
    private bool _closing;

    public RoomListWindow()
    {
        InitializeComponent();
        RoomList.DoubleTapped += (_, e) =>
        {
            if (DataContext is not RoomListViewModel vm) return;
            // A double-click in a cell that can be edited selects its text; elsewhere it opens Room Properties.
            if (vm.CanEdit && e.Source is Avalonia.Visual v && v.FindAncestorOfType<TextBox>(includeSelf: true) is { IsReadOnly: false }) return;
            if (vm.EditCommand.CanExecute(null)) vm.EditCommand.Execute(null);
        };
        Closing += async (_, e) =>
        {
            if (_closing || DataContext is not RoomListViewModel { HasChanges: true } vm) return;
            e.Cancel = true; // the view model asks, then closes the window (CloseRequested)
            _closing = true;
            try
            {
                await vm.TryCloseAsync();
            }
            finally
            {
                _closing = false;
            }
        };
    }
}
