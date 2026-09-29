using System.Net.Security;
using System.Net.Sockets;

namespace AMud.Client.Net;

/// <summary>TCP transport with optional TLS, built on <see cref="Socket"/> and <see cref="SslStream"/>.</summary>
public sealed class TcpTransport : ITransport
{
    private Socket? _socket;
    private Stream? _stream;

    /// <summary>Maximum time to wait for the TCP connection and TLS handshake.</summary>
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(30);

    public bool IsSecure { get; private set; }

    public async Task ConnectAsync(TransportEndpoint endpoint, CancellationToken cancellationToken)
    {
        if (_socket is not null) throw new InvalidOperationException("A transport can only be connected once.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ConnectTimeout);

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        _socket = socket;
        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        try
        {
            await socket.ConnectAsync(endpoint.Host, endpoint.Port, timeout.Token).ConfigureAwait(false);
            Stream stream = new NetworkStream(socket, ownsSocket: true);
            if (endpoint.UseTls)
            {
                var ssl = new SslStream(stream, leaveInnerStreamOpen: false);
                var options = new SslClientAuthenticationOptions { TargetHost = endpoint.Host };
                if (endpoint.AllowInvalidCertificates) options.RemoteCertificateValidationCallback = static (_, _, _, _) => true;
                await ssl.AuthenticateAsClientAsync(options, timeout.Token).ConfigureAwait(false);
                stream = ssl;
                IsSecure = true;
            }
            _stream = stream;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            socket.Dispose();
            throw new TimeoutException($"Timed out connecting to {endpoint}.");
        }
        catch
        {
            socket.Dispose();
            throw;
        }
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
