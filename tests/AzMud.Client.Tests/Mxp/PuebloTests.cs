using AzMud.Client.Ansi;
using AzMud.Client.Mxp;
using AzMud.Client.Tests.Support;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Mxp;

/// <summary>
/// cMUD's Pueblo emulation (help, "Pueblo Emulation"): "This world is Pueblo … enhanced" is answered with
/// <c>PUEBLOCLIENT 2.01</c>, and Pueblo's HTML is read by the MXP engine (<c>xch_cmd</c>/<c>xch_hint</c> as
/// <c>&lt;SEND&gt;</c>, <c>&lt;IMG&gt;</c> as <c>&lt;IMAGE&gt;</c>, <c>xch_mudtext</c> switching modes).
/// </summary>
public class PuebloTests
{
    private static MxpLink LinkAt(StyledLine line, string text) => MxpLink.Parse(line.StyleAt(line.Text.IndexOf(text, StringComparison.Ordinal)).Link!);

    [Fact]
    public async Task The_banner_is_answered_and_Pueblo_links_become_send_links()
    {
        await using var h = new SessionHarness();
        await h.ConnectAsync();
        h.Receive("Welcome!\r\nThis world is Pueblo 1.10 Enhanced.\r\n");
        await h.WaitForSentAsync("PUEBLOCLIENT");
        Assert.Matches("PUEBLOCLIENT 2\\.01 md5=\"[0-9a-f]{32}\"\r\n", h.Sent);
        Assert.True(h.Session.IsPuebloActive);
        Assert.Contains("This world is Pueblo 1.10 Enhanced.", h.Texts); // the banner is still shown

        h.Receive("</xch_mudtext><img xch_mode=html>Go <a xch_cmd=\"look\" xch_hint=\"Look around\">here</a> or <a href=\"http://pueblo.example/\">there</a>\r\n");
        var line = h.Lines[^1];
        Assert.Equal("Go here or there", line.Text);
        var send = LinkAt(line, "here");
        Assert.Equal(MxpLinkKind.Send, send.Kind);
        Assert.Equal(["look"], send.Commands);
        Assert.Equal("Look around", send.Tooltip);
        Assert.Equal("http://pueblo.example/", LinkAt(line, "there").Url);

        // <xch_mudtext> goes back to the MUD's plain text: secure tags are text again.
        h.Receive("<xch_mudtext><a xch_cmd=look>x</a>\r\n");
        Assert.Equal("<a xch_cmd=look>x</a>", h.Lines[^1].Text);
    }

    [Fact]
    public async Task Detection_is_a_preference()
    {
        await using var h = new SessionHarness(options: new ClientSessionOptions { DetectPueblo = false });
        await h.ConnectAsync();
        h.Receive("This world is Pueblo enhanced.\r\n");
        h.Run();
        Assert.DoesNotContain("PUEBLOCLIENT", h.Sent);
        Assert.False(h.Session.IsPuebloActive);

        // DoPueblo off: #PUEBLO still answers, but no Pueblo tags are read.
        await using var off = new SessionHarness(options: new ClientSessionOptions { EnablePueblo = false });
        await off.ConnectAsync();
        off.Receive("This world is Pueblo 2.50 enhanced\r\n");
        off.Run();
        Assert.DoesNotContain("PUEBLOCLIENT", off.Sent);
        ((AzMud.Core.Scripting.IClientHost)off.Session).StartPueblo();
        await off.WaitForSentAsync("PUEBLOCLIENT");
        Assert.False(off.Session.IsPuebloActive);
    }

    [Fact]
    public void Img_is_an_inline_image_and_ismap_an_image_map()
    {
        var mxp = new MxpProcessor { Pueblo = true };
        var parser = new AnsiParser { Mxp = mxp };
        var lines = new List<StyledLine>();
        parser.LineCompleted += lines.Add;
        parser.Feed("</xch_mudtext><a xch_cmd=\"go\"><img src=\"http://pueblo.example/maps/town.gif\" width=64 ismap></a> <img src=door.png>\r\n");
        var line = lines[^1];
        var map = line.StyleAt(0);
        Assert.Equal(new InlineImage("town.gif", "http://pueblo.example/maps/") { Width = 64, IsMap = true }, map.Image);
        Assert.Equal(["go"], MxpLink.Parse(map.Link!).Commands);
        Assert.Equal(new InlineImage("door.png"), line.StyleAt(2).Image);
    }

    [Fact]
    public void Font_fgcolor_and_xch_pane_as_a_frame_when_popups_are_allowed()
    {
        foreach (var popups in new[] { true, false })
        {
            var mxp = new MxpProcessor { Pueblo = true, PuebloPopups = popups };
            var parser = new AnsiParser { Mxp = mxp };
            var lines = new List<StyledLine>();
            var tags = new List<MxpTagEventArgs>();
            parser.LineCompleted += lines.Add;
            mxp.TagReceived += tags.Add;
            parser.Feed("</xch_mudtext><font fgcolor=red bgcolor=#0000ff>hot</font><xch_pane action=open name=Map title=\"Town map\">\r\n");
            var style = lines[^1].StyleAt(0);
            Assert.Equal("hot", lines[^1].Text);
            Assert.Equal(RgbColor.FromHex("#FF0000"), style.Foreground);
            Assert.Equal(RgbColor.FromHex("#0000FF"), style.Background);
            if (popups)
            {
                var frame = Assert.Single(tags, t => t.Tag == "FRAME");
                Assert.Equal("Map", frame.Attributes["name"]);
                Assert.Equal("open", frame.Attributes["action"]);
                Assert.Equal("Town map", frame.Attributes["title"]);
            }
            else Assert.DoesNotContain(tags, t => t.Tag == "FRAME");
        }
    }

    [Fact]
    public void Without_Pueblo_the_xch_attributes_are_ignored()
    {
        var mxp = new MxpProcessor();
        var parser = new AnsiParser { Mxp = mxp };
        var lines = new List<StyledLine>();
        parser.LineCompleted += lines.Add;
        parser.Feed("\x1B[1z<a xch_cmd=look href=\"http://x/\">x</a>\r\n");
        Assert.Equal(MxpLinkKind.Url, MxpLink.Parse(lines[^1].StyleAt(0).Link!).Kind);
    }
}
