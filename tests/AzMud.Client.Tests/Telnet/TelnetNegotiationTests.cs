using AzMud.Client.Telnet;
using static AzMud.Client.Tests.Telnet.TelnetProbe;

namespace AzMud.Client.Tests.Telnet;

public class TelnetNegotiationTests
{
    [Fact]
    public void Server_echo_enables_password_mode_and_back()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, TelnetOption.Echo);
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Echo }, p.TakeOutput());
        Assert.True(p.Session.ServerEchoes);
        Assert.Contains("echo:True", p.Events);

        p.Receive(IAC, WONT, TelnetOption.Echo);
        Assert.Equal(new byte[] { IAC, DONT, TelnetOption.Echo }, p.TakeOutput());
        Assert.False(p.Session.ServerEchoes);
        Assert.Contains("echo:False", p.Events);
    }

    [Fact]
    public void Repeated_will_is_not_acknowledged_again()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, TelnetOption.Echo);
        p.TakeOutput();
        p.Receive(IAC, WILL, TelnetOption.Echo);
        Assert.Empty(p.TakeOutput()); // RFC 1143: no reply loop
    }

    [Fact]
    public void We_refuse_to_echo()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, DO, TelnetOption.Echo);
        Assert.Equal(new byte[] { IAC, WONT, TelnetOption.Echo }, p.TakeOutput());
    }

    [Theory]
    [InlineData(99)]
    [InlineData(TelnetOption.Linemode)]
    [InlineData(5)] // STATUS
    public void Unknown_options_are_refused(byte option)
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, option);
        Assert.Equal(new byte[] { IAC, DONT, option }, p.TakeOutput());
        p.Receive(IAC, DO, option);
        Assert.Equal(new byte[] { IAC, WONT, option }, p.TakeOutput());
        // A refusal (WONT/DONT) of a disabled option needs no answer.
        p.Receive(IAC, WONT, option, IAC, DONT, option);
        Assert.Empty(p.TakeOutput());
    }

    [Fact]
    public void Suppress_go_ahead_and_eor_are_accepted()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, TelnetOption.SuppressGoAhead, IAC, DO, TelnetOption.SuppressGoAhead, IAC, WILL, TelnetOption.EndOfRecord);
        Assert.Equal(new byte[]
        {
            IAC, DO, TelnetOption.SuppressGoAhead,
            IAC, WILL, TelnetOption.SuppressGoAhead,
            IAC, DO, TelnetOption.EndOfRecord,
        }, p.TakeOutput());
    }

    [Fact]
    public void Disabled_features_are_refused()
    {
        var options = new TelnetSessionOptions { EnableGmcp = false, EnableNaws = false, EnableMccp2 = false };
        var p = new TelnetProbe(options);
        p.Receive(IAC, WILL, TelnetOption.Gmcp, IAC, DO, TelnetOption.Naws, IAC, WILL, TelnetOption.Mccp2);
        Assert.Equal(new byte[]
        {
            IAC, DONT, TelnetOption.Gmcp, IAC, WONT, TelnetOption.Naws, IAC, DONT, TelnetOption.Mccp2,
        }, p.TakeOutput());
    }

    [Fact]
    public void Terminal_type_cycles_through_mtts()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, DO, TelnetOption.TerminalType);
        Assert.Equal(new byte[] { IAC, WILL, TelnetOption.TerminalType }, p.TakeOutput());

        string Next()
        {
            p.Receive(IAC, SB, TelnetOption.TerminalType, 1, IAC, SE);
            var o = p.TakeOutput();
            Assert.Equal(new byte[] { IAC, SB, TelnetOption.TerminalType, 0 }, o[..4]);
            Assert.Equal(new byte[] { IAC, SE }, o[^2..]);
            return System.Text.Encoding.ASCII.GetString(o[4..^2]);
        }

        Assert.Equal("AZMUD", Next());
        Assert.Equal("XTERM-256COLOR", Next());
        Assert.Equal("MTTS 781", Next()); // ANSI(1) + UTF-8(4) + 256(8) + TRUECOLOR(256) + MNES(512)
        Assert.Equal("MTTS 781", Next()); // repeated: end of list
        Assert.Equal("AZMUD", Next());     // and around again
    }

    [Fact]
    public void Mtts_reports_ssl_on_secure_connections()
    {
        var p = new TelnetProbe(secure: true);
        Assert.Equal(781 + 2048, p.Session.MttsValue);
    }

    private const byte EnvIs = 0, EnvSend = 1, EnvVar = 0, EnvValue = 1;

    /// <summary>A NEW-ENVIRON IS reply's variables (name, value or null).</summary>
    private static List<(string Name, string? Value)> EnvReply(byte[] o)
    {
        Assert.Equal(new byte[] { IAC, SB, TelnetOption.NewEnviron, EnvIs }, o[..4]);
        Assert.Equal(new byte[] { IAC, SE }, o[^2..]);
        var list = new List<(string, string?)>();
        var body = o[4..^2];
        for (var i = 0; i < body.Length;)
        {
            i++; // VAR / USERVAR
            var name = new System.Text.StringBuilder();
            while (i < body.Length && body[i] > 3) name.Append((char)body[i++]);
            string? value = null;
            if (i < body.Length && body[i] == EnvValue)
            {
                i++;
                var v = new System.Text.StringBuilder();
                while (i < body.Length && body[i] > 3) v.Append((char)body[i++]);
                value = v.ToString();
            }
            list.Add((name.ToString(), value));
        }
        return list;
    }

    [Fact]
    public void New_environ_answers_the_MNES_variables_with_azMUDs_name_and_version()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, DO, TelnetOption.NewEnviron);
        Assert.Equal(new byte[] { IAC, WILL, TelnetOption.NewEnviron }, p.TakeOutput());

        // SEND with no names: every variable.
        p.Receive(IAC, SB, TelnetOption.NewEnviron, EnvSend, IAC, SE);
        var all = EnvReply(p.TakeOutput());
        Assert.Equal(["CLIENT_NAME", "CLIENT_VERSION", "TERMINAL_TYPE", "MTTS", "CHARSET"], all.Select(v => v.Name));
        Assert.Equal("azMUD", all[0].Value);
        Assert.Equal(TelnetSessionOptions.DefaultClientVersion, all[1].Value);
        Assert.Matches(@"^\d+\.\d+\.\d+", all[1].Value!);
        Assert.Equal("XTERM-256COLOR", all[2].Value);
        Assert.Equal("781", all[3].Value);
        Assert.Equal("UTF-8", all[4].Value);

        // SEND VAR "CLIENT_VERSION" VAR "IPADDRESS": the one asked for, and an unknown one without a value.
        var ask = new List<byte> { IAC, SB, TelnetOption.NewEnviron, EnvSend, EnvVar };
        ask.AddRange("CLIENT_VERSION"u8.ToArray());
        ask.Add(EnvVar);
        ask.AddRange("IPADDRESS"u8.ToArray());
        ask.AddRange([IAC, SE]);
        p.Receive([.. ask]);
        Assert.Equal([("CLIENT_VERSION", TelnetSessionOptions.DefaultClientVersion), ("IPADDRESS", null)], EnvReply(p.TakeOutput()));
    }

    [Fact]
    public void New_environ_can_be_switched_off_and_MTTS_then_leaves_out_MNES()
    {
        var p = new TelnetProbe(new TelnetSessionOptions { EnableNewEnviron = false });
        p.Receive(IAC, DO, TelnetOption.NewEnviron);
        Assert.Equal(new byte[] { IAC, WONT, TelnetOption.NewEnviron }, p.TakeOutput());
        Assert.Equal(269, p.Session.MttsValue);
    }

    [Fact]
    public void Terminal_type_request_is_ignored_unless_negotiated()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, SB, TelnetOption.TerminalType, 1, IAC, SE);
        Assert.Empty(p.TakeOutput());
    }

    [Fact]
    public void Naws_is_sent_when_enabled_and_on_resize()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, DO, TelnetOption.Naws);
        Assert.Equal(new byte[]
        {
            IAC, WILL, TelnetOption.Naws,
            IAC, SB, TelnetOption.Naws, 0, 80, 0, 24, IAC, SE,
        }, p.TakeOutput());

        p.Session.SetWindowSize(300, 255);
        // 300 = 0x012C; a 255 byte in the payload must be doubled.
        Assert.Equal(new byte[] { IAC, SB, TelnetOption.Naws, 0x01, 0x2C, 0, 255, 255, IAC, SE }, p.TakeOutput());

        p.Session.SetWindowSize(300, 255);
        Assert.Empty(p.TakeOutput()); // unchanged
    }

    [Fact]
    public void Window_size_before_negotiation_is_remembered()
    {
        var p = new TelnetProbe();
        p.Session.SetWindowSize(132, 50);
        Assert.Empty(p.TakeOutput());
        p.Receive(IAC, DO, TelnetOption.Naws);
        Assert.Equal(new byte[] { IAC, WILL, TelnetOption.Naws, IAC, SB, TelnetOption.Naws, 0, 132, 0, 50, IAC, SE }, p.TakeOutput());
    }

    [Fact]
    public void Charset_request_accepts_utf8()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, TelnetOption.Charset);
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Charset }, p.TakeOutput());

        p.Receive(Bytes(IAC, SB, TelnetOption.Charset, 1, ";ISO-8859-1;UTF-8", IAC, SE));
        Assert.Equal(Bytes(IAC, SB, TelnetOption.Charset, 2, "UTF-8", IAC, SE), p.TakeOutput());
        Assert.Contains("charset:UTF-8", p.Events);
    }

    [Fact]
    public void Charset_request_with_ttable_prefix_and_unusual_spelling()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, DO, TelnetOption.Charset);
        p.TakeOutput();
        p.Receive(Bytes(IAC, SB, TelnetOption.Charset, 1, "[TTABLE]", 1, " utf8 latin1", IAC, SE));
        Assert.Equal(Bytes(IAC, SB, TelnetOption.Charset, 2, "utf8", IAC, SE), p.TakeOutput());
    }

    [Fact]
    public void Charset_request_without_acceptable_charset_is_rejected()
    {
        var p = new TelnetProbe();
        p.Receive(Bytes(IAC, SB, TelnetOption.Charset, 1, ";KOI8-R;CP437", IAC, SE));
        Assert.Equal(Bytes(IAC, SB, TelnetOption.Charset, 3, IAC, SE), p.TakeOutput());
        Assert.DoesNotContain(p.Events, e => e.StartsWith("charset:"));
    }

    [Fact]
    public void Mxp_and_msp_are_accepted()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, TelnetOption.Mxp, IAC, WILL, TelnetOption.Msp);
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Mxp, IAC, DO, TelnetOption.Msp }, p.TakeOutput());
        p.Receive(IAC, SB, TelnetOption.Mxp, IAC, SE);
        Assert.Contains($"sb:{TelnetOption.Mxp}:0", p.Events);
    }

    [Fact]
    public void Client_initiated_request_completes_when_acknowledged()
    {
        var p = new TelnetProbe();
        var changes = new List<string>();
        p.Session.OptionChanged += (o, s, e) => changes.Add($"{o}:{s}:{e}");

        Assert.True(p.Session.RequestOption(TelnetOption.SuppressGoAhead, OptionSide.Remote, enable: true));
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.SuppressGoAhead }, p.TakeOutput());
        Assert.True(p.Session.Negotiator.IsPending(TelnetOption.SuppressGoAhead, OptionSide.Remote));

        p.Receive(IAC, WILL, TelnetOption.SuppressGoAhead);
        Assert.Empty(p.TakeOutput()); // an acknowledgement is not answered
        Assert.True(p.Session.IsEnabled(TelnetOption.SuppressGoAhead, OptionSide.Remote));
        Assert.Equal(["3:Remote:True"], changes);
    }
}

