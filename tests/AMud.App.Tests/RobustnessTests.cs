using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AMud.App.Services;
using AMud.App.Session;
using AMud.App.Tests.Support;
using AMud.App.Views;
using AMud.Client.Telnet;
using AMud.Core.Model;
using AMud.Core.Scripting;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AMud.App.Tests;

/// <summary>
/// The hardening after the recorded Aardwolf session exited silently: the crash reporter, App Nap, DevControl, the GMCP
/// room request after login, and disconnecting and quitting with real TCP sessions open.
/// </summary>
public class RobustnessTests
{
    // ------------------------------------------------------------------ CrashReporter

    private static void WriteMarker(string dir, int pid, params (string Key, string Value)[] values)
    {
        Directory.CreateDirectory(dir);
        var lines = new List<string> { $"pid={pid}", "started=2026-09-30 12:19:44" };
        lines.AddRange(values.Select(v => $"{v.Key}={v.Value}"));
        File.WriteAllLines(Path.Combine(dir, $"running-{pid}.txt"), lines);
    }

    [Fact]
    public void A_run_that_ended_without_a_crash_log_is_reported_with_when_it_was_last_seen()
    {
        using var dir = new TempDir();
        WriteMarker(dir.Path, 999_991, ("alive", "2026-09-30 12:28:40"), ("memory", "512 MB working set, 90 MB managed"));
        using var reporter = new CrashReporter(dir.Path);
        reporter.Start();

        Assert.NotNull(reporter.PreviousRunNotice);
        Assert.Contains("did not shut down normally", reporter.PreviousRunNotice);
        Assert.Contains("started 2026-09-30 12:19:44", reporter.PreviousRunNotice);
        Assert.Contains("last seen running at 2026-09-30 12:28:40 using 512 MB working set", reporter.PreviousRunNotice);
        Assert.Contains("no crash log", reporter.PreviousRunNotice);
        Assert.False(File.Exists(Path.Combine(dir.Path, "running-999991.txt"))); // reported once
        Assert.True(File.Exists(reporter.MarkerPath)); // this run's marker

        reporter.Stop();
        Assert.False(File.Exists(reporter.MarkerPath)); // a normal exit leaves nothing behind
        using var next = new CrashReporter(dir.Path);
        next.Start();
        Assert.Null(next.PreviousRunNotice);
    }

    [Fact]
    public void A_termination_signal_and_a_crash_log_are_named_in_the_notice()
    {
        using var dir = new TempDir();
        WriteMarker(dir.Path, 999_992, ("signal", "SIGTERM at 2026-09-30 12:28:43"));
        using (var reporter = new CrashReporter(dir.Path))
        {
            reporter.Start();
            Assert.Contains("it received SIGTERM at 2026-09-30 12:28:43", reporter.PreviousRunNotice);
        }

        // A crash: the log has the exception and the marker points at it for the next launch.
        using var crashed = new CrashReporter(dir.Path);
        crashed.Start();
        var log = crashed.WriteCrash("Unhandled exception (fatal)", new InvalidOperationException("the test crash"));
        Assert.NotNull(log);
        var text = File.ReadAllText(log!);
        Assert.Contains("Unhandled exception (fatal)", text);
        Assert.Contains("System.InvalidOperationException: the test crash", text);
        Assert.Contains("Memory:", text);
        // The next launch is another process: move the marker to another pid, as that run's would be.
        File.Move(crashed.MarkerPath, Path.Combine(dir.Path, "running-999993.txt"));
        using var after = new CrashReporter(dir.Path);
        after.Start();
        Assert.Equal(log, after.PreviousCrashLog);
        Assert.Contains("aMUD crashed the last time it ran", after.PreviousRunNotice);
        Assert.Contains(log!, after.PreviousRunNotice);
    }

