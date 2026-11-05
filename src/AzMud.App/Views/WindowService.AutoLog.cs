using AzMud.App.ViewModels;

namespace AzMud.App.Views;

/// <summary>The AutoLog wizard (<see cref="IAutoLogDialogs"/>), modal to the main window.</summary>
public sealed partial class WindowService : IAutoLogDialogs
{
    public async Task<AutoLogChoice> ShowAutoLogWizardAsync(AutoLogWizardViewModel wizard)
    {
        var dialog = new AutoLogWindow { DataContext = wizard };
        wizard.CloseRequested += dialog.Close;
        await dialog.ShowDialog(Owner);
        return wizard.Choice;
    }
}