public class TelnetOptionNegotiatorTests
{
    private readonly List<(byte Verb, byte Option)> _sent = new();
    private readonly List<(byte Option, OptionSide Side, bool Enabled)> _changes = new();
    private readonly TelnetOptionNegotiator _q;

    public TelnetOptionNegotiatorTests() =>
        _q = new TelnetOptionNegotiator((_, _) => true, (v, o) => _sent.Add((v, o)), (o, s, e) => _changes.Add((o, s, e)));

    [Fact]
    public void Refused_request_returns_to_disabled()
    {
        _q.Request(24, OptionSide.Local, true);
        Assert.Equal([(TelnetCommand.WILL, (byte)24)], _sent);
        _q.Receive(TelnetCommand.DONT, 24);
        Assert.False(_q.IsEnabled(24, OptionSide.Local));
        Assert.False(_q.IsPending(24, OptionSide.Local));
        Assert.Single(_sent); // no reply to the refusal
        Assert.Empty(_changes);
    }

    [Fact]
    public void Disable_requested_while_enable_pending_is_queued()
    {
        _q.Request(5, OptionSide.Remote, true);            // DO sent, WANTYES
        Assert.True(_q.Request(5, OptionSide.Remote, false)); // queued as OPPOSITE, nothing sent yet
        Assert.Single(_sent);

        _q.Receive(TelnetCommand.WILL, 5);                 // peer agrees → we immediately ask to disable
        Assert.Equal((TelnetCommand.DONT, (byte)5), _sent[^1]);
        Assert.False(_q.IsEnabled(5, OptionSide.Remote));
        _q.Receive(TelnetCommand.WONT, 5);
        Assert.False(_q.IsPending(5, OptionSide.Remote));
        Assert.Empty(_changes);
    }

