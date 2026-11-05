using AzMud.App.ViewModels;
using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>Define Macro: the key box has the focus first, so the next key pressed is the macro's key.</summary>
public partial class DefineMacroWindow : Window
{
    public DefineMacroWindow()
    {
        InitializeComponent();
        Opened += (_, _) => KeyBox.Focus();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is DefineMacroViewModel vm)
        {
            vm.CloseRequested += (_, _) => Close();
            vm.PropertyChanged += (_, args) =>
            {
                // A key was pressed: go on to its command.
                if (args.PropertyName == nameof(DefineMacroViewModel.Key) && vm.Key.Length > 0 && KeyBox.IsFocused)
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => CommandBox.Focus());
            };
        }
    }
}
