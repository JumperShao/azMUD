using System.Threading.Channels;

namespace AzMud.Client.Net;

/// <summary>
/// An in-memory <see cref="ITransport"/> for tests and log replay: the "server" side injects bytes with
/// <see cref="ServerSend"/> and observes what the client wrote through <see cref="Written"/>.
/// </summary>
public sealed class InMemoryTransport : ITransport
{
    private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
    private readonly List<byte> _written = new();
    private readonly object _gate = new();
    private byte[]? _pending;
    private int _pendingOffset;
    private TaskCompletionSource _writeSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>If set, <see cref="ConnectAsync"/> fails with this exception.</summary>
    public Exception? ConnectError { get; init; }

    public bool IsSecure { get; init; }

    public TransportEndpoint? Endpoint { get; private set; }

    public bool IsDisposed { get; private set; }

    public Task ConnectAsync(TransportEndpoint endpoint, CancellationToken cancellationToken)
    {
        Endpoint = endpoint;
        return ConnectError is null ? Task.CompletedTask : Task.FromException(ConnectError);
    }

    /// <summary>Delivers bytes to the client as if the server sent them.</summary>
    public void ServerSend(ReadOnlySpan<byte> data) => _incoming.Writer.TryWrite(data.ToArray());

    /// <summary>Closes the server side: the client's next read returns 0.</summary>
    public void ServerClose() => _incoming.Writer.TryComplete();

    /// <summary>A copy of every byte the client has written so far.</summary>
    public byte[] Written
    {
        get
        {
            lock (_gate) return _written.ToArray();
        }
    }

    /// <summary>Discards the record of written bytes.</summary>
    public void ClearWritten()
    {
        lock (_gate) _written.Clear();
    }

    /// <summary>Waits until the written bytes satisfy <paramref name="condition"/>.</summary>
    public async Task WaitForWrittenAsync(Func<byte[], bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        while (true)
        {
            Task signal;
            lock (_gate)
            {
                if (condition(_written.ToArray())) return;
                signal = _writeSignal.Task;
            }
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero) throw new TimeoutException("Expected data was not written.");
            await Task.WhenAny(signal, Task.Delay(remaining)).ConfigureAwait(false);
        }
    }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (_pending is null)
        {
            try
            {
                _pending = await _incoming.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                _pendingOffset = 0;
            }
            catch (ChannelClosedException)
            {
                return 0;
            }
        }
        var n = Math.Min(buffer.Length, _pending.Length - _pendingOffset);
        _pending.AsMemory(_pendingOffset, n).CopyTo(buffer);
        _pendingOffset += n;
        if (_pendingOffset >= _pending.Length) _pending = null;
        return n;
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        TaskCompletionSource signal;
        lock (_gate)
        {
            _written.AddRange(data.Span);
            signal = _writeSignal;
            _writeSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        signal.TrySetResult();
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        IsDisposed = true;
        _incoming.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }
}
