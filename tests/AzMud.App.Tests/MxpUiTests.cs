using AzMud.App.Docking;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Client.Mxp;
using AzMud.Core.Text;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// The MXP the window acts on: &lt;FRAME&gt; as named windows, &lt;RELOCATE&gt; (asking first), the MXP preferences
/// (ExpandMXP, MXPCommandMenu, DownloadImage, the line tags, elements switched off) and the debugger's MXP tab.
/// </summary>
public class MxpUiTests
{
    private const string Secure = "\x1B[1z";

    private static async Task<(TransportHarness H, SessionViewModel Tab)> Connect(FakeWindowService? windows = null)
    {
        var h = TransportHarness.Create(windows: windows);
        var tab = await h.ConnectAsync("Mxp");
        tab.Client!.Client.SetMxpEnabled(true);
        return (h, tab);
    }

    private static async Task Receive(TransportHarness h, SessionViewModel tab, string text, Func<bool> until, string what)
    {
        h.ServerSend(tab, text);
        await Ui.WaitUntil(until, what: what);
        Ui.Drain();
    }

    [AvaloniaFact]
    public async Task Frames_are_named_windows_docked_or_floating_that_redirect_and_close()
    {
        var (h, tab) = await Connect();
        await using var _ = h;
        await Receive(h, tab, Secure + "<FRAME Name=Map Title=\"The map\" Internal Align=right>\r\n", () => tab.FindNamedWindow("Map") is not null, "the Map frame");
        var map = tab.FindNamedWindow("Map")!;
        var tool = tab.Layout.WindowTool(map)!;
        Assert.Equal("The map", tool.Title);
        Assert.False(tab.Layout.IsFloating(tool)); // INTERNAL: docked to the MUD window
        Assert.Contains("Map", tab.MxpFrames);

        await Receive(h, tab, Secure + "<FRAME Name=Popup>\r\n", () => tab.FindNamedWindow("Popup") is not null, "the Popup frame");
        Assert.True(tab.Layout.IsFloating(tab.Layout.WindowTool(tab.FindNamedWindow("Popup")!)!)); // not internal: its own window

        await Receive(h, tab, Secure + "<FRAME Map REDIRECT>\r\nrow one\r\n" + Secure + "<FRAME _top REDIRECT>\r\nback home\r\n",
            () => TransportHarness.Lines(tab).Contains("back home"), "the main text");
        Assert.Equal("row one", map.Output[map.Output.EndIndex - 1].Text);
        Assert.DoesNotContain("row one", TransportHarness.Lines(tab));

        await Receive(h, tab, Secure + "<FRAME Name=Map Action=CLOSE>\r\n", () => tab.FindNamedWindow("Map") is null, "the frame closed");
    }

    [AvaloniaFact]
    public async Task Frames_take_their_size_and_position()
    {
        var (h, tab) = await Connect();
        await using var _ = h;
        tab.Layout.ScreenArea = () => (0, 0, 1600, 1000, 1);
        tab.Layout.MainArea = () => (1000, 700);

        // Floating at Left/Top, Width × Height (pixels, % of the screen, characters); a negative Left from the right edge.
        await Receive(h, tab, Secure + "<FRAME Name=Chat Left=100 Top=10% Width=400 Height=200 Scrolling=no>\r\n",
            () => tab.FindNamedWindow("Chat") is not null, "the Chat frame");
        var chat = tab.FindNamedWindow("Chat")!;
        var floating = tab.Layout.WindowOf(tab.Layout.WindowTool(chat)!)!;
        Assert.Equal((100d, 100d, 400d, 200d), (floating.X, floating.Y, floating.Width, floating.Height));
        Assert.False(chat.IsScrolling);
        await Receive(h, tab, Secure + "<FRAME Name=Corner Left=-300 Top=0 Width=300 Height=50%>\r\n",
            () => tab.FindNamedWindow("Corner") is not null, "the Corner frame");
        var corner = tab.Layout.WindowOf(tab.Layout.WindowTool(tab.FindNamedWindow("Corner")!)!)!;
        Assert.Equal((1300d, 0d, 300d, 500d), (corner.X, corner.Y, corner.Width, corner.Height));

        // Internal: docked at its edge, its Width beside the output or its Height above it (a share of the tab).
        await Receive(h, tab, Secure + "<FRAME Name=Side Internal Align=Right Width=30%>\r\n",
            () => tab.FindNamedWindow("Side") is not null, "the Side frame");
        var side = tab.Layout.WindowTool(tab.FindNamedWindow("Side")!)!;
        Assert.Equal(DockIds.Right, tab.Layout.DockIdOf(side));
        Assert.Equal(0.3, tab.Layout.DockProportionOf(side), 3);
        await Receive(h, tab, Secure + "<FRAME Name=Banner Internal Align=Top Height=140>\r\n",
            () => tab.FindNamedWindow("Banner") is not null, "the Banner frame");
        var banner = tab.Layout.WindowTool(tab.FindNamedWindow("Banner")!)!;
        Assert.Equal(DockIds.Top, tab.Layout.DockIdOf(banner));
        Assert.Equal(0.2, tab.Layout.DockProportionOf(banner), 3);
    }

