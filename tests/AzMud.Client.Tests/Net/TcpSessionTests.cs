using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AzMud.Client.Net;
using AzMud.Client.Telnet;
using AzMud.Client.Threading;
using AzMud.Core.Model;

namespace AzMud.Client.Tests.Net;

/// <summary>
/// Real TCP (a local <see cref="TcpListener"/> speaking a little telnet) rather than the in-memory transport: disconnecting,
/// the server closing or resetting the connection, writing to a closed socket and disposing while data streams in must
/// never take the process down (no SIGPIPE, no unobserved or unhandled exceptions) and must report the disconnect once.
/// </summary>
public class TcpSessionTests
{
    private static readonly byte[] Prompt = [.. Encoding.ASCII.GetBytes("<100hp> "), TelnetCommand.IAC, TelnetCommand.GA];

    /// <summary>A telnet-ish server on 127.0.0.1: offers GMCP, sends a welcome and GA prompts.</summary>
    private sealed class LocalServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public LocalServer() => _listener.Start();

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public async Task<Socket> AcceptAsync()
        {
            var socket = await _listener.AcceptSocketAsync().WaitAsync(TimeSpan.FromSeconds(10));
            await socket.SendAsync(new byte[] { TelnetCommand.IAC, TelnetCommand.WILL, TelnetOption.Gmcp });
            await socket.SendAsync(Encoding.ASCII.GetBytes("Welcome to the test server.\r\n"));
            await socket.SendAsync(Prompt);
            return socket;
        }

        /// <summary>Reads until the text read contains <paramref name="expected"/>; returns it.</summary>
        public static async Task<string> ReadUntilAsync(Socket socket, string expected, TimeSpan timeout)
        {
            var sb = new StringBuilder();
            var buffer = new byte[4096];
            using var cts = new CancellationTokenSource(timeout);
            while (!sb.ToString().Contains(expected, StringComparison.Ordinal))
            {
                var n = await socket.ReceiveAsync(buffer, SocketFlags.None, cts.Token);
                if (n == 0) throw new IOException($"closed before \"{expected.Trim()}\" arrived: {sb}");
                sb.Append(Encoding.Latin1.GetString(buffer, 0, n));
            }
            return sb.ToString();
        }

        /// <summary>Reads until the client closes its side (0 bytes) or <paramref name="timeout"/>; returns the text read.</summary>
        public static async Task<(string Text, bool Closed)> ReadUntilClosedAsync(Socket socket, TimeSpan timeout)
        {
            var sb = new StringBuilder();
            var buffer = new byte[4096];
            using var cts = new CancellationTokenSource(timeout);
            try
            {
                while (true)
                {
                    var n = await socket.ReceiveAsync(buffer, SocketFlags.None, cts.Token);
                    if (n == 0) return (sb.ToString(), true);
                    sb.Append(Encoding.Latin1.GetString(buffer, 0, n));
                }
            }
            catch (OperationCanceledException) { return (sb.ToString(), false); }
            catch (SocketException) { return (sb.ToString(), true); }
        }

