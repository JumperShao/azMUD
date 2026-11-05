using System.Diagnostics;
using System.Text;
using AzMud.App.Output;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Client.Net;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

namespace AzMud.App.Tests;

public class OutputBatchingTests(ITestOutputHelper output)
{
    private static (MainWindowViewModel Vm, FakeMudSession Session) Connect()
    {
        FakeMudSession? session = null;
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => session = new FakeMudSession(p)));
        vm.ConnectTo(new Profile { Name = "fake", Host = "fake.invalid" });
        Ui.Drain();
        return (vm, session!);
    }

    private static List<int> CountAppends(OutputBuffer buffer)
    {
        var appends = new List<int>();
        buffer.Changed += (_, e) =>
        {
            if (e.Change == OutputBufferChange.Appended) appends.Add(e.Count);
        };
        return appends;
    }

    [AvaloniaFact]
    public async Task EventsFromWorkerThread_AreAppliedInOrder_AndBatched()
    {
        var (vm, s) = Connect();
        var appends = CountAppends(vm.Output);
        var start = vm.Output.EndIndex;
        await Task.Run(() =>
        {
            for (var i = 0; i < 1000; i++) s.RaiseLine($"line {i}");
            s.RaisePrompt("<prompt>");
            s.RaiseLine("after prompt");
        });
        await Ui.WaitUntil(() => vm.Output.EndIndex == start + 1001);
        Assert.Equal("line 0", vm.Output[start].Text);
        Assert.Equal("line 999", vm.Output[start + 999].Text);
        Assert.Equal("after prompt", vm.Output[start + 1000].Text);
        Assert.Null(vm.Output.Prompt); // the completed line superseded the prompt
        // Batched: fewer appends than lines. How many depends on how the worker and the UI thread interleave (a slow CI
        // machine flushes more often); the order checks above are the point.
        Assert.True(appends.Count < 1001, $"expected lines to be appended in batches, got {appends.Count} appends");
    }

    [AvaloniaFact]
    public async Task EventsRaisedOnUiThread_KeepOrder_AndBatch()
    {
        var (vm, s) = Connect();
        var appends = CountAppends(vm.Output);
        var start = vm.Output.EndIndex;
        // As with the UI-thread script dispatcher: events are raised synchronously on the UI thread.
        for (var i = 0; i < 500; i++) s.RaiseLine($"a{i}");
        s.RaiseStatus("status 1");
        s.RaiseCleared();
        for (var i = 0; i < 10; i++) s.RaiseLine($"b{i}");
        s.RaisePrompt("<hp>");
        Assert.Equal(start, vm.Output.EndIndex); // nothing applied synchronously: queued for one flush
        await Ui.WaitUntil(() => vm.Output.Prompt is not null);
        Assert.Equal("status 1", vm.StatusText);
        Assert.Equal(10, vm.Output.Count); // cleared after the first 500
        Assert.Equal("b0", vm.Output[vm.Output.FirstIndex].Text);
        Assert.Equal("<hp>", vm.Output.Prompt!.Text);
        // Batched, and the clear splits the batches. A flush that runs out of its time slice (a loaded machine) yields
        // with the rest queued, so the first 500 can come in more than one append.
        Assert.Equal(10, appends[^1]);
        Assert.Equal(500, appends.Take(appends.Count - 1).Sum());
        Assert.True(appends.Count <= 4, $"{appends.Count} appends: not batched");
    }

    [AvaloniaFact]
    public async Task EventsOfAClosedSession_AreDropped()
    {
        FakeMudSession? first = null;
        var sessions = new List<FakeMudSession>();
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p =>
        {
            var s = new FakeMudSession(p);
            sessions.Add(s);
            return s;
        }));
        vm.ConnectTo(new Profile { Name = "one", Host = "a.invalid" });
        first = sessions[0];
        first.RaiseLine("from first");
        vm.ConnectTo(new Profile { Name = "two", Host = "b.invalid" });
        sessions[1].RaiseLine("from second");
        await Ui.WaitUntil(() => vm.Output[vm.Output.EndIndex - 1].Text == "from second");
        Assert.DoesNotContain(Enumerable.Range(0, vm.Output.Count), i => vm.Output[vm.Output.FirstIndex + i].Text == "from first");
    }

    [AvaloniaFact]
    public async Task ConnectionEvents_UpdateState()
    {
        var (vm, s) = Connect();
        s.RaiseConnected();
        s.RaiseEcho(true);
        await Ui.WaitUntil(() => vm.IsConnected && vm.Input.IsPasswordMode);
        s.RaiseDisconnected("bye");
        await Ui.WaitUntil(() => !vm.IsConnected);
        Assert.False(vm.Input.IsPasswordMode);
        Assert.Contains("Disconnected: bye", vm.Output[vm.Output.EndIndex - 1].Text);
    }

    /// <summary>
    /// A flood through a real ClientSession on the UI thread: chunks are posted by a worker (as the network read loop
    /// does) and parsed with <see cref="AzMud.Client.ClientSession.ReceiveData"/> on the UI thread. Input-priority probes
    /// must keep getting through, lines must arrive complete and in order, and the output must be appended in batches.
    /// </summary>
    [AvaloniaFact]
    public async Task Flood_ThroughClientSession_StaysResponsive_AndBatched()
    {
        const int chunks = 400, linesPerChunk = 100, total = chunks * linesPerChunk;
        var transport = new InMemoryTransport();
        var factory = new ClientSessionFactory { TransportFactory = () => transport };
        var vm = Ui.CreateMainViewModel(factory);
        vm.ConnectTo(new Profile { Name = "flood", Host = "flood.invalid" });
        var session = ((ClientMudSession)vm.Session!).Client;
        await Ui.WaitUntil(() => session.IsConnected);
        Ui.Drain();
        var appends = CountAppends(vm.Output);
        var start = vm.Output.EndIndex;

        var payloads = Enumerable.Range(0, chunks).Select(c =>
        {
            var sb = new StringBuilder();
            for (var i = 0; i < linesPerChunk; i++)
                sb.Append($"\e[1;3{i % 7 + 1}mLine {c * linesPerChunk + i:D6}\e[0m the quick brown fox jumps over the lazy dog\r\n");
            return Encoding.UTF8.GetBytes(sb.ToString());
        }).ToList();

        var latencies = new List<double>();
        var stop = false;
        var probe = new Thread(() =>
        {
            using var done = new ManualResetEventSlim();
            while (!Volatile.Read(ref stop))
            {
                done.Reset();
                var t0 = Stopwatch.GetTimestamp();
                Dispatcher.UIThread.Post(() =>
                {
                    lock (latencies) latencies.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                    done.Set();
                }, DispatcherPriority.Input);
                if (!done.Wait(10_000)) break;
                Thread.Sleep(1);
            }
        }) { IsBackground = true };

        var sw = Stopwatch.StartNew();
        probe.Start();
        var producer = Task.Run(() =>
        {
            foreach (var p in payloads)
            {
                session.Post(() => session.ReceiveData(p));
                Thread.Sleep(0);
            }
        });
        await Ui.WaitUntil(() => vm.Output.EndIndex >= start + total, 60_000, "flood lines");
        var elapsed = sw.Elapsed;
        Volatile.Write(ref stop, true);
        probe.Join(5000);
        await producer;

        // Complete and in order (the oldest lines have scrolled out of the 20 000-line scrollback).
        Assert.Equal(start + total, vm.Output.EndIndex);
        for (var i = 0; i < total; i += 997)
            if (vm.Output.Contains(start + i)) Assert.StartsWith($"Line {i:D6}", vm.Output[start + i].Text);
        Assert.StartsWith($"Line {total - 1:D6}", vm.Output[start + total - 1].Text);

        double max, p99, mean;
        lock (latencies)
        {
            var sorted = latencies.OrderBy(x => x).ToList();
            max = sorted[^1];
            p99 = sorted[Math.Max(0, (int)Math.Ceiling(sorted.Count * 0.99) - 1)];
            mean = sorted.Average();
        }
        output.WriteLine($"{total} lines in {elapsed.TotalMilliseconds:0} ms ({total / elapsed.TotalSeconds:0} lines/s), " +
                         $"{appends.Count} appends (avg {appends.Average():0} lines), {latencies.Count} input probes: " +
                         $"max {max:0.0} ms, p99 {p99:0.0} ms, mean {mean:0.00} ms");
        Assert.True(appends.Count <= chunks, $"lines must be appended in batches ({appends.Count} appends for {chunks} chunks)");
        Assert.True(latencies.Count >= 5, "input probes must get through during the flood");
        // The mean is the real responsiveness check; the max only catches gross stalls, because a single GC pause
        // or a busy machine (other test assemblies run in parallel) can add ~100 ms to one probe.
        Assert.True(mean < 30, $"input waited {mean:0.0} ms on average behind session work");
        Assert.True(max < 250, $"input waited {max:0} ms behind session work");
        vm.Dispose();
    }
}
