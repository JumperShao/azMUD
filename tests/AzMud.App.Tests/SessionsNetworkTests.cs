using System.Net;
using System.Net.Sockets;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Button = Avalonia.Controls.Button;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's Edit Session extras in the sessions list: Lookup and Ping (on a click, against the session's own host; the
/// tests use a local server and a fake, never a real host), and Last Connected and Total Time, recorded by the session
/// tab, kept in the profile, shown in the window's status bar and brought over from cMUD's sessions.db.
/// </summary>
public class SessionsNetworkTests
{
    /// <summary>Answers from a script and records what it was asked (never touches the network).</summary>
    private sealed class FakeProbe : INetworkProbe
    {
        public List<string> Calls { get; } = new();
        public Func<string, IReadOnlyList<IPAddress>> Lookup { get; set; } = _ => [IPAddress.Parse("192.0.2.7")];
        public Func<string, int, (TimeSpan, IPAddress)> Connect { get; set; } = (_, _) => (TimeSpan.FromMilliseconds(42), IPAddress.Parse("192.0.2.7"));

        public Task<IReadOnlyList<IPAddress>> LookupAsync(string host, CancellationToken cancellationToken = default)
        {
            Calls.Add($"lookup {host}");
            return Task.FromResult(Lookup(host));
        }

