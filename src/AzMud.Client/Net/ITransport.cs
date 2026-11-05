namespace AzMud.Client.Net;

/// <summary>Where to connect.</summary>
/// <param name="Host">Host name or IP address.</param>
/// <param name="Port">TCP port.</param>
/// <param name="UseTls">Wrap the connection in TLS.</param>
/// <param name="AllowInvalidCertificates">Accept self-signed/expired certificates (many MUDs use them).</param>
public sealed record TransportEndpoint(string Host, int Port, bool UseTls = false, bool AllowInvalidCertificates = false)
{
    public override string ToString() => $"{Host}:{Port}{(UseTls ? " (TLS)" : "")}";
}

/// <summary>
/// A bidirectional byte stream to a server. Abstracted so that tests (and log replay) can use an
/// in-memory implementation. One instance is used for a single connection attempt.
/// </summary>
public interface ITransport : IAsyncDisposable
{
    /// <summary>True if the connection is encrypted.</summary>
    bool IsSecure { get; }

    Task ConnectAsync(TransportEndpoint endpoint, CancellationToken cancellationToken);

    /// <summary>Reads available bytes; returns 0 when the peer has closed the connection.</summary>
    ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken);

    ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken);
}
