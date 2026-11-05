using System.Net;
using System.Net.Sockets;
using System.Text;
using AzMud.App.Preferences;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Client.Net;
using AzMud.Client.Telnet;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's connection options in the Preferences: the connect timeout, the proxy page (SOCKS4/SOCKS5 with a login, a telnet
/// proxy; All sessions with a per-session override, the passwords outside the files) and the Emulation page's telnet
/// switches (negotiation off, extra options for Telnet triggers). A session connects through a SOCKS5 server run by the test.
/// </summary>
public class ConnectionOptionsTests
{
    /// <summary>A minimal SOCKS5 server (RFC 1928/1929) that answers the CONNECT itself as the "MUD" with a banner.</summary>
    private sealed class FakeSocks5 : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public FakeSocks5(string? user = null, string? password = null)
        {
            _listener.Start();
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var client = await _listener.AcceptTcpClientAsync();
                        _ = Task.Run(() => Serve(client, user, password));
                    }
                }
                catch (Exception ex) when (ex is ObjectDisposedException or SocketException) { }
            });
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public string? RequestedHost { get; private set; }

        public int RequestedPort { get; private set; }

        public string? LoginSeen { get; private set; }

        private async Task Serve(TcpClient client, string? user, string? password)
        {
            using var connection = client;
            var s = client.GetStream();
            async Task<byte[]> Read(int n)
            {
                var b = new byte[n];
                await s.ReadExactlyAsync(b);
                return b;
            }
            var head = await Read(2);                       // VER, NMETHODS
            var methods = await Read(head[1]);
            var method = user is null ? (byte)0 : (byte)2;
            if (!methods.Contains(method))
            {
                await s.WriteAsync(new byte[] { 5, 0xFF });
                return;
            }
            await s.WriteAsync(new byte[] { 5, method });
            if (method == 2)
            {
                var ver = await Read(2);
                var u = Encoding.ASCII.GetString(await Read(ver[1]));
                var plen = await Read(1);
                var pw = Encoding.ASCII.GetString(await Read(plen[0]));
                LoginSeen = $"{u}:{pw}";
                var ok = u == user && pw == password;
                await s.WriteAsync(new byte[] { 1, ok ? (byte)0 : (byte)1 });
                if (!ok) return;
            }
            var req = await Read(4);                        // VER CMD RSV ATYP
            RequestedHost = req[3] switch
            {
                3 => Encoding.ASCII.GetString(await Read((await Read(1))[0])),
                1 => new IPAddress(await Read(4)).ToString(),
                _ => new IPAddress(await Read(16)).ToString(),
            };
            var port = await Read(2);
            RequestedPort = port[0] << 8 | port[1];
            await s.WriteAsync(new byte[] { 5, 0, 0, 1, 127, 0, 0, 1, 0, 0 });
            await s.WriteAsync(Encoding.ASCII.GetBytes("Welcome, you came through the proxy.\r\n"));
            try { _ = await s.ReadAtLeastAsync(new byte[256], 1, throwOnEndOfStream: false); } catch (IOException) { } // keep it open until the client goes
        }

        public void Dispose() => _listener.Stop();
    }

    private static MainWindowViewModel Shell(ClientSessionFactory factory, FakeWindowService? windows = null) => Ui.CreateMainViewModel(factory, windows);

    [AvaloniaFact]
    public async Task A_session_connects_through_the_SOCKS5_proxy_of_the_preferences()
    {
        using var proxy = new FakeSocks5("zugg", "s3cret");
        using var dir = new TempDir();
        var vm = Shell(new ClientSessionFactory { DataDirectory = dir.Path }); // the real TCP transport
        var p = vm.Prefs;
        p.Set("ProxyType", null, "socks5");
        p.Set("ProxyHost", null, "127.0.0.1");
        p.Set("ProxyPort", null, proxy.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
        p.Set("ProxyUser", null, "zugg");
        p.Set("ProxyPassword", null, "s3cret");
        p.Set("ConnTimeout", null, "5");

        var profile = vm.Library.Add(new Profile { Name = "Proxied", Host = "mud.example.org", Port = 4000 });
        var tab = vm.ConnectTo(profile);
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Any(l => l.Contains("came through the proxy")), what: "the banner through the proxy");
        Assert.Equal("mud.example.org", proxy.RequestedHost); // SOCKS5 sends the name: the proxy resolves it
        Assert.Equal(4000, proxy.RequestedPort);
        Assert.Equal("zugg:s3cret", proxy.LoginSeen);
        var options = tab.Client!.Client.Options;
        Assert.Equal(TimeSpan.FromSeconds(5), options.ConnectTimeout);
        Assert.Equal(ProxyKind.Socks5, options.Proxy!.Kind);

        // The password is in no file: not in the app's preferences, not in the profile.
        Assert.DoesNotContain(vm.Preferences.Values, kv => kv.Value.Contains("s3cret"));
        Assert.DoesNotContain(profile.Options, kv => kv.Value.Contains("s3cret"));
        Assert.Equal("s3cret", p.Get("ProxyPassword", null));
        p.Set("ProxyPassword", null, null); // tidy up the shared secret cache
        p.Set("ProxyType", null, null);
        vm.Dispose();
    }

    [AvaloniaFact]
    public void A_session_can_use_its_own_proxy_or_none()
    {
        var vm = Shell(new ClientSessionFactory());
        var p = vm.Prefs;
        var mine = new Profile { Name = "Mine" };
        p.Set("ProxyType", null, "socks4");
        p.Set("ProxyHost", null, "firewall.local");
        var inherited = ConnectionPreferences.ProxyFor(p, mine)!;
        Assert.Equal(new ProxySettings(ProxyKind.Socks4, "firewall.local", 1080), inherited);

        p.Set("ProxyType", mine, "telnet");
        p.Set("TelnetHost", mine, "shell.local");
        p.Set("TelnetUser", mine, "me");
        p.Set("TelnetPassword", mine, "pw");
        var own = ConnectionPreferences.ProxyFor(p, mine)!;
        Assert.Equal(ProxyKind.Telnet, own.Kind);
        Assert.Equal("shell.local", own.Host);
        Assert.Equal(23, own.Port);
        Assert.Equal("me", own.User);
        Assert.Equal("pw", own.Password);
        Assert.Equal(TelnetProxyConnector.DefaultConnectCommand, own.ConnectCommand);
        Assert.DoesNotContain(mine.Options, kv => kv.Value == "pw");      // the session's password is in the credential store too
        Assert.True(mine.Options.ContainsKey(PreferenceSecrets.SecretIdOption));

        p.Set("ProxyType", mine, "none");
        Assert.Null(ConnectionPreferences.ProxyFor(p, mine));
        p.Set("ProxyType", mine, "socks5");
        p.Set("ProxyHost", null, "");                                     // no host: connect directly
        Assert.Null(ConnectionPreferences.ProxyFor(p, mine));
        p.Set("TelnetPassword", mine, null);
        p.Set("ProxyType", null, null);
        vm.Dispose();
    }

    [AvaloniaFact]
    public async Task The_connect_timeout_and_the_Emulation_switches_reach_the_client()
    {
        await using var h = TransportHarness.Create();
        var p = h.ViewModel.Prefs;
        p.Set("TelnetExtraOptions", null, "200, 201");
        var s = await h.ConnectAsync("Emulation", profile => profile.Options["pref.ConnTimeout"] = "12");
        var options = s.Client!.Client.Options;
        Assert.Equal(TimeSpan.FromSeconds(12), options.ConnectTimeout);
        Assert.Null(options.Proxy);
        Assert.True(options.Telnet.EnableNegotiation);
        Assert.Equal(new byte[] { 200, 201 }, options.Telnet.ExtraOptions.Order());

        // cMUD's "Telnet Options" off: the next connection answers nothing.
        p.Set("TelnetOptions", s.Session!.Profile, "0");
        Assert.False(options.Telnet.EnableNegotiation);
        Assert.Equal("0", s.Session.Profile.Options["pref.TelnetOptions"]);

        // An invalid list is refused.
        var def = p.Definition("TelnetExtraOptions");
        Assert.NotNull(def.Validate!("200 x"));
        Assert.Null(def.Validate!("24 200"));
        p.Set("TelnetExtraOptions", null, null);
    }

    [AvaloniaFact]
    public async Task An_extra_option_is_accepted_on_the_wire()
    {
        await using var h = TransportHarness.Create();
        h.ViewModel.Prefs.Set("TelnetExtraOptions", null, "200");
        var s = await h.ConnectAsync("Atcp");
        h.ServerSend(s, [TelnetCommand.IAC, TelnetCommand.WILL, 200]);
        await h.WaitSent(s, "\xFF\xFD\xC8"); // DO 200
        h.ViewModel.Prefs.Set("TelnetExtraOptions", null, null);
    }

    [AvaloniaFact]
    public void The_proxy_page_is_in_the_Preferences_window_with_masked_passwords()
    {
        var vm = Shell(new ClientSessionFactory());
        var prefs = vm.CreatePreferencesViewModel("Network/Proxy server");
        var catalog = PreferenceCatalog.Default;
        Assert.Equal(["ProxyType", "ProxyHost", "ProxyPort", "ProxyUser", "ProxyPassword", "TelnetHost", "TelnetPort", "TelnetUser", "TelnetPassword", "ProxyCommand"],
            catalog.Definitions.Where(d => d.Page == "Proxy server").Select(d => d.Id));
        Assert.True(catalog["ProxyPassword"].IsSecret);
        Assert.Equal("Emulation", catalog["TermType"].Page);
        Assert.Equal("Emulation", catalog["DoNAWS"].Page);
        Assert.Equal("Connection", catalog["ConnTimeout"].Page);
        Assert.Equal("Network", catalog["ConnTimeout"].Category);
        Assert.Equal("Session", catalog["TermType"].Category);
        Assert.Equal(["ProxyType", "ProxyHost", "ProxyPort", "ProxyUser", "ProxyPassword", "TelnetHost", "TelnetPort", "TelnetUser", "TelnetPassword", "ProxyCommand"],
            prefs.VisibleItems.Select(i => i.Definition.Id));
        vm.Dispose();
    }
}
