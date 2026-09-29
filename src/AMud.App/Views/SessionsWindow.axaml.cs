using AMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;

namespace AMud.App.Views;

public partial class SessionsWindow : Window
{
    public SessionsWindow()
    {
        InitializeComponent();
        ProfileList.DoubleTapped += OnProfileDoubleTapped;
    }

    private void OnProfileDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is SessionsViewModel vm && vm.ConnectCommand.CanExecute(null)) vm.ConnectCommand.Execute(null);
    }
}
