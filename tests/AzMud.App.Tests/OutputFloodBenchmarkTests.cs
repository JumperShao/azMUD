using System.Diagnostics;
using System.Globalization;
using System.Text;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

namespace AzMud.App.Tests;

/// <summary>
/// The output pipeline under an Aardwolf-like flood (the user's #1 priority: the window must stay responsive while a
/// fight scrolls by): coloured lines from the network in 16 KB chunks (as <see cref="AzMud.Client.Net.Connection"/> reads
/// them) through telnet, ANSI, zScript triggers (gags, #CAPTURE to named windows, #CW, #SUB, a prompt trigger feeding a
/// #STATUS item and a gauge), into the main window's output, its named windows and status strip, rendered at ~60 frames
/// a second. Measures the drain time, how long input-priority work waits for the UI thread (what a keystroke would
/// wait), the longest output flush and session job, allocations and collections, and the memory a scrollback line
/// takes. The budgets are generous (CI machines are slow and run assemblies in parallel); the numbers are written to
/// the test output for comparison.
/// </summary>
public class OutputFloodBenchmarkTests(ITestOutputHelper output)
{
    private static readonly string[] Mobs = ["a goblin warrior", "the cave troll", "a rabid wolf", "an ancient lich", "the hill giant"];
    private static readonly string[] Attacks = ["slash", "pierce", "bite", "blast of fire", "crushing blow"];
    private static readonly string[] Verbs = ["DECIMATES", "MASSACRES", "obliterates", "mauls", "scratches"];
    private static readonly string[] Names = ["Rhavage", "Sintuhl", "Aurra", "Odroerir", "Feihu", "Seris"];

    /// <summary>One Aardwolf-like line (colour codes every few words; some long enough to wrap), CRLF-terminated.</summary>
    internal static string Line(int i)
    {
        var mob = Mobs[i % Mobs.Length];
        return (i % 20) switch
        {
            0 or 1 or 2 or 3 or 4 or 5 =>
                $"\e[0;32mYour \e[1;33m{Attacks[i % Attacks.Length]}\e[0;32m <\e[1;31m*\e[0;32m> \e[1;37m{Verbs[i % Verbs.Length]}\e[0;32m {mob}! \e[0;37m[\e[1;31m{i % 400}\e[0;37m]\r\n",
            6 or 7 or 8 =>
                $"\e[0;36m{mob}'s \e[1;36m{Attacks[(i + 2) % Attacks.Length]}\e[0;36m \e[1;31m{Verbs[(i + 1) % Verbs.Length]}\e[0;36m you! \e[0;37m[\e[1;31m{i % 300}\e[0;37m]\r\n",
            9 => $"\e[0;32mYour {Attacks[i % Attacks.Length]} misses {mob}.\e[0m\r\n",
            10 => "\e[0;37mYou are thirsty.\e[0m\r\n",
            11 or 12 =>
                $"\e[1;35m(Gossip) \e[1;37m{Names[i % Names.Length]}: \e[0;35mhas anyone seen the \e[1;33mgolden key\e[0;35m that opens the gate in the far north of the realm? I have been looking for hours and my group is getting impatient, message {i}\e[0m\r\n",
            13 => $"\e[1;31mINFO: \e[1;37m{Names[(i + 3) % Names.Length]}\e[1;31m has reached level \e[1;37m{i % 200 + 1}\e[1;31m.\e[0m\r\n",
            14 =>
                "\e[0;37mThe dark forest closes in around you; gnarled branches twist overhead and the \e[0;32mmoss\e[0;37m underfoot muffles every step. Somewhere to the \e[1;37mnorth\e[0;37m a stream gurgles over rocks, and the smell of wet earth hangs heavy in the air.\e[0m\r\n",
            15 => $"\e[1;37m{mob}\e[0;37m is in \e[1;33mgood\e[0;37m shape. \e[0;37m(\e[1;32m{100 - i % 100}%\e[0;37m)\r\n",
            _ => $"\e[0;37mYou receive \e[1;33m{i % 97}\e[0;37m experience points and \e[1;33m{i % 13}\e[0;37m gold coins.\r\n",
        };
    }

