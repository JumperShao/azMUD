using Avalonia.Input;

namespace AMud.App.Input;

/// <summary>
/// What a key sends to the MUD in cMUD's character mode (<c>CharMode</c>) and with "Ctrl-Alt-key sends Ctrl-key"
/// (<c>CtrlAlt</c>): the control codes and the VT keys' escape sequences. Typed text is sent as it is typed (the
/// window's text input), so only the keys that type nothing are here.
/// </summary>
/// <remarks>
/// cMUD's change log: "Pressing the Enter and ESC keys while in Telnet Character mode will now properly send a Newline and
/// ESC to the server", "HOME now sends ESC[1~ and END key now sends ESC[4~", "F1..F12 now send ESC[nn~". The rest follow
/// the xterm aMUD announces as its terminal type: the arrows ESC[A..D (aMUD has no VT100 application keypad mode), Ins
/// ESC[2~, Del ESC[3~, Backspace DEL (0x7F; cMUD's byte is not documented). PageUp and PageDown are not sent: cMUD's
/// Keyboard page ticks them by default as keys that "DO NOT send control codes", so they scroll the output.
/// </remarks>
public static class CharacterModeKeys
{
    /// <summary>
    /// The control code of Ctrl+<paramref name="key"/> (the Keyboard page's Ctrl-A … Ctrl-Z, Ctrl-[, Ctrl-\, Ctrl-],
    /// Ctrl-^ and Ctrl-_), or null.
    /// </summary>
    public static string? ControlCode(Key key) => key switch
    {
        >= Key.A and <= Key.Z => ((char)(key - Key.A + 1)).ToString(),
        Key.OemOpenBrackets => "\u001b",
        Key.OemPipe or Key.OemBackslash => "\u001c",
        Key.OemCloseBrackets => "\u001d",
        Key.D6 => "\u001e",
        Key.OemMinus => "\u001f",
        _ => null,
    };

    /// <summary>
    /// What <paramref name="key"/> sends in character mode: a Ctrl-key's control code, Enter's CR LF, Backspace, Tab, Esc,
    /// the arrows, Home, End, Ins, Del and F1–F12 (alone or with Shift); null for the rest (typed text, PageUp and
    /// PageDown, Alt and ⌘ combinations).
    /// </summary>
    public static string? Translate(Key key, KeyModifiers modifiers)
    {
        if (modifiers.HasFlag(KeyModifiers.Alt) || modifiers.HasFlag(KeyModifiers.Meta)) return null;
        if (modifiers.HasFlag(KeyModifiers.Control)) return ControlCode(key);
        return key switch
        {
            Key.Enter => "\r\n",
            Key.Back => "\u007f",
            Key.Tab => "\t",
            Key.Escape => "\u001b",
            Key.Up => "\u001b[A",
            Key.Down => "\u001b[B",
            Key.Right => "\u001b[C",
            Key.Left => "\u001b[D",
            Key.Home => "\u001b[1~",
            Key.Insert => "\u001b[2~",
            Key.Delete => "\u001b[3~",
            Key.End => "\u001b[4~",
            >= Key.F1 and <= Key.F12 => $"\u001b[{FunctionKeyCodes[key - Key.F1]}~",
            _ => null,
        };
    }

    /// <summary>The VT220 numbers of F1–F12 (ESC[11~ … ESC[24~, skipping 16 and 22).</summary>
    private static readonly int[] FunctionKeyCodes = [11, 12, 13, 14, 15, 17, 18, 19, 20, 21, 23, 24];

    /// <summary>Ctrl+Alt (⌃⌥ on a Mac), with or without Shift: cMUD's "Ctrl-Alt-key sends Ctrl-key".</summary>
    public static bool IsCtrlAlt(KeyModifiers modifiers) =>
        (modifiers & ~KeyModifiers.Shift) == (KeyModifiers.Control | KeyModifiers.Alt);
}