        public void Dispose() => _listener.Stop();
    }

    /// <summary>A session on its own script thread (as a headless host would run it), recording what it reports.</summary>
    private sealed class Client : IAsyncDisposable
    {
        public Client(int port)
        {
            Session = new ClientSession(new Profile { Name = "Tcp", Host = "127.0.0.1", Port = port }, dispatcher: Dispatcher);
            Session.LineAdded += (_, l) => Lines.Enqueue(l.Text);
            Session.PromptUpdated += (_, p) => { if (p is not null) Prompts.Enqueue(p.Text); };
            Session.Disconnected += (_, e) => Disconnects.Enqueue(e);
        }

        public ScriptThreadDispatcher Dispatcher { get; } = new("tcp test script thread");
        public ClientSession Session { get; }
        public ConcurrentQueue<string> Lines { get; } = new();
        public ConcurrentQueue<string> Prompts { get; } = new();
        public ConcurrentQueue<DisconnectedEventArgs> Disconnects { get; } = new();

        public IEnumerable<string> Errors => Lines.Where(l => l.StartsWith("Error: ", StringComparison.Ordinal));

        public async ValueTask DisposeAsync()
        {
            await Session.DisposeAsync();
            Dispatcher.Dispose();
        }
    }

    private static async Task WaitUntil(Func<bool> condition, string what, int timeoutMs = 10_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Timed out waiting for {what}.");
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task Disconnecting_a_real_tcp_session_closes_the_socket_and_reports_once()
    {
        using var server = new LocalServer();
        await using var client = new Client(server.Port);
        var connect = client.Session.ConnectAsync();
        using var socket = await server.AcceptAsync();
        await connect;
        await WaitUntil(() => client.Prompts.Contains("<100hp> "), "the prompt");

        client.Session.SubmitInput("look");
        var received = await LocalServer.ReadUntilAsync(socket, "look\r\n", TimeSpan.FromSeconds(10));
        Assert.Contains("Core.Hello", received); // the GMCP handshake went out first
        await client.Session.DisconnectAsync();
        var (_, closed) = await LocalServer.ReadUntilClosedAsync(socket, TimeSpan.FromSeconds(10));

        Assert.True(closed, "the server should see the connection close");
        await WaitUntil(() => !client.Disconnects.IsEmpty, "the disconnect");
        await Task.Delay(100);
        Assert.Equal(DisconnectReason.LocalRequest, Assert.Single(client.Disconnects).Reason);
        Assert.False(client.Session.IsConnected);
        Assert.Empty(client.Errors);
    }

    [Fact]
    public async Task The_server_closing_the_connection_is_a_clean_remote_close()
    {
        using var server = new LocalServer();
        await using var client = new Client(server.Port);
        var connect = client.Session.ConnectAsync();
        var socket = await server.AcceptAsync();
        await connect;
        // Read what the client sent (its telnet replies) first: closing with it unread makes the server's OS reset the
        // connection, and Linux then drops the client's unread data too ("Goodbye." would be lost).
        await Task.Delay(100);
        var unread = new byte[4096];
        while (socket.Available > 0) await socket.ReceiveAsync(unread);
        await socket.SendAsync(Encoding.ASCII.GetBytes("Goodbye.\r\n"));
        socket.Shutdown(SocketShutdown.Both);
        socket.Dispose();

        await WaitUntil(() => !client.Disconnects.IsEmpty, "the disconnect");
        Assert.Equal(DisconnectReason.RemoteClosed, Assert.Single(client.Disconnects).Reason);
        Assert.Contains("<100hp> Goodbye.", client.Lines); // the text completes the prompt line
        Assert.Empty(client.Errors);

        // Commands after the close are dropped, not written to a dead socket.
        client.Session.SubmitInput("look");
        await Task.Delay(100);
        Assert.Single(client.Disconnects);
    }

    [Fact]
    public async Task Writing_to_a_connection_the_server_has_reset_ends_it_without_sigpipe()
    {
        using var server = new LocalServer();
        await using var client = new Client(server.Port);
        var connect = client.Session.ConnectAsync();
        var socket = await server.AcceptAsync();
        await connect;
        await WaitUntil(() => client.Prompts.Contains("<100hp> "), "the prompt");

        // An RST (linger 0) instead of a FIN: the next writes fail with "connection reset" / "broken pipe" (EPIPE), which
        // must be an ordinary error here, not a SIGPIPE ending the test host.
        socket.LingerState = new LingerOption(true, 0);
        socket.Close();
        for (var i = 0; i < 200 && client.Disconnects.IsEmpty; i++)
        {
            client.Session.SubmitInput("say " + new string('x', 2000));
            await Task.Delay(5);
        }
        await WaitUntil(() => !client.Disconnects.IsEmpty, "the disconnect");
        var e = Assert.Single(client.Disconnects);
        Assert.True(e.Reason is DisconnectReason.Error or DisconnectReason.RemoteClosed, $"reason {e.Reason}");
        Assert.False(client.Session.IsConnected);
    }

    [Fact]
    public async Task Disposing_while_data_streams_in_races_the_read_loop_safely()
    {
        var unobserved = new ConcurrentQueue<Exception>();
        void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e) => unobserved.Enqueue(e.Exception);
        TaskScheduler.UnobservedTaskException += OnUnobserved;
        try
        {
            using var server = new LocalServer();
            var random = new Random(7);
            for (var round = 0; round < 12; round++)
            {
                var client = new Client(server.Port);
                var connect = client.Session.ConnectAsync();
                using var socket = await server.AcceptAsync();
                await connect;
                using var stop = new CancellationTokenSource();
                var flood = Task.Run(async () =>
                {
                    var line = Encoding.ASCII.GetBytes("[Newbie] Someone: a line of channel chatter to keep the read loop busy\r\n");
                    try
                    {
                        while (!stop.IsCancellationRequested)
                        {
                            await socket.SendAsync(line, SocketFlags.None, stop.Token);
                            await socket.SendAsync(Prompt, SocketFlags.None, stop.Token);
                        }
                    }
                    catch (Exception ex) when (ex is SocketException or OperationCanceledException or ObjectDisposedException) { }
                });
                await Task.Delay(random.Next(0, 30));
                client.Session.SubmitInput("look");
                await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10)); // must not hang either
                Assert.True(client.Disconnects.Count <= 1, $"round {round}: {client.Disconnects.Count} disconnects");
                await stop.CancelAsync();
                await flood.WaitAsync(TimeSpan.FromSeconds(10));
            }
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.DoesNotContain(unobserved, ex => ex.ToString().Contains("AzMud.Client", StringComparison.Ordinal));
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }
    }

    [Fact]
    public async Task A_refused_connection_is_reported_without_throwing()
    {
        int port;
        using (var probe = new LocalServer()) port = probe.Port; // nothing listens there any more
        await using var client = new Client(port);
        await client.Session.ConnectAsync();
        await WaitUntil(() => !client.Disconnects.IsEmpty, "the failed connection");
        Assert.Equal(DisconnectReason.ConnectFailed, Assert.Single(client.Disconnects).Reason);
        await WaitUntil(() => client.Errors.Any(), "the error line");
        Assert.Contains(client.Errors, l => l.Contains("Could not connect", StringComparison.Ordinal));
    }
}