    /// <summary>The prompt (with IAC GA) sent after every 25 lines.</summary>
    private static string Prompt(int i) =>
        string.Create(CultureInfo.InvariantCulture, $"\e[0;37m[\e[1;32m{1000 + i % 500}\e[0;37m/1500hp \e[1;36m{600 + i % 300}\e[0;37m/900mn \e[1;33m{i % 800}\e[0;37m/800mv] > ");

    /// <summary>The flood as the network would deliver it: 16 KB chunks (lines split across chunks), Latin-1 bytes.</summary>
    internal static List<byte[]> Chunks(int lines, int from = 0, bool prompts = true)
    {
        var all = new MemoryStream();
        for (var i = from; i < from + lines; i++)
        {
            var bytes = Encoding.Latin1.GetBytes(Line(i));
            all.Write(bytes);
            if (prompts && i % 25 == 24)
            {
                all.Write(Encoding.Latin1.GetBytes(Prompt(i)));
                all.Write([0xFF, 0xF9]); // IAC GA
            }
        }
        var data = all.ToArray();
        var chunks = new List<byte[]>();
        for (var at = 0; at < data.Length; at += 16 * 1024) chunks.Add(data[at..Math.Min(data.Length, at + 16 * 1024)]);
        return chunks;
    }

    /// <summary>The triggers, windows and status bar of the benchmark (a typical Aardwolf profile's kind of work).</summary>
    private static readonly string[] Setup =
    [
        "#TRIGGER {^~(Gossip~) (%w):} {#CAPTURE Chat;#GAG}",
        "#TRIGGER {^INFO:} {#CAPTURE Info}",
        "#TRIGGER {^You are thirsty.} {#GAG}",
        "#TRIGGER {DECIMATES} {#CW yellow}",
        "#TRIGGER {^Your (*) misses (*).} {#SUB {You whiff your %1 at %2.}}",
        "#TRIGGER {experience points} {#ADD xp 1}",
        "#TRIGGER {^~[(%d)/(%d)hp (%d)/(%d)mn} {#VAR hp %1;#VAR maxhp %2;#VAR mn %3;#VAR maxmn %4} \"\" \"prompt\"",
        "#VAR xp 0;#VAR hp 1;#VAR maxhp 1",
        "#WIN Combat {combat log}",
        "#STATUS {HP: @hp/@maxhp  XP: @xp}",
        "#GAUGE hpg \"HP\" {@hp} {@maxhp}",
    ];

    [AvaloniaFact]
    public async Task Aardwolf_like_flood_stays_responsive()
    {
        const int warmup = 2_000, lines = 30_000;
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Flood");
        var window = new MainWindow { DataContext = h.ViewModel, Width = 1280, Height = 800 };
        window.Show();
        try
        {
            foreach (var command in Setup) tab.Input.SubmitText(command);
            Ui.Drain();

            // ~60 frames a second while the flood runs, as the compositor would ask for them; their cost is measured.
            var renderMs = 0.0;
            var longestRenderMs = 0.0;
            var frames = 0;
            var renderTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) =>
            {
                var t0 = Stopwatch.GetTimestamp();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                var ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                renderMs += ms;
                longestRenderMs = Math.Max(longestRenderMs, ms);
                frames++;
            });
            renderTimer.Start();

            await Flood(h, tab, Chunks(warmup), warmup); // JIT, first layouts, windows created
            var chat = tab.FindNamedWindow("Chat")!;
            Assert.NotNull(tab.FindNamedWindow("Info"));

