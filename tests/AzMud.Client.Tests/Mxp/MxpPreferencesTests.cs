using AzMud.Client.Ansi;
using AzMud.Client.Mxp;
using AzMud.Client.Tests.Support;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Mxp;

/// <summary>cMUD's MXP preferences (underline, Debug MXP, the Elements and Tags pages) and &lt;FRAME&gt; redirection.</summary>
public class MxpPreferencesTests
{
    private const string Secure = "\x1B[1z";

    private sealed class Probe
    {
        public Probe(MxpDisplayOptions display)
        {
            Mxp = new MxpProcessor(new MxpOptions { Display = display });
            Parser = new AnsiParser { Mxp = Mxp };
            Parser.LineCompleted += Lines.Add;
            Mxp.WindowLine += (w, l) => Windows.Add((w, l));
            Mxp.TagReceived += Tags.Add;
        }

        public MxpProcessor Mxp { get; }
        public AnsiParser Parser { get; }
        public List<StyledLine> Lines { get; } = new();
        public List<(string Window, StyledLine Line)> Windows { get; } = new();
        public List<MxpTagEventArgs> Tags { get; } = new();
        public List<string> Texts => Lines.Select(l => l.Text).ToList();

        public Probe Feed(string text)
        {
            Parser.Feed(text);
            return this;
        }
    }

    [Fact]
    public void Links_are_underlined_unless_MXPUnderline_is_off()
    {
        var display = new MxpDisplayOptions();
        var p = new Probe(display).Feed(Secure + "<send>north</send>\n");
        Assert.True(p.Lines[0].StyleAt(0).Has(TextAttributes.Underline));
        display.UnderlineLinks = false;
        p.Feed(Secure + "<send>south</send>\n");
        Assert.False(p.Lines[1].StyleAt(0).Has(TextAttributes.Underline));
        Assert.NotNull(p.Lines[1].StyleAt(0).Link); // still a link
    }

    [Fact]
    public void Debug_MXP_shows_the_tags_as_well()
    {
        var p = new Probe(new MxpDisplayOptions { ShowTags = true }).Feed("<b>bold</b> text\n");
        Assert.Equal("<b>bold</b> text", p.Texts[0]);
        var line = p.Lines[0];
        Assert.True(line.StyleAt(line.Text.IndexOf("bold", StringComparison.Ordinal)).Has(TextAttributes.Bold)); // still interpreted
        Assert.True(line.StyleAt(0).Has(TextAttributes.Italic)); // the tag in the debug style
    }

    [Fact]
    public void A_disabled_element_is_ignored_and_its_text_shown()
    {
        var display = new MxpDisplayOptions();
        display.SetEnabled("send", false);
        var p = new Probe(display).Feed(Secure + "<send href=\"kill rat\">a rat</send> is here\n");
        Assert.Equal("a rat is here", p.Texts[0]);
        Assert.Null(p.Lines[0].StyleAt(0).Link);
        display.SetEnabled("SEND", true);
        p.Feed(Secure + "<send href=\"kill rat\">a rat</send>\n");
        Assert.NotNull(p.Lines[1].StyleAt(0).Link);
    }

    [Fact]
    public void Line_tags_can_be_gagged_coloured_sent_to_a_window_or_switched_off()
    {
        var display = new MxpDisplayOptions();
        display.SetLineTags([
            MxpLineTagOptions.Parse("20 gag", out _)!,
            MxpLineTagOptions.Parse("21 fore=red back=#000080", out _)!,
            MxpLineTagOptions.Parse("22 window=Chat", out _)!,
            MxpLineTagOptions.Parse("23 off", out _)!,
        ]);
        var p = new Probe(display).Feed(Secure + "<!ELEMENT Tell '<color green>' TAG=23>\n");
        p.Feed("\x1B[20zspam line\nshown\n\x1B[21zred line\n\x1B[22zBob: hi\n\x1B[23ztell text\nlast\n");
        Assert.Equal(["shown", "red line", "tell text", "last"], p.Texts);
        var red = p.Lines[1].StyleAt(0);
        Assert.Equal(RgbColor.FromHex("#FF0000"), red.Foreground);
        Assert.Equal(RgbColor.FromHex("#000080"), red.Background);
        Assert.Equal(("Chat", "Bob: hi"), (p.Windows[0].Window, p.Windows[0].Line.Text));
        Assert.True(p.Lines[2].StyleAt(0).Foreground.IsDefault); // the tag is off: not even the MUD's element applies
        Assert.True(p.Lines[3].StyleAt(0).Foreground.IsDefault); // the next line is normal again
    }

