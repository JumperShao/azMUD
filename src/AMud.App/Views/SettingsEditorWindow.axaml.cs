using AMud.App.Services;
using AMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;

namespace AMud.App.Views;

public partial class SettingsEditorWindow : Window
{
    public SettingsEditorWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        KeyBindings.Clear();
        if (DataContext is SettingsEditorViewModel vm)
            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.S, PlatformInfo.IsMacOS ? KeyModifiers.Meta : KeyModifiers.Control),
                Command = vm.SaveCommand,
            });
    }
}