    [Fact]
    public void Another_running_instance_is_not_reported()
    {
        if (OperatingSystem.IsWindows()) return; // uses /bin/sleep as the other instance
        using var dir = new TempDir();
        using var other = Process.Start(new ProcessStartInfo("/bin/sleep", "30") { UseShellExecute = false })!;
        try
        {
            WriteMarker(dir.Path, other.Id, ("processStarted", other.StartTime.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture)));
            using var reporter = new CrashReporter(dir.Path);
            reporter.Start();
            Assert.Null(reporter.PreviousRunNotice);
            Assert.True(File.Exists(Path.Combine(dir.Path, $"running-{other.Id}.txt")));
        }
        finally
        {
            other.Kill();
        }
    }

    [Fact]
    public void Non_fatal_errors_go_to_one_bounded_log_per_run()
    {
        using var dir = new TempDir();
        using var reporter = new CrashReporter(dir.Path);
        reporter.Start();
        var raised = new List<(string Message, string Log)>();
        reporter.NonFatalError += (m, l) => raised.Add((m, l));
        for (var i = 0; i < 300; i++) reporter.ReportNonFatal("test handler", new IOException("failure " + i));

        var log = Assert.Single(Directory.GetFiles(dir.Path, "errors-*.log"));
        Assert.Equal(200, raised.Count);
        Assert.All(raised, r => Assert.Equal(log, r.Log));
        Assert.Contains("test handler: failure 0", raised[0].Message);
        var text = File.ReadAllText(log);
        Assert.Contains("failure 199", text);
        Assert.DoesNotContain("failure 200", text);
    }

    [AvaloniaFact]
    public void Exceptions_the_ui_dispatcher_did_not_handle_are_logged_and_the_app_keeps_running()
    {
        using var dir = new TempDir();
        using var reporter = new CrashReporter(dir.Path);
        reporter.Start();
        var raised = new List<string>();
        reporter.NonFatalError += (m, _) => raised.Add(m);
        using (reporter.AttachDispatcher(Dispatcher.UIThread))
        {
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("thrown by a UI job"));
            Ui.Drain();
            var ran = false;
            Dispatcher.UIThread.Post(() => ran = true);
            Ui.Drain();
            Assert.True(ran);
        }
        Assert.Equal(["Unhandled exception on the UI thread: thrown by a UI job"], raised);
        Assert.Contains("thrown by a UI job", File.ReadAllText(Assert.Single(Directory.GetFiles(dir.Path, "errors-*.log"))));
    }

    [AvaloniaFact]
    public async Task Recursion_across_the_script_engines_is_an_error_not_a_crash()
    {
        // A Lua #FUNCTION calling itself through zs.execfunc goes zScript → Lua → zScript... without the session's
        // RunScript in between; each engine's own limits must stop it.
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p =>
        {
            p.Root.Add(new FunctionSetting { Name = "lf", Language = ScriptLanguage.Lua, Script = "return zs.execfunc('lf') + 1" });
            p.Root.Add(new EventSetting { EventName = "zloop", Script = "#RAISE zloop" });
        });
        h.Session.SubmitInput("#SHOW result @lf()");
        h.Session.SubmitInput("#RAISE zloop");
        h.Session.SubmitInput("#SHOW still alive");
        await Ui.WaitUntil(() => TransportHarness.Lines(h.ViewModel.Active).Contains("still alive"), what: "the session to keep going");
        var lines = TransportHarness.Lines(h.ViewModel.Active);
        Assert.Contains(lines, l => l.Contains("Script nesting too deep in event \"zloop\"", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("Error:", StringComparison.Ordinal) && !l.Contains("zloop", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ App Nap

    private sealed class FakeActivityHost : IBackgroundActivityHost
    {
        public List<string> Calls { get; } = new();
        private int _next;

        public object Begin(string reason)
        {
            Calls.Add("begin: " + reason);
            return ++_next;
        }

        public void End(object token) => Calls.Add("end " + token);
    }

    [AvaloniaFact]
    public async Task The_background_activity_is_held_while_any_session_is_connected()
    {
        await using var h = TransportHarness.Create(scripting: false);
        var host = new FakeActivityHost();
        h.ViewModel.Activity = new BackgroundActivity(host);

        var first = await h.ConnectAsync("One");
        Assert.True(h.ViewModel.Activity.IsHeld);
        var second = await h.ConnectAsync("Two");
        Assert.Equal(["begin: " + BackgroundActivity.Reason], host.Calls); // one activity for all sessions

        first.Session!.Disconnect();
        await Ui.WaitUntil(() => !first.IsConnected, what: "first disconnected");
        Assert.True(h.ViewModel.Activity.IsHeld);

        h.Transport(second).ServerClose(); // the MUD closes the second
        await Ui.WaitUntil(() => !second.IsConnected, what: "second disconnected");
        Assert.False(h.ViewModel.Activity.IsHeld);
        Assert.Equal(["begin: " + BackgroundActivity.Reason, "end 1"], host.Calls);

        // Reconnecting takes it again; closing the tab releases it.
        second.ReconnectCommand.Execute(null);
        await Ui.WaitUntil(() => second.IsConnected, what: "reconnected");
        Assert.True(h.ViewModel.Activity.IsHeld);
        second.Dispose();
        Assert.False(h.ViewModel.Activity.IsHeld);
        Assert.Equal(4, host.Calls.Count);
    }

    [Fact]
    public void The_macos_activity_can_be_taken_and_released()
    {
        if (!OperatingSystem.IsMacOS()) return; // no App Nap elsewhere; the shared instance has no host there
        var activity = new BackgroundActivity(new MacProcessActivity());
        var owner = new object();
        activity.SetConnected(owner, true);
        Assert.True(activity.IsHeld);
        activity.SetConnected(owner, false);
        Assert.False(activity.IsHeld);
    }

    // ------------------------------------------------------------------ DevControl

    [AvaloniaFact]
    public async Task DevControl_sends_a_bare_enter_and_reports_bad_directives()
    {
        await using var h = TransportHarness.Create(scripting: true);
        var tab = await h.ConnectAsync("Dev");
        var window = new MainWindow { DataContext = h.ViewModel, Width = 900, Height = 600 };
        window.Show();
        try
        {
            using var dir = new TempDir();
            var recorder = new DevControl.FrameRecorder(window, dir.Path);
            h.Transport(tab).ClearWritten();
            Assert.False(await DevControl.ExecuteAsync("@enter", null, window, h.ViewModel, recorder, dir.Path));
            await h.WaitSent(tab, "\r\n");
            Assert.Equal("\r\n", h.Sent(tab));

            // @@ types a line that starts with @ (here the variable @who) instead of reading it as a directive.
            Assert.False(await DevControl.ExecuteAsync("#VAR who Bob", null, window, h.ViewModel, recorder, dir.Path));
            Assert.False(await DevControl.ExecuteAsync("@@who", null, window, h.ViewModel, recorder, dir.Path));
            await h.WaitSent(tab, "Bob\r\n");
            await Assert.ThrowsAsync<ArgumentException>(() => DevControl.ExecuteAsync("@nosuch 1", null, window, h.ViewModel, recorder, dir.Path));
            await Assert.ThrowsAsync<ArgumentException>(() => DevControl.ExecuteAsync("@wait", null, window, h.ViewModel, recorder, dir.Path));
            Assert.True(await DevControl.ExecuteAsync("@quit", null, window, h.ViewModel, recorder, dir.Path));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DevControl_recording_skips_identical_frames_and_keeps_the_caret_steady()
    {
        await using var h = TransportHarness.Create(scripting: false);
        var tab = await h.ConnectAsync("Frames");
        var window = new MainWindow { DataContext = h.ViewModel, Width = 900, Height = 600 };
        window.Show();
        try
        {
            using var dir = new TempDir();
            var recorder = new DevControl.FrameRecorder(window, dir.Path);
            var box = window.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "CommandLine");
            var blink = box.CaretBlinkInterval;
            recorder.Start(fps: 0.5); // the timer barely ticks; frames are taken by hand below
            Ui.Drain();

            Assert.True(recorder.Capture());
            Assert.True(box.CaretBlinkInterval >= TimeSpan.FromHours(1)); // no blinking while recording
            for (var i = 0; i < 3; i++) Assert.False(recorder.Capture()); // nothing changed
            Assert.Equal(3, recorder.Skipped);

            h.ServerSend(tab, "Something new arrives.\r\n");
            await Ui.WaitUntil(() => TransportHarness.Lines(tab).Contains("Something new arrives."), what: "the line");
            Ui.Drain();
            Assert.True(recorder.Capture());
            await recorder.FlushAsync();
            Assert.Equal(2, recorder.Saved);
            Assert.Equal(2, Directory.GetFiles(dir.Path, "*.png").Length);

            recorder.Stop();
            Assert.Equal(blink, box.CaretBlinkInterval);
        }
        finally
        {
            window.Close();
        }
    }

    // ------------------------------------------------------------------ GMCP room request

    [AvaloniaFact]
    public async Task After_a_reconnect_without_room_info_the_room_request_locates_the_player()
    {
        // Aardwolf does not send room.info when a character reconnects; "request room" makes it.
        var mud = new LoopbackMud { SendRoomOnConnect = false, Vitals = () => "{\"hp\":160}" };
        await using var h = await LoopbackHarness.StartAsync(mud: mud,
            configure: p => p.Options[GmcpLoginRequests.RoomRequestOption] = GmcpLoginRequests.AardwolfRoomRequest);
        Assert.Equal(1001, h.CurrentVnum);
        Assert.Contains("request room", mud.GmcpReceived);
    }

    [AvaloniaFact]
    public async Task Without_the_room_request_the_location_stays_unknown_until_a_move()
    {
        var mud = new LoopbackMud { SendRoomOnConnect = false, Vitals = () => "{\"hp\":160}" };
        await using var h = await LoopbackHarness.StartAsync(mud: mud, withMap: false); // loopback.amud.invalid: not Aardwolf, so off
        h.Session.SubmitInput("look"); // a round trip: everything the client would have sent after the prompt has gone out
        await Ui.WaitUntil(() => mud.Received.Contains("look"), what: "look");
        Assert.DoesNotContain(mud.GmcpReceived, m => m.StartsWith("request", StringComparison.Ordinal));
        Assert.Contains(mud.GmcpReceived, m => m.StartsWith("Core.Supports.Set", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", "aardmud.org", "request room")] // automatic: Aardwolf only
    [InlineData("", "mud.example", null)]
    [InlineData("off", "aardmud.org", null)]
    [InlineData("Room.Get", "mud.example", "Room.Get")]
    public void The_room_request_is_set_in_mapper_preferences(string entered, string host, string? sent)
    {
        var profile = new Profile { Name = "P", Host = host };
        var dialog = new ViewModels.MapperPreferencesViewModel(AMud.Mapper.Services.MapperSettings.Load(profile.Options)) { GmcpRoomRequest = entered };
        dialog.OkCommand.Execute(null);
        Assert.True(dialog.Accepted);
        dialog.Result.Save(profile.Options);
        Assert.Equal(sent, GmcpLoginRequests.RoomRequestFor(profile, host));
        // ...and it reads back into the dialog the same way.
        Assert.Equal(entered, AMud.Mapper.Services.MapperSettings.Load(profile.Options).GmcpRoomRequest);
    }

    // ------------------------------------------------------------------ real TCP: disconnect and quit

    /// <summary>A local telnet server: offers GMCP, sends a prompt with GA, and records whether each client went away.</summary>
    private sealed class LocalMud : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();

        public LocalMud()
        {
            _listener.Start();
            _ = AcceptLoopAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public int Accepted => _accepted;

        public int Closed => _closed;

        private int _accepted, _closed;

        private async Task AcceptLoopAsync()
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    var socket = await _listener.AcceptSocketAsync(_stop.Token);
                    Interlocked.Increment(ref _accepted);
                    _ = ServeAsync(socket);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException) { }
        }

        private async Task ServeAsync(Socket socket)
        {
            using (socket)
            {
                var buffer = new byte[4096];
                try
                {
                    await socket.SendAsync(new byte[] { TelnetCommand.IAC, TelnetCommand.WILL, TelnetOption.Gmcp });
                    await socket.SendAsync(Encoding.ASCII.GetBytes("Welcome.\r\n<100hp> "));
                    await socket.SendAsync(new byte[] { TelnetCommand.IAC, TelnetCommand.GA });
                    while (await socket.ReceiveAsync(buffer, SocketFlags.None, _stop.Token) > 0)
                        await socket.SendAsync(Encoding.ASCII.GetBytes("[Newbie] Someone: hello\r\n"), SocketFlags.None, _stop.Token);
                }
                catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException) { }
                Interlocked.Increment(ref _closed);
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
        }
    }

    [AvaloniaFact]
    public async Task Quitting_with_several_real_tcp_sessions_connected_closes_them_all_cleanly()
    {
        using var server = new LocalMud();
        using var dir = new TempDir();
        var factory = new ClientSessionFactory { DataDirectory = dir.Path }; // TcpTransport
        var vm = Ui.CreateMainViewModel(factory, new FakeWindowService());
        vm.Activity = new BackgroundActivity(new FakeActivityHost());
        var failures = new ConcurrentQueue<string>();
        void OnDispatcher(object? s, DispatcherUnhandledExceptionEventArgs e) => failures.Enqueue(e.Exception.ToString());
        void OnUnobserved(object? s, UnobservedTaskExceptionEventArgs e) => failures.Enqueue(e.Exception.ToString());
        Dispatcher.UIThread.UnhandledException += OnDispatcher;
        TaskScheduler.UnobservedTaskException += OnUnobserved;
        try
        {
            var window = new MainWindow { DataContext = vm, Width = 1000, Height = 700 };
            window.Show();
            var tabs = new List<ViewModels.SessionViewModel>();
            for (var i = 0; i < 3; i++)
            {
                var tab = vm.ConnectTo(new Profile { Name = "Tcp" + i, Host = "127.0.0.1", Port = server.Port });
                tabs.Add(tab);
                await Ui.WaitUntil(() => tab.IsConnected, what: $"tab {i} connected");
            }
            await Ui.WaitUntil(() => server.Accepted == 3, what: "three connections");
            foreach (var tab in tabs) tab.Input.SubmitText("say hi");
            await Ui.WaitUntil(() => tabs.All(t => TransportHarness.Lines(t).Any(l => l.Contains("[Newbie] Someone: hello", StringComparison.Ordinal))),
                what: "the server's replies");
            Assert.True(vm.Activity.IsHeld);

            // What the app does on quit: the window closes and ShutdownRequested disposes the view model.
            window.Close();
            vm.Dispose();
            await Ui.WaitUntil(() => server.Closed == 3, what: "every connection closed");
            Assert.False(vm.Activity.IsHeld);
            await Task.Delay(100);
            Ui.Drain();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Assert.Empty(failures);
        }
        finally
        {
            Dispatcher.UIThread.UnhandledException -= OnDispatcher;
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }
    }

    [AvaloniaFact]
    public async Task Disconnecting_and_the_server_closing_a_real_tcp_session_are_reported_in_the_tab()
    {
        using var server = new LocalMud();
        using var dir = new TempDir();
        var vm = Ui.CreateMainViewModel(new ClientSessionFactory { DataDirectory = dir.Path }, new FakeWindowService());
        vm.Activity = new BackgroundActivity(new FakeActivityHost());
        try
        {
            var tab = vm.ConnectTo(new Profile { Name = "Tcp", Host = "127.0.0.1", Port = server.Port });
            await Ui.WaitUntil(() => tab.IsConnected, what: "connected");
            tab.DisconnectCommand.Execute(null);
            await Ui.WaitUntil(() => !tab.IsConnected && server.Closed == 1, what: "disconnected");
            Assert.DoesNotContain(TransportHarness.Lines(tab), l => l.StartsWith("Error:", StringComparison.Ordinal));

            tab.ReconnectCommand.Execute(null);
            await Ui.WaitUntil(() => tab.IsConnected && server.Accepted == 2, what: "reconnected");
            server.Dispose(); // the server goes away: its sockets are closed under the session
            await Ui.WaitUntil(() => !tab.IsConnected, what: "the remote close noticed");
            Assert.False(vm.Activity.IsHeld);
        }
        finally
        {
            vm.Dispose();
            await Task.Delay(20);
            Ui.Drain();
        }
    }
}
