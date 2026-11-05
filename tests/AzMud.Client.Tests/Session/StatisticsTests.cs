using AzMud.Client.Tests.Support;

namespace AzMud.Client.Tests.Session;

/// <summary>Tools › Statistics: what the session counts as it receives and sends.</summary>
public class StatisticsTests
{
    [Fact]
    public async Task Counts_bytes_lines_gags_commands_and_connections()
    {
        await using var h = new SessionHarness();
        h.Engine.On("gag", c => c.Line!.Gagged = true);
        h.AddTrigger("^hidden", "gag");
        await h.ConnectAsync();

        h.Receive("one\r\nhidden\r\ntwo\r\n");
        h.Session.Send("look");
        h.Run();
        await h.WaitForSentAsync("look\r\n");

        var stats = h.Session.Statistics;
        Assert.Equal(1, stats.Connections);
        Assert.Equal(3, stats.LinesReceived);
        Assert.Equal(1, stats.LinesGagged);
        Assert.Equal(1, stats.CommandsSent);
        Assert.Equal("one\r\nhidden\r\ntwo\r\n".Length, stats.BytesReceived);
        Assert.Equal(stats.BytesReceived, stats.TextBytesReceived);
        Assert.True(stats.BytesSent >= "look\r\n".Length);
        Assert.Equal(0, stats.CompressionSaving);
        Assert.False(h.Session.IsCompressing);
    }

    [Fact]
    public void Telnet_negotiation_counts_as_received_but_not_as_text()
    {
        var h = new SessionHarness();
        h.Receive(255, 251, 1, (byte)'h', (byte)'i', 13, 10); // IAC WILL ECHO, then "hi"
        Assert.Equal(7, h.Session.Statistics.BytesReceived);
        Assert.Equal(4, h.Session.Statistics.TextBytesReceived);
        Assert.Equal(1, h.Session.Statistics.LinesReceived);
    }

    [Fact]
    public void Compression_saving_compares_the_wire_with_the_text()
    {
        var stats = new SessionStatistics { BytesReceived = 200, TextBytesReceived = 1000 };
        Assert.Equal(0.8, stats.CompressionSaving, 3);
        Assert.Equal(0, new SessionStatistics().CompressionSaving);
    }
}
