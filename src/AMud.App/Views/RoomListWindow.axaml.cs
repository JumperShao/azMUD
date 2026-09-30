using AMud.App.ViewModels;
using Avalonia.Controls;

namespace AMud.App.Views;

/// <summary>The spreadsheet view: double-click a room for its Room Properties.</summary>
public partial class RoomListWindow : Window
{
    public RoomListWindow()
    {
        InitializeComponent();
        RoomList.DoubleTapped += (_, _) =>
        {
            if (DataContext is RoomListViewModel vm && vm.EditCommand.CanExecute(null)) vm.EditCommand.Execute(null);
        };
    }
}
