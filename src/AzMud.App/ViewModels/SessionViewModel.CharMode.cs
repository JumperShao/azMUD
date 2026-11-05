using AzMud.App.Input;
using AzMud.App.Preferences;
using AzMud.Core.Model;
using Avalonia.Input;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AzMud.App.ViewModels;

/// <summary>How the window treats a key pressed in character mode (<see cref="SessionViewModel.RouteCharacterKey"/>).</summary>
public enum CharacterKeyRoute
{
    /// <summary>Not character mode's: the window's usual handling (⌘ shortcuts, Ctrl+Tab, PageUp and PageDown).</summary>
    Normal,

    /// <summary>Sent to the MUD (or a macro ran): nothing else happens.</summary>
    Handled,

    /// <summary>A key that types: its text goes to the MUD when it arrives (the window's text input).</summary>
    Text,
}

/// <summary>
/// cMUD's keyboard options: character mode (<c>CharMode</c>: "the user can click on the MUD output window and can enter
/// text directly into the window ... each character is sent to the MUD immediately, and Ctrl-key codes are also
/// recognized"), its local echo (<c>LocalEcho</c>) and macros (<c>CharMacros</c>), "Ctrl-Alt-key sends Ctrl-key"
/// (<c>CtrlAlt</c>) and the command line's word wrap (<c>WrapCommand</c>).
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>The command line wraps long commands (cMUD's "Word-wrap command line", on by default).</summary>
    [ObservableProperty] public partial TextWrapping CommandLineWrapping { get; private set; } = TextWrapping.Wrap;

    /// <summary>Character mode is on for this session: a click on the output makes it the typing target.</summary>
    [ObservableProperty] public partial bool CharMode { get; private set; }

    /// <summary>In character mode, the characters typed are shown at once (cMUD's <c>LocalEcho</c>).</summary>
    public bool CharLocalEcho { get; private set; }

    /// <summary>In character mode, macros on Ctrl-keys run instead of the control code going to the MUD (<c>CharMacros</c>).</summary>
    public bool CharMacros { get; private set; } = true;

    /// <summary>Ctrl+Alt+key (⌃⌥ on a Mac) sends Ctrl+key's control code to the MUD at once (<c>CtrlAlt</c>).</summary>
    public bool CtrlAltSendsCtrl { get; private set; }

    /// <summary>
    /// The output has the keyboard in character mode: keys go to the MUD as they are pressed (set by the view; Shift+Tab
    /// or a click on the command line goes back to it).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CharTypingTip))]
    public partial bool IsCharTyping { get; set; }

    /// <summary>The character-mode badge's tip.</summary>
    public string CharTypingTip => "Character mode: each key goes to the MUD as you press it" +
                                   (CharLocalEcho ? " and is shown in the output" : "") + ". Shift+Tab returns to the command line.";

    private void ApplyKeyboardPreferences(PreferenceService p, Profile? profile)
    {
        CharMode = p.GetBool("CharMode", profile);
        CharLocalEcho = p.GetBool("LocalEcho", profile);
        CharMacros = p.GetBool("CharMacros", profile);
        CtrlAltSendsCtrl = p.GetBool("CtrlAlt", profile);
        if (!CharMode) IsCharTyping = false;
        OnPropertyChanged(nameof(CharTypingTip));
    }

    /// <summary>
    /// Sends keys to the MUD as they are pressed (character mode, Ctrl-Alt-key), with the local echo in character mode.
    /// False when the session is not connected.
    /// </summary>
    public bool SendKeys(string keys)
    {
        if (keys.Length == 0 || _session is not { IsConnected: true } session) return false;
        // No local echo while the MUD has echo off (a password).
        session.SendKeys(keys, CharMode && CharLocalEcho && IsCharTyping && !Input.IsPasswordMode);
        return true;
    }

    /// <summary>Paste in character mode: the text goes to the MUD as typed, its line breaks as Enter (CR LF).</summary>
    public bool SendPastedKeys(string text) =>
        SendKeys(text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n"));

    /// <summary>
    /// A key pressed while the output has the keyboard in character mode. ⌘ shortcuts, Ctrl+Tab (the next window) and
    /// PageUp/PageDown (they scroll: cMUD's Keyboard page ticks them as keys that do not send; in the VT100 keypad mode,
    /// where its list ticks nothing, they send ESC[5~ and ESC[6~) are the window's; in that mode the numeric keypad sends
    /// its application codes; a macro on
    /// the key runs (on a Ctrl-key only with <see cref="CharMacros"/>); Ctrl+Alt+key sends Ctrl+key with
    /// <see cref="CtrlAltSendsCtrl"/> and otherwise types (AltGr); the other keys send their codes
    /// (<see cref="CharacterModeKeys"/>), and keys that type send their text as it arrives.
    /// </summary>
    public CharacterKeyRoute RouteCharacterKey(Key key, KeyModifiers modifiers, string? keyName)
    {
        if (modifiers.HasFlag(KeyModifiers.Meta)) return CharacterKeyRoute.Normal;
        if (key == Key.Tab && modifiers.HasFlag(KeyModifiers.Control)) return CharacterKeyRoute.Normal;
        if (key is Key.PageUp or Key.PageDown)
        {
            // cMUD's Keyboard page: PageUp and PageDn are ticked (they scroll) in normal mode, but nothing is in VT100 keypad mode.
            if (!VtKeypadApplication || modifiers != KeyModifiers.None) return CharacterKeyRoute.Normal;
            SendKeys(key == Key.PageUp ? "\u001b[5~" : "\u001b[6~");
            return CharacterKeyRoute.Handled;
        }
        // The VT100's application keypad (DECKPAM): the program asked for the keypad's own codes, before the keypad's walks.
        if (VtKeypadApplication && CharacterModeKeys.KeypadApplicationCode(keyName) is { } keypad)
        {
            SendKeys(keypad);
            return CharacterKeyRoute.Handled;
        }
        var ctrlKey = modifiers.HasFlag(KeyModifiers.Control) && !modifiers.HasFlag(KeyModifiers.Alt);
        if (keyName is not null && (!ctrlKey || CharMacros) && MacroHandler.HandleKey(keyName)) return CharacterKeyRoute.Handled;
        if (CharacterModeKeys.IsCtrlAlt(modifiers))
            return CtrlAltSendsCtrl && CharacterModeKeys.ControlCode(key) is { } code && SendKeys(code) ? CharacterKeyRoute.Handled : CharacterKeyRoute.Text;
        if (CharacterModeKeys.Translate(key, modifiers, VtCursorKeysApplication) is { } data)
        {
            SendKeys(data);
            return CharacterKeyRoute.Handled;
        }
        return CharacterKeyRoute.Text;
    }

    /// <summary>
    /// cMUD's "Ctrl-Alt-key sends Ctrl-key" from anywhere in the window (⌃⌥ on a Mac): true when the key's control code was
    /// sent. A macro on the key runs first (the window asks the macros before this).
    /// </summary>
    public bool SendCtrlAltKey(Key key, KeyModifiers modifiers) =>
        CtrlAltSendsCtrl && CharacterModeKeys.IsCtrlAlt(modifiers) && CharacterModeKeys.ControlCode(key) is { } code && SendKeys(code);
}
