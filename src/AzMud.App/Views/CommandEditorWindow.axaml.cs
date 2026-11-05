using AzMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace AzMud.App.Views;

/// <summary>
/// The command editor: the text has the focus, the caret at its end. Ctrl+Shift+Enter (and ⌘⇧↩ on macOS) sends and
/// closes, as in cMUD's editor; Enter makes a new line; Esc cancels.
/// </summary>
public partial class CommandEditorWindow : Window
{
    public CommandEditorWindow()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            EditorBox.Focus();
            EditorBox.CaretIndex = EditorBox.Text?.Length ?? 0;
        };
        // Tunnel, so the key is seen before the text box turns it into a new line.
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>The editor's text box.</summary>
    public TextBox Editor => EditorBox;

    private CommandEditorViewModel? ViewModel => DataContext as CommandEditorViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { } vm) vm.CloseRequested += (_, _) => Close();
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm || e.Key != Key.Enter || !IsSendKey(e.KeyModifiers)) return;
        vm.Send();
        e.Handled = true;
    }

    /// <summary>cMUD's "Ctrl-Shift-Enter send and close"; on macOS ⌘⇧↩ too.</summary>
    internal static bool IsSendKey(KeyModifiers modifiers) =>
        modifiers.HasFlag(KeyModifiers.Shift) && (modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta))
                                              && !modifiers.HasFlag(KeyModifiers.Alt);
}