        public Task<(TimeSpan Elapsed, IPAddress Address)> ConnectTimeAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            Calls.Add($"ping {host}:{port}");
            return Task.FromResult(Connect(host, port));
        }
    }

    private static (SessionsViewModel Vm, ProfileLibrary Library, FakeProbe Probe) Sessions(params Profile[] profiles)
    {
        var library = new ProfileLibrary(new MemoryProfileStore());
        foreach (var p in profiles) library.Add(p);
        var probe = new FakeProbe();
        return (new SessionsViewModel(library, profiles[0]) { Probe = probe }, library, probe);
    }

    [AvaloniaFact]
    public async Task Lookup_and_Ping_run_only_when_clicked_against_the_host_in_the_field()
    {
        var (vm, _, probe) = Sessions(new Profile { Name = "Mud", Host = "mud.example.org", Port = 4000 });
        var item = vm.SelectedProfile!;
        Assert.Empty(probe.Calls); // nothing on opening or selecting
        Assert.False(item.HasProbeResult);

        await item.LookupCommand.ExecuteAsync(null);
        Assert.Equal(["lookup mud.example.org"], probe.Calls);
        Assert.Equal("mud.example.org: 192.0.2.7", item.ProbeResult);

        await item.PingCommand.ExecuteAsync(null);
        Assert.Equal("ping mud.example.org:4000", probe.Calls[^1]);
        Assert.Equal("mud.example.org:4000 (192.0.2.7) answered in 42 ms.", item.ProbeResult);

        // The draft's host and port (not yet saved) are what is looked up; editing them clears the result.
        item.Host = "other.example.org";
        item.Port = 5000;
        Assert.False(item.HasProbeResult);
        await item.PingCommand.ExecuteAsync(null);
        Assert.Equal("ping other.example.org:5000", probe.Calls[^1]);

        // Failures say why.
        probe.Lookup = _ => throw new SocketException((int)SocketError.HostNotFound);
        await item.LookupCommand.ExecuteAsync(null);
        Assert.Equal("Lookup failed: the host name is not known.", item.ProbeResult);
        probe.Connect = (_, _) => throw new TimeoutException();
        await item.PingCommand.ExecuteAsync(null);
        Assert.Equal("Ping failed: no answer (timed out).", item.ProbeResult);

        // Without a host there is nothing to look up.
        item.Host = "";
        Assert.False(item.LookupCommand.CanExecute(null));
        Assert.False(item.PingCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Ping_times_a_TCP_connection_to_a_local_server_and_Lookup_resolves_an_address()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var (vm, _, _) = Sessions(new Profile { Name = "Local", Host = "127.0.0.1", Port = port });
            vm.Probe = SystemNetworkProbe.Instance; // the real probe, against the local server only
            var item = vm.SelectedProfile!;
            Assert.Equal("127.0.0.1", item.Host);

            var accept = listener.AcceptTcpClientAsync();
            await item.PingCommand.ExecuteAsync(null);
            using (var accepted = await accept.WaitAsync(TimeSpan.FromSeconds(5))) Assert.NotNull(accepted); // the server saw the connection
            Assert.StartsWith($"127.0.0.1:{port} (127.0.0.1) answered in ", item.ProbeResult);
            Assert.EndsWith(" ms.", item.ProbeResult);

            await item.LookupCommand.ExecuteAsync(null);
            Assert.Equal("127.0.0.1: 127.0.0.1", item.ProbeResult);

            // Nothing listening: refused.
            var closed = new TcpListener(IPAddress.Loopback, 0);
            closed.Start();
            var closedPort = ((IPEndPoint)closed.LocalEndpoint).Port;
            closed.Stop();
            item.Port = closedPort;
            await item.PingCommand.ExecuteAsync(null);
            Assert.Equal("Ping failed: the connection was refused (nothing listens on that port).", item.ProbeResult);
        }
        finally { listener.Stop(); }
    }

    [AvaloniaFact]
    public async Task The_sessions_window_has_Lookup_and_Ping_beside_the_host_and_the_play_time_in_its_status_bar()
    {
        var profile = new Profile { Name = "Mud", Host = "mud.example.org", Port = 4000 };
        SessionPlayTime.SetLastConnected(profile, new DateTimeOffset(2026, 9, 30, 20, 15, 0, TimeSpan.Zero));
        SessionPlayTime.SetTotal(profile, TimeSpan.FromSeconds(288305));
        var (vm, _, probe) = Sessions(profile);
        using var errors = new BindingErrors();
        var window = new SessionsWindow { DataContext = vm };
        window.Show();
        Ui.Drain();

        var status = window.FindControl<TextBlock>("PlayTimeText")!;
        var when = SessionPlayTime.FormatWhen(new DateTimeOffset(2026, 9, 30, 20, 15, 0, TimeSpan.Zero));
        Assert.Equal($"Last connected: {when}   Total time: 80:05:05", status.Text);
        Assert.True(status.IsEffectivelyVisible);

        var probeText = window.FindControl<TextBlock>("ProbeText")!;
        Assert.False(probeText.IsVisible);
        var lookup = window.FindControl<Button>("LookupButton")!;
        lookup.Command!.Execute(null);
        await Ui.WaitUntil(() => probeText.IsVisible, what: "the lookup's result");
        Assert.Equal("mud.example.org: 192.0.2.7", probeText.Text);
        window.FindControl<Button>("PingButton")!.Command!.Execute(null);
        await Ui.WaitUntil(() => probe.Calls.Count == 2 && probeText.Text!.Contains("42 ms"), what: "the ping's result");

        // A new session has no play time yet.
        vm.AddCommand.Execute(null);
        Ui.Drain();
        Assert.Equal("", status.Text);
        Assert.Empty(errors.Errors);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_session_tab_records_the_last_connection_and_adds_up_the_time_connected()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero));
        await using var h = TransportHarness.Create();
        h.ViewModel.Time = clock;
        var profile = h.ViewModel.Library.Add(new Profile { Name = "Played", Host = "played.invalid", Port = 4000 });
        Assert.Null(SessionPlayTime.LastConnected(profile));

        var tab = await h.ConnectAsync(profile);
        Assert.Equal(new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero), SessionPlayTime.LastConnected(profile));
        Assert.Equal(TimeSpan.Zero, SessionPlayTime.Total(profile));

        // An hour and a half later the MUD closes the connection.
        clock.Advance(TimeSpan.FromMinutes(90));
        tab.DisconnectCommand.Execute(null);
        await Ui.WaitUntil(() => !tab.IsConnected, what: "disconnected");
        Assert.Equal(TimeSpan.FromMinutes(90), SessionPlayTime.Total(profile));

        // Offline time does not count; the next connection is the last one, and closing the tab adds its time.
        clock.Advance(TimeSpan.FromHours(5));
        tab.ReconnectCommand.Execute(null);
        await Ui.WaitUntil(() => tab.IsConnected, what: "reconnected");
        Assert.Equal(new DateTimeOffset(2026, 10, 1, 15, 30, 0, TimeSpan.Zero), SessionPlayTime.LastConnected(profile));
        clock.Advance(TimeSpan.FromSeconds(30));
        h.ViewModel.CloseSessionCommand.Execute(null);
        Ui.Drain();
        Assert.Equal(TimeSpan.FromSeconds(90 * 60 + 30), SessionPlayTime.Total(profile));

        // Kept in the profile (saved with it), and shown in the sessions list.
        Assert.Equal("5430", profile.Options[SessionPlayTime.TotalSecondsKey]);
        Assert.Equal("2026-10-01T15:30:00Z", profile.Options[SessionPlayTime.LastConnectedKey]);
        var list = new SessionsViewModel(h.ViewModel.Library, profile);
        Assert.Equal("1:30:30", list.SelectedProfile!.TotalTimeText);
        Assert.Contains("Total time: 1:30:30", list.SelectedProfile.PlayTimeText);
    }

    [AvaloniaFact]
    public void Importing_cMUDs_sessions_db_brings_Last_Connected_and_Total_Time_over()
    {
        using var dir = new TempDir();
        var db = dir.File("sessions.db");
        using (var c = new SqliteConnection($"Data Source={db};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText =
                "CREATE TABLE chardb ([RecNum] INTEGER PRIMARY KEY,[Title] VARCHAR(81),[CharName] VARCHAR(81),[hostid] INTEGER,[Host] VARCHAR(81)," +
                "[Port] INTEGER DEFAULT '0',[Filename] VARCHAR(255),[Password] VARCHAR(81),[LastTime] TIMESTAMP,[Secs] INTEGER DEFAULT '0',[cName] VARCHAR(81));" +
                "INSERT INTO chardb (Title,Host,Port,LastTime,Secs) VALUES ('Example','mud.example.org',4000,'2021-04-29 02:54:04',288305)," +
                "('Fresh','fresh.example.org',23,NULL,0);";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
        var library = new ProfileLibrary(new MemoryProfileStore());
        var vm = new SessionsViewModel(library);
        Assert.Equal(2, vm.ImportSessionsFrom(db));

        var example = library.Find("Example")!;
        Assert.Equal(new DateTimeOffset(new DateTime(2021, 4, 29, 2, 54, 4, DateTimeKind.Local)), SessionPlayTime.LastConnected(example));
        Assert.Equal(TimeSpan.FromSeconds(288305), SessionPlayTime.Total(example));
        var item = vm.Profiles.Single(p => ReferenceEquals(p.Profile, example));
        Assert.Equal("80:05:05", item.TotalTimeText);
        var fresh = vm.Profiles.Single(p => p.Profile.Name == "Fresh");
        Assert.Equal("never", fresh.LastConnectedText);
        Assert.Equal("0:00:00", fresh.TotalTimeText);
    }
}
