using System.Text;
using AMud.Client.Telnet;
using AMud.Client.Tests.Support;
using AMud.Core.Model;

namespace AMud.Client.Tests.Session;

/// <summary>
/// GMCP requests after a (re)login (<see cref="GmcpLoginRequests"/>): Aardwolf does not resend room.info when a
/// character reconnects, so the client asks with "request room" on the first prompt after login.
/// </summary>
public class GmcpLoginRequestTests
{
    private const byte IAC = TelnetCommand.IAC, WILL = TelnetCommand.WILL, WONT = TelnetCommand.WONT, SB = TelnetCommand.SB,
        SE = TelnetCommand.SE, GA = TelnetCommand.GA;

    private static byte[] B(params object[] parts) => Telnet.TelnetProbe.Bytes(parts);

    private static string Gmcp(string text) => Encoding.Latin1.GetString(B(IAC, SB, TelnetOption.Gmcp, text, IAC, SE));

    private static async Task<SessionHarness> ConnectAsync(string host, Action<Profile>? configure = null)
    {
        var profile = new Profile { Name = "Aard", Host = host, Port = 4000 };
        configure?.Invoke(profile);
        var h = new SessionHarness(profile);
        await h.ConnectAsync();
        h.Receive(B(IAC, WILL, TelnetOption.Gmcp));
        await h.WaitForSentAsync("Core.Supports.Set");
        return h;
    }

    /// <summary>Logs in the way Aardwolf's login looks on the wire: a password prompt with echo off, then echo on again.</summary>
    private static void LogIn(SessionHarness h)
    {
        h.Receive(B("What be thy name, adventurer? ", IAC, GA));
        h.Receive(B(IAC, WILL, TelnetOption.Echo, "Password: ", IAC, GA));
        Assert.True(h.Session.IsPasswordMode);
        h.Receive(B(IAC, WONT, TelnetOption.Echo, "\r\n"));
        Assert.False(h.Session.IsPasswordMode);
    }

    /// <summary>Everything is sent in order, so once a marker has been written anything queued before it has been too.</summary>
    private static async Task<string> SentAfterMarkerAsync(SessionHarness h)
    {
        h.Session.SendRaw("test marker\r\n");
        await h.WaitForSentAsync("test marker");
        return h.Sent;
    }

    private static int Count(string text, string part)
    {
        var n = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal)) n++;
        return n;
    }

    [Fact]
    public async Task Aardwolf_reconnect_without_room_info_asks_for_the_room_on_the_first_prompt_after_login()
    {
        await using var h = await ConnectAsync("aardmud.org");
        LogIn(h);
        Assert.DoesNotContain(Gmcp("request room"), await SentAfterMarkerAsync(h)); // no prompt yet
        h.Receive(B("[160/160hp 150/150mn 358/500mv 0qt 1000tnl] > ", IAC, GA));
        await h.WaitForSentAsync(Gmcp("request room"));

        // Only once per login: later prompts do not repeat it.
        h.Receive(B("\r\n[160/160hp 150/150mn 358/500mv 0qt 1000tnl] > ", IAC, GA));
        Assert.Equal(1, Count(await SentAfterMarkerAsync(h), Gmcp("request room")));
        Assert.Equal(1, Count(h.Sent, "Core.Supports.Set")); // not re-announced unless the profile asks for it
    }

    [Fact]
    public async Task Char_data_counts_as_a_login_and_room_data_makes_the_request_unnecessary()
    {
        await using var h = await ConnectAsync("aardmud.org");
        h.Receive(B(IAC, SB, TelnetOption.Gmcp, "char.vitals {\"hp\":\"160\"}", IAC, SE));
        h.Receive(B("[160/160hp] > ", IAC, GA));
        await h.WaitForSentAsync(Gmcp("request room"));

        // A second login signal after the room has arrived sends nothing.
        await using var h2 = await ConnectAsync("aardmud.org");
        h2.Receive(B(IAC, SB, TelnetOption.Gmcp, "room.info {\"num\":32428}", IAC, SE));
        LogIn(h2);
        h2.Receive(B("[160/160hp] > ", IAC, GA));
        Assert.DoesNotContain(Gmcp("request room"), await SentAfterMarkerAsync(h2));
    }

    [Fact]
    public async Task Other_servers_get_nothing_unless_the_profile_configures_a_request()
    {
        await using var plain = await ConnectAsync("mud.example");
        LogIn(plain);
        plain.Receive(B("> ", IAC, GA));
        var sent = await SentAfterMarkerAsync(plain);
        Assert.DoesNotContain("request", sent);
        Assert.Equal(1, Count(sent, "Core.Supports.Set"));

        await using var custom = await ConnectAsync("mud.example", p =>
        {
            p.Options[GmcpLoginRequests.RoomRequestOption] = "Room.Get";
            p.Options[GmcpLoginRequests.ReannounceOption] = "1";
        });
        LogIn(custom);
        custom.Receive(B("> ", IAC, GA));
        await custom.WaitForSentAsync(Gmcp("Room.Get"));
        Assert.Equal(2, Count(await SentAfterMarkerAsync(custom), "Core.Supports.Set")); // the handshake and the re-announce

        await using var off = await ConnectAsync("aardmud.org", p => p.Options[GmcpLoginRequests.RoomRequestOption] = "off");
        LogIn(off);
        off.Receive(B("> ", IAC, GA));
        Assert.DoesNotContain("request room", await SentAfterMarkerAsync(off));
    }

    [Fact]
    public async Task Nothing_is_sent_while_in_password_mode_or_without_gmcp()
    {
        var profile = new Profile { Name = "Aard", Host = "aardmud.org", Port = 4000 };
        await using var h = new SessionHarness(profile);
        await h.ConnectAsync();
        LogIn(h); // no GMCP negotiated
        h.Receive(B("> ", IAC, GA));
        Assert.DoesNotContain("request room", await SentAfterMarkerAsync(h));
    }

    [Theory]
    [InlineData("aardmud.org", true)]
    [InlineData("AARDMUD.ORG.", true)]
    [InlineData("www.aardmud.org", true)]
    [InlineData("aardwolf.com", true)]
    [InlineData("23.111.136.202", false)]
    [InlineData("notaardmud.org", false)]
    [InlineData("", false)]
    public void Aardwolf_hosts_are_recognised(string host, bool expected) =>
        Assert.Equal(expected, GmcpLoginRequests.IsAardwolf(host));

    [Fact]
    public void Requests_are_limited_per_connection_and_reset_on_reconnect()
    {
        var r = new GmcpLoginRequests();
        var profile = new Profile { Host = "aardmud.org" };
        r.Reset(profile, "aardmud.org");
        Assert.Empty(r.OnPrompt()); // GMCP not enabled yet
        r.GmcpEnabled();
        Assert.Empty(r.OnPrompt()); // not logged in
        for (var i = 0; i < 5; i++)
        {
            r.Received("char.status");
            var sent = r.OnPrompt();
            Assert.Equal(i < 3 ? [GmcpLoginRequests.AardwolfRoomRequest] : [], sent);
        }
        Assert.Equal(3, r.RoomRequestsSent);

        r.Reset(profile, "aardmud.org");
        r.GmcpEnabled();
        r.PasswordModeChanged(true);
        Assert.Empty(r.OnPrompt());
        r.PasswordModeChanged(false);
        Assert.Equal([GmcpLoginRequests.AardwolfRoomRequest], r.OnPrompt());
        Assert.Empty(r.OnPrompt());
    }
}
