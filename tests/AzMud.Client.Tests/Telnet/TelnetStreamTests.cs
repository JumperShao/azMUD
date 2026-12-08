using AzMud.Client.Gmcp;
using System.Text;
using AzMud.Client.Telnet;
using static AzMud.Client.Tests.Telnet.TelnetProbe;

namespace AzMud.Client.Tests.Telnet;

public class TelnetStreamTests
{
    [Fact]
    public void Plain_data_passes_through()
    {
        var p = new TelnetProbe();
        p.Receive("Hello\r\nWorld");
        Assert.Equal("Hello\r\nWorld", p.Text);
        Assert.Empty(p.Output);
    }

    [Fact]
    public void Escaped_iac_becomes_a_data_byte()
    {
        var p = new TelnetProbe();
        p.Receive(Bytes("a", IAC, IAC, "b"));
        Assert.Equal(new byte[] { (byte)'a', 255, (byte)'b' }, p.Data);
    }

    [Fact]
    public void Sending_data_escapes_iac()
    {
        var p = new TelnetProbe();
        p.Session.SendData(new byte[] { 1, 255, 2, 255 });
        Assert.Equal(new byte[] { 1, 255, 255, 2, 255, 255 }, p.TakeOutput());
        p.Session.SendData("look\r\n"u8);
        Assert.Equal("look\r\n"u8.ToArray(), p.TakeOutput());
    }

