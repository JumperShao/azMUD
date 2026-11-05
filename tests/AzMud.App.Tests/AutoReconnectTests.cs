using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Client.Net;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's auto-reconnect in a session tab, on in-memory transports: the countdown in the output with its Cancel link, the
/// tries, the yellow tab dot, and no reconnect after Disconnect, #DISCONNECT or quit.
/// </summary>
public class AutoReconnectTests
{
    private sealed class Harness : IAsyncDisposable
    {
        private readonly List<InMemoryTransport> _transports = new();

        public Harness()
        {
            Factory = new ClientSessionFactory
            {
                DataDirectory = Dir.Path,
                TransportFactory = () =>
                {
                    var t = FailConnects ? new InMemoryTransport { ConnectError = new IOException("connection refused") } : new InMemoryTransport();
                    lock (_transports) _transports.Add(t);
                    return t;
                },
            };
            ViewModel = Ui.CreateMainViewModel(Factory, Windows);
            ViewModel.Time = Time;
        }

        public TempDir Dir { get; } = new();
        public FakeWindowService Windows { get; } = new();
        public ClientSessionFactory Factory { get; }
        public MainWindowViewModel ViewModel { get; }
        public ManualTimeProvider Time { get; } = new();
        public bool FailConnects { get; set; }

        public int Connections
        {
            get { lock (_transports) return _transports.Count; }
        }

        public InMemoryTransport Last
        {
            get { lock (_transports) return _transports[^1]; }
        }

        public async Task<SessionViewModel> ConnectAsync(Action<Profile>? configure = null)
        {
            var profile = new Profile { Name = "Aard", Host = "aard.invalid", Port = 4000 };
            configure?.Invoke(profile);
            var tab = ViewModel.ConnectTo(profile);
            await Ui.WaitUntil(() => tab.IsConnected, what: "connected");
            return tab;
        }

        /// <summary>Moves the manual clock forward a second at a time, running the UI jobs the timers post.</summary>
        public void Advance(int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                Time.Advance(TimeSpan.FromSeconds(1));
                Ui.Drain();
            }
        }

