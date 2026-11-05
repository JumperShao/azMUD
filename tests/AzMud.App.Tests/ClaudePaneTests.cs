using System.Diagnostics;
using System.Text.Json.Nodes;
using AzMud.App.Claude;
using AzMud.App.Docking;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Core.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// Claude's work kept off the UI thread: the tools answer while the UI thread is busy, and the UI thread's own part (the
/// snapshot, the sandbox's copy) stays short with a large session. (The package editor's Ask Claude and the pane beside
/// the editor: <see cref="PackageEditorToolTests"/>.)
/// </summary>
public class ClaudePaneTests(ITestOutputHelper output)
{
    private static async Task<(TransportHarness Harness, SessionViewModel Tab, FakeClaudeRunner Runner)> StartAsync(Action<Profile>? configure = null)
    {
        var harness = TransportHarness.Create();
        var runner = new FakeClaudeRunner();
        harness.ViewModel.Claude = runner.Integration();
        var tab = await harness.ConnectAsync("Aardwolf", p =>
        {
            p.Root.Add(new ClassFolder { Name = "Food" }).Add(new Alias { Name = "eb", Script = "eat bread" });
            configure?.Invoke(p);
        });
        return (harness, tab, runner);
    }

    [AvaloniaFact]
    public async Task Session_info_tells_Claude_the_mapper_mode_the_lock_and_the_maps_room_types()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.ViewModel.Claude = new FakeClaudeRunner().Integration();
        var kinds = h.Mapper.Map!.Database.RoomKinds.ToList();
        Assert.NotEmpty(kinds);
        var server = new AzMudMcpServer(h.ViewModel.Active!.ClaudeChat.Host.TakeSnapshot(""));
        var info = FakeClaudeRunner.Call(server, "get_session_info", null).Text;
        Assert.Contains("Mapper mode: Follow", info);
        Assert.Contains("Edit map: off", info);
        Assert.Contains("Current room: key", info);
        Assert.Contains("Room types (%roomkind number: name", info);
        Assert.All(kinds, k => Assert.Contains($"  {k.Id}: {k.Name}", info));
    }

    [AvaloniaFact]
    public async Task Claudes_tools_answer_without_the_UI_thread_and_its_part_stays_short_with_a_large_session()
    {
        // A large session: 2000 settings in 40 classes, 1000 lines of coloured output.
        var (harness, tab, _) = await StartAsync(p =>
        {
            for (var c = 0; c < 40; c++)
            {
                var cls = p.Root.Add(new ClassFolder { Name = $"Class{c}" });
                for (var i = 0; i < 50; i++)
                {
                    cls.Add(new Alias { Name = $"a{c}_{i}", Script = $"#IF (@hp < {i}) {{cast heal}} {{say fine {i}}}" });
                    if (i % 10 == 0) cls.Add(new Variable { Name = $"v{c}_{i}", Value = new string('x', 200) });
                }
            }
        });
        await using var _ = harness;
        for (var i = 0; i < 1000; i++)
        {
            var line = new StyledLine($"Line {i}: ");
            line.Runs.Add(new TextRun("the Grey Wolf", new TextStyle(RgbColor.FromHex("#C0C0C0"), RgbColor.Default)));
            tab.Output.Append(line);
        }
        var host = tab.ClaudeChat.Host;

        // The UI thread's part: the snapshot (copies, no formatting).
        var watch = Stopwatch.StartNew();
        var snapshot = host.TakeSnapshot("");
        var snapshotMs = watch.Elapsed.TotalMilliseconds;
        var server = new AzMudMcpServer(snapshot, simulator: host.CreateSimulator());

        // Every reading tool, called while the UI thread is blocked (not pumping): none needs it.
        var calls = Task.Run(() =>
        {
            var times = new List<(string, double)>();
            foreach (var (tool, args) in new[]
                     {
                         ("get_scrollback", """{"lines":1000,"colors":true}"""), ("get_variables", "{}"), ("list_settings", "{}"), ("get_setting", """{"name":"a3_7"}"""),
                         ("get_session_info", "{}"), ("check_script", """{"script":"#IF (@hp < 5) {cast heal}"}"""), ("check_pattern", """{"pattern":"^You are (%w)","test_lines":["You are hungry"]}"""),
                         ("get_reference", """{"search":"trigger"}"""),
                         ("propose_settings", """{"settings":[{"kind":"alias","name":"zz","script":"look","explanation":"Looks."}]}"""),
                     })
            {
                var w = Stopwatch.StartNew();
                var (text, isError) = FakeClaudeRunner.Call(server, tool, JsonNode.Parse(args)!.AsObject());
                Assert.False(isError, tool + ": " + text);
                Assert.False(Dispatcher.UIThread.CheckAccess());
                times.Add((tool, w.Elapsed.TotalMilliseconds));
            }
            return times;
        });
        Assert.True(calls.Wait(TimeSpan.FromSeconds(30)), "the tools needed the UI thread");
        foreach (var (tool, ms) in calls.Result) output.WriteLine($"{tool}: {ms:0.0} ms (bridge thread)");

        // simulate: the sandbox's copy of the settings is made on the UI thread once, when first needed (so pump it).
        var simulate = Task.Run(() => FakeClaudeRunner.Call(server, "simulate", JsonNode.Parse("""{"typed_input":["a1_1"]}""")!.AsObject()));
        await Ui.WaitUntil(() => simulate.IsCompleted, 30_000, "the simulation");
        Assert.Contains("SENT>", simulate.Result.Text);
        output.WriteLine($"snapshot on the UI thread: {snapshotMs:0.0} ms; longest UI-thread part so far: {ClaudeChatViewModel.LongestUiThreadMs:0.0} ms");
        Assert.True(snapshotMs < 250, $"the snapshot took {snapshotMs:0} ms on the UI thread");
        Assert.True(ClaudeChatViewModel.LongestUiThreadMs < 400, $"the UI thread was busy {ClaudeChatViewModel.LongestUiThreadMs:0} ms");
    }
}