            var payload = Chunks(lines, from: warmup);
            renderMs = longestRenderMs = 0;
            frames = 0;
            MainWindowViewModel.LongestFlushMs = 0;
            AvaloniaScriptDispatcher.LongestActionMs = 0;
            GC.Collect();
            var gc0 = GC.CollectionCount(0);
            var gc2 = GC.CollectionCount(2);
            var allocated = GC.GetTotalAllocatedBytes(precise: true);
            var pause = GC.GetTotalPauseDuration();
            var layouts = 0;
            void OnLayout(object? sender, EventArgs e) => layouts++;
            window.LayoutUpdated += OnLayout;
            var probe = LatencyProbe.Start();
            var sw = Stopwatch.StartNew();
            await Flood(h, tab, payload, lines, from: warmup);
            var elapsed = sw.Elapsed;
            var latency = await probe.StopAsync();
            renderTimer.Stop();
            window.LayoutUpdated -= OnLayout;
            var bytes = GC.GetTotalAllocatedBytes(precise: true) - allocated;
            var live = SettledMemory();

            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{lines} lines in {elapsed.TotalMilliseconds:0} ms ({lines / elapsed.TotalSeconds:0} lines/s); " +
                $"input waited max {latency.Max:0.0} ms, p99 {latency.P99:0.0} ms, mean {latency.Mean:0.00} ms ({latency.Count} probes); " +
                $"longest session job {AvaloniaScriptDispatcher.LongestActionMs:0.0} ms, longest flush {MainWindowViewModel.LongestFlushMs:0.0} ms; " +
                $"{frames} frames, render total {renderMs:0} ms, longest {longestRenderMs:0.0} ms, {layouts} layout passes; " +
                $"allocated {bytes / lines} bytes/line ({bytes / 1024 / 1024} MB); GC {GC.CollectionCount(0) - gc0} ({GC.CollectionCount(2) - gc2} gen2), " +
                $"paused {(GC.GetTotalPauseDuration() - pause).TotalMilliseconds:0} ms; live managed memory after it {live / 1024 / 1024} MB"));

            // The triggers did their work: gagged and captured lines, the prompt trigger, the status item.
            var last = tab.Output[tab.Output.EndIndex - 1].Text;
            Assert.DoesNotContain(TransportHarness.Lines(tab), l => l.StartsWith("(Gossip)", StringComparison.Ordinal) || l == "You are thirsty.");
            Assert.StartsWith("(Gossip)", chat.Output[chat.Output.EndIndex - 1].Text);
            Assert.Contains(TransportHarness.Lines(tab), l => l.StartsWith("You whiff your", StringComparison.Ordinal));
            Assert.NotEmpty(last);

            // Generous budgets, catching gross regressions without flaking. Shared CI runners get three times as much: their
            // GC pauses alone (1.6 s over a flood on a Linux runner) push single waits and flushes past the local budgets.
            var slack = string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI")) ? 1 : 3;
            Assert.True(latency.Count >= 5, "input probes must get through during the flood");
            Assert.True(latency.Mean < 20 * slack, $"input waited {latency.Mean:0.0} ms on average");
            Assert.True(latency.Max < 250 * slack, $"input waited {latency.Max:0} ms behind session work");
            Assert.True(MainWindowViewModel.LongestFlushMs < 100 * slack, $"an output flush took {MainWindowViewModel.LongestFlushMs:0} ms");
            Assert.True(elapsed.TotalMilliseconds < lines * 2.0 * slack, $"{lines} lines took {elapsed.TotalMilliseconds:0} ms");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// What a line of scrollback costs: 100 000 lines of the flood (no triggers) kept in the main output. Measured as the
    /// live managed memory the scrollback frees when it is cleared (what the rest of the session holds, a flood's queue
    /// included, is not counted).
    /// </summary>
    [AvaloniaFact]
    public async Task Scrollback_memory_per_line_is_bounded()
    {
        const int lines = 100_000;
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Memory");
        tab.Output.Capacity = lines;
        var before = SettledMemory();
        await Flood(h, tab, Chunks(lines, prompts: false), lines);
        var after = SettledMemory();
        Assert.Equal(lines, tab.Output.Count);
        long chars = 0;
        for (var i = tab.Output.FirstIndex; i < tab.Output.EndIndex; i++) chars += tab.Output[i].Length;
        tab.Output.Clear();
        var cleared = SettledMemory();
        var perLine = (after - cleared) / (double)lines;
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{lines} lines of scrollback: {(after - cleared) / 1024.0 / 1024:0.0} MB, {perLine:0} bytes/line " +
            $"({chars / (double)lines:0.0} chars/line = {2 * chars / (double)lines:0} bytes of UTF-16 text); " +
            $"the session grew by {(after - before) / 1024.0 / 1024:0.0} MB in all"));
        Assert.True(perLine < 768, $"{perLine:0} bytes per scrollback line");
    }

    private static async Task Flood(TransportHarness h, SessionViewModel tab, List<byte[]> chunks, int lines, int from = 0)
    {
        var transport = h.Transport(tab);
        var producer = Task.Run(() =>
        {
            foreach (var chunk in chunks)
            {
                transport.ServerSend(chunk);
                Thread.Sleep(0);
            }
        });
        await WaitWithoutPumping(() => tab.Client!.Client.Statistics.LinesReceived >= from + lines, 120_000);
        await producer;
        await WaitWithoutPumping(() => IsDrained(tab), 30_000);
    }

    /// <summary>The session's queued output has been applied (nothing left to flush).</summary>
    private static bool IsDrained(SessionViewModel tab) => tab.HasNoPendingOutput;

    /// <summary>
    /// Waits while the dispatcher runs its own loop (unlike <see cref="Ui.WaitUntil"/>, which runs every queued job at
    /// once): the flush time slicing and priorities work as in the app.
    /// </summary>
    private static async Task WaitWithoutPumping(Func<bool> condition, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) Assert.Fail("Timed out waiting for the flood to drain.");
            await Task.Delay(5);
        }
    }

    /// <summary>
    /// The bytes of live objects after full, compacting collections: the heap less its free space (GC.GetTotalMemory
    /// counts free space in the heap's regions too, about doubling what a line seems to take).
    /// </summary>
    private static long SettledMemory()
    {
        for (var i = 0; i < 3; i++)
        {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }
        var info = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        return info.HeapSizeBytes - info.FragmentedBytes;
    }

    /// <summary>
    /// From its own thread, posts an Input-priority job ~2 ms after the last ran and records how long each waited for the UI thread:
    /// the worst case is how long a keystroke could be delayed by session work.
    /// </summary>
    private sealed class LatencyProbe
    {
        private readonly List<double> _samples = [];
        private volatile bool _stop;
        private Thread? _thread;

        public static LatencyProbe Start()
        {
            var p = new LatencyProbe();
            var dispatcher = Dispatcher.UIThread;
            p._thread = new Thread(() =>
            {
                using var done = new ManualResetEventSlim();
                while (!p._stop)
                {
                    done.Reset();
                    var posted = Stopwatch.GetTimestamp();
                    dispatcher.Post(() =>
                    {
                        lock (p._samples) p._samples.Add(Stopwatch.GetElapsedTime(posted).TotalMilliseconds);
                        done.Set();
                    }, DispatcherPriority.Input);
                    if (!done.Wait(TimeSpan.FromSeconds(10))) break;
                    // ~2 ms between probes. Not Thread.Sleep: under load macOS lets a 2 ms sleep last 40 ms or more.
                    var resume = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 500;
                    while (Stopwatch.GetTimestamp() < resume && !p._stop) Thread.Yield();
                }
            }) { IsBackground = true, Name = "UI latency probe" };
            p._thread.Start();
            return p;
        }

        public async Task<(double Max, double P99, double Mean, int Count)> StopAsync()
        {
            _stop = true;
            await Task.Run(() => _thread?.Join(TimeSpan.FromSeconds(11)));
            lock (_samples)
            {
                if (_samples.Count == 0) return (0, 0, 0, 0);
                var sorted = _samples.Order().ToList();
                return (sorted[^1], sorted[(int)Math.Min(sorted.Count - 1, Math.Ceiling(sorted.Count * 0.99) - 1)], sorted.Average(), sorted.Count);
            }
        }
    }
}
