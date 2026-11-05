using AzMud.App.Input;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's keyboard preferences: character mode (<c>CharMode</c>: "the user can click on the MUD output window and can enter
/// text directly into the window ... each character is sent to the MUD immediately, and Ctrl-key codes are also
/// recognized"), <c>LocalEcho</c>, <c>CharMacros</c>, "Ctrl-Alt-key sends Ctrl-key" (<c>CtrlAlt</c>), "Allow any key to be
/// a macro" (<c>AnyMacro</c>), "Word-wrap command line" (<c>WrapCommand</c>) and "Expand Aliases with tab completion".
/// </summary>
public class CharacterModeTests
{
    private static async Task<(TransportHarness H, MainWindow Window, SessionViewModel Tab)> ConnectAsync(params (string Id, string Value)[] prefs)
    {
        var h = TransportHarness.Create();
        foreach (var (id, value) in prefs) h.ViewModel.Prefs.Set(id, null, value);
        var window = new MainWindow { DataContext = h.ViewModel, Width = 1000, Height = 700 };
        window.Show();
        Ui.Drain();
        var tab = await h.ConnectAsync("Keys");
        Ui.Drain();
        return (h, window, tab);
    }

    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        Ui.Drain();
    }

    private static void Type(MainWindow window, string text)
    {
        window.KeyTextInput(text);
        Ui.Drain();
    }

    /// <summary>A plain click on the output.</summary>
    private static void ClickOutput(MainWindow window)
    {
        var output = window.ActiveView!.Output;
        var at = output.TranslatePoint(new Point(40, 40), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Ui.Drain();
    }

    [Fact]
    public void Keys_send_the_codes_cMUD_sends_in_character_mode()
    {
        Assert.Equal("\r\n", CharacterModeKeys.Translate(Key.Enter, KeyModifiers.None));
        Assert.Equal("\u001b", CharacterModeKeys.Translate(Key.Escape, KeyModifiers.None));
        Assert.Equal("\u007f", CharacterModeKeys.Translate(Key.Back, KeyModifiers.None));
        Assert.Equal("\t", CharacterModeKeys.Translate(Key.Tab, KeyModifiers.None));
        Assert.Equal("\u001b[A", CharacterModeKeys.Translate(Key.Up, KeyModifiers.None));
        Assert.Equal("\u001b[D", CharacterModeKeys.Translate(Key.Left, KeyModifiers.None));
        // "HOME now sends ESC[1~ and END key now sends ESC[4~", "F1..F12 now send ESC[nn~".
        Assert.Equal("\u001b[1~", CharacterModeKeys.Translate(Key.Home, KeyModifiers.None));
        Assert.Equal("\u001b[4~", CharacterModeKeys.Translate(Key.End, KeyModifiers.None));
        Assert.Equal("\u001b[11~", CharacterModeKeys.Translate(Key.F1, KeyModifiers.None));
        Assert.Equal("\u001b[15~", CharacterModeKeys.Translate(Key.F5, KeyModifiers.None));
        Assert.Equal("\u001b[17~", CharacterModeKeys.Translate(Key.F6, KeyModifiers.None));
        Assert.Equal("\u001b[24~", CharacterModeKeys.Translate(Key.F12, KeyModifiers.None));
        // The Keyboard page's Ctrl-A … Ctrl-Z, Ctrl-[, Ctrl-\, Ctrl-], Ctrl-^ and Ctrl-_.
        Assert.Equal("\u0001", CharacterModeKeys.Translate(Key.A, KeyModifiers.Control));
        Assert.Equal("\u0003", CharacterModeKeys.Translate(Key.C, KeyModifiers.Control));
        Assert.Equal("\u001a", CharacterModeKeys.Translate(Key.Z, KeyModifiers.Control));
        Assert.Equal("\u001b", CharacterModeKeys.Translate(Key.OemOpenBrackets, KeyModifiers.Control));
        Assert.Equal("\u001f", CharacterModeKeys.Translate(Key.OemMinus, KeyModifiers.Control | KeyModifiers.Shift));
        // PageUp and PageDown scroll (ticked on the Keyboard page); typing keys, Alt and ⌘ send nothing of their own.
        Assert.Null(CharacterModeKeys.Translate(Key.PageUp, KeyModifiers.None));
        Assert.Null(CharacterModeKeys.Translate(Key.A, KeyModifiers.None));
        Assert.Null(CharacterModeKeys.Translate(Key.A, KeyModifiers.Control | KeyModifiers.Alt));
        Assert.Null(CharacterModeKeys.Translate(Key.C, KeyModifiers.Meta));
        Assert.True(CharacterModeKeys.IsCtrlAlt(KeyModifiers.Control | KeyModifiers.Alt));
        Assert.True(CharacterModeKeys.IsCtrlAlt(KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift));
        Assert.False(CharacterModeKeys.IsCtrlAlt(KeyModifiers.Control));
    }

    [AvaloniaFact]
    public async Task In_character_mode_a_click_on_the_output_sends_each_key_as_it_is_pressed()
    {
        var (h, window, tab) = await ConnectAsync(("CharMode", "1"));
        await using var _ = h;
        var view = window.ActiveView!;
        Assert.True(tab.CharMode);
        view.CommandInput.Focus(); // the command line first
        Ui.Drain();
        Assert.False(tab.IsCharTyping);

        ClickOutput(window);
        Assert.True(tab.IsCharTyping);
        Assert.True(view.Document!.FindControl<Border>("CharModeBadge")!.IsVisible);
        h.Transport(tab).ClearWritten();

        Type(window, "l");
        Type(window, "s");
        await h.WaitSent(tab, "ls");
        Press(window, Key.Back);
        Press(window, Key.Up);
        Press(window, Key.C, RawInputModifiers.Control);
        Press(window, Key.F5);
        Press(window, Key.Escape);
        Press(window, Key.Enter);
        await h.WaitSent(tab, "\r\n");
        Assert.Equal("ls\u007f\u001b[A\u0003\u001b[15~\u001b\r\n", h.Sent(tab));
        Assert.Equal("", view.CommandInput.Text ?? ""); // nothing went to the command line
        Assert.Empty(tab.Input.History.Items);

        // PageUp still scrolls; nothing is sent.
        for (var i = 0; i < 80; i++) h.ServerSend(tab, $"line {i}\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Any(l => l == "line 79"), what: "the output");
        h.Transport(tab).ClearWritten();
        Press(window, Key.PageUp);
        Assert.True(view.Output.Main.IsScrolledBack);
        Assert.Equal("", h.Sent(tab));

        // Shift+Tab: back to the command line, which sends a line at a time; Shift+Tab again returns to the output.
        Press(window, Key.Tab, RawInputModifiers.Shift);
        Assert.True(view.CommandInput.IsFocused);
        Assert.False(tab.IsCharTyping);
        Type(window, "look");
        Assert.Equal("", h.Sent(tab));
        Press(window, Key.Enter);
        await h.WaitSent(tab, "look\r\n");
        Press(window, Key.Tab, RawInputModifiers.Shift);
        Assert.True(tab.IsCharTyping);

        // Off again: the output gives the keyboard back to the command line.
        h.ViewModel.Prefs.Set("CharMode", null, "0");
        Ui.Drain();
        Assert.False(tab.IsCharTyping);
        Assert.True(view.CommandInput.IsFocused);
        ClickOutput(window);
        Assert.False(tab.IsCharTyping);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Macros_on_Ctrl_keys_run_in_character_mode_only_with_CharMacros()
    {
        var (h, window, tab) = await ConnectAsync(("CharMode", "1"));
        await using var _ = h;
        tab.Input.Submit("#KEY CTRL-D {say from the macro}");
        tab.Input.Submit("#KEY F7 {say f7 macro}");
        Ui.Drain();
        ClickOutput(window);
        h.Transport(tab).ClearWritten();

        // cMUD: "If enabled, macros assigned to Ctrl-keys will be executed instead of sending the Ctrl-key" (on by default).
        Press(window, Key.D, RawInputModifiers.Control);
        await h.WaitSent(tab, "say from the macro\r\n");
        Assert.DoesNotContain("\u0004", h.Sent(tab), StringComparison.Ordinal);

        h.ViewModel.Prefs.Set("CharMacros", null, "0");
        Ui.Drain();
        h.Transport(tab).ClearWritten();
        Press(window, Key.D, RawInputModifiers.Control);
        await h.WaitSent(tab, "\u0004");
        Assert.DoesNotContain("say from the macro", h.Sent(tab));
        // A macro on another key still runs.
        Press(window, Key.F7);
        await h.WaitSent(tab, "say f7 macro\r\n");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Local_echo_shows_the_typed_line_in_character_mode()
    {
        var (h, window, tab) = await ConnectAsync(("CharMode", "1"), ("LocalEcho", "1"));
        await using var _ = h;
        ClickOutput(window);
        Type(window, "n");
        Type(window, "o");
        Type(window, "x");
        Press(window, Key.Back);
        Press(window, Key.Enter);
        await h.WaitSent(tab, "\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Contains("no"), what: "the echoed line");
        Assert.DoesNotContain("nox", TransportHarness.Lines(tab));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Paste_in_character_mode_sends_the_clipboard_as_typed()
    {
        var (h, window, tab) = await ConnectAsync(("CharMode", "1"));
        await using var _ = h;
        Assert.True(tab.SendPastedKeys("one\ntwo"));
        await h.WaitSent(tab, "one\r\ntwo");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Ctrl_Alt_key_sends_the_Ctrl_key_when_CtrlAlt_is_on()
    {
        var (h, window, tab) = await ConnectAsync();
        await using var _ = h;
        var view = window.ActiveView!;
        view.CommandInput.Focus();
        Type(window, "kill orc");
        h.Transport(tab).ClearWritten();

        // Off by default (cMUD: "this conflicts with some foreign keyboards"): nothing is sent.
        Press(window, Key.C, RawInputModifiers.Control | RawInputModifiers.Alt);
        Assert.Equal("", h.Sent(tab));

        h.ViewModel.Prefs.Set("CtrlAlt", null, "1");
        Ui.Drain();
        Press(window, Key.C, RawInputModifiers.Control | RawInputModifiers.Alt);
        await h.WaitSent(tab, "\u0003");
        Assert.Equal("\u0003", h.Sent(tab)); // at once, and only the code
        Assert.Equal("kill orc", view.CommandInput.Text);
        Press(window, Key.OemCloseBrackets, RawInputModifiers.Control | RawInputModifiers.Alt);
        await h.WaitSent(tab, "\u001d");

        // A macro on the key wins.
        tab.Input.Submit("#KEY CTRL-ALT-X {say macro}");
        Ui.Drain();
        Press(window, Key.X, RawInputModifiers.Control | RawInputModifiers.Alt);
        await h.WaitSent(tab, "say macro\r\n");
        Assert.DoesNotContain("\u0018", h.Sent(tab), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Macros_on_typing_keys_run_only_with_AnyMacro()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Any");
        tab.Input.Submit("#KEY q {say q macro}");
        tab.Input.Submit("#KEY F2 {say f2}");
        Ui.Drain();
        // cMUD: "You can also actually assign macros to normal text characters by enabling the 'allow any key' option".
        Assert.False(tab.MacroHandler.HandleKey("Q"));
        Assert.False(tab.MacroHandler.HandleKey("SHIFT-Q"));
        Assert.True(tab.MacroHandler.HandleKey("F2"));
        h.ViewModel.Prefs.Set("AnyMacro", null, "1");
        Assert.True(tab.MacroHandler.HandleKey("Q"));
        await h.WaitSent(tab, "say q macro\r\n");

        Assert.True(AzMud.App.Input.ProfileKeyMacroHandler.IsTypingKey("A"));
        Assert.True(AzMud.App.Input.ProfileKeyMacroHandler.IsTypingKey("SHIFT-1"));
        Assert.True(AzMud.App.Input.ProfileKeyMacroHandler.IsTypingKey("SPACE"));
        Assert.True(AzMud.App.Input.ProfileKeyMacroHandler.IsTypingKey(";"));
        Assert.False(AzMud.App.Input.ProfileKeyMacroHandler.IsTypingKey("CTRL-A"));
        Assert.False(AzMud.App.Input.ProfileKeyMacroHandler.IsTypingKey("KEY8"));
        Assert.False(AzMud.App.Input.ProfileKeyMacroHandler.IsTypingKey("F1"));
        Assert.False(AzMud.App.Input.ProfileKeyMacroHandler.IsTypingKey("UP"));
    }

    [AvaloniaFact]
    public async Task Word_wrap_and_alias_expansion_follow_their_preferences()
    {
        var (h, window, tab) = await ConnectAsync();
        await using var _ = h;
        var box = window.ActiveView!.CommandInput;
        Assert.Equal(Avalonia.Media.TextWrapping.Wrap, box.TextWrapping); // cMUD: on by default
        h.ViewModel.Prefs.Set("WrapCommand", null, "0");
        Ui.Drain();
        Assert.Equal(Avalonia.Media.TextWrapping.NoWrap, box.TextWrapping);

        tab.Input.Submit("#ALIAS kk {kill %1;kick %1}");
        Ui.Drain();
        Assert.False(tab.Input.ExpandAliases);
        Assert.NotEqual("kill %1;kick %1", tab.Input.Complete("kk", 2, outputOnly: false)?.Text);
        h.ViewModel.Prefs.Set("TabExpandAliases", null, "1");
        Assert.True(tab.Input.ExpandAliases);
        Assert.Equal("kill %1;kick %1", tab.Input.Complete("kk", 2, outputOnly: false)?.Text);
        window.Close();
    }
}
