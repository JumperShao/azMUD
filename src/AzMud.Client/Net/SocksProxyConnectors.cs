using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace AzMud.Client.Net;

/// <summary>
/// SOCKS4: the MUD host is resolved here to an IPv4 address; a name that does not resolve locally is sent to the proxy
/// to resolve (SOCKS4a). <see cref="ProxySettings.User"/> is the user id (empty if not set). SOCKS4 has no passwords.
/// </summary>
public sealed class Socks4ProxyConnector(ProxySettings settings) : IProxyConnector
{
    private const byte Version = 4, CommandConnect = 1, Granted = 90;

    public ProxySettings Settings { get; } = settings;

    /// <summary>Resolves a host name to an IPv4 address, or null to let the proxy resolve it (SOCKS4a). Replaceable for tests.</summary>
    internal Func<string, CancellationToken, Task<IPAddress?>> Resolver { get; init; } = ResolveIPv4Async;

    public async Task<Stream> ConnectAsync(Stream proxyStream, TransportEndpoint target, CancellationToken cancellationToken)
    {
        IPAddress? address;
        if (IPAddress.TryParse(target.Host, out var literal))
        {
            if (literal.IsIPv4MappedToIPv6) literal = literal.MapToIPv4();
            if (literal.AddressFamily != AddressFamily.InterNetwork)
                throw new ProxyException($"{Settings.Describe()} cannot connect to {target.Host}: SOCKS4 supports IPv4 addresses only (use SOCKS5).");
            address = literal;
        }
        else
        {
            address = await Resolver(target.Host, cancellationToken).ConfigureAwait(false);
        }

        var request = new List<byte>(64) { Version, CommandConnect, (byte)(target.Port >> 8), (byte)target.Port };
        // SOCKS4a: the address 0.0.0.x (x != 0) means "the host name follows the user id".
        request.AddRange(address is null ? [0, 0, 0, 1] : address.GetAddressBytes());
        request.AddRange(Encoding.UTF8.GetBytes(Settings.User ?? ""));
        request.Add(0);
        if (address is null)
        {
            request.AddRange(SocksHost.Bytes(target.Host));
            request.Add(0);
        }
        await ProxyConnector.WriteAsync(proxyStream, request.ToArray(), cancellationToken).ConfigureAwait(false);

        var reply = new byte[8];
        await ProxyConnector.ReadExactAsync(proxyStream, reply, Settings, cancellationToken).ConfigureAwait(false);
        if (reply[1] == Granted) return proxyStream;
        var reason = reply[1] switch
        {
            91 => "request rejected or failed",
            92 => "the proxy could not reach the identd service on this computer",
            93 => "identd did not confirm the user id",
            var code => $"unexpected reply code {code}",
        };
        throw new ProxyException($"{Settings.Describe()} refused the connection to {target.Host}:{target.Port}: {reason}");
    }

    private static async Task<IPAddress?> ResolveIPv4Async(string host, CancellationToken cancellationToken)
    {
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, cancellationToken).ConfigureAwait(false);
            return addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
        }
        catch (SocketException)
        {
            return null; // not resolvable here: let the proxy try (SOCKS4a)
        }
    }
}

/// <summary>
/// SOCKS5 (RFC 1928): offers "no authentication", and user name / password (RFC 1929) as well when
/// <see cref="ProxySettings.User"/> is set. The MUD host is sent as a domain name (the proxy resolves it) unless it is an
/// IPv4 or IPv6 literal.
/// </summary>
public sealed class Socks5ProxyConnector(ProxySettings settings) : IProxyConnector
{
    private const byte Version = 5, CommandConnect = 1;
    private const byte MethodNone = 0, MethodPassword = 2, MethodRefused = 0xFF;
    private const byte AddressIPv4 = 1, AddressDomain = 3, AddressIPv6 = 4;

    public ProxySettings Settings { get; } = settings;

