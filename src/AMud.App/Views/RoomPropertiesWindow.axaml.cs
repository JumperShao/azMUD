using Avalonia.Controls;

namespace AMud.App.Views;

public partial class RoomPropertiesWindow : Window
{
    public RoomPropertiesWindow()
    {
        InitializeComponent();
        Opened += (_, _) => NameBox.Focus();
    }
}
