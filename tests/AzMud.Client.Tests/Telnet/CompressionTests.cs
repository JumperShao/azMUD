using System.IO.Compression;
using System.Text;
using AzMud.Client.Telnet;
using static AzMud.Client.Tests.Telnet.TelnetProbe;

namespace AzMud.Client.Tests.Telnet;

public class CompressionTests
{
    private static byte[] Compress(byte[] data, bool finish = true)
    {
        using var ms = new MemoryStream();
        var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true);
        z.Write(data);
        if (finish) z.Dispose();
        else z.Flush();
        return ms.ToArray();
    }

    private static TelnetProbe NegotiatedMccp2()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, TelnetOption.Mccp2);
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Mccp2 }, p.TakeOutput());
        return p;
    }

    private static TelnetProbe NegotiatedMccp2WithStrip()
    {
        var p = new TelnetProbe(new TelnetSessionOptions { StripGaPromptMarker = true });
        p.Receive(IAC, WILL, TelnetOption.Mccp2);
        p.TakeOutput();
        return p;
    }

    [Fact]
    public void StripGaPromptMarker_works_inside_a_compressed_stream()
    {
        // Decompressed output used to arrive one byte at a time, so the stripper never saw a complete "> ".
        var p = NegotiatedMccp2WithStrip();
        p.Receive(Bytes(IAC, SB, TelnetOption.Mccp2, IAC, SE, Compress(Bytes("hp> ", IAC, GA, "tail"))));
        Assert.Equal("hptail", p.Text);
        Assert.Contains(p.Events, e => e.StartsWith("prompt:GA"));
    }

    [Fact]
    public void StripGaPromptMarker_strips_a_coloured_marker_inside_a_compressed_stream()
    {
        var p = NegotiatedMccp2WithStrip();
        p.Receive(Bytes(IAC, SB, TelnetOption.Mccp2, IAC, SE, Compress(Bytes("hp> \x1b[0m", IAC, GA, "tail"))));
        Assert.Equal("hp\x1b[0mtail", p.Text); // "> " dropped, reset code preserved
    }

    [Fact]
    public void Mccp2_stream_starting_mid_buffer_is_decompressed()
    {
        var p = NegotiatedMccp2();
        var payload = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("The quick brown fox jumps. ", 50)));
        var compressed = Compress(payload, finish: false);

        // Plain text, the start marker and the first compressed bytes all arrive in one packet.
        p.Receive(Bytes("plain before ", IAC, SB, TelnetOption.Mccp2, IAC, SE, compressed));
        Assert.True(p.Session.IsCompressing);
        Assert.Equal("plain before " + Encoding.ASCII.GetString(payload), p.Text);
        Assert.Contains("compress:True", p.Events);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(17)]
    [InlineData(1000)]
    public void Mccp2_stream_split_into_arbitrary_chunks(int chunk)
    {
        var p = NegotiatedMccp2();
        // Telnet commands inside the compressed stream must be interpreted too.
        var inner = Bytes("Room\r\n", IAC, WILL, TelnetOption.Echo, "Password: ", IAC, GA, string.Concat(Enumerable.Repeat("xyz", 300)));
        var all = Bytes(IAC, SB, TelnetOption.Mccp2, IAC, SE, Compress(inner, finish: false));
        for (var i = 0; i < all.Length; i += chunk) p.Receive(all[i..Math.Min(all.Length, i + chunk)]);

        Assert.Equal("Room\r\nPassword: " + string.Concat(Enumerable.Repeat("xyz", 300)), p.Text);
        Assert.Contains(p.Events, e => e.StartsWith("prompt:GA"));
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Echo }, p.TakeOutput());
    }

    [Fact]
    public void End_of_compressed_stream_returns_to_plain_data_in_the_same_buffer()
    {
        var p = NegotiatedMccp2();
        var compressed = Compress("inside the stream\r\n"u8.ToArray(), finish: true);
        p.Receive(Bytes(IAC, SB, TelnetOption.Mccp2, IAC, SE, compressed, "after\r\n", IAC, WILL, TelnetOption.Echo));

        Assert.False(p.Session.IsCompressing);
        Assert.Equal("inside the stream\r\nafter\r\n", p.Text);
        Assert.Equal(["compress:True", "compress:False", "echo:True"], p.Events);
    }

    [Fact]
    public void Compression_ending_exactly_at_a_packet_boundary()
    {
        var p = NegotiatedMccp2();
        var compressed = Compress("abc"u8.ToArray(), finish: true);
        p.Receive(Bytes(IAC, SB, TelnetOption.Mccp2, IAC, SE, compressed));
        p.Receive("plain");
        Assert.Equal("abcplain", p.Text);
        Assert.False(p.Session.IsCompressing);
    }

    [Fact]
    public void Compression_can_restart_after_ending()
    {
        var p = NegotiatedMccp2();
        p.Receive(Bytes(IAC, SB, TelnetOption.Mccp2, IAC, SE, Compress("one "u8.ToArray())));
        p.Receive(Bytes(IAC, SB, TelnetOption.Mccp2, IAC, SE, Compress("two"u8.ToArray())));
        Assert.Equal("one two", p.Text);
    }

    [Fact]
    public void Start_marker_is_ignored_unless_negotiated()
    {
        var p = new TelnetProbe();
        p.Receive(Bytes(IAC, SB, TelnetOption.Mccp2, IAC, SE, "plain"));
        Assert.False(p.Session.IsCompressing);
        Assert.Equal("plain", p.Text);
    }

    [Fact]
    public void Corrupt_compressed_data_ends_compression_and_disables_the_option()
    {
        var p = NegotiatedMccp2();
        p.Receive(Bytes(IAC, SB, TelnetOption.Mccp2, IAC, SE, 0x78, 0x9C, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF));
        Assert.False(p.Session.IsCompressing);
        Assert.NotEmpty(p.Errors);
        Assert.Equal(new byte[] { IAC, DONT, TelnetOption.Mccp2 }, p.TakeOutput());
    }

    [Fact]
    public void Mccp1_uses_its_malformed_start_marker()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, TelnetOption.Mccp1);
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Mccp1 }, p.TakeOutput());

        // v1 start marker: IAC SB 85 WILL SE (no IAC before SE)
        p.Receive(Bytes("pre ", IAC, SB, TelnetOption.Mccp1, WILL, SE, Compress("compressed v1"u8.ToArray()), " post"));
        Assert.Equal("pre compressed v1 post", p.Text);
        Assert.Equal(["compress:True", "compress:False"], p.Events);
    }

    [Fact]
    public void Mccp2_is_preferred_when_both_are_offered()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, TelnetOption.Mccp2, IAC, WILL, TelnetOption.Mccp1);
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Mccp2, IAC, DONT, TelnetOption.Mccp1 }, p.TakeOutput());
    }

    [Fact]
    public void Mccp1_is_dropped_when_mccp2_is_offered_later()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, TelnetOption.Mccp1, IAC, WILL, TelnetOption.Mccp2);
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Mccp1, IAC, DO, TelnetOption.Mccp2, IAC, DONT, TelnetOption.Mccp1 }, p.TakeOutput());
        Assert.False(p.Session.IsEnabled(TelnetOption.Mccp1, OptionSide.Remote));
        Assert.True(p.Session.IsEnabled(TelnetOption.Mccp2, OptionSide.Remote));
    }

    [Fact]
    public void Mccp3_compresses_outgoing_data()
    {
        var p = new TelnetProbe(new TelnetSessionOptions { EnableMccp3 = true });
        p.Receive(IAC, WILL, TelnetOption.Mccp3);
        Assert.Equal(new byte[] { IAC, DO, TelnetOption.Mccp3, IAC, SB, TelnetOption.Mccp3, IAC, SE }, p.TakeOutput());
        Assert.True(p.Session.IsOutboundCompressed);

        p.Session.SendData("look\r\n"u8);
        p.Session.SendData("north\r\n"u8);
        var compressed = p.TakeOutput();

        using var z = new ZLibStream(new MemoryStream(compressed), CompressionMode.Decompress);
        var buffer = new byte[64];
        var total = 0;
        int n;
        // A sync-flushed (unterminated) stream: read until the data we expect is available.
        while (total < 13 && (n = z.Read(buffer, total, buffer.Length - total)) > 0) total += n;
        Assert.Equal("look\r\nnorth\r\n", Encoding.ASCII.GetString(buffer, 0, total));
    }

    [Fact]
    public void Mccp3_is_refused_by_default()
    {
        var p = new TelnetProbe();
        p.Receive(IAC, WILL, TelnetOption.Mccp3);
        Assert.Equal(new byte[] { IAC, DONT, TelnetOption.Mccp3 }, p.TakeOutput());
    }
}
