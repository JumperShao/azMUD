using AzMud.App.Controls;
using AzMud.App.Input;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Client.Ansi;
using AzMud.Core.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's VT102 emulation (<c>DoVT100</c>) in the window: a MUD's status bar (the rows outside its scroll region) in fixed
/// panes above and below the output, a full-screen program over it, the window size reported by NAWS, and character
/// mode's keys in the cursor-key and keypad modes.
/// </summary>
public class Vt100Tests
{
    private static async Task<(TransportHarness H, MainWindow Window, SessionViewModel Tab)> ConnectAsync(params (string Id, string Value)[] prefs)
    {
        var h = TransportHarness.Create();
        foreach (var (id, value) in prefs) h.ViewModel.Prefs.Set(id, null, value);
        var window = new MainWindow { DataContext = h.ViewModel, Width = 1000, Height = 700 };
        window.Show();
        Ui.Drain();
        var tab = await h.ConnectAsync("Status");
        // The screen is the size reported by NAWS (after the output's layout and the NAWS debounce).
        await Ui.WaitUntil(() => tab.TerminalRows > 5 && tab.Client!.Client.Screen.Rows == tab.TerminalRows
                                                      && tab.Client.Client.Screen.Columns == tab.TerminalColumns, what: "the screen's size");
        return (h, window, tab);
    }

    private static string Status(int rows, string hp, string room) =>
        $"\u001b7\u001b[{rows - 1};1H\u001b[1;37;44m HP {hp} \u001b[K\u001b[{rows};1H\u001b[0m{room}\u001b[K\u001b8";

    private static List<string> Rows(MudTextView pane)
    {
        var rows = new List<string>();
        if (pane.Buffer is { } b)
            for (var i = b.FirstIndex; i < b.EndIndex; i++) rows.Add(b[i].Text.TrimEnd());
        return rows;
    }

    private static bool Shown(MudTextView pane) => pane.Parent is Border { IsVisible: true };

    [AvaloniaFact]
    public async Task A_status_bar_outside_the_scroll_region_is_a_fixed_pane_below_the_output()
    {
        var (h, window, tab) = await ConnectAsync();
        await using var _ = h;
        var output = window.ActiveView!.Output;
        var rows = tab.TerminalRows;
        Assert.False(Shown(output.StatusBottom));
        Assert.False(Shown(output.StatusTop));

        h.ServerSend(tab, $"\u001b[1;{rows - 2}r\u001b[{rows - 2};1HWelcome to the MUD.\r\n{Status(rows, "100", "Temple")}<100hp> ");
        await Ui.WaitUntil(() => Rows(output.StatusBottom).Count == 2, what: "the status pane");
        Assert.True(Shown(output.StatusBottom));
        Assert.Equal([" HP 100", "Temple"], Rows(output.StatusBottom));
        Assert.False(Shown(output.StatusTop));
        // The room text is output (and seen by triggers); the status bar is not.
        Assert.Contains("Welcome to the MUD.", TransportHarness.Lines(tab));
        Assert.DoesNotContain(TransportHarness.Lines(tab), l => l.Contains("HP 100"));
        // The status rows keep their colours: the pane shows the rows as the MUD painted them.
        var hp = output.StatusBottom.Buffer![output.StatusBottom.Buffer.FirstIndex];
        Assert.Equal(AnsiPalette.ZMud[4], hp.Runs[0].Style.Background);

        // The pane is as tall as its rows; the size reported by NAWS stays the whole area's, the pane's rows included.
        Ui.Drain();
        Assert.Equal(2 * output.Main.RowHeight, output.StatusBottom.Height, 3);
        await Task.Delay(300);
        Ui.Drain();
        Assert.Equal(rows, tab.TerminalRows);
        Assert.Equal(rows, tab.Client!.Client.Screen.Rows);

        // Updated in place, and printed with the screen.
        h.ServerSend(tab, "north\r\nThe Square.\r\n" + Status(rows, "95", "Square"));
        await Ui.WaitUntil(() => Rows(output.StatusBottom).FirstOrDefault() == " HP 95", what: "the status update");
        Assert.Equal([" HP 95", "Square"], Rows(output.StatusBottom));
        Assert.Contains("The Square.", TransportHarness.Lines(tab));
        Assert.Equal("Square", output.GetScreenLines()[^1].Text.TrimEnd());
        Ui.Drain();
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "vt100-status-bar.png");

