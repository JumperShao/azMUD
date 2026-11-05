using AzMud.Client.Telnet;
using AzMud.Client.Tests.Support;
using AzMud.Core.Model;

namespace AzMud.Client.Tests.Session;

/// <summary>
/// What the script debugger shows about the connection (cMUD's raw input/output, text sent and output line changes):
/// the bytes and the telnet negotiation, the commands sent (never a password), and the lines triggers change or gag.
/// </summary>
public class DebugEventsTests
{
    [Fact]
    public async Task Raw_data_and_telnet_negotiation_are_reported_readably()
    {
        await using var h = new SessionHarness();
        var raw = new List<RawDataEventArgs>();
        var negotiation = new List<TelnetNegotiationEventArgs>();
        h.Session.RawData += (_, e) => raw.Add(e);
        h.Session.TelnetNegotiation += (_, e) => negotiation.Add(e);
        await h.ConnectAsync();
        h.Receive([TelnetCommand.IAC, TelnetCommand.WILL, TelnetOption.Gmcp, (byte)'h', (byte)'i', 13, 10]);
        h.Run();
        var incoming = raw.First(r => r.Incoming);
        Assert.Equal("<IAC><WILL><GMCP>hi<CR><LF>", incoming.Text);
        Assert.Equal(7, incoming.Data.Length);
        // azMUD answers DO GMCP (and its GMCP hello): the reply is reported as sent.
        Assert.Contains(raw, r => !r.Incoming && r.Text.StartsWith("<IAC><DO><GMCP>", StringComparison.Ordinal));
        Assert.Contains(negotiation, n => n.Option == TelnetOption.Gmcp && n.Enabled && n.Side == OptionSide.Remote && n.Name == "GMCP");
        Assert.Equal("GMCP (201) on, done by the MUD", negotiation.First(n => n.Option == TelnetOption.Gmcp).ToString());
    }

    [Fact]
    public async Task Commands_sent_are_reported_but_not_a_password()
    {
        var profile = new Profile { Name = "t", Password = "hunter2" };
        await using var h = new SessionHarness(profile);
        var sent = new List<string>();
        var raw = new List<RawDataEventArgs>();
        h.Session.CommandSent += (_, text) => sent.Add(text);
        h.Session.RawData += (_, e) => raw.Add(e);
        await h.ConnectAsync();
        h.Session.Send("look");
        h.Session.SendRaw("hunter2\r\n"); // what #PW sends
        h.Receive([TelnetCommand.IAC, TelnetCommand.WILL, TelnetOption.Echo]); // the MUD's password prompt
        h.Run();
        h.Session.Send("typed secret");
        h.Run();
        Assert.Equal(["look", ClientSession.HiddenPassword, ClientSession.HiddenPassword], sent);
        Assert.DoesNotContain(raw, r => r.Text.Contains("hunter2", StringComparison.Ordinal) || r.Text.Contains("typed secret", StringComparison.Ordinal));
        Assert.Contains(raw, r => r is { Incoming: false, IsSecret: true });
        await h.WaitForSentAsync("hunter2\r\n"); // it did go to the MUD
    }

    [Fact]
    public async Task Lines_changed_or_gagged_by_triggers_are_reported()
    {
        await using var h = new SessionHarness();
        var changes = new List<LineChangedEventArgs>();
        h.Session.LineChanged += (_, e) => changes.Add(e);
        h.Engine.On("sub", c => c.Line!.Line.Replace(0, c.Line.Line.Text.Length, "CHANGED"));
        h.Engine.On("gag", c => c.Line!.Gagged = true);
        h.AddTrigger("^change", "sub");
        h.AddTrigger("^hidden", "gag");
        h.Receive("change me\r\nhidden line\r\nplain\r\n");
        h.Run();
        Assert.Equal(2, changes.Count);
        Assert.Equal(("change me", "CHANGED", false), (changes[0].Original, changes[0].Line.Text, changes[0].Gagged));
        Assert.Equal(("hidden line", true), (changes[1].Original, changes[1].Gagged));
    }

    [Fact]
    public async Task Nothing_is_formatted_without_a_listener()
    {
        await using var h = new SessionHarness();
        await h.ConnectAsync();
        h.Receive("plain\r\n");
        h.Session.Send("look");
        h.Run();
        await h.WaitForSentAsync("look\r\n"); // the transport writes in the background
        Assert.Contains("plain", h.Texts);
    }

    [Theory]
    [InlineData(new byte[] { 255, 255 }, "<IAC><IAC>")]
    [InlineData(new byte[] { 255, 250, 201, (byte)'x', 255, 240 }, "<IAC><SB><GMCP>x<IAC><SE>")]
    [InlineData(new byte[] { 27, (byte)'[', (byte)'1', (byte)'m' }, "<ESC>[1m")]
    [InlineData(new byte[] { 255, 249 }, "<IAC><GA>")]
    public void Telnet_text_names_commands_and_options(byte[] data, string text) => Assert.Equal(text, ClientSession.TelnetText(data));
}
