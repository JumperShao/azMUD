using System.Net.Security;
using System.Net.Sockets;

namespace AzMud.Client.Net;

/// <summary>
/// TCP transport with optional TLS, built on <see cref="Socket"/> and <see cref="SslStream"/>, optionally through a
/// proxy (<see cref="Proxy"/>: SOCKS4, SOCKS5 or a telnet proxy).
/// </summary>
public sealed class TcpTransport : ITransport
{
    private Socket? _socket;
    private Stream? _stream;

    /// <summary>
    /// Maximum time for the whole connection attempt: the TCP connection, the proxy handshake (if any) and the TLS
    /// handshake (if any) together. On expiry <see cref="ConnectAsync"/> throws <see cref="TimeoutException"/>.
    /// </summary>
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Connect through this proxy (null, or one that is not <see cref="ProxySettings.IsEnabled"/>, connects directly).
    /// With TLS, the TLS session runs inside the tunnel and is authenticated against the MUD's host name.
    /// </summary>
    public ProxySettings? Proxy { get; init; }

    public bool IsSecure { get; private set; }

    public async Task ConnectAsync(TransportEndpoint endpoint, CancellationToken cancellationToken)
    {
        if (_socket is not null) throw new InvalidOperationException("A transport can only be connected once.");
        var proxy = Proxy is { IsEnabled: true } p ? p : null;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ConnectTimeout);

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        _socket = socket;
        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        Stream? stream = null;
        try
        {
            if (proxy is null)
            {
                await socket.ConnectAsync(endpoint.Host, endpoint.Port, timeout.Token).ConfigureAwait(false);
                stream = new NetworkStream(socket, ownsSocket: true);
            }
            else
            {
                stream = await ConnectThroughProxyAsync(socket, proxy, endpoint, timeout.Token).ConfigureAwait(false);
            }

            if (endpoint.UseTls)
            {
                var ssl = new SslStream(stream, leaveInnerStreamOpen: false);
                stream = ssl;
                var options = new SslClientAuthenticationOptions { TargetHost = endpoint.Host };
                if (endpoint.AllowInvalidCertificates) options.RemoteCertificateValidationCallback = static (_, _, _, _) => true;
                await ssl.AuthenticateAsClientAsync(options, timeout.Token).ConfigureAwait(false);
                IsSecure = true;
            }
            _stream = stream;
        }
        catch (Exception ex) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            await CloseAsync(stream, socket).ConfigureAwait(false);
            throw new TimeoutException(proxy is null
                ? $"Timed out connecting to {endpoint}."
                : $"Timed out connecting to {endpoint} via {proxy.Describe()}.", ex);
        }
        catch
        {
            await CloseAsync(stream, socket).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<Stream> ConnectThroughProxyAsync(Socket socket, ProxySettings proxy, TransportEndpoint endpoint, CancellationToken cancellationToken)
    {
        try
        {
            await socket.ConnectAsync(proxy.Host, proxy.Port, cancellationToken).ConfigureAwait(false);
        }
        catch (SocketException ex)
        {
            throw new ProxyException($"Could not reach the {proxy.Describe()}: {ex.Message}", ex);
        }

        var tunnel = new NetworkStream(socket, ownsSocket: true);
        try
        {
            return await ProxyConnector.For(proxy).ConnectAsync(tunnel, endpoint, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException and not ProxyException || ex is SocketException)
        {
            if (cancellationToken.IsCancellationRequested) throw;
            throw new ProxyException($"{proxy.Describe()} failed during the handshake: {ex.Message}", ex);
        }
    }

    private static async Task CloseAsync(Stream? stream, Socket socket)
    {
        try
        {
            if (stream is not null) await stream.DisposeAsync().ConfigureAwait(false);
        }
        catch
        {
            // best effort
        }
        socket.Dispose();
    }

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
        Stream.ReadAsync(buffer, cancellationToken);

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        await Stream.WriteAsync(data, cancellationToken).ConfigureAwait(false);
        await Stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private Stream Stream => _stream ?? throw new InvalidOperationException("Not connected.");

    public async ValueTask DisposeAsync()
    {
        if (_stream is not null) await _stream.DisposeAsync().ConfigureAwait(false);
        _socket?.Dispose();
    }
}
