using Avalonia.Controls;

namespace AMud.App.Views;

public partial class MoveRoomsWindow : Window
{
    public MoveRoomsWindow()
    {
        InitializeComponent();
        Opened += (_, _) => DxBox.Focus();
    }
}