    [Fact]
    public void Line_tag_rows_are_validated()
    {
        Assert.Null(MxpLineTagOptions.Parse("19 gag", out var low));
        Assert.NotNull(low);
        Assert.Null(MxpLineTagOptions.Parse("30 blink", out var word));
        Assert.Contains("blink", word);
        Assert.Null(MxpLineTagOptions.Parse("30 fore=notacolour", out var colour));
        Assert.NotNull(colour);
        Assert.Equal(new MxpLineTagOptions(30, Gag: true, Window: "Chat"), MxpLineTagOptions.Parse("30: gag, window=Chat", out _));
    }

    [Fact]
    public void Frame_redirect_sends_the_text_to_the_frame_until_top_or_previous()
    {
        var p = new Probe(new MxpDisplayOptions());
        p.Feed(Secure + "<FRAME Name=Map Action=OPEN Align=right>\n");
        p.Feed(Secure + "<FRAME Map REDIRECT>\nmap row 1\nmap row 2\n");
        p.Feed(Secure + "<FRAME Chat REDIRECT>\nchat line\n");
        p.Feed(Secure + "<FRAME _previous REDIRECT>\nmap row 3\n");
        p.Feed(Secure + "<FRAME _top REDIRECT>\nmain text\n");
        Assert.Equal(["main text"], p.Texts);
        Assert.Equal([("Map", "map row 1"), ("Map", "map row 2"), ("Chat", "chat line"), ("Map", "map row 3")],
            p.Windows.Select(w => (w.Window, w.Line.Text)));
        Assert.Equal(5, p.Tags.Count(t => t.Tag == "FRAME")); // every FRAME is passed on to the UI
    }

    [Fact]
    public void Closing_the_frame_ends_its_redirection()
    {
        var p = new Probe(new MxpDisplayOptions());
        p.Feed(Secure + "<FRAME Name=Map Action=REDIRECT>\nin the map\n" + Secure + "<FRAME Name=Map Action=CLOSE>\nback in main\n");
        Assert.Equal(["back in main"], p.Texts);
        Assert.Null(p.Mxp.RedirectFrame);
    }

    [Fact]
    public void The_tag_table_lists_the_muds_elements_and_entities_and_the_built_in_ones()
    {
        var p = new Probe(new MxpDisplayOptions());
        p.Feed(Secure + "<!ELEMENT RName '<font color=red>' FLAG=RoomName>\n" + Secure + "<!ELEMENT Chat '<color green>' TAG=20 OPEN>\n"
               + Secure + "<!ENTITY hp 100><!ENTITY pw secret PRIVATE>\n");
        var elements = p.Mxp.DescribeElements();
        var chat = Assert.Single(elements, e => e.Name == "Chat");
        Assert.Equal((MxpElementOrigin.Mud, true, 20, "<color green>"), (chat.Origin, chat.Open, chat.LineTag, chat.Definition));
        Assert.Equal("RoomName", elements.Single(e => e.Name == "RName").Flag);
        Assert.Contains(elements, e => e is { Name: "SEND", Origin: MxpElementOrigin.System, Open: false });
        Assert.Contains(elements, e => e is { Name: "B", Origin: MxpElementOrigin.System, Open: true });
        var entities = p.Mxp.DescribeEntities();
        Assert.Contains(new MxpEntitySummary("hp", "100", MxpElementOrigin.Mud, false), entities);
        Assert.Contains(new MxpEntitySummary("pw", null, MxpElementOrigin.Mud, true), entities);
        Assert.Contains(entities, e => e is { Name: "lt", Value: "<", Origin: MxpElementOrigin.System });
    }

    [Fact]
    public void Mxp_command_definitions_are_user_elements_in_the_session()
    {
        var h = new SessionHarness();
        h.Session.ShowMxp("<!ELEMENT mine '<b>'>");
        h.Session.ShowMxp("<mine>x</mine>");
        Assert.True(h.Lines[^1].StyleAt(0).Has(TextAttributes.Bold)); // kept between #MXP calls
        Assert.Contains(h.Session.DescribeMxpElements(), e => e is { Name: "mine", Origin: MxpElementOrigin.User });
    }
}
