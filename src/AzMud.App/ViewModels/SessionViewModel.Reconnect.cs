using AzMud.App.Session;
using AzMud.Client;
using AzMud.Client.Net;
using AzMud.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's auto-reconnect for a session tab (Preferences › Network › Connection: <c>AutoConnect</c>, <c>ConnTime</c>,
/// <c>ConnTime2</c>, azMUD's <c>ConnRetries</c> and <c>QuitCommands</c>): after the MUD closed the connection or the
/// network failed, the output counts down to the next try, with Cancel and Reconnect Now links; up to 20 tries. It
/// never starts after Disconnect, #DISCONNECT (both close the connection locally) or a quit command. A session that
/// reconnected on its own shows a yellow dot on its tab.
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>The countdown's Cancel link.</summary>
    public const string CancelReconnectLink = "azmud:reconnect-cancel";

    /// <summary>The countdown's Reconnect Now link.</summary>
    public const string ReconnectNowLink = "azmud:reconnect-now";

    private AutoReconnect? _reconnect;
    private ClientSession? _reconnectClient;
    private StyledLine? _countdownLine;

    /// <summary>The auto-reconnect of this tab (its timers use <see cref="MainWindowViewModel.Time"/>).</summary>
    public AutoReconnect AutoReconnect => _reconnect ??= CreateAutoReconnect();

    /// <summary>A reconnect try is counting down or being made.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DisconnectCommand))]
    public partial bool IsReconnectPending { get; private set; }

    /// <summary>The session reconnected on its own (cMUD's yellow tab dot), until the next disconnect.</summary>
    [ObservableProperty] public partial bool WasAutoReconnected { get; private set; }

    private AutoReconnect CreateAutoReconnect()
    {
        var reconnect = new AutoReconnect(Shell.Time, a => Avalonia.Threading.Dispatcher.UIThread.Post(a));
        reconnect.Changed += (_, _) => OnReconnectChanged();
        reconnect.Reconnecting += (_, _) => TryReconnect();
        reconnect.GaveUp += (_, _) => LocalLine($"Automatic reconnect gave up after {reconnect.MaxAttempts} tries. Use File › Reconnect to try again.", error: true);
        return reconnect;
    }

    private void AttachReconnect(ClientMudSession client)
    {
        _reconnectClient = client.Client;
        client.Client.Disconnected += OnReconnectDisconnected;
        client.Client.Connected += OnReconnectConnected;
    }

    private void DetachReconnect()
    {
        if (_reconnectClient is { } c)
        {
            c.Disconnected -= OnReconnectDisconnected;
            c.Connected -= OnReconnectConnected;
        }
        _reconnectClient = null;
        _reconnect?.Cancel();
        WasAutoReconnected = false;
    }

    /// <summary>The settings for the next series, read from the preferences of the session.</summary>
    private ReconnectSettings ReconnectSettings()
    {
        var p = Shell.Prefs;
        var profile = _session?.Profile;
        return new ReconnectSettings(p.GetBool("AutoConnect", profile), p.GetInt("ConnTime", profile), p.GetInt("ConnTime2", profile),
            p.GetInt("ConnRetries", profile));
    }

    private void OnReconnectDisconnected(object? sender, DisconnectedEventArgs e)
    {
        if (!ReferenceEquals(sender, _reconnectClient)) return;
        var client = (ClientSession)sender!;
        // After the output queued so far (the "--- Disconnected ---" line comes first).
        EnqueueAfterOutput(() =>
        {
            if (_disposed || !ReferenceEquals(client, _reconnectClient)) return;
            WasAutoReconnected = false;
            var reconnect = AutoReconnect;
            if (e.Reason == DisconnectReason.ConnectFailed)
            {
                reconnect.OnConnectFailed();
                return;
            }
            reconnect.Settings = ReconnectSettings();
            var unexpected = e.Reason is DisconnectReason.RemoteClosed or DisconnectReason.Error && !QuitRecently(client);
            reconnect.OnDisconnected(unexpected);
        });
    }

    private void OnReconnectConnected(object? sender, EventArgs e)
    {
        if (!ReferenceEquals(sender, _reconnectClient)) return;
        EnqueueAfterOutput(() =>
        {
            if (_disposed) return;
            var reconnect = AutoReconnect;
            reconnect.OnConnected();
            WasAutoReconnected = reconnect.Reconnected;
        });
    }

    /// <summary>
    /// The MUD closed the connection because it was asked to: the last command sent, within the last minute, starts with
    /// one of the <c>QuitCommands</c> (quit, logout...).
    /// </summary>
    internal bool QuitRecently(ClientSession client)
    {
        if (client.LastSentCommand is not { } last || client.LastSentAt is not { } at) return false;
        if (client.TimeProvider.GetUtcNow() - at > TimeSpan.FromMinutes(1)) return false;
        var word = last.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        if (word.Length == 0) return false;
        var quits = Shell.Prefs.Get("QuitCommands", _session?.Profile).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return quits.Any(q => string.Equals(q, word, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The countdown's line in the output, updated in place every second.</summary>
    private void OnReconnectChanged()
    {
        var reconnect = AutoReconnect;
        IsReconnectPending = reconnect.IsActive;
        switch (reconnect.State)
        {
            case ReconnectState.Waiting:
                var text = $"Reconnecting in {reconnect.RemainingSeconds} s (try {reconnect.Attempt} of {reconnect.MaxAttempts}). ";
                ShowCountdown(text, withLinks: true);
                break;
            case ReconnectState.Connecting:
                ShowCountdown($"Reconnecting now (try {reconnect.Attempt} of {reconnect.MaxAttempts})…", withLinks: false);
                _countdownLine = null; // the next countdown gets a line of its own, after the outcome
                break;
            case ReconnectState.Idle when _countdownLine is not null:
                ShowCountdown("Automatic reconnect cancelled.", withLinks: false);
                _countdownLine = null;
                break;
        }
    }

    private void ShowCountdown(string text, bool withLinks)
    {
        var line = new StyledLine(text, LocalStyle) { IsLocal = true };
        if (withLinks)
        {
            var link = LocalStyle with { Attributes = LocalStyle.Attributes | TextAttributes.Underline };
            line.Append("Cancel", link with { Link = CancelReconnectLink });
            line.Append(" · ", LocalStyle);
            line.Append("Reconnect now", link with { Link = ReconnectNowLink });
        }
        var index = _countdownLine is { } old ? Output.IndexOf(old, 200) : -1;
        if (index >= 0) Output.Replace(index, line);
        else Output.Append(line);
        _countdownLine = line;
    }

    /// <summary>A try: connects again to the last address (onConnect's ReconnectFlag is 1).</summary>
    private void TryReconnect()
    {
        if (_session is null) return;
        BeginConnecting();
        if (_session is ClientMudSession client) _ = client.Client.ReconnectAsync();
        else _session.Connect(_session.Profile.Host, _session.Profile.Port);
    }

    /// <summary>The countdown's links.</summary>
    private bool HandleReconnectLink(string link)
    {
        switch (link)
        {
            case CancelReconnectLink:
                _reconnect?.Cancel();
                return true;
            case ReconnectNowLink:
                _reconnect?.ReconnectNow();
                return true;
            default:
                return false;
        }
    }
}