    public async Task<Stream> ConnectAsync(Stream proxyStream, TransportEndpoint target, CancellationToken cancellationToken)
    {
        var name = Settings.Describe();
        var withPassword = !string.IsNullOrEmpty(Settings.User);
        byte[] greeting = withPassword ? [Version, 2, MethodNone, MethodPassword] : [Version, 1, MethodNone];
        await ProxyConnector.WriteAsync(proxyStream, greeting, cancellationToken).ConfigureAwait(false);

        var choice = new byte[2];
        await ProxyConnector.ReadExactAsync(proxyStream, choice, Settings, cancellationToken).ConfigureAwait(false);
        if (choice[0] != Version) throw new ProxyException($"{name} did not answer as a SOCKS5 proxy.");
        switch (choice[1])
        {
            case MethodNone:
                break;
            case MethodPassword when withPassword:
                await AuthenticateAsync(proxyStream, cancellationToken).ConfigureAwait(false);
                break;
            case MethodRefused:
                throw new ProxyException(withPassword
                    ? $"{name} accepts none of the offered authentication methods."
                    : $"{name} requires authentication: set a user name and password.");
            default:
                throw new ProxyException($"{name} asked for an unsupported authentication method ({choice[1]}).");
        }

        var request = new List<byte>(300) { Version, CommandConnect, 0 };
        if (IPAddress.TryParse(target.Host, out var ip))
        {
            request.Add(ip.AddressFamily == AddressFamily.InterNetworkV6 ? AddressIPv6 : AddressIPv4);
            request.AddRange(ip.GetAddressBytes());
        }
        else
        {
            var host = SocksHost.Bytes(target.Host);
            if (host.Length is 0 or > 255) throw new ProxyException($"{name} cannot be asked for the host name \"{target.Host}\" (1 to 255 characters).");
            request.Add(AddressDomain);
            request.Add((byte)host.Length);
            request.AddRange(host);
        }
        request.Add((byte)(target.Port >> 8));
        request.Add((byte)target.Port);
        await ProxyConnector.WriteAsync(proxyStream, request.ToArray(), cancellationToken).ConfigureAwait(false);

        var reply = new byte[4];
        await ProxyConnector.ReadExactAsync(proxyStream, reply, Settings, cancellationToken).ConfigureAwait(false);
        if (reply[0] != Version) throw new ProxyException($"{name} did not answer as a SOCKS5 proxy.");
        if (reply[1] != 0)
            throw new ProxyException($"{name} refused the connection to {target.Host}:{target.Port}: {ReplyMessage(reply[1])}");

        // The bound address and port, which a client does not need, then the tunnel is open.
        var rest = reply[3] switch
        {
            AddressIPv4 => 4 + 2,
            AddressIPv6 => 16 + 2,
            AddressDomain => -1,
            var type => throw new ProxyException($"{name} sent an unknown address type ({type})."),
        };
        if (rest < 0)
        {
            var length = new byte[1];
            await ProxyConnector.ReadExactAsync(proxyStream, length, Settings, cancellationToken).ConfigureAwait(false);
            rest = length[0] + 2;
        }
        await ProxyConnector.ReadExactAsync(proxyStream, new byte[rest], Settings, cancellationToken).ConfigureAwait(false);
        return proxyStream;
    }

    private async Task AuthenticateAsync(Stream proxyStream, CancellationToken cancellationToken)
    {
        var name = Settings.Describe();
        var user = Encoding.UTF8.GetBytes(Settings.User ?? "");
        var password = Encoding.UTF8.GetBytes(Settings.Password ?? "");
        if (user.Length > 255 || password.Length > 255)
            throw new ProxyException($"{name}: the user name and password must each be at most 255 bytes.");
        var request = new List<byte>(3 + user.Length + password.Length) { 1, (byte)user.Length };
        request.AddRange(user);
        request.Add((byte)password.Length);
        request.AddRange(password);
        await ProxyConnector.WriteAsync(proxyStream, request.ToArray(), cancellationToken).ConfigureAwait(false);

        var status = new byte[2];
        await ProxyConnector.ReadExactAsync(proxyStream, status, Settings, cancellationToken).ConfigureAwait(false);
        if (status[1] != 0) throw new ProxyException($"{name} rejected the user name or password.");
    }

    /// <summary>The RFC 1928 reply codes.</summary>
    internal static string ReplyMessage(byte code) => code switch
    {
        1 => "general SOCKS server failure",
        2 => "connection not allowed by the proxy's rules",
        3 => "network unreachable",
        4 => "host unreachable",
        5 => "connection refused by the destination",
        6 => "TTL expired",
        7 => "command not supported",
        8 => "address type not supported",
        _ => $"unexpected reply code {code}",
    };
}

internal static class SocksHost
{
    /// <summary>A host name as sent to a proxy: ASCII, with international names in their punycode form.</summary>
    public static byte[] Bytes(string host)
    {
        try
        {
            return Encoding.ASCII.GetBytes(new IdnMapping().GetAscii(host));
        }
        catch (ArgumentException)
        {
            return Encoding.UTF8.GetBytes(host);
        }
    }
}
