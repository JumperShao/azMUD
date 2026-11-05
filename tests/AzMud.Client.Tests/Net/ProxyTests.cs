using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AzMud.Client.Net;
using AzMud.Client.Telnet;
using AzMud.Client.Threading;
using AzMud.Core.Model;

namespace AzMud.Client.Tests.Net;

/// <summary>
/// Proxies (cMUD Preferences › Network › Proxy) against small fake proxies on local <see cref="TcpListener"/>s: SOCKS5
/// with and without user/password, SOCKS4 and 4a, a telnet proxy with a login and a connect command, and the connect
/// timeout. Nothing leaves 127.0.0.1.
/// </summary>
public class ProxyTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);
    private static readonly byte[] Banner = Encoding.ASCII.GetBytes("Welcome to the MUD.\r\n");

    /// <summary>A listener on 127.0.0.1 whose single connection is handled by <paramref name="serve"/>.</summary>
    private sealed class FakeServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();

        public FakeServer(Func<NetworkStream, CancellationToken, Task>? serve)
        {
            _listener.Start();
            Task = serve is null ? Task.CompletedTask : System.Threading.Tasks.Task.Run(async () =>
            {
                using var socket = await _listener.AcceptSocketAsync(_stop.Token);
                await using var stream = new NetworkStream(socket, ownsSocket: false);
                await serve(stream, _stop.Token);
                // Keep the connection open until the test is done with it.
                try { await System.Threading.Tasks.Task.Delay(Timeout.Infinite, _stop.Token); }
                catch (OperationCanceledException) { }
            });
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        /// <summary>The server-side script; faults if one of its assertions failed.</summary>
        public Task Task { get; }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            _listener.Stop();
            try { await Task.WaitAsync(Generous); }
            catch (OperationCanceledException) { }
            _stop.Dispose();
        }
    }

    private static async Task<byte[]> ReadAsync(Stream s, int count, CancellationToken ct)
    {
        var buffer = new byte[count];
        await s.ReadExactlyAsync(buffer, ct);
        return buffer;
    }

    /// <summary>Reads until the (Latin-1) text read contains <paramref name="expected"/>; returns everything read.</summary>
    private static async Task<string> ReadUntilAsync(Stream s, string expected, CancellationToken ct)
    {
        var sb = new StringBuilder();
        var buffer = new byte[1024];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Generous);
        while (!sb.ToString().Contains(expected, StringComparison.Ordinal))
        {
            var n = await s.ReadAsync(buffer, timeout.Token);
            if (n == 0) throw new IOException($"closed before \"{expected}\" arrived: {sb}");
            sb.Append(Encoding.Latin1.GetString(buffer, 0, n));
        }
        return sb.ToString();
    }

    private static async Task<string> ReadUntilAsync(ITransport t, string expected)
    {
        var sb = new StringBuilder();
        var buffer = new byte[1024];
        using var timeout = new CancellationTokenSource(Generous);
        while (!sb.ToString().Contains(expected, StringComparison.Ordinal))
        {
            var n = await t.ReadAsync(buffer, timeout.Token);
            if (n == 0) throw new IOException($"closed before \"{expected}\" arrived: {sb}");
            sb.Append(Encoding.Latin1.GetString(buffer, 0, n));
        }
        return sb.ToString();
    }

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

    /// <summary>
    /// The server side of a SOCKS5 handshake. Asserts the request is for <paramref name="host"/>:<paramref name="port"/>
    /// (a domain name, or an IPv4 literal), answers <paramref name="reply"/>, and on success sends the banner in the same
    /// write as the reply (so a client that reads too far would swallow it).
    /// </summary>
    private static async Task ServeSocks5Async(NetworkStream s, CancellationToken ct, string host, int port,
        string? user = null, string? password = null, byte reply = 0, bool domainBoundAddress = false, bool banner = true)
    {
        var head = await ReadAsync(s, 2, ct);
        Assert.Equal(5, head[0]);
        var methods = await ReadAsync(s, head[1], ct);
        if (user is null)
        {
            Assert.Equal([0], methods);
            await s.WriteAsync(new byte[] { 5, 0 }, ct);
        }
        else
        {
            Assert.Equal([0, 2], methods);
            await s.WriteAsync(new byte[] { 5, 2 }, ct);
            var auth = await ReadAsync(s, 2, ct);
            Assert.Equal(1, auth[0]);
            var gotUser = Encoding.UTF8.GetString(await ReadAsync(s, auth[1], ct));
            var gotPassword = Encoding.UTF8.GetString(await ReadAsync(s, (await ReadAsync(s, 1, ct))[0], ct));
            var ok = gotUser == user && gotPassword == password;
            await s.WriteAsync(new byte[] { 1, (byte)(ok ? 0 : 1) }, ct);
            if (!ok) return;
        }

        var request = await ReadAsync(s, 4, ct);
        Assert.Equal([5, 1, 0], request[..3]);
        string requested;
        if (request[3] == 3)
        {
            var length = (await ReadAsync(s, 1, ct))[0];
            requested = Encoding.ASCII.GetString(await ReadAsync(s, length, ct));
        }
        else
        {
            Assert.Equal(1, request[3]);
            requested = new IPAddress(await ReadAsync(s, 4, ct)).ToString();
        }
        var portBytes = await ReadAsync(s, 2, ct);
        Assert.Equal(host, requested);
        Assert.Equal(port, portBytes[0] << 8 | portBytes[1]);

        byte[] bound = domainBoundAddress
            ? [5, reply, 0, 3, 9, .. "localhost"u8, 0x12, 0x34]
            : [5, reply, 0, 1, 127, 0, 0, 1, 0x12, 0x34];
        await s.WriteAsync(reply == 0 && banner ? Concat(bound, Banner) : bound, ct);
    }

    private static TcpTransport Via(ProxySettings proxy, TimeSpan? timeout = null) =>
        new() { Proxy = proxy, ConnectTimeout = timeout ?? Generous };

    // ------------------------------------------------------------------ settings

    [Fact]
    public void Settings_describe_themselves_without_the_password()
    {
        var p = new ProxySettings(ProxyKind.Socks5, "proxy.example", 1080, "zugg", "hunter2");
        Assert.Equal("SOCKS5 proxy proxy.example:1080 (user zugg)", p.ToString());
        Assert.DoesNotContain("hunter2", p.ToString());
        Assert.True(p.IsEnabled);
        Assert.False(ProxySettings.None.IsEnabled);
        Assert.False(new ProxySettings(ProxyKind.Socks4, "", 1080).IsEnabled);
        Assert.False(new ProxySettings(ProxyKind.Telnet, "host", 0).IsEnabled);
        Assert.IsType<Socks4ProxyConnector>(ProxyConnector.For(p with { Kind = ProxyKind.Socks4 }));
        Assert.IsType<Socks5ProxyConnector>(ProxyConnector.For(p));
        Assert.IsType<TelnetProxyConnector>(ProxyConnector.For(p with { Kind = ProxyKind.Telnet }));
        Assert.Throws<ArgumentException>(() => ProxyConnector.For(ProxySettings.None));
    }

    [Fact]
    public void The_telnet_connect_command_fills_in_host_and_port_case_insensitively()
    {
        var target = new TransportEndpoint("aardmud.org", 4000);
        Assert.Equal("telnet aardmud.org 4000",
            new TelnetProxyConnector(new ProxySettings(ProxyKind.Telnet, "shell", 23)).ConnectCommandFor(target));
        Assert.Equal("open aardmud.org:4000 (aardmud.org)",
            new TelnetProxyConnector(new ProxySettings(ProxyKind.Telnet, "shell", 23, ConnectCommand: "open %HOST:%Port (%host)"))
                .ConnectCommandFor(target));
    }

    // ------------------------------------------------------------------ SOCKS5

    [Fact]
    public async Task Socks5_without_authentication_sends_the_host_name_and_keeps_the_banner()
    {
        await using var proxy = new FakeServer(async (s, ct) =>
        {
            await ServeSocks5Async(s, ct, "mud.example", 4000);
            Assert.Contains("look\r\n", await ReadUntilAsync(s, "look\r\n", ct)); // the tunnel carries the session both ways
        });
        await using var transport = Via(new ProxySettings(ProxyKind.Socks5, "127.0.0.1", proxy.Port));
        await transport.ConnectAsync(new TransportEndpoint("mud.example", 4000), CancellationToken.None);

        Assert.Equal("Welcome to the MUD.\r\n", await ReadUntilAsync(transport, "\r\n"));
        await transport.WriteAsync(Encoding.ASCII.GetBytes("look\r\n"), CancellationToken.None);
        await Task.Delay(50);
        Assert.False(proxy.Task.IsFaulted, proxy.Task.Exception?.ToString());
    }

    [Fact]
    public async Task Socks5_with_a_user_name_authenticates_and_sends_an_ip_literal_as_an_address()
    {
        await using var proxy = new FakeServer((s, ct) =>
            ServeSocks5Async(s, ct, "10.1.2.3", 23, user: "zugg", password: "secret", domainBoundAddress: true));
        await using var transport = Via(new ProxySettings(ProxyKind.Socks5, "127.0.0.1", proxy.Port, "zugg", "secret"));
        await transport.ConnectAsync(new TransportEndpoint("10.1.2.3", 23), CancellationToken.None);

        Assert.Equal("Welcome to the MUD.\r\n", await ReadUntilAsync(transport, "\r\n"));
        Assert.False(proxy.Task.IsFaulted, proxy.Task.Exception?.ToString());
    }

    [Fact]
    public async Task Socks5_wrong_password_is_reported_as_the_proxy_rejecting_the_login()
    {
        await using var proxy = new FakeServer((s, ct) =>
            ServeSocks5Async(s, ct, "mud.example", 4000, user: "zugg", password: "secret"));
        await using var transport = Via(new ProxySettings(ProxyKind.Socks5, "127.0.0.1", proxy.Port, "zugg", "wrong"));

        var ex = await Assert.ThrowsAsync<ProxyException>(() =>
            transport.ConnectAsync(new TransportEndpoint("mud.example", 4000), CancellationToken.None));
        Assert.Equal($"SOCKS5 proxy 127.0.0.1:{proxy.Port} rejected the user name or password.", ex.Message);
        Assert.DoesNotContain("wrong", ex.Message);
    }

    [Fact]
    public async Task Socks5_reply_codes_become_readable_messages()
    {
        await using var proxy = new FakeServer((s, ct) => ServeSocks5Async(s, ct, "mud.example", 4000, reply: 4));
        await using var transport = Via(new ProxySettings(ProxyKind.Socks5, "127.0.0.1", proxy.Port));

        var ex = await Assert.ThrowsAsync<ProxyException>(() =>
            transport.ConnectAsync(new TransportEndpoint("mud.example", 4000), CancellationToken.None));
        Assert.Equal($"SOCKS5 proxy 127.0.0.1:{proxy.Port} refused the connection to mud.example:4000: host unreachable", ex.Message);
        Assert.Equal("connection refused by the destination", Socks5ProxyConnector.ReplyMessage(5));
    }

    [Fact]
    public async Task Socks5_asking_for_authentication_that_is_not_configured_says_so()
    {
        await using var proxy = new FakeServer(async (s, ct) =>
        {
            await ReadAsync(s, 3, ct);
            await s.WriteAsync(new byte[] { 5, 0xFF }, ct);
        });
        await using var transport = Via(new ProxySettings(ProxyKind.Socks5, "127.0.0.1", proxy.Port));

        var ex = await Assert.ThrowsAsync<ProxyException>(() =>
            transport.ConnectAsync(new TransportEndpoint("mud.example", 4000), CancellationToken.None));
        Assert.Contains("requires authentication", ex.Message);
    }

    [Fact]
    public async Task A_proxy_that_is_not_listening_is_named_in_the_error()
    {
        int port;
        await using (var probe = new FakeServer(null)) port = probe.Port;
        await using var transport = Via(new ProxySettings(ProxyKind.Socks5, "127.0.0.1", port));

        var ex = await Assert.ThrowsAsync<ProxyException>(() =>
            transport.ConnectAsync(new TransportEndpoint("mud.example", 4000), CancellationToken.None));
        Assert.StartsWith($"Could not reach the SOCKS5 proxy 127.0.0.1:{port}", ex.Message);
    }

    // ------------------------------------------------------------------ SOCKS4

    [Fact]
    public async Task Socks4_sends_the_ipv4_address_and_user_id()
    {
        await using var proxy = new FakeServer(async (s, ct) =>
        {
            var request = await ReadAsync(s, 8, ct);
            Assert.Equal([4, 1, 0x0F, 0xA0, 10, 0, 0, 5], request);
            Assert.Equal("zugg\0", await ReadUntilAsync(s, "\0", ct));
            await s.WriteAsync(Concat([0, 90, 0, 0, 0, 0, 0, 0], Banner), ct);
        });
        await using var transport = Via(new ProxySettings(ProxyKind.Socks4, "127.0.0.1", proxy.Port, "zugg"));
        await transport.ConnectAsync(new TransportEndpoint("10.0.0.5", 4000), CancellationToken.None);

        Assert.Equal("Welcome to the MUD.\r\n", await ReadUntilAsync(transport, "\r\n"));
        Assert.False(proxy.Task.IsFaulted, proxy.Task.Exception?.ToString());
    }

    [Fact]
    public async Task Socks4a_sends_a_name_that_does_not_resolve_locally()
    {
        await using var proxy = new FakeServer(async (s, ct) =>
        {
            var request = await ReadAsync(s, 8, ct);
            Assert.Equal([4, 1, 0x0F, 0xA0, 0, 0, 0, 1], request); // 0.0.0.1: the name follows
            Assert.Equal("\0mud.example\0", await ReadUntilAsync(s, "mud.example\0", ct)); // empty user id, then the name
            await s.WriteAsync(Concat([0, 90, 0, 0, 0, 0, 0, 0], Banner), ct);
        });
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, proxy.Port);
        var connector = new Socks4ProxyConnector(new ProxySettings(ProxyKind.Socks4, "127.0.0.1", proxy.Port))
        {
            Resolver = (_, _) => Task.FromResult<IPAddress?>(null), // as for a name only the proxy's network knows
        };
        var stream = await connector.ConnectAsync(client.GetStream(), new TransportEndpoint("mud.example", 4000), CancellationToken.None);

        Assert.Equal("Welcome to the MUD.\r\n", await ReadUntilAsync(stream, "\r\n", CancellationToken.None));
        Assert.False(proxy.Task.IsFaulted, proxy.Task.Exception?.ToString());
    }

    [Fact]
    public async Task Socks4_rejection_is_reported()
    {
        await using var proxy = new FakeServer(async (s, ct) =>
        {
            await ReadUntilAsync(s, "\0", ct);
            await s.WriteAsync(new byte[] { 0, 91, 0, 0, 0, 0, 0, 0 }, ct);
        });
        await using var transport = Via(new ProxySettings(ProxyKind.Socks4, "127.0.0.1", proxy.Port));

        var ex = await Assert.ThrowsAsync<ProxyException>(() =>
            transport.ConnectAsync(new TransportEndpoint("127.0.0.1", 4000), CancellationToken.None));
        Assert.Equal($"SOCKS4 proxy 127.0.0.1:{proxy.Port} refused the connection to 127.0.0.1:4000: request rejected or failed", ex.Message);
    }

    // ------------------------------------------------------------------ telnet proxy

    [Fact]
    public async Task Telnet_proxy_logs_in_refuses_negotiation_and_keeps_the_mud_banner()
    {
        await using var proxy = new FakeServer(async (s, ct) =>
        {
            // Negotiation during the login, which a real telnetd sends and waits on.
            await s.WriteAsync(Concat([TelnetCommand.IAC, TelnetCommand.DO, TelnetOption.TerminalType,
                TelnetCommand.IAC, TelnetCommand.WILL, TelnetOption.Echo], "Proxy host\r\nlogin: "u8.ToArray()), ct);
            var login = await ReadUntilAsync(s, "zugg\r\n", ct);
            Assert.Contains(Encoding.Latin1.GetString([TelnetCommand.IAC, TelnetCommand.WONT, TelnetOption.TerminalType]), login);
            Assert.Contains(Encoding.Latin1.GetString([TelnetCommand.IAC, TelnetCommand.DONT, TelnetOption.Echo]), login);
            await s.WriteAsync("Password: "u8.ToArray(), ct);
            Assert.EndsWith("secret\r\n", await ReadUntilAsync(s, "\r\n", ct));
            await s.WriteAsync("Last login: today\r\nshell$ "u8.ToArray(), ct);
            Assert.Equal("TELNET mud.example 4000\r\n", await ReadUntilAsync(s, "\r\n", ct));
            // The MUD's first bytes arrive right after the command.
            await s.WriteAsync(Concat("Trying 10.0.0.5...\r\n"u8.ToArray(), Banner), ct);
        });
        await using var transport = Via(new ProxySettings(ProxyKind.Telnet, "127.0.0.1", proxy.Port, "zugg", "secret",
            "TELNET %HOST %Port"));
        await transport.ConnectAsync(new TransportEndpoint("mud.example", 4000), CancellationToken.None);

        Assert.Equal("Trying 10.0.0.5...\r\nWelcome to the MUD.\r\n", await ReadUntilAsync(transport, "MUD.\r\n"));
        Assert.False(proxy.Task.IsFaulted, proxy.Task.Exception?.ToString());
    }

    [Fact]
    public async Task Telnet_proxy_without_a_prompt_sends_the_command_after_a_quiet_time_and_loses_nothing()
    {
        await using var proxy = new FakeServer(async (s, ct) =>
        {
            await s.WriteAsync("Relay ready.\r\n"u8.ToArray(), ct); // no recognisable prompt
            Assert.Equal("telnet mud.example 4000\r\n", await ReadUntilAsync(s, "\r\n", ct));
            await s.WriteAsync(Banner, ct); // lands in the read the connector left pending
        });
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, proxy.Port);
        var connector = new TelnetProxyConnector(new ProxySettings(ProxyKind.Telnet, "127.0.0.1", proxy.Port))
        {
            QuietTime = TimeSpan.FromMilliseconds(100),
        };
        var stream = await connector.ConnectAsync(client.GetStream(), new TransportEndpoint("mud.example", 4000), CancellationToken.None);

        // (On a slow machine "Relay ready." can arrive after the quiet time and be passed on too.)
        Assert.EndsWith("Welcome to the MUD.\r\n", await ReadUntilAsync(stream, "MUD.\r\n", CancellationToken.None));
        Assert.False(proxy.Task.IsFaulted, proxy.Task.Exception?.ToString());
    }

    [Fact]
    public async Task Telnet_proxy_login_failure_is_reported()
    {
        await using var proxy = new FakeServer(async (s, ct) =>
        {
            await s.WriteAsync("login: "u8.ToArray(), ct);
            await ReadUntilAsync(s, "\r\n", ct);
            await s.WriteAsync("Password: "u8.ToArray(), ct);
            await ReadUntilAsync(s, "\r\n", ct);
            await s.WriteAsync("\r\nLogin incorrect\r\nlogin: "u8.ToArray(), ct);
        });
        await using var transport = Via(new ProxySettings(ProxyKind.Telnet, "127.0.0.1", proxy.Port, "zugg", "wrong"));

        var ex = await Assert.ThrowsAsync<ProxyException>(() =>
            transport.ConnectAsync(new TransportEndpoint("mud.example", 4000), CancellationToken.None));
        Assert.Equal($"telnet proxy 127.0.0.1:{proxy.Port} rejected the login.", ex.Message);
    }

    // ------------------------------------------------------------------ connect timeout

    [Fact]
    public async Task A_proxy_that_never_answers_times_out_naming_the_proxy()
    {
        await using var proxy = new FakeServer(async (s, ct) => await Task.Delay(Timeout.Infinite, ct));
        await using var transport = Via(new ProxySettings(ProxyKind.Socks5, "127.0.0.1", proxy.Port), TimeSpan.FromMilliseconds(300));

        var clock = Stopwatch.StartNew();
        var ex = await Assert.ThrowsAsync<TimeoutException>(() =>
            transport.ConnectAsync(new TransportEndpoint("mud.example", 4000), CancellationToken.None));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"took {clock.Elapsed}");
        Assert.Equal($"Timed out connecting to mud.example:4000 via SOCKS5 proxy 127.0.0.1:{proxy.Port}.", ex.Message);
    }

    [Fact]
    public async Task The_timeout_covers_the_tls_handshake_through_a_proxy()
    {
        // The SOCKS5 handshake succeeds, then the "MUD" never answers the TLS ClientHello.
        await using var proxy = new FakeServer(async (s, ct) =>
        {
            await ServeSocks5Async(s, ct, "mud.example", 4000, banner: false);
        });
        await using var transport = Via(new ProxySettings(ProxyKind.Socks5, "127.0.0.1", proxy.Port), TimeSpan.FromMilliseconds(500));

        await Assert.ThrowsAsync<TimeoutException>(() =>
            transport.ConnectAsync(new TransportEndpoint("mud.example", 4000, UseTls: true), CancellationToken.None));
    }

    // ------------------------------------------------------------------ ClientSession

    private sealed class Client : IAsyncDisposable
    {
        public Client(string host, int port, ClientSessionOptions options, bool useTls = false)
        {
            Session = new ClientSession(new Profile { Name = "Proxy", Host = host, Port = port, UseTls = useTls }, options, Dispatcher);
            Session.LineAdded += (_, l) => Lines.Enqueue(l.Text);
            Session.StatusChanged += (_, s) => Statuses.Enqueue(s);
            Session.Disconnected += (_, e) => Disconnects.Enqueue(e);
        }

        public ScriptThreadDispatcher Dispatcher { get; } = new("proxy test script thread");
        public ClientSession Session { get; }
        public ConcurrentQueue<string> Lines { get; } = new();
        public ConcurrentQueue<string> Statuses { get; } = new();
        public ConcurrentQueue<DisconnectedEventArgs> Disconnects { get; } = new();

        public async ValueTask DisposeAsync()
        {
            await Session.DisposeAsync();
            Dispatcher.Dispose();
        }
    }

    private static async Task WaitUntil(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Generous;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Timed out waiting for {what}.");
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task A_session_connects_through_the_proxy_in_its_options()
    {
        await using var proxy = new FakeServer((s, ct) => ServeSocks5Async(s, ct, "mud.example", 4000));
        var options = new ClientSessionOptions();
        await using var client = new Client("mud.example", 4000, options);
        // Set after the session was made: the default transport reads the options at each attempt.
        options.Proxy = new ProxySettings(ProxyKind.Socks5, "127.0.0.1", proxy.Port);

        await client.Session.ConnectAsync();
        await WaitUntil(() => client.Lines.Contains("Welcome to the MUD."), "the banner");
        Assert.Contains(client.Statuses, s => s == $"Connecting to mud.example:4000 via SOCKS5 proxy 127.0.0.1:{proxy.Port}...");
        Assert.True(client.Session.IsConnected);
        Assert.False(proxy.Task.IsFaulted, proxy.Task.Exception?.ToString());
    }

    [Fact]
    public async Task The_session_connect_timeout_applies_to_its_default_transport()
    {
        // Accepts the TCP connection but never answers the TLS handshake.
        await using var mud = new FakeServer(async (s, ct) => await Task.Delay(Timeout.Infinite, ct));
        await using var client = new Client("127.0.0.1", mud.Port, new ClientSessionOptions { ConnectTimeout = TimeSpan.FromMilliseconds(300) }, useTls: true);

        var clock = Stopwatch.StartNew();
        await client.Session.ConnectAsync();
        await WaitUntil(() => !client.Disconnects.IsEmpty, "the failed connection");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"took {clock.Elapsed}");
        Assert.Equal(DisconnectReason.ConnectFailed, Assert.Single(client.Disconnects).Reason);
        await WaitUntil(() => client.Lines.Any(l => l.Contains("Timed out", StringComparison.Ordinal)), "the timeout error");
    }
}
