using AzMud.App.ViewModels;
using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>Package Properties: the name box has the focus first.</summary>
public partial class PackagePropertiesWindow : Window
{
    public PackagePropertiesWindow()
    {
        InitializeComponent();
        Opened += (_, _) => PackageNameBox.Focus();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is PackagePropertiesViewModel vm) vm.CloseRequested += (_, _) => Close();
    }
}
