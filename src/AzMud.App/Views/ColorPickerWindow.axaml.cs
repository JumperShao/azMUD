using AzMud.App.ViewModels;
using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>The colour picker: Insert or Cancel closes it with the text to insert (null: cancelled).</summary>
public partial class ColorPickerWindow : Window
{
    public ColorPickerWindow() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is ColorPickerViewModel vm) vm.CloseRequested += (_, _) => Close(vm.Result);
    }
}
