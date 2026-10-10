using System.Text;
using AMud.Client.Telnet;

namespace AMud.Client.Tests.Gmcp;

public sealed class GmcpMessageTests
{
    [Fact]
    public void A_payload_that_is_not_utf8_is_read_as_windows_1252()
    {
        // Aardwolf's room.info for "-=]·Sn00bie HQ·[=-": the middle dot as the single byte B7.
        var payload = Encoding.ASCII.GetBytes("room.info { \"name\": \"-=]X Sn00bie HQ X[=-\" }");
        payload[Array.IndexOf(payload, (byte)'X')] = 0xB7;
        payload[Array.LastIndexOf(payload, (byte)'X')] = 0xB7;
        var message = GmcpMessage.Parse(payload);
        Assert.Equal("room.info", message.Package);
        Assert.Equal("{ \"name\": \"-=]· Sn00bie HQ ·[=-\" }", message.Json);
    }

    [Fact]
    public void A_utf8_payload_is_read_as_utf8()
    {
        var message = GmcpMessage.Parse(Encoding.UTF8.GetBytes("Comm.Channel.Text { \"text\": \"café ·\" }"));
        Assert.Equal("{ \"text\": \"café ·\" }", message.Json);
    }
}
