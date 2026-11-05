using System.Text;
using Avalonia.Input;

namespace AzMud.App.Input;

/// <summary>
/// Converts Avalonia key events to zMUD key-macro notation: modifiers "CTRL-", "ALT-", "SHIFT-" (and "META-"
/// for the Command/Windows key) followed by the key name, e.g. "F1", "CTRL-A", "ALT-F2", "SHIFT-F5",
/// "KEY_PAD8", "CTRL-KEY_PAD+", "PGUP", "ESC".
/// </summary>
public static class KeyNames
{
    public static string? FromKeyEvent(KeyEventArgs e) => From(e.Key, e.KeyModifiers, e.PhysicalKey);

    public static string? From(Key key, KeyModifiers modifiers, PhysicalKey physical = PhysicalKey.None)
    {
        var name = KeypadName(physical) ?? BaseName(key);
        if (name is null) return null;

        var sb = new StringBuilder();
        if (modifiers.HasFlag(KeyModifiers.Control)) sb.Append("CTRL-");
        if (modifiers.HasFlag(KeyModifiers.Alt)) sb.Append("ALT-");
        if (modifiers.HasFlag(KeyModifiers.Shift)) sb.Append("SHIFT-");
        if (modifiers.HasFlag(KeyModifiers.Meta)) sb.Append("META-");
        return sb.Append(name).ToString();
    }

    /// <summary>True for keys that normally type text or edit the command line when pressed without Ctrl/Alt/Meta.</summary>
    public static bool IsEditingKey(Key key) => key switch
    {
        >= Key.A and <= Key.Z => true,
        >= Key.D0 and <= Key.D9 => true,
        Key.Space or Key.Back or Key.Delete or Key.Enter or Key.Tab or Key.Left or Key.Right or Key.Up or Key.Down
            or Key.Home or Key.End or Key.Escape => true,
        >= Key.OemSemicolon and <= Key.OemBackslash => true,
        _ => false,
    };

    private static string? KeypadName(PhysicalKey physical) => physical switch
    {
        >= PhysicalKey.NumPad0 and <= PhysicalKey.NumPad9 => "KEY_PAD" + (char)('0' + (physical - PhysicalKey.NumPad0)),
        PhysicalKey.NumPadAdd => "KEY_PAD+",
        PhysicalKey.NumPadSubtract => "KEY_PAD-",
        PhysicalKey.NumPadMultiply => "KEY_PAD*",
        PhysicalKey.NumPadDivide => "KEY_PAD/",
        PhysicalKey.NumPadDecimal => "KEY_PAD.",
        PhysicalKey.NumPadEnter => "KEY_PADENTER",
        PhysicalKey.NumPadEqual => "KEY_PAD=",
        PhysicalKey.NumPadClear => "KEY_PADCLEAR",
        _ => null,
    };

    private static string? BaseName(Key key) => key switch
    {
        >= Key.F1 and <= Key.F24 => "F" + (key - Key.F1 + 1),
        >= Key.A and <= Key.Z => ((char)('A' + (key - Key.A))).ToString(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => "KEY_PAD" + (char)('0' + (key - Key.NumPad0)),
        Key.Add => "KEY_PAD+",
        Key.Subtract => "KEY_PAD-",
        Key.Multiply => "KEY_PAD*",
        Key.Divide => "KEY_PAD/",
        Key.Decimal => "KEY_PAD.",
        Key.Enter => "ENTER",
        Key.Tab => "TAB",
        Key.Space => "SPACE",
        Key.Back => "BKSP",
        Key.Escape => "ESC",
        Key.Insert => "INS",
        Key.Delete => "DEL",
        Key.Home => "HOME",
        Key.End => "END",
        Key.PageUp => "PGUP",
        Key.PageDown => "PGDN",
        Key.Up => "UP",
        Key.Down => "DOWN",
        Key.Left => "LEFT",
        Key.Right => "RIGHT",
        Key.Pause => "PAUSE",
        Key.OemMinus => "-",
        Key.OemPlus => "=",
        Key.OemComma => ",",
        Key.OemPeriod => ".",
        Key.OemQuestion => "/",
        Key.OemSemicolon => ";",
        Key.OemQuotes => "'",
        Key.OemOpenBrackets => "[",
        Key.OemCloseBrackets => "]",
        Key.OemPipe => "\\",
        Key.OemTilde => "`",
        // Pure modifier presses and unknown keys are not macro keys.
        _ => null,
    };
}
