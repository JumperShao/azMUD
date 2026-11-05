using AzMud.App.Input;
using Avalonia.Controls;
using Avalonia.Input;

namespace AzMud.App.Controls;

/// <summary>
/// A text box for macro keys: pressing a key (with modifiers) writes its zMUD name, e.g. "CTRL-F5" or "KEY_PAD8".
/// Backspace/Delete without modifiers clear it.
/// </summary>
public sealed class KeyCaptureBox : TextBox
{
    protected override Type StyleKeyOverride => typeof(TextBox);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Back or Key.Delete)
        {
            Text = "";
            e.Handled = true;
            return;
        }
        if (e.KeyModifiers == KeyModifiers.None && e.Key == Key.Tab)
        {
            base.OnKeyDown(e); // keep keyboard navigation
            return;
        }
        if (KeyNames.FromKeyEvent(e) is { } name)
        {
            Text = name;
            CaretIndex = name.Length;
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    // Capture everything as key names; plain typed characters are handled in OnKeyDown above.
    protected override void OnTextInput(TextInputEventArgs e) => e.Handled = true;
}
