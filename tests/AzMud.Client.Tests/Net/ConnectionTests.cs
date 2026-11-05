using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AzMud.Client.Net;

namespace AzMud.Client.Tests.Net;

public class ConnectionTests
{
    private static readonly TransportEndpoint Endpoint = new("mud.example", 4000);

    private sealed class Recorder
    {
        public Recorder(Connection c)
        {
            c.Connected += (_, _) => Events.Enqueue("connected");
            c.DataReceived += (_, d) => Events.Enqueue("data:" + Encoding.ASCII.GetString(d));
            c.Disconnected += (_, e) =>
            {
                Events.Enqueue("disconnected:" + e.Reason);
                DisconnectedSignal.TrySetResult(e);
            };
            c.Reconnecting += (_, e) => Events.Enqueue("reconnecting:" + e.Host);
        }

        public ConcurrentQueue<string> Events { get; } = new();
        public TaskCompletionSource<DisconnectedEventArgs> DisconnectedSignal { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task WaitFor(string e)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!Events.Contains(e))
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException($"No '{e}' event; got [{string.Join(", ", Events)}]");
                await Task.Delay(5);
            }
        }
    }

    [Fact]
    public async Task Connect_receive_send_and_disconnect()
    {
        var transport = new InMemoryTransport();
        await using var c = new Connection(() => transport);
        var r = new Recorder(c);

        await c.ConnectAsync(Endpoint);
        Assert.Equal(ConnectionState.Connected, c.State);
        Assert.Equal(Endpoint, transport.Endpoint);

        transport.ServerSend("hello"u8);
        await r.WaitFor("data:hello");
        Assert.Equal("connected", r.Events.First()); // always before data

        Assert.True(c.Send("look\r\n"u8.ToArray()));
        await transport.WaitForWrittenAsync(w => w.Length == 6);
        Assert.Equal("look\r\n"u8.ToArray(), transport.Written);

        await c.DisconnectAsync();
        var e = await r.DisconnectedSignal.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(DisconnectReason.LocalRequest, e.Reason);
        Assert.Equal(ConnectionState.Disconnected, c.State);
        Assert.True(transport.IsDisposed);
        Assert.False(c.Send("x"u8.ToArray()));
    }

    [Fact]
    public async Task Queued_data_is_flushed_before_a_local_disconnect()
    {
        var transport = new InMemoryTransport();
        await using var c = new Connection(() => transport);
        await c.ConnectAsync(Endpoint);
        for (var i = 0; i < 100; i++) c.Send(new[] { (byte)'x' });
        c.Send("quit\r\n"u8.ToArray());
        await c.DisconnectAsync();
        Assert.EndsWith("quit\r\n", Encoding.ASCII.GetString(transport.Written));
    }

    [Fact]
    public async Task Remote_close_is_reported_once()
    {
        var transport = new InMemoryTransport();
        await using var c = new Connection(() => transport);
        var r = new Recorder(c);
        await c.ConnectAsync(Endpoint);
        transport.ServerClose();
        var e = await r.DisconnectedSignal.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(DisconnectReason.RemoteClosed, e.Reason);
        await c.DisconnectAsync();
        await Task.Delay(20);
        Assert.Single(r.Events, x => x.StartsWith("disconnected"));
    }

    [Fact]
    public async Task Connect_failure_raises_connect_failed_and_throws()
    {
        var transport = new InMemoryTransport { ConnectError = new SocketException((int)SocketError.ConnectionRefused) };
        await using var c = new Connection(() => transport);
        var r = new Recorder(c);
        await Assert.ThrowsAsync<SocketException>(() => c.ConnectAsync(Endpoint));
        Assert.Equal(DisconnectReason.ConnectFailed, (await r.DisconnectedSignal.Task).Reason);
        Assert.Equal(ConnectionState.Disconnected, c.State);
        Assert.DoesNotContain("connected", r.Events);
    }

    [Fact]
    public async Task Reconnect_uses_a_new_transport_and_the_last_endpoint()
    {
        var transports = new List<InMemoryTransport>();
        await using var c = new Connection(() =>
        {
            var t = new InMemoryTransport();
            transports.Add(t);
            return t;
        });
        var r = new Recorder(c);
        await Assert.ThrowsAsync<InvalidOperationException>(() => c.ReconnectAsync());

        await c.ConnectAsync(Endpoint);
        await c.ReconnectAsync();
        Assert.Equal(2, transports.Count);
        Assert.True(transports[0].IsDisposed);
        Assert.Equal(Endpoint, transports[1].Endpoint);
        Assert.Equal(ConnectionState.Connected, c.State);
        Assert.Contains("reconnecting:mud.example", r.Events);
        Assert.Equal(2, r.Events.Count(e => e == "connected"));
    }

    [Fact]
    public async Task Tcp_transport_talks_to_a_real_socket()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            var stream = client.GetStream();
            await stream.WriteAsync("Welcome!\r\n"u8.ToArray());
            var buffer = new byte[64];
            var n = await stream.ReadAsync(buffer);
            return Encoding.ASCII.GetString(buffer, 0, n);
        });

        await using var c = new Connection();
        var r = new Recorder(c);
        await c.ConnectAsync(new TransportEndpoint("127.0.0.1", port));
        Assert.False(c.IsSecure);
        await r.WaitFor("data:Welcome!\r\n");
        c.Send("hi\r\n"u8.ToArray());
        Assert.Equal("hi\r\n", await serverTask.WaitAsync(TimeSpan.FromSeconds(5)));

        var e = await r.DisconnectedSignal.Task.WaitAsync(TimeSpan.FromSeconds(5)); // server closed
        Assert.Equal(DisconnectReason.RemoteClosed, e.Reason);
    }

    [Fact]
    public async Task Tcp_connect_to_a_closed_port_fails()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        await using var c = new Connection();
        await Assert.ThrowsAnyAsync<Exception>(() => c.ConnectAsync(new TransportEndpoint("127.0.0.1", port)));
        Assert.Equal(ConnectionState.Disconnected, c.State);
    }

    [Fact]
    public async Task Tls_transport_accepts_self_signed_certificates_when_allowed()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var ephemeral = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        using var cert = X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pfx), null);

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serverTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            await using var ssl = new SslStream(client.GetStream());
            await ssl.AuthenticateAsServerAsync(cert);
            await ssl.WriteAsync("secure hello"u8.ToArray());
            var buffer = new byte[16];
            var n = await ssl.ReadAsync(buffer);
            return Encoding.ASCII.GetString(buffer, 0, n);
        });

        await using var c = new Connection();
        var r = new Recorder(c);
        await c.ConnectAsync(new TransportEndpoint("localhost", port, UseTls: true, AllowInvalidCertificates: true));
        Assert.True(c.IsSecure);
        await r.WaitFor("data:secure hello");
        c.Send("ok"u8.ToArray());
        Assert.Equal("ok", await serverTask.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task Tls_transport_rejects_untrusted_certificates_by_default()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var ephemeral = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        using var cert = X509CertificateLoader.LoadPkcs12(ephemeral.Export(X509ContentType.Pfx), null);

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _ = Task.Run(async () =>
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync();
                await using var ssl = new SslStream(client.GetStream());
                await ssl.AuthenticateAsServerAsync(cert);
            }
            catch
            {
                // the client aborts the handshake
            }
        });

        await using var c = new Connection();
        await Assert.ThrowsAsync<System.Security.Authentication.AuthenticationException>(
            () => c.ConnectAsync(new TransportEndpoint("localhost", port, UseTls: true)));
        Assert.Equal(ConnectionState.Disconnected, c.State);
    }
}
