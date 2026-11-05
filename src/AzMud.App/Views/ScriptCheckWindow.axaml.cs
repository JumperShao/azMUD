using AzMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;

namespace AzMud.App.Views;

/// <summary>Shows a <see cref="ScriptCheckViewModel"/> (Tools › Check Scripts); a double-click opens the setting.</summary>
public partial class ScriptCheckWindow : Window
{
    public ScriptCheckWindow()
    {
        InitializeComponent();
        ProblemList.DoubleTapped += (_, _) => (DataContext as ScriptCheckViewModel)?.Open();
        ProblemList.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || DataContext is not ScriptCheckViewModel vm) return;
            vm.Open();
            e.Handled = true;
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is ScriptCheckViewModel vm) vm.CloseRequested += (_, _) => Close();
    }
}