    [Fact]
    public void Frame_attributes_parse_as_MakeWindow_options_with_negative_positions()
    {
        var o = MakeWindowOptions.ParseFrame(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            { ["name"] = "Map", ["left"] = "-20c", ["top"] = "-10%", ["width"] = "20c", ["height"] = "10%", ["scrolling"] = "no" });
        Assert.Equal(new WindowCoordinate(20, WindowUnit.Characters, FromEnd: true), o.Left);
        Assert.False(o.Scrolling);
        var b = o.Bounds(0, 0, 1000, 800, 8, 16);
        Assert.Equal((840d, 720d, 160d, 80d), (b.X, b.Y, b.Width, b.Height));
        Assert.Null(MakeWindowOptions.Parse(new Dictionary<string, string> { ["left"] = "-20" }).Left); // #MAKEWINDOW: no negatives
    }

    [AvaloniaFact]
    public async Task Relocate_asks_first_and_moves_the_connection()
    {
        var windows = new FakeWindowService();
        var (h, tab) = await Connect(windows);
        await using var _ = h;
        windows.DialogAnswers.Enqueue(1); // Stay
        await Receive(h, tab, Secure + "<RELOCATE other.example 5000>\r\n", () => windows.Dialogs.Any(d => d.Kind == "yesno"), "the question");
        Assert.Contains("other.example:5000", windows.Dialogs[^1].Caption);
        Assert.DoesNotContain(TransportHarness.Lines(tab), l => l.Contains("moved the connection", StringComparison.Ordinal));

        windows.DialogAnswers.Enqueue(0); // Connect
        await Receive(h, tab, Secure + "<RELOCATE other.example 5000>\r\n",
            () => TransportHarness.Lines(tab).Any(l => l.Contains("moved the connection to other.example:5000", StringComparison.Ordinal)), "the move");
        await Ui.WaitUntil(() => tab.Client!.Client.IsConnected, what: "connected again");
    }

    [AvaloniaFact]
    public async Task Relocate_without_ReportRelocate_moves_without_asking()
    {
        var windows = new FakeWindowService();
        var (h, tab) = await Connect(windows);
        await using var _ = h;
        h.ViewModel.Prefs.Set("ReportRelocate", null, "0");
        await Receive(h, tab, Secure + "<RELOCATE third.example 6000>\r\n",
            () => TransportHarness.Lines(tab).Any(l => l.Contains("third.example:6000", StringComparison.Ordinal)), "the move");
        Assert.DoesNotContain(windows.Dialogs, d => d.Kind == "yesno");
    }

