using System.Threading.Channels;

namespace AzMud.Client.Net;

public enum ConnectionState
{
    Disconnected,
    Connecting,
    Connected,
}

public enum DisconnectReason
{
    /// <summary><see cref="Connection.DisconnectAsync"/> was called.</summary>
    LocalRequest,
    /// <summary>The server closed the connection.</summary>
    RemoteClosed,
    /// <summary>A network error occurred.</summary>
    Error,
    /// <summary>The connection attempt failed (never connected).</summary>
    ConnectFailed,
}

public sealed class DisconnectedEventArgs(DisconnectReason reason, Exception? error = null) : EventArgs
{
    public DisconnectReason Reason { get; } = reason;
    public Exception? Error { get; } = error;
}

/// <summary>
/// Manages one logical connection over an <see cref="ITransport"/>: a background read loop, a send
/// queue drained by a background write loop, and connect / disconnect / reconnect events.
/// </summary>
/// <remarks>
/// Events are raised on thread-pool threads; <see cref="AzMud.Client.ClientSession"/> marshals them onto its script
/// thread. <see cref="Connected"/> is always raised before the first <see cref="DataReceived"/>, and
/// <see cref="Disconnected"/> exactly once per successful connection.
/// </remarks>
public sealed class Connection : IAsyncDisposable
{
    private readonly Func<ITransport> _transportFactory;
    private volatile Link? _link;
    private volatile bool _connecting;

    public Connection(Func<ITransport>? transportFactory = null)
    {
        _transportFactory = transportFactory ?? (() => new TcpTransport());
    }

    public event EventHandler? Connected;

    /// <summary>Bytes received. Each array is a fresh copy owned by the handler.</summary>
    public event EventHandler<byte[]>? DataReceived;

    public event EventHandler<DisconnectedEventArgs>? Disconnected;

    /// <summary>Raised by <see cref="ReconnectAsync"/> before the new connection attempt.</summary>
    public event EventHandler<TransportEndpoint>? Reconnecting;

    public ConnectionState State => _link is { IsClosed: false }
        ? ConnectionState.Connected
        : _connecting ? ConnectionState.Connecting : ConnectionState.Disconnected;

    /// <summary>The endpoint of the current or most recent connection.</summary>
    public TransportEndpoint? Endpoint { get; private set; }

    public bool IsSecure => _link?.Transport.IsSecure ?? false;

