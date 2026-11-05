using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace AzMud.App.Services;

/// <summary>
/// The sessions list's Lookup and Ping buttons (cMUD's Edit Session): resolve a session's host, and time a connection to
/// its host and port. They run only when the button is clicked, and only against the session's own host.
/// </summary>
public interface INetworkProbe
{
    /// <summary>The host's addresses (the system resolver's answer; an address is its own answer).</summary>
    Task<IReadOnlyList<IPAddress>> LookupAsync(string host, CancellationToken cancellationToken = default);

    /// <summary>
    /// How long a TCP connection to <paramref name="host"/>:<paramref name="port"/> takes to open (it is closed at once),
    /// the address it reached, or an exception (<see cref="SocketException"/>, <see cref="TimeoutException"/>).
    /// </summary>
    Task<(TimeSpan Elapsed, IPAddress Address)> ConnectTimeAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken = default);
}

/// <summary>
/// The probe on the system's network stack. cMUD's Ping uses ICMP, which needs privileges on macOS and is blocked by
/// many MUDs and networks (as its help says); azMUD's times a TCP connection to the MUD's own port instead, which is
/// what connecting depends on. The MUD sees a connection that closes straight away.
/// </summary>
public sealed class SystemNetworkProbe : INetworkProbe
{
    public static SystemNetworkProbe Instance { get; } = new();

    public async Task<IReadOnlyList<IPAddress>> LookupAsync(string host, CancellationToken cancellationToken = default)
    {
        if (IPAddress.TryParse(host, out var literal)) return [literal];
        return await Dns.GetHostAddressesAsync(host, cancellationToken);
    }

    public async Task<(TimeSpan Elapsed, IPAddress Address)> ConnectTimeAsync(string host, int port, TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var addresses = await LookupAsync(host, cancellationToken);
        if (addresses.Count == 0) throw new SocketException((int)SocketError.HostNotFound);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        SocketException? last = null;
        // IPv4 first, as most MUDs listen there; then the others the name has.
        foreach (var address in addresses.OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1))
        {
            using var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            var watch = Stopwatch.StartNew();
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, port), cts.Token);
                watch.Stop();
                try { socket.Shutdown(SocketShutdown.Both); }
                catch (SocketException) { }
                return (watch.Elapsed, address);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"No answer in {timeout.TotalSeconds:0} s.");
            }
            catch (SocketException ex)
            {
                last = ex;
            }
        }
        throw last ?? new SocketException((int)SocketError.HostUnreachable);
    }
}
