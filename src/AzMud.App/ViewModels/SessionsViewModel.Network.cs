using System.Net.Sockets;
using AzMud.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

public sealed partial class SessionsViewModel
{
    /// <summary>What the Lookup and Ping buttons use (tests give a fake, or the real one against a local server).</summary>
    public INetworkProbe Probe { get; set; } = SystemNetworkProbe.Instance;

    /// <summary>How long Ping waits for the connection.</summary>
    public TimeSpan PingTimeout { get; set; } = TimeSpan.FromSeconds(10);
}

/// <summary>
/// cMUD's Edit Session extras: the Lookup and Ping buttons next to the host (on a click only, against the host in the
/// field), and the Last Connected and Total Time of its status bar (<see cref="SessionPlayTime"/>).
/// </summary>
public sealed partial class ProfileItemViewModel
{
    /// <summary>What Lookup or Ping found (the addresses, the connect time, or why it failed); "" before either ran.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProbeResult))]
    public partial string ProbeResult { get; set; } = "";

    public bool HasProbeResult => ProbeResult.Length > 0;

    /// <summary>Lookup or Ping is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LookupCommand), nameof(PingCommand))]
    public partial bool IsProbing { get; set; }

    private bool CanProbe() => !IsProbing && _host.Length > 0 && !IsComposite;

    private INetworkProbe Probe => _owner?.Probe ?? SystemNetworkProbe.Instance;

    /// <summary>Lookup (cMUD: "a DNS Lookup of the Host name"): the host's addresses.</summary>
    [RelayCommand(CanExecute = nameof(CanProbe))]
    private async Task Lookup()
    {
        var host = _host;
        IsProbing = true;
        ProbeResult = $"Looking up {host}…";
        try
        {
            var addresses = await Probe.LookupAsync(host);
            ProbeResult = addresses.Count == 0
                ? $"{host} has no addresses."
                : $"{host}: {string.Join(", ", addresses.Select(a => a.ToString()))}";
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException)
        {
            ProbeResult = $"Lookup failed: {Reason(ex)}";
        }
        finally { IsProbing = false; }
    }

    /// <summary>
    /// Ping (cMUD: "connect to the Host and Port and ... display the round-trip delay"): how long a TCP connection to the
    /// session's host and port takes to open. It is closed at once.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanProbe))]
    private async Task Ping()
    {
        var (host, port) = (_host, _port);
        IsProbing = true;
        ProbeResult = $"Connecting to {host}:{port}…";
        try
        {
            var (elapsed, address) = await Probe.ConnectTimeAsync(host, port, _owner?.PingTimeout ?? TimeSpan.FromSeconds(10));
            ProbeResult = $"{host}:{port} ({address}) answered in {Math.Max(1, (int)Math.Round(elapsed.TotalMilliseconds))} ms.";
        }
        catch (Exception ex) when (ex is SocketException or TimeoutException or ArgumentException)
        {
            ProbeResult = $"Ping failed: {Reason(ex)}";
        }
        finally { IsProbing = false; }
    }

    private static string Reason(Exception ex) => ex switch
    {
        SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData } => "the host name is not known.",
        SocketException { SocketErrorCode: SocketError.ConnectionRefused } => "the connection was refused (nothing listens on that port).",
        SocketException { SocketErrorCode: SocketError.TimedOut } or TimeoutException => "no answer (timed out).",
        _ => ex.Message,
    };

    partial void OnHostEdited()
    {
        ProbeResult = "";
        LookupCommand.NotifyCanExecuteChanged();
        PingCommand.NotifyCanExecuteChanged();
    }

    // ------------------------------------------------------------------ last connected, total time

    /// <summary>cMUD's Last Connected: when the session last connected, or "never".</summary>
    public string LastConnectedText => SessionPlayTime.LastConnected(Profile) is { } at ? SessionPlayTime.FormatWhen(at) : "never";

    /// <summary>cMUD's Total Time: how long the session has been connected in all (h:mm:ss).</summary>
    public string TotalTimeText => SessionPlayTime.FormatTotal(SessionPlayTime.Total(Profile));

    /// <summary>The sessions window's status bar: "Last connected … · Total time …".</summary>
    public string PlayTimeText => IsNew || IsComposite ? "" : $"Last connected: {LastConnectedText}   Total time: {TotalTimeText}";
}
