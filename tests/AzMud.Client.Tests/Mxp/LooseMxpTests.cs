using AzMud.Client.Mxp;
using AzMud.Client.Tests.Support;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Mxp;

/// <summary>
/// Loose MXP: servers (notably Chinese MUDs) that emit raw &lt;send&gt;/&lt;H2&gt; markup without the Telnet
/// handshake and without entering secure mode. With the preference on, the interpreter is mounted on connect and
/// secure elements are allowed in open mode; with it off (the default) the tags stay literal text.
/// </summary>
public class LooseMxpTests
{
    private const string Markup =
        "<H2>悦来客店 -</H2>\r\n" +
        "你可以看看(look):<send \"look paizi\" hint=\"paizi\">paizi</send>\r\n";

    private static MxpLink LinkAt(StyledLine line, string text) =>
        MxpLink.Parse(line.StyleAt(line.Text.IndexOf(text, StringComparison.Ordinal)).Link!);

    [Fact]
    public async Task LooseMxp_on_parses_tags_from_the_first_byte_without_a_handshake()
    {
        await using var h = new SessionHarness(options: new ClientSessionOptions { LooseMxp = true });
        await h.ConnectAsync();
        Assert.NotNull(h.Session.Mxp); // mounted up front, not waiting for a negotiation

        h.Receive(Markup);
        Assert.Equal("悦来客店 -", h.Texts[0]);
        Assert.Equal("你可以看看(look):paizi", h.Texts[1]);
        var link = LinkAt(h.Lines[1], "paizi");
        Assert.Equal(MxpLinkKind.Send, link.Kind);
        Assert.Equal(["look paizi"], link.Commands);
        Assert.Equal("paizi", Assert.Single(link.Hints));
    }

    [Fact]
    public async Task LooseMxp_off_defaults_to_literal_tags()
    {
        await using var h = new SessionHarness();
        await h.ConnectAsync();
        Assert.Null(h.Session.Mxp);

        h.Receive(Markup);
        Assert.Equal("<H2>悦来客店 -</H2>", h.Texts[0]);
        Assert.Equal("你可以看看(look):<send \"look paizi\" hint=\"paizi\">paizi</send>", h.Texts[1]);
    }
}