    /// <summary>Connects, closing any existing connection first. Throws if the attempt fails (after raising
    /// <see cref="Disconnected"/> with <see cref="DisconnectReason.ConnectFailed"/>).</summary>
    public async Task ConnectAsync(TransportEndpoint endpoint, CancellationToken cancellationToken = default)
    {
        await DisconnectAsync().ConfigureAwait(false);
        Endpoint = endpoint;
        _connecting = true;
        var transport = _transportFactory();
        try
        {
            await transport.ConnectAsync(endpoint, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _connecting = false;
            await transport.DisposeAsync().ConfigureAwait(false);
            Disconnected?.Invoke(this, new DisconnectedEventArgs(DisconnectReason.ConnectFailed, ex));
            throw;
        }

        var link = new Link(transport);
        _link = link;
        _connecting = false;
        Raise(() => Connected?.Invoke(this, EventArgs.Empty), nameof(Connected));
        link.ReadLoop = Task.Run(() => ReadLoopAsync(link));
        link.WriteLoop = Task.Run(() => WriteLoopAsync(link));
    }

    /// <summary>Disconnects (if connected) and connects again to the last endpoint.</summary>
    public async Task ReconnectAsync(CancellationToken cancellationToken = default)
    {
        var endpoint = Endpoint ?? throw new InvalidOperationException("There is no previous connection to re-establish.");
        Reconnecting?.Invoke(this, endpoint);
        await ConnectAsync(endpoint, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Queues bytes for sending. Returns false if not connected.</summary>
    public bool Send(ReadOnlyMemory<byte> data)
    {
        var link = _link;
        if (link is not { IsClosed: false }) return false;
        Interlocked.Increment(ref _pendingWrites);
        if (link.Outgoing.Writer.TryWrite(data.ToArray())) return true;
        Interlocked.Decrement(ref _pendingWrites);
        return false;
    }

    private int _pendingWrites;

    /// <summary>Chunks queued by <see cref="Send"/> and not yet written to the transport.</summary>
    public int PendingWrites => _link is { IsClosed: false } ? Math.Max(0, Volatile.Read(ref _pendingWrites)) : 0;

    /// <summary>Closes the connection after trying briefly to flush queued data.</summary>
    public async Task DisconnectAsync()
    {
        var link = _link;
        if (link is null || link.IsClosed) return;
        link.Outgoing.Writer.TryComplete();
        if (link.WriteLoop is { } writer)
            await Task.WhenAny(writer, Task.Delay(TimeSpan.FromSeconds(1))).ConfigureAwait(false);
        await CloseAsync(link, DisconnectReason.LocalRequest, null).ConfigureAwait(false);
    }

    private async Task ReadLoopAsync(Link link)
    {
        var buffer = new byte[16 * 1024];
        try
        {
            while (!link.Cancellation.IsCancellationRequested)
            {
                var n = await link.Transport.ReadAsync(buffer, link.Cancellation.Token).ConfigureAwait(false);
                if (n <= 0)
                {
                    await CloseAsync(link, DisconnectReason.RemoteClosed, null).ConfigureAwait(false);
                    return;
                }
                DataReceived?.Invoke(this, buffer.AsSpan(0, n).ToArray());
            }
        }
        catch (OperationCanceledException) when (link.Cancellation.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (!link.IsClosed && IsReset(ex))
        {
            // The server closed with bytes of ours unread (telnet replies, a command): Windows (and some servers) then
            // reset the connection instead of closing it cleanly. To the user it is the MUD closing the connection.
            await CloseAsync(link, DisconnectReason.RemoteClosed, null).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            await CloseAsync(link, link.IsClosed ? DisconnectReason.LocalRequest : DisconnectReason.Error, ex).ConfigureAwait(false);
        }
    }

    /// <summary>A connection reset, aborted or shut down (a broken pipe) by the other side, however the transport wraps it.</summary>
    private static bool IsReset(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.ConnectionReset or System.Net.Sockets.SocketError.ConnectionAborted or System.Net.Sockets.SocketError.Shutdown })
                return true;
        return false;
    }

    private async Task WriteLoopAsync(Link link)
    {
        try
        {
            await foreach (var data in link.Outgoing.Reader.ReadAllAsync(link.Cancellation.Token).ConfigureAwait(false))
            {
                try
                {
                    await link.Transport.WriteAsync(data, link.Cancellation.Token).ConfigureAwait(false);
                }
                finally
                {
                    Interlocked.Decrement(ref _pendingWrites);
                }
            }
        }
        catch (OperationCanceledException) when (link.Cancellation.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (!link.IsClosed && IsReset(ex))
        {
            // Writing (telnet replies, a command) as the server closes: a reset or broken pipe is the MUD closing.
            await CloseAsync(link, DisconnectReason.RemoteClosed, null).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            await CloseAsync(link, DisconnectReason.Error, ex).ConfigureAwait(false);
        }
    }

    private async Task CloseAsync(Link link, DisconnectReason reason, Exception? error)
    {
        if (Interlocked.Exchange(ref link.Closed, 1) == 1) return;
        link.Outgoing.Writer.TryComplete();
        try
        {
            await link.Cancellation.CancelAsync().ConfigureAwait(false);
            await link.Transport.DisposeAsync().ConfigureAwait(false);
        }
        catch
        {
            // best effort: the socket may already be gone
        }
        Raise(() => Disconnected?.Invoke(this, new DisconnectedEventArgs(reason, error)), nameof(Disconnected));
    }

    /// <summary>
    /// Raises an event from a background loop. A throwing handler must not fault the loop (an unobserved task) or leave
    /// the connection half closed; during shutdown handlers can fail because what they post to is already gone.
    /// </summary>
    private static void Raise(Action raise, string name)
    {
        try
        {
            raise();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"azMUD: a {name} handler failed: {ex}");
        }
    }

    public async ValueTask DisposeAsync() => await DisconnectAsync().ConfigureAwait(false);

    private sealed class Link(ITransport transport)
    {
        public readonly ITransport Transport = transport;
        public readonly CancellationTokenSource Cancellation = new();
        public readonly Channel<byte[]> Outgoing = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
        public int Closed;
        public Task? ReadLoop;
        public Task? WriteLoop;

        public bool IsClosed => Volatile.Read(ref Closed) == 1;
    }
}
