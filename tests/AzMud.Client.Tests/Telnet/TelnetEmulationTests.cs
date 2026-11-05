using AzMud.Client.Telnet;
using static AzMud.Client.Tests.Telnet.TelnetProbe;

namespace AzMud.Client.Tests.Telnet;

/// <summary>cMUD's Emulation page: the "Telnet Options" switch, and options agreed to beyond the built-in ones.</summary>
public class TelnetEmulationTests
{
    [Fact]
    public void With_negotiation_off_nothing_is_answered_but_the_text_stays_clean()
    {
        var p = new TelnetProbe(new TelnetSessionOptions { EnableNegotiation = false });
        p.Receive(Bytes(IAC, DO, TelnetOption.TerminalType, "Hello", IAC, WILL, TelnetOption.Gmcp, IAC, IAC, " world",
            IAC, DO, TelnetOption.Naws, IAC, WILL, TelnetOption.Echo, IAC, SB, TelnetOption.TerminalType, 1, IAC, SE,
            IAC, SB, TelnetOption.Charset, 1, ";UTF-8", IAC, SE, "\r\n"));

        Assert.Empty(p.TakeOutput());
        Assert.Equal("Hello\xFF world\r\n", p.Text);
        Assert.False(p.Session.IsEnabled(TelnetOption.Gmcp, OptionSide.Remote));
        Assert.False(p.Session.ServerEchoes);
        Assert.False(p.Session.RequestOption(TelnetOption.Naws, OptionSide.Local, enable: true)); // nothing is initiated
        p.Session.SetWindowSize(120, 40);
        Assert.Empty(p.TakeOutput());
    }

    [Fact]
    public void With_negotiation_off_subnegotiations_still_reach_their_handlers()
    {
        var p = new TelnetProbe(new TelnetSessionOptions { EnableNegotiation = false });
        p.Receive(Bytes(IAC, SB, TelnetOption.Gmcp, "Char.Name {}", IAC, SE, IAC, SB, 200, "Char.Name Zugg", IAC, SE));
        Assert.Equal("Char.Name", Assert.Single(p.Gmcp).Package);
        Assert.Contains("sb:200:14", p.Events);
        Assert.Empty(p.TakeOutput());
    }

    [Fact]
    public void Extra_options_are_agreed_to_on_both_sides()
    {
        var options = new TelnetSessionOptions();
        options.ExtraOptions.Add(200);
        var p = new TelnetProbe(options);

        p.Receive(IAC, WILL, 200);
        Assert.Equal(new byte[] { IAC, DO, 200 }, p.TakeOutput());
        Assert.True(p.Session.IsEnabled(200, OptionSide.Remote));
        p.Receive(IAC, DO, 200);
        Assert.Equal(new byte[] { IAC, WILL, 200 }, p.TakeOutput());
        Assert.True(p.Session.IsEnabled(200, OptionSide.Local));

        p.Receive(IAC, WILL, 199); // not listed
        Assert.Equal(new byte[] { IAC, DONT, 199 }, p.TakeOutput());
    }

    [Fact]
    public void Extra_options_do_not_override_a_built_in_option_switched_off()
    {
        var options = new TelnetSessionOptions { EnableGmcp = false };
        options.ExtraOptions.UnionWith([TelnetOption.Gmcp, TelnetOption.Echo]);
        var p = new TelnetProbe(options);

        p.Receive(IAC, WILL, TelnetOption.Gmcp);
        Assert.Equal(new byte[] { IAC, DONT, TelnetOption.Gmcp }, p.TakeOutput());
        p.Receive(IAC, DO, TelnetOption.Echo); // we never echo for the server
        Assert.Equal(new byte[] { IAC, WONT, TelnetOption.Echo }, p.TakeOutput());
        Assert.True(TelnetSession.HasBuiltInHandling(TelnetOption.Gmcp));
        Assert.False(TelnetSession.HasBuiltInHandling(200));
    }

    [Fact]
    public void The_accept_hook_decides_unknown_options_only()
    {
        var asked = new List<(byte, OptionSide)>();
        var p = new TelnetProbe();
        p.Session.AcceptUnknownOption = (option, side) =>
        {
            asked.Add((option, side));
            return option == 222 && side == OptionSide.Remote;
        };

        p.Receive(IAC, WILL, 222);
        Assert.Equal(new byte[] { IAC, DO, 222 }, p.TakeOutput());
        p.Receive(IAC, DO, 222);
        Assert.Equal(new byte[] { IAC, WONT, 222 }, p.TakeOutput());
        p.Receive(IAC, WILL, TelnetOption.Echo);
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Echo }, p.TakeOutput());
        Assert.Equal([(222, OptionSide.Remote), (222, OptionSide.Local)], asked); // not asked about ECHO
    }

    [Fact]
    public void Clone_copies_the_emulation_switches()
    {
        var options = new TelnetSessionOptions { EnableNegotiation = false };
        options.ExtraOptions.Add(200);
        var copy = options.Clone();
        Assert.False(copy.EnableNegotiation);
        Assert.Equal([200], copy.ExtraOptions);
        copy.ExtraOptions.Add(201);
        Assert.Single(options.ExtraOptions); // a copy, not the same set
    }
}