    [AvaloniaFact]
    public async Task ExpandMXP_shows_typed_tags_and_MXPCommandMenu_off_sends_link_commands_as_they_are()
    {
        var (h, tab) = await Connect();
        await using var _ = h;
        var prefs = h.ViewModel.Prefs;
        tab.Input.Submit("<b>not expanded</b>");
        await h.WaitSent(tab, "<b>not expanded</b>\r\n"); // off by default: sent to the MUD

        prefs.Set("ExpandMXP", null, "1");
        tab.Input.Submit("<b>shown here</b>");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Contains("shown here"), what: "the expanded line");
        var line = tab.Output[tab.Output.EndIndex - 1];
        Assert.True(line.StyleAt(0).Has(TextAttributes.Bold));
        Assert.DoesNotContain("shown here", h.Sent(tab));

        var link = MxpLink.ForSend(["#echo hi;look"], [], false, null).Format();
        tab.OpenLinkCommand.Execute(link);
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Contains("hi"), what: "the #echo ran");
        prefs.Set("MXPCommandMenu", null, "0");
        tab.OpenLinkCommand.Execute(link);
        await h.WaitSent(tab, "#echo hi;look\r\n");
    }

    [AvaloniaFact]
    public async Task The_MXP_preferences_reach_the_session()
    {
        var (h, tab) = await Connect();
        await using var _ = h;
        var prefs = h.ViewModel.Prefs;
        var profile = tab.Session!.Profile;
        var options = tab.Client!.Client.Options.Mxp;
        prefs.Set("MXPTags", profile, "20 gag\n21 window=Chat");
        prefs.Set("MXPDebug", profile, "1");
        prefs.Set("MXPUnderline", null, "0");
        Assert.True(options.ShowTags);
        Assert.False(options.UnderlineLinks);
        Assert.False(tab.UnderlineLinks);
        Assert.True(options.LineTag(20)!.Gag);
        Assert.Equal("Chat", options.LineTag(21)!.Window);
        Assert.NotNull(prefs.Definition("MXPTags").Check("19 gag")); // validated
        prefs.Set("MXPDebug", profile, "0");

        await Receive(h, tab, "\x1B[20zspam\r\n\x1B[21zBob chats\r\nnormal\r\n", () => TransportHarness.Lines(tab).Contains("normal"), "the lines");
        Assert.DoesNotContain("spam", TransportHarness.Lines(tab));
        Assert.DoesNotContain("Bob chats", TransportHarness.Lines(tab));
        Assert.Equal("Bob chats", tab.FindNamedWindow("Chat")!.Output[0].Text);
    }

    [AvaloniaFact]
    public async Task The_debugger_MXP_tab_lists_the_tables_and_switches_elements_off()
    {
        var (h, tab) = await Connect();
        await using var _ = h;
        await Receive(h, tab, Secure + "<!ELEMENT Loot '<color gold>'><!ENTITY hp 250>\r\n" + Secure + "<Loot>coins</Loot>\r\n",
            () => TransportHarness.Lines(tab).Contains("coins"), "the loot line");
        var tables = tab.MxpTables;
        tables.IsShown = true;
        Assert.Contains(tables.Elements, r => r is { Name: "Loot", Origin: "MUD" });
        Assert.Contains(tables.Elements, r => r is { Name: "SEND", Origin: "System" });
        Assert.Contains(tables.Entities, e => e is { Name: "hp", Value: "250" });
        tables.Filter = "MUD";
        Assert.All(tables.Elements, r => Assert.Equal("MUD", r.Origin));

        tables.Elements.Single(r => r.Name == "Loot").IsEnabled = false;
        Assert.Equal("Loot", h.ViewModel.Prefs.Get("MXPDisabledElements", tab.Session!.Profile));
        Assert.True(tab.Client!.Client.Options.Mxp.IsDisabled("loot"));
        await Receive(h, tab, Secure + "<Loot>more coins</Loot>\r\n", () => TransportHarness.Lines(tab).Contains("more coins"), "plain text");
        Assert.True(tab.Output[tab.Output.EndIndex - 1].StyleAt(0).Foreground.IsDefault);
    }
}
