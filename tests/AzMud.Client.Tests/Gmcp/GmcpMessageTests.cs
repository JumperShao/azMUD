using System.Text;
using AzMud.Client.Telnet;

namespace AzMud.Client.Tests.Gmcp;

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

    [Fact]
    public void Raw_control_characters_in_strings_are_escaped_so_the_json_parses()
    {
        // As Aardwolf sends a coloured room name: raw ESC bytes inside the string (not valid JSON as it stands).
        var message = GmcpMessage.Parse("room.info { \"num\": 22903, \"name\": \"\u001b[1;31mThe Warzone\u001b[0;37m\",\n \"zone\": \"manor3\" }");
        Assert.Equal("{ \"num\": 22903, \"name\": \"\\u001b[1;31mThe Warzone\\u001b[0;37m\",\n \"zone\": \"manor3\" }", message.Json);
        using var doc = System.Text.Json.JsonDocument.Parse(message.Json!);
        Assert.Equal("\u001b[1;31mThe Warzone\u001b[0;37m", doc.RootElement.GetProperty("name").GetString());
        Assert.Equal("{\"a\":\"x\\\"\\u0007\"}", GmcpMessage.EscapeControlChars("{\"a\":\"x\\\"\u0007\"}")); // after an escaped quote
    }
}