    [Fact]
    public void Commands_split_across_packets_are_reassembled()
    {
        var p = new TelnetProbe();
        p.Receive(Bytes("ab", IAC));
        p.Receive(WILL);
        p.Receive(Bytes(TelnetOption.Echo, "cd"));
        Assert.Equal("abcd", p.Text);
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Echo }, p.TakeOutput());
    }

    [Fact]
    public void Split_subnegotiation_is_reassembled()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, TelnetOption.Gmcp);
        var bytes = Bytes(IAC, SB, TelnetOption.Gmcp, "Char.Vitals {\"hp\":10}", IAC, SE);
        foreach (var b in bytes) p.Receive(b);
        var m = Assert.Single(p.Gmcp);
        Assert.Equal("Char.Vitals", m.Package);
        Assert.Equal("{\"hp\":10}", m.Json);
    }

    [Fact]
    public void Ga_and_eor_mark_prompts_in_stream_order()
    {
        var p = new TelnetProbe();
        p.Receive(Bytes("line\r\n<100hp> ", IAC, GA, "more", IAC, EOR));
        Assert.Equal(["prompt:GA@14", "prompt:EOR@18"], p.Events);
    }

    [Fact]
    public void StripGaPromptMarker_drops_the_marker_before_ga()
    {
        var p = new TelnetProbe(new TelnetSessionOptions { StripGaPromptMarker = true });
        p.Receive(Bytes("hp> ", IAC, GA, "tail"));
        Assert.Equal("hptail", p.Text);
        Assert.Equal(["prompt:GA@2"], p.Events);
    }

    [Fact]
    public void StripGaPromptMarker_works_across_packets_but_not_for_eor()
    {
        var p = new TelnetProbe(new TelnetSessionOptions { StripGaPromptMarker = true });
        p.Receive(Bytes("hp> "));
        p.Receive(IAC, GA);
        Assert.Equal("hp", p.Text);
        Assert.Equal(["prompt:GA@2"], p.Events);

        p.Receive(Bytes("x> ", IAC, EOR));
        Assert.Equal("hpx> ", p.Text); // EOR keeps the marker
    }

    [Fact]
    public void StripGaPromptMarker_releases_the_marker_before_other_commands()
    {
        var p = new TelnetProbe(new TelnetSessionOptions { StripGaPromptMarker = true });
        p.Receive(Bytes("hp> "));
        p.Receive(IAC, TelnetCommand.NOP);
        Assert.Equal("hp> ", p.Text);
        Assert.Equal(["cmd:NOP"], p.Events);
    }

    [Fact]
    public void StripGaPromptMarker_strips_a_coloured_marker_but_keeps_the_ansi_code()
    {
        var p = new TelnetProbe(new TelnetSessionOptions { StripGaPromptMarker = true });
        p.Receive(Bytes("hp> > ", "\x1b[0m", IAC, GA, "tail"));
        Assert.Equal("hp> \x1b[0mtail", p.Text); // "> " dropped, reset code preserved
        Assert.Equal(["prompt:GA@8"], p.Events);
    }

    [Fact]
    public void StripGaPromptMarker_survives_clone()
    {
        var options = new TelnetSessionOptions { StripGaPromptMarker = true };
        Assert.True(options.Clone().StripGaPromptMarker);
    }

    [Fact]
    public void Other_commands_are_reported()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, TelnetCommand.NOP, IAC, TelnetCommand.AYT);
        Assert.Equal(["cmd:NOP", "cmd:AYT"], p.Events);
    }

    [Fact]
    public void Iac_iac_inside_subnegotiation_is_unescaped()
    {
        var p = new TelnetProbe();
        byte[]? payload = null;
        p.Session.SubnegotiationReceived += (_, b) => payload = b;
        p.Receive(IAC, SB, 99, 1, IAC, IAC, 2, IAC, SE);
        Assert.Equal(new byte[] { 1, 255, 2 }, payload);
    }

    [Fact]
    public void Unterminated_subnegotiation_is_abandoned_for_a_following_command()
    {
        var p = new TelnetProbe();
        p.Receive(Bytes(IAC, SB, 99, "junk", IAC, WILL, TelnetOption.Echo, "ok"));
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Echo }, p.TakeOutput());
        Assert.Equal("ok", p.Text);
        Assert.NotEmpty(p.Errors);
    }

    [Fact]
    public void Oversized_subnegotiation_is_truncated()
    {
        var p = new TelnetProbe(new TelnetSessionOptions { MaxSubnegotiationLength = 4 });
        byte[]? payload = null;
        p.Session.SubnegotiationReceived += (_, b) => payload = b;
        p.Receive(Bytes(IAC, SB, 99, "123456789", IAC, SE, "after"));
        Assert.Equal("1234"u8.ToArray(), payload);
        Assert.Equal("after", p.Text);
        Assert.Single(p.Errors);
    }

    [Fact]
    public void Gmcp_handshake_is_sent_when_enabled()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, TelnetOption.Gmcp);
        var raw = p.TakeOutput();
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Gmcp }, raw[..3]);
        var output = Encoding.UTF8.GetString(raw);
        // The standard's lowercase keys; the client name as written, the version of this build.
        Assert.Contains($"Core.Hello {{\"client\":\"azMUD\",\"version\":\"{TelnetSessionOptions.DefaultClientVersion}\"}}", output);
        Assert.Matches(@"^\d+\.\d+\.\d+", TelnetSessionOptions.DefaultClientVersion);
        Assert.Contains("Core.Supports.Set [\"Char 1\",\"Char.Items 1\",\"Char.Skills 1\",\"Comm 1\",\"Comm.Channel 1\",\"Room 1\",\"Group 1\",\"Client.Media 1\"]", output);
        Assert.True(output.IndexOf("Core.Hello", StringComparison.Ordinal) < output.IndexOf("Core.Supports.Set", StringComparison.Ordinal));
        Assert.Equal(GmcpModules.Standard, p.Session.GmcpSupports);
    }

    [Fact]
    public void Gmcp_messages_are_parsed_and_sent()
    {
        var p = new TelnetProbe();
        Assert.False(p.Session.SendGmcp("Core.Ping")); // not negotiated yet
        p.Receive(IAC, WILL, TelnetOption.Gmcp);
        p.TakeOutput();

        p.Receive(Bytes(IAC, SB, TelnetOption.Gmcp, "Core.Goodbye", IAC, SE));
        p.Receive(Bytes(IAC, SB, TelnetOption.Gmcp, "Room.Info  {\"num\": 1, \"name\": \"Cafe\"}  ", IAC, SE));
        Assert.Equal(new GmcpMessage("Core.Goodbye", null), p.Gmcp[0]);
        Assert.Equal("Room.Info", p.Gmcp[1].Package);
        Assert.Equal("{\"num\": 1, \"name\": \"Cafe\"}", p.Gmcp[1].Json);

        Assert.True(p.Session.SendGmcp("Char.Skills.Get", "{\"group\":\"all\"}"));
        Assert.Equal(Bytes(IAC, SB, TelnetOption.Gmcp, "Char.Skills.Get {\"group\":\"all\"}", IAC, SE), p.TakeOutput());
    }

    [Fact]
    public void Gmcp_payload_is_utf8()
    {
        var p = new TelnetProbe();
        p.Receive(Bytes(IAC, SB, TelnetOption.Gmcp, Encoding.UTF8.GetBytes("Comm.Channel.Text {\"text\":\"héllo ☃\"}"), IAC, SE));
        Assert.Equal("{\"text\":\"héllo ☃\"}", p.Gmcp.Single().Json);
    }

    [Fact]
    public void Msdp_variables_are_parsed_into_nested_values()
    {
        const byte V = MsdpCodec.Var, L = MsdpCodec.Val, TO = MsdpCodec.TableOpen, TC = MsdpCodec.TableClose, AO = MsdpCodec.ArrayOpen, AC = MsdpCodec.ArrayClose;
        var p = new TelnetProbe();
        p.Receive(Bytes(IAC, SB, TelnetOption.Msdp,
            V, "HEALTH", L, "100",
            V, "ROOM", L, TO, V, "VNUM", L, "6008", V, "EXITS", L, TO, V, "n", L, "6011", V, "e", L, "6007", TC, TC,
            V, "AFFECTS", L, AO, L, "blind", L, "sanctuary", AC,
            V, "MULTI", L, "a", L, "b",
            IAC, SE));

        Assert.Equal(["HEALTH", "ROOM", "AFFECTS", "MULTI"], p.Msdp.Select(m => m.Name));
        Assert.Equal("100", p.Msdp[0].Value.String);

        var room = p.Msdp[1].Value;
        Assert.Equal(MsdpValueKind.Table, room.Kind);
        Assert.Equal("6008", room["VNUM"]!.String);
        Assert.Equal("6011", room["EXITS"]!["n"]!.String);
        Assert.Equal("{\"VNUM\":\"6008\",\"EXITS\":{\"n\":\"6011\",\"e\":\"6007\"}}", room.ToJson());

        Assert.Equal("[\"blind\",\"sanctuary\"]", p.Msdp[2].Value.ToJson());
        Assert.Equal("[\"a\",\"b\"]", p.Msdp[3].Value.ToJson()); // several VALs make an array
    }

    [Fact]
    public void Msdp_commands_are_encoded()
    {
        var p = new TelnetProbe();
        Assert.False(p.Session.SendMsdp("LIST", "COMMANDS"));
        p.Receive(IAC, WILL, TelnetOption.Msdp);
        p.TakeOutput();
        Assert.True(p.Session.SendMsdp("REPORT", "HEALTH", "MANA"));
        Assert.Equal(Bytes(IAC, SB, TelnetOption.Msdp, 1, "REPORT", 2, "HEALTH", 2, "MANA", IAC, SE), p.TakeOutput());
    }

    [Fact]
    public void Msdp_encoding_round_trips_nested_values()
    {
        var value = MsdpValue.FromTable([
            new("name", MsdpValue.FromString("Bob")),
            new("list", MsdpValue.FromArray([MsdpValue.FromString("x"), MsdpValue.FromString("y")])),
        ]);
        var parsed = MsdpCodec.Parse(MsdpCodec.Encode("CHAR", value));
        Assert.Equal("CHAR", parsed.Single().Key);
        Assert.Equal(value.ToJson(), parsed.Single().Value.ToJson());
    }

    [Fact]
    public void Mssp_is_parsed_to_a_dictionary()
    {
        var p = new TelnetProbe();
        p.Receive(Bytes(IAC, SB, TelnetOption.Mssp, 1, "NAME", 2, "Test MUD", 1, "PLAYERS", 2, "42", 1, "PORT", 2, "4000", 2, "4001", IAC, SE));
        var d = Assert.Single(p.Mssp);
        Assert.Equal(["Test MUD"], d["name"]);
        Assert.Equal(["42"], d["PLAYERS"]);
        Assert.Equal(["4000", "4001"], d["PORT"]);
    }

    [Fact]
    public void Receive_after_dispose_throws()
    {
        var p = new TelnetProbe();
        p.Session.Dispose();
        Assert.Throws<ObjectDisposedException>(() => p.Receive("x"));
    }
}
