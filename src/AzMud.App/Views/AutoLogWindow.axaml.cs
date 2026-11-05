using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>The AutoLog wizard (<see cref="ViewModels.AutoLogWizardViewModel"/>).</summary>
public partial class AutoLogWindow : Window
{
    public AutoLogWindow()
    {
        InitializeComponent();
        Opened += (_, _) => CharacterBox.Focus();
    }
}
