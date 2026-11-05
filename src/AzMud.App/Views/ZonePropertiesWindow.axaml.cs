using Avalonia.Controls;

namespace AzMud.App.Views;

public partial class ZonePropertiesWindow : Window
{
    public ZonePropertiesWindow()
    {
        InitializeComponent();
        Opened += (_, _) => NameBox.Focus();
    }
}
