namespace AzMud.Client.Net;

/// <summary>The kind of proxy a MUD connection is tunnelled through (cMUD Preferences › Network › Proxy).</summary>
public enum ProxyKind
{
    /// <summary>Connect directly.</summary>
    None,
    /// <summary>SOCKS4 (SOCKS4a when the MUD host cannot be resolved locally).</summary>
    Socks4,
    /// <summary>SOCKS5 (RFC 1928), with optional user name / password authentication (RFC 1929).</summary>
    Socks5,
    /// <summary>A telnet server or shell that makes the outgoing connection when sent a connect command.</summary>
    Telnet,
}

/// <summary>
/// A proxy to connect through. For SOCKS4 <see cref="User"/> is the user id; for SOCKS5 <see cref="User"/> and
/// <see cref="Password"/> enable authentication; for a telnet proxy they are the login, and
/// <see cref="ConnectCommand"/> is sent once logged in, with <c>%host</c> and <c>%port</c> replaced by the MUD's.
/// </summary>
/// <param name="Kind">The protocol spoken to the proxy.</param>
/// <param name="Host">Proxy host name or IP address.</param>
/// <param name="Port">Proxy port (SOCKS usually 1080, telnet 23).</param>
/// <param name="User">SOCKS4 user id, SOCKS5 user name or telnet login; null or empty for none.</param>
/// <param name="Password">SOCKS5 or telnet password.</param>
/// <param name="ConnectCommand">Telnet proxy only: the command that opens the MUD connection
/// (default <see cref="TelnetProxyConnector.DefaultConnectCommand"/>).</param>
public sealed record ProxySettings(
    ProxyKind Kind,
    string Host,
    int Port,
    string? User = null,
    string? Password = null,
    string? ConnectCommand = null)
{
    /// <summary>No proxy.</summary>
    public static ProxySettings None { get; } = new(ProxyKind.None, "", 0);

    /// <summary>True when a proxy kind, a host and a valid port are set.</summary>
    public bool IsEnabled => Kind != ProxyKind.None && !string.IsNullOrWhiteSpace(Host) && Port is > 0 and <= 65535;

    /// <summary>The protocol's display name: <c>SOCKS4</c>, <c>SOCKS5</c>, <c>telnet</c> (empty for none).</summary>
    public string KindName => Kind switch
    {
        ProxyKind.Socks4 => "SOCKS4",
        ProxyKind.Socks5 => "SOCKS5",
        ProxyKind.Telnet => "telnet",
        _ => "",
    };

    /// <summary>E.g. <c>SOCKS5 proxy 127.0.0.1:1080</c> (with the user name, never the password).</summary>
    public override string ToString() => Kind == ProxyKind.None
        ? "no proxy"
        : $"{KindName} proxy {Host}:{Port}{(string.IsNullOrEmpty(User) ? "" : $" (user {User})")}";

    /// <summary>E.g. <c>SOCKS5 proxy 127.0.0.1:1080</c>: used at the start of error messages.</summary>
    internal string Describe() => $"{KindName} proxy {Host}:{Port}";
}

/// <summary>A proxy handshake failed or was refused. The message names the proxy.</summary>
public sealed class ProxyException : IOException
{
    public ProxyException(string message) : base(message) { }

    public ProxyException(string message, Exception? innerException) : base(message, innerException) { }
}

/// <summary>
/// Performs a proxy's handshake over an open connection to the proxy, after which the stream carries the MUD session.
/// </summary>
public interface IProxyConnector
{
    /// <summary>
    /// Asks the proxy (already connected through <paramref name="proxyStream"/>) to connect to <paramref name="target"/>.
    /// Throws <see cref="ProxyException"/> when the proxy refuses. Returns the stream the session uses from then on:
    /// <paramref name="proxyStream"/> itself, or a stream that first replays bytes the handshake read past its end.
    /// TLS (<see cref="TransportEndpoint.UseTls"/>) is not the connector's business: the caller layers it on top.
    /// </summary>
    Task<Stream> ConnectAsync(Stream proxyStream, TransportEndpoint target, CancellationToken cancellationToken);
}

/// <summary>Creates the <see cref="IProxyConnector"/> for a <see cref="ProxySettings"/>.</summary>
public static class ProxyConnector
{
    /// <summary>The connector for <paramref name="settings"/>; throws for <see cref="ProxyKind.None"/>.</summary>
    public static IProxyConnector For(ProxySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Kind switch
        {
            ProxyKind.Socks4 => new Socks4ProxyConnector(settings),
            ProxyKind.Socks5 => new Socks5ProxyConnector(settings),
            ProxyKind.Telnet => new TelnetProxyConnector(settings),
            _ => throw new ArgumentException("No proxy is configured.", nameof(settings)),
        };
    }

    /// <summary>Reads exactly <paramref name="buffer"/>.Length bytes; a close is a <see cref="ProxyException"/>.</summary>
    internal static async Task ReadExactAsync(Stream stream, Memory<byte> buffer, ProxySettings proxy, CancellationToken cancellationToken)
    {
        try
        {
            await stream.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (EndOfStreamException ex)
        {
            throw new ProxyException($"{proxy.Describe()} closed the connection during the handshake.", ex);
        }
    }

    internal static async Task WriteAsync(Stream stream, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        await stream.WriteAsync(data, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