    [Fact]
    public void Enable_requested_while_disable_pending_is_queued()
    {
        _q.Receive(TelnetCommand.WILL, 7);                 // enabled (we accepted)
        _q.Request(7, OptionSide.Remote, false);           // DONT, WANTNO
        _q.Request(7, OptionSide.Remote, true);            // queued
        _q.Receive(TelnetCommand.WONT, 7);                 // → WANTYES, DO sent
        Assert.Equal((TelnetCommand.DO, (byte)7), _sent[^1]);
        _q.Receive(TelnetCommand.WILL, 7);
        Assert.True(_q.IsEnabled(7, OptionSide.Remote));
        Assert.Equal([(7, OptionSide.Remote, true), (7, OptionSide.Remote, false), (7, OptionSide.Remote, true)], _changes.Select(c => ((int)c.Option, c.Side, c.Enabled)));
    }

    [Fact]
    public void Redundant_requests_do_nothing()
    {
        Assert.False(_q.Request(1, OptionSide.Local, false));
        _q.Receive(TelnetCommand.DO, 1);
        Assert.False(_q.Request(1, OptionSide.Local, true));
        Assert.Single(_sent);
    }

    [Fact]
    public void Peer_disabling_an_enabled_option_is_acknowledged()
    {
        _q.Receive(TelnetCommand.DO, 31);
        _q.Receive(TelnetCommand.DONT, 31);
        Assert.Equal([(TelnetCommand.WILL, (byte)31), (TelnetCommand.WONT, (byte)31)], _sent);
        Assert.False(_q.IsEnabled(31, OptionSide.Local));
    }
}
