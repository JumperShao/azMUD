using AzMud.Client.Ansi;
using AzMud.Client.Tests.Support;

namespace AzMud.Client.Tests.Session;

/// <summary>
/// A MUD with a VT100 status bar, end to end: the window size the session reports by NAWS is the screen's, the text in
/// the scroll region reaches triggers and the output, and the status rows reach <see cref="ClientSession.ScreenChanged"/>.
/// </summary>
public class VtSessionTests
{
    /// <summary>A fake MUD stream: a 2-row status bar at the bottom of a 40×10 screen, painted after each room.</summary>
    private static string Room(string name, string hp) =>
        $"{name}\r\nExits: north south\r\n" +
        $"\u001b7\u001b[9;1H\u001b[44m HP {hp} \u001b[K\u001b[10;1H\u001b[0m{name}\u001b[K\u001b8" +
        $"<{hp}hp> ";

    [Fact]
    public async Task A_status_bar_goes_to_the_screen_and_the_room_text_to_triggers()
    {
        await using var h = new SessionHarness();
        h.Session.SetWindowSize(40, 10);
        h.Run();
        Assert.Equal((40, 10), (h.Session.Screen.Columns, h.Session.Screen.Rows)); // the NAWS size is the screen's
        var screens = new List<VtDisplay>();
        h.Session.ScreenChanged += (_, d) => screens.Add(d);
        h.AddTrigger("^Exits: (.*)$", "exits");
        h.AddTrigger("HP \\d+", "status seen");

        h.Receive("\u001b[1;8r\u001b[8;1H"); // rows 1-8 scroll, 9 and 10 are the status bar
        h.Receive(Room("Temple", "100"));
        h.Receive("north\r\n" + Room("Square", "95"));

        Assert.Equal(["Temple", "Exits: north south", "<100hp> north", "Square", "Exits: north south"], h.Texts);
        Assert.Equal(2, h.Engine.Executed.Count(c => c == "exits"));
        Assert.DoesNotContain("status seen", h.Engine.Executed); // the status rows are not lines
        var bottom = h.Session.ScreenDisplay.Bottom;
        Assert.Equal([" HP 95", "Square"], bottom.Select(l => l.Text.TrimEnd()));
        Assert.Same(h.Session.ScreenDisplay, screens[^1]);
        Assert.Equal(" HP 100", screens.First(s => s.FixedRows == 2).Bottom[0].Text.TrimEnd());
    }

    [Fact]
    public async Task A_new_connection_resets_the_screen()
    {
        await using var h = new SessionHarness();
        await h.ConnectAsync();
        h.Receive("\u001b[1;22r\u001b[23;1HStatus");
        Assert.Equal(1, h.Session.ScreenDisplay.FixedRows);
        await h.Session.DisconnectAsync();
        h.Run();
        h.NewTransport();
        await h.ConnectAsync();
        Assert.Same(VtDisplay.Empty, h.Session.ScreenDisplay);
        Assert.False(h.Session.Screen.HasScrollRegion);
    }

    [Fact]
    public async Task Cursor_position_reports_are_answered_with_the_window_size()
    {
        await using var h = new SessionHarness();
        await h.ConnectAsync();
        h.Session.SetWindowSize(100, 30);
        h.Run();
        // Some MUDs find the screen size by moving the cursor as far as it goes and asking where it is.
        h.Receive("\u001b[999;999H\u001b[6n");
        await h.WaitForSentAsync("\u001b[30;100R");
        Assert.Empty(h.Texts);
    }

    [Fact]
    public async Task Without_vt100_the_status_text_is_output()
    {
        await using var h = new SessionHarness(options: new ClientSessionOptions { Ansi = new AnsiParserOptions { Vt100 = false } });
        h.Receive("\u001b[1;8r\u001b[8;1H" + Room("Temple", "100") + "\r\n");
        Assert.Equal(["Temple", "Exits: north south", " HP 100 Temple<100hp> "], h.Texts);
        Assert.Same(VtDisplay.Empty, h.Session.ScreenDisplay);
    }
}
