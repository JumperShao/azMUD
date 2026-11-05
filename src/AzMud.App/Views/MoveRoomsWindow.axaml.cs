using Avalonia.Controls;

namespace AzMud.App.Views;

public partial class MoveRoomsWindow : Window
{
    public MoveRoomsWindow()
    {
        InitializeComponent();
        Opened += (_, _) => DxBox.Focus();
    }
}
