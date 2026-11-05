using System.Collections.Concurrent;
using System.Globalization;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;

namespace AzMud.App.Tests;

/// <summary>
/// A long session the way the recorded Aardwolf test ran it: the real window with the docked mapper, both script
/// engines, Aardwolf prompts (with GA and GMCP char.vitals), channel and info lines, room output with GMCP room.info,
/// the prompt trigger that preceded the unexplained exit, gauges bound to its variables (defined before the variables
/// exist, as in that session), a #CAPTURE trigger, and frames rendered from the window (DevControl's recorder) while it
/// is being resized. Ten minutes of MUD time run as fast as the client can take them.
/// </summary>
public class SoakTests
{
    private const string PromptTrigger =
        "#TRIGGER {^~[(%d)/(%d)hp (%d)/(%d)mn (%d)/(%d)mv} {#VAR hp %1;#VAR maxhp %2;#VAR mn %3;#VAR maxmn %4;#VAR mv %5;#VAR maxmv %6} \"\" \"prompt\"";

    private static readonly string[] Channels = ["[Newbie]", "[Gossip]", "[Question]"];
    private static readonly string[] Names = ["Rhavage", "Sintuhl", "Aurra", "Odroerir", "Feihu", "Seris"];

    [AvaloniaFact]
    public async Task Ten_minutes_of_an_aardwolf_like_session_stay_healthy_and_bounded()
    {
        using var dir = new TempDir();
        int hp = 160, mn = 150, mv = 500;
        var mud = new LoopbackMud
        {
            Prompt = () => string.Create(CultureInfo.InvariantCulture, $"[{hp}/160hp {mn}/150mn {mv}/500mv 0qt 1000tnl] > "),
            Vitals = () => string.Create(CultureInfo.InvariantCulture, $"{{\"hp\":{hp},\"mana\":{mn},\"moves\":{mv}}}"),
        };
        var map = dir.File("soak.dbm");
        LoopbackMud.CreateMap(map);
        var profile = LoopbackMud.CreateProfile(map);
        var prefs = new MemoryPreferencesStore();
        prefs.Current.MapperDocked = true;
        prefs.Current.ScrollbackLines = 2000; // the ring buffer fills up, so memory must level off
        var factory = new ClientSessionFactory { Loopback = mud, DataDirectory = dir.Path };
        var vm = Ui.CreateMainViewModel(factory, new FakeWindowService(), prefs);

        var failures = new ConcurrentQueue<string>();
        void OnDispatcher(object? s, DispatcherUnhandledExceptionEventArgs e) => failures.Enqueue("dispatcher: " + e.Exception);
        void OnUnobserved(object? s, UnobservedTaskExceptionEventArgs e) => failures.Enqueue("unobserved: " + e.Exception);
        Dispatcher.UIThread.UnhandledException += OnDispatcher;
        TaskScheduler.UnobservedTaskException += OnUnobserved;
        var window = new MainWindow { DataContext = vm, Width = 1280, Height = 800 };
        try
        {
            window.Show();
            var tab = vm.ConnectTo(profile);
            var client = (ClientMudSession)tab.Session!;
            await Ui.WaitUntil(() => client.Client.IsConnected && tab.SessionMapper?.Map is { CurrentRoomId: >= 0 }, what: "connected and located");

            // The recorded session's commands, gauges first (their variables do not exist yet).
            foreach (var command in new[]
                     {
                         "#GAUGE hpg \"HP\" {@hp} {@maxhp} {@maxhp/4}",
                         "#GAUGE mng \"Mana\" {@mn} {@maxmn}",
                         "#GAUGE mvg \"Moves\" {@mv} {@maxmv}",
                         "#ALIAS lk {look}",
                         PromptTrigger,
                         "#TRIGGER {^~[Newbie~]} {#CAPTURE 1 Channels}",
                     })
                tab.Input.SubmitText(command);
            Ui.Drain();

            var recorder = new DevControl.FrameRecorder(window, dir.File("frames"));
            Directory.CreateDirectory(dir.File("frames"));
            string[] route = ["e", "e", "e", "n", "s", "w", "w", "w", "n", "s"];
            var random = new Random(144);
            long baseline = 0;
            const int seconds = 600, batch = 10;
            var newbie = 0;
            var started = System.Diagnostics.Stopwatch.StartNew();
            for (var second = 1; second <= seconds; second++)
            {
                // Vitals drift like a fight and a rest; one dip below a quarter (the gauge's low colour).
                hp = second is >= 400 and < 410 ? 30 : 100 + second % 61;
                mn = 90 + second % 61;
                mv = 300 + second % 201;

                var channel = Channels[second % Channels.Length];
                if (channel == "[Newbie]") newbie++;
                var marker = $"{channel} {Names[random.Next(Names.Length)]}: message {second} of the soak test";
                if (second % 7 == 0) mud.Broadcast("INFO: Someone has reached level " + (second % 200 + 1) + ".");
                if (second % 45 == 0)
                    mud.Broadcast("Global Quest: Bloodkiller has completed Global Quest # 7123.\nGlobal Quest: No active players remaining.");
                mud.Broadcast(marker);
                if (second % 30 == 0) tab.Input.SubmitText("lk");
                if (second % batch != 0) continue;

                // Every ten seconds: a move, then wait until the client has caught up with the MUD.
                tab.Input.SubmitText(route[second / batch % route.Length]);
                await Ui.WaitUntil(() => LastLines(tab, 60).Any(l => l.Contains(marker, StringComparison.Ordinal)), what: $"second {second}");
                await Ui.WaitUntil(() => tab.SessionMapper!.Map!.Database.GetRoom(tab.SessionMapper.Map.CurrentRoomId)?.Vnum == mud.CurrentVnum,
                    what: $"the mapper following the move at {second}");
                recorder.Capture();
                if (second == 400)
                {
                    // hp 30 is below @maxhp/4: the gauge turns to its low colour.
                    await Ui.WaitUntil(() => tab.StatusStrip.Gauges.FirstOrDefault(g => g.Id == "hpg") is { Value: 30 } g &&
                                             ((ISolidColorBrush)g.Fill).Color == GaugeViewModel.LowColor, what: "the low HP colour");
                }
                if (second % 60 == 0)
                {
                    window.Width = second % 120 == 0 ? 1280 : 1100; // render while resizing
                    Ui.Drain();
                    recorder.Capture();
                }
                if (second == seconds / 4)
                {
                    await recorder.FlushAsync();
                    baseline = SettledMemory();
                }
            }
            await Ui.WaitUntil(() => tab.StatusStrip.Gauges.Count == 3 && tab.StatusStrip.Gauges[0].Value == hp, what: "gauges up to date");
            await recorder.FlushAsync();
            var growth = SettledMemory() - baseline;
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{seconds} s of MUD time in {started.Elapsed.TotalSeconds:0.0} s; {recorder.Saved} frames saved, {recorder.Skipped} unchanged; " +
                $"managed memory after warm-up {baseline / 1024 / 1024} MB, growth {growth / 1024.0 / 1024:0.0} MB; {tab.Output.Count} lines kept");

            // Nothing went wrong...
            Assert.Empty(failures);
            Assert.DoesNotContain(tab.Debugger.Entries, e => e.IsError);
            Assert.DoesNotContain(LastLines(tab, tab.Output.Count), l => l.Contains("Error:", StringComparison.Ordinal));

            // ...the trigger, gauges, capture and mapper did their jobs...
            var z = client.Scripting!.ZScript;
            Assert.Equal(hp.ToString(CultureInfo.InvariantCulture), z.GetVariable("hp").AsString());
            Assert.Equal("160", z.GetVariable("maxhp").AsString());
            Assert.Equal(mv.ToString(CultureInfo.InvariantCulture), z.GetVariable("mv").AsString());
            var hpGauge = tab.StatusStrip.Gauges.Single(g => g.Id == "hpg");
            Assert.Equal(160, hpGauge.Maximum);
            Assert.Equal(GaugeViewModel.DefaultColor, ((ISolidColorBrush)hpGauge.Fill).Color);
            var channels = tab.NamedWindows.Single(w => w.Name == "Channels");
            Assert.InRange(channels.Output.Count, Math.Min(newbie, 500), channels.Output.Capacity);
            Assert.Contains("[Newbie]", channels.Output[channels.Output.EndIndex - 1].Text);
            Assert.True(recorder.Saved >= 10, $"{recorder.Saved} frames saved");

            // ...and memory levelled off once the scrollback was full.
            Assert.True(tab.Output.Count <= 2000, $"{tab.Output.Count} lines kept");
            Assert.True(growth < 48L * 1024 * 1024, $"managed memory grew by {growth / 1024 / 1024} MB after warm-up");
        }
        finally
        {
            Dispatcher.UIThread.UnhandledException -= OnDispatcher;
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
            window.Close();
            vm.Dispose();
            await Task.Delay(20);
            Ui.Drain();
        }
    }

    private static IEnumerable<string> LastLines(SessionViewModel tab, long count)
    {
        for (var i = Math.Max(tab.Output.FirstIndex, tab.Output.EndIndex - count); i < tab.Output.EndIndex; i++)
            yield return tab.Output[i].Text;
    }

    private static long SettledMemory()
    {
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        return GC.GetTotalMemory(forceFullCollection: true);
    }
}