        // The MUD resets its scroll region: no status rows any more.
        h.ServerSend(tab, "\u001b[r");
        await Ui.WaitUntil(() => !Shown(output.StatusBottom), what: "the pane to close");
        Assert.Empty(tab.VtBottomRows);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_status_bar_above_the_region_is_a_pane_above_the_output()
    {
        var (h, window, tab) = await ConnectAsync();
        await using var _ = h;
        var output = window.ActiveView!.Output;
        var rows = tab.TerminalRows;
        h.ServerSend(tab, $"\u001b[2;{rows}r\u001b[1;1H\u001b[7m Score 10 \u001b[0m\u001b[{rows};1Hline one\r\n");
        await Ui.WaitUntil(() => Shown(output.StatusTop), what: "the top pane");
        Assert.Equal([" Score 10"], Rows(output.StatusTop));
        Assert.False(Shown(output.StatusBottom));
        Assert.Equal(output.Main.RowHeight, output.StatusTop.Height, 3);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_full_screen_program_covers_the_output_until_it_ends()
    {
        var (h, window, tab) = await ConnectAsync();
        await using var _ = h;
        var output = window.ActiveView!.Output;
        var rows = tab.TerminalRows;
        h.ServerSend(tab, "$ vi notes\r\n\u001b[?1049h\u001b[H~\r\n~\r\n" + $"\u001b[{rows};1H\"notes\" 2L");
        await Ui.WaitUntil(() => Shown(output.FullScreen), what: "the full screen");
        Assert.Equal(rows, Rows(output.FullScreen).Count);
        Assert.Equal("~", Rows(output.FullScreen)[0]);
        Assert.Equal("\"notes\" 2L", Rows(output.FullScreen)[^1]);
        Assert.Equal(rows, output.GetScreenLines().Count); // printing the screen prints the program's
        Assert.DoesNotContain(TransportHarness.Lines(tab), l => l.StartsWith('~'));
        Ui.Drain();
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "vt100-full-screen.png");

        h.ServerSend(tab, "\u001b[?1049l$ ");
        await Ui.WaitUntil(() => !Shown(output.FullScreen), what: "the scrollback again");
        Assert.Null(tab.VtScreenRows);
        Assert.Contains("$ vi notes", TransportHarness.Lines(tab));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Character_mode_keys_follow_the_cursor_key_and_keypad_modes()
    {
        var (h, window, tab) = await ConnectAsync(("CharMode", "1"));
        await using var _ = h;
        var output = window.ActiveView!.Output;
        var at = output.TranslatePoint(new Point(40, 40), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Ui.Drain();
        Assert.True(tab.IsCharTyping);

        h.ServerSend(tab, "\u001b[?1h\u001b=");
        await Ui.WaitUntil(() => tab.VtCursorKeysApplication && tab.VtKeypadApplication, what: "the application modes");
        h.Transport(tab).ClearWritten();
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        window.KeyPress(Key.NumPad8, RawInputModifiers.None, PhysicalKey.NumPad8, null);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.NumPadEnter, null);
        Ui.Drain();
        await h.WaitSent(tab, "\u001bOM");
        Assert.Equal("\u001bOA\u001bOx\u001bOM", h.Sent(tab)); // the keypad's walk (KeypadNav) does not run
        // cMUD's list of keys that do not send is empty in VT100 keypad mode: PageUp and PageDown send too.
        h.Transport(tab).ClearWritten();
        window.KeyPress(Key.PageUp, RawInputModifiers.None, PhysicalKey.PageUp, null);
        window.KeyPress(Key.PageDown, RawInputModifiers.None, PhysicalKey.PageDown, null);
        Ui.Drain();
        await h.WaitSent(tab, "\u001b[6~");
        Assert.Equal("\u001b[5~\u001b[6~", h.Sent(tab));
        Assert.False(output.Main.IsScrolledBack);

        h.ServerSend(tab, "\u001b[?1l\u001b>");
        await Ui.WaitUntil(() => !tab.VtCursorKeysApplication && !tab.VtKeypadApplication, what: "the normal modes");
        h.Transport(tab).ClearWritten();
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        Ui.Drain();
        await h.WaitSent(tab, "\u001b[B");
        window.Close();
    }

    [Fact]
    public void Keypad_application_codes()
    {
        Assert.Equal("\u001bOp", CharacterModeKeys.KeypadApplicationCode("KEY_PAD0"));
        Assert.Equal("\u001bOy", CharacterModeKeys.KeypadApplicationCode("KEY_PAD9"));
        Assert.Equal("\u001bOn", CharacterModeKeys.KeypadApplicationCode("KEY_PAD."));
        Assert.Equal("\u001bOk", CharacterModeKeys.KeypadApplicationCode("KEY_PAD+"));
        Assert.Equal("\u001bOm", CharacterModeKeys.KeypadApplicationCode("KEY_PAD-"));
        Assert.Equal("\u001bOj", CharacterModeKeys.KeypadApplicationCode("KEY_PAD*"));
        Assert.Equal("\u001bOo", CharacterModeKeys.KeypadApplicationCode("KEY_PAD/"));
        Assert.Null(CharacterModeKeys.KeypadApplicationCode("CTRL-KEY_PAD8"));
        Assert.Null(CharacterModeKeys.KeypadApplicationCode("F1"));
        Assert.Equal("\u001bOD", CharacterModeKeys.Translate(Key.Left, KeyModifiers.None, cursorKeysApplication: true));
        Assert.Equal("\u001b[D", CharacterModeKeys.Translate(Key.Left, KeyModifiers.None));
    }

    [AvaloniaFact]
    public async Task With_VT102_emulation_off_the_status_text_is_output()
    {
        var (h, window, tab) = await ConnectAsync(("DoVT100", "0"));
        await using var _ = h;
        var output = window.ActiveView!.Output;
        var rows = tab.TerminalRows;
        h.ServerSend(tab, $"\u001b[1;{rows - 2}r\u001b[{rows - 2};1H{Status(rows, "100", "Temple")}ready\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Any(l => l.EndsWith("ready")), what: "the line");
        Assert.Contains(TransportHarness.Lines(tab), l => l == " HP 100 Templeready");
        Assert.False(Shown(output.StatusBottom));

        // On again (at once, for the text that follows).
        h.ViewModel.Prefs.Set("DoVT100", null, "1");
        Ui.Drain();
        Assert.True(tab.Client!.Client.Options.Ansi.Vt100);
        h.ServerSend(tab, $"\u001b[1;{rows - 2}r\u001b[{rows - 2};1H{Status(rows, "90", "Hall")}");
        await Ui.WaitUntil(() => Rows(output.StatusBottom).Count == 2, what: "the status pane");
        window.Close();
    }

    [AvaloniaFact]
    public void The_panes_show_the_view_models_rows()
    {
        // The view model's side alone (no MUD): what the output binds to.
        var h = TransportHarness.Create();
        var tab = h.ViewModel.Active;
        tab.ApplyScreen(new VtDisplay([new StyledLine("top")], [new StyledLine("a"), new StyledLine("b")], null, true, false));
        Assert.Equal("top", Assert.Single(tab.VtTopRows).Text);
        Assert.Equal(2, tab.VtBottomRows.Count);
        Assert.True(tab.VtCursorKeysApplication);
        tab.ApplyScreen(VtDisplay.Empty);
        Assert.Empty(tab.VtTopRows);
        Assert.False(tab.VtCursorKeysApplication);
        h.ViewModel.Dispose();
    }
}