        public async ValueTask DisposeAsync()
        {
            ViewModel.Dispose();
            await Task.Delay(20);
            Ui.Drain();
            Dir.Dispose();
        }
    }

    private static List<string> Lines(SessionViewModel tab) => TransportHarness.Lines(tab);

    [AvaloniaFact]
    public async Task The_MUD_closing_the_connection_counts_down_and_reconnects()
    {
        await using var h = new Harness();
        var tab = await h.ConnectAsync();
        h.Last.ServerClose();
        await Ui.WaitUntil(() => tab.IsReconnectPending, what: "the countdown");
        Assert.False(tab.IsConnected);
        Assert.Contains(Lines(tab), l => l.StartsWith("--- Disconnected", StringComparison.Ordinal));
        Assert.Equal("Reconnecting in 10 s (try 1 of 20). Cancel · Reconnect now", Lines(tab)[^1]);
        // The countdown is one line, updated in place, with the Cancel link.
        var countdown = tab.Output[tab.Output.EndIndex - 1];
        Assert.Contains(countdown.Runs, r => r.Style.Link == SessionViewModel.CancelReconnectLink && r.Text == "Cancel");
        Assert.True(tab.DisconnectCommand.CanExecute(null)); // Disconnect cancels the countdown
        var count = tab.Output.Count;
        h.Advance(4);
        Assert.Equal("Reconnecting in 6 s (try 1 of 20). Cancel · Reconnect now", Lines(tab)[^1]);
        Assert.Equal(count, tab.Output.Count);
        Assert.Equal(1, h.Connections);

        h.Advance(6);
        await Ui.WaitUntil(() => tab.IsConnected, what: "reconnected");
        Assert.Equal(2, h.Connections);
        Assert.False(tab.IsReconnectPending);
        Assert.True(tab.WasAutoReconnected); // cMUD's yellow dot
        Assert.Contains(Lines(tab), l => l == "Reconnecting now (try 1 of 20)…");

        // The next disconnect clears the dot.
        tab.DisconnectCommand.Execute(null);
        await Ui.WaitUntil(() => !tab.IsConnected, what: "disconnected");
        Ui.Drain();
        Assert.False(tab.WasAutoReconnected);
        Assert.False(tab.IsReconnectPending);
    }

    [AvaloniaFact]
    public async Task Disconnect_and_the_DISCONNECT_command_never_reconnect()
    {
        await using var h = new Harness();
        var tab = await h.ConnectAsync();
        tab.DisconnectCommand.Execute(null);
        await Ui.WaitUntil(() => !tab.IsConnected, what: "disconnected");
        Ui.Drain();
        Assert.False(tab.IsReconnectPending);

        tab.ReconnectCommand.Execute(null);
        await Ui.WaitUntil(() => tab.IsConnected, what: "reconnected by hand");
        Assert.False(tab.WasAutoReconnected);
        tab.Input.Submit("#DISCONNECT");
        await Ui.WaitUntil(() => !tab.IsConnected, what: "#DISCONNECT");
        Ui.Drain();
        h.Advance(15);
        Assert.False(tab.IsReconnectPending);
        Assert.Equal(2, h.Connections);
    }

    [AvaloniaFact]
    public async Task A_quit_command_before_the_MUD_closes_is_not_reconnected()
    {
        await using var h = new Harness();
        var tab = await h.ConnectAsync();
        tab.Input.Submit("quit");
        await h.Last.WaitForWrittenAsync(b => System.Text.Encoding.ASCII.GetString(b).Contains("quit\r\n"));
        h.Last.ServerClose();
        await Ui.WaitUntil(() => !tab.IsConnected, what: "the MUD closed");
        Ui.Drain();
        h.Advance(15);
        Assert.False(tab.IsReconnectPending);
        Assert.Equal(1, h.Connections);

        // Another command: a drop after it is unexpected again.
        tab.ReconnectCommand.Execute(null);
        await Ui.WaitUntil(() => tab.IsConnected, what: "reconnected by hand");
        tab.Input.Submit("look");
        await h.Last.WaitForWrittenAsync(b => System.Text.Encoding.ASCII.GetString(b).Contains("look\r\n"));
        h.Last.ServerClose();
        await Ui.WaitUntil(() => tab.IsReconnectPending, what: "the countdown");
    }

    [AvaloniaFact]
    public async Task The_Cancel_link_stops_the_countdown()
    {
        await using var h = new Harness();
        var tab = await h.ConnectAsync();
        h.Last.ServerClose();
        await Ui.WaitUntil(() => tab.IsReconnectPending, what: "the countdown");
        tab.OpenLinkCommand.Execute(SessionViewModel.CancelReconnectLink);
        Assert.False(tab.IsReconnectPending);
        Assert.Equal("Automatic reconnect cancelled.", Lines(tab)[^1]);
        h.Advance(30);
        Assert.Equal(1, h.Connections);
        Assert.False(tab.DisconnectCommand.CanExecute(null));

        // Reconnect Now tries at once.
        tab.ReconnectCommand.Execute(null);
        await Ui.WaitUntil(() => tab.IsConnected, what: "reconnected");
        h.Last.ServerClose();
        await Ui.WaitUntil(() => tab.IsReconnectPending, what: "the countdown");
        tab.OpenLinkCommand.Execute(SessionViewModel.ReconnectNowLink);
        await Ui.WaitUntil(() => tab.IsConnected, what: "reconnected now");
        Assert.True(tab.WasAutoReconnected);
    }

    [AvaloniaFact]
    public async Task Failed_tries_count_up_to_the_limit_then_give_up()
    {
        await using var h = new Harness();
        var tab = await h.ConnectAsync(p => p.Options["pref.ConnRetries"] = "3");
        h.ViewModel.Prefs.Set("ConnTime", null, "2");
        h.FailConnects = true;
        h.Last.ServerClose();
        await Ui.WaitUntil(() => tab.IsReconnectPending, what: "the countdown");
        Assert.Equal("Reconnecting in 2 s (try 1 of 3). Cancel · Reconnect now", Lines(tab)[^1]);
        for (var i = 0; i < 10 && tab.IsReconnectPending; i++)
        {
            h.Advance(1);
            await Task.Delay(10);
            Ui.Drain();
        }
        Assert.False(tab.IsReconnectPending);
        Assert.Equal(4, h.Connections); // the first connection and three tries
        Assert.Contains(Lines(tab), l => l == "Reconnecting now (try 3 of 3)…");
        Assert.Contains(Lines(tab), l => l.StartsWith("Automatic reconnect gave up after 3 tries", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task Auto_reconnect_off_for_the_session()
    {
        await using var h = new Harness();
        var tab = await h.ConnectAsync(p => p.Options["pref.AutoConnect"] = "0");
        h.Last.ServerClose();
        await Ui.WaitUntil(() => !tab.IsConnected, what: "the MUD closed");
        Ui.Drain();
        h.Advance(20);
        Assert.False(tab.IsReconnectPending);
        Assert.Equal(1, h.Connections);
        Assert.False(h.ViewModel.Prefs.GetBool("AutoConnect", tab.Session!.Profile));
        Assert.True(h.ViewModel.Prefs.GetBool("AutoConnect", null)); // cMUD's default: on
    }

    [AvaloniaFact]
    public async Task Closing_the_tab_stops_the_countdown()
    {
        await using var h = new Harness();
        var one = await h.ConnectAsync();
        h.Last.ServerClose();
        await Ui.WaitUntil(() => one.IsReconnectPending, what: "the countdown");
        h.ViewModel.CloseSessionCommand.Execute(one);
        h.Advance(15);
        Assert.Equal(1, h.Connections);
    }

    [AvaloniaFact]
    public async Task Reconnect_while_connected_drops_the_connection_and_connects_again()
    {
        await using var h = new Harness();
        var tab = await h.ConnectAsync();
        var first = h.Last;
        Assert.True(tab.ReconnectCommand.CanExecute(null)); // not greyed out while connected
        Assert.True(h.ViewModel.ReconnectCommand.CanExecute(null));

        tab.ReconnectCommand.Execute(null);
        await Ui.WaitUntil(() => h.Connections == 2 && tab.IsConnected, what: "connected again");
        await Ui.WaitUntil(() => first.IsDisposed, what: "the old connection closed");
        Assert.NotSame(first, h.Last);
        Assert.False(tab.IsReconnectPending); // no automatic reconnect started on top of it
    }
}
