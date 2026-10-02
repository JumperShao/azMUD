using System.Diagnostics;
using System.Text.Json.Nodes;
using AMud.App.Claude;
using AMud.App.Docking;
using AMud.App.Tests.Support;
using AMud.App.ViewModels;
using AMud.App.Views;
using AMud.Core.Model;
using AMud.Core.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AMud.App.Tests;

/// <summary>
/// The Claude pane docked in the package editor window (where Ask Claude opens it: dock, Auto Hide, float, close, and
/// where it was is remembered for the next editor window), and Claude's work kept off the UI thread: the tools answer
/// while the UI thread is busy, and the UI thread's own part (the snapshot, the sandbox's copy) stays short with a large
/// session.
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

    private static SettingsEditorWindow EditorWindow(SessionViewModel tab, TransportHarness harness)
    {
        tab.ShowSettingsEditorCommand.Execute(null);
        Ui.Drain();
        var window = new SettingsEditorWindow { DataContext = harness.Windows.SettingsEditors[^1], Width = 1300, Height = 800 };
        window.Show();
        Ui.Drain();
        return window;
    }

    private static ClaudeChatView? Pane(Window window) =>
        window.GetVisualDescendants().OfType<ClaudeChatView>().FirstOrDefault(v => v.IsEffectivelyVisible);

    [AvaloniaFact]
    public async Task Ask_Claude_in_the_editor_docks_the_pane_in_the_editor_window_with_the_keyboard_in_it()
    {
        var (harness, tab, _) = await StartAsync();
        await using var _ = harness;
        var window = EditorWindow(tab, harness);
        var editor = (SettingsEditorViewModel)window.DataContext!;
        Assert.Null(window.ClaudeDock); // no dock until Claude is used here: the editor is as it always was

        editor.SelectItem(tab.Session!.Profile.Root.FindClass("Food")!);
        editor.AskClaudeCommand.Execute(null);
        await Ui.WaitUntil(() => Pane(window) is { } pane && ReferenceEquals(window.FocusManager?.GetFocusedElement(), pane.FindControl<TextBox>("InputBox")),
            what: "the pane docked in the editor, its message box focused");
        Assert.Equal(EditorPanePlacement.Right, window.ClaudeDock!.Placement);
        Assert.False(tab.Layout.IsOpen(tab.Layout.Claude)); // not the session window's
        Assert.Equal("Food", tab.ClaudeChat.SelectedClass);
        // The editor's own panels still work (they kept their names and their data context).
        Assert.Same(editor, window.FindControl<TreeView>("Tree")!.DataContext);
        Assert.True(window.FindControl<TreeView>("Tree")!.IsEffectivelyVisible);

        // Auto Hide, bottom, close: and the next editor window opens it where it was.
        window.ClaudeDock.Pin();
        Assert.Equal(EditorPanePlacement.Pinned, window.ClaudeDock.Placement);
        window.ClaudeDock.Present(); // flies out
        window.ClaudeDock.Dock(EditorPanePlacement.Bottom);
        Assert.Equal(EditorPanePlacement.Bottom, window.ClaudeDock.Placement);
        Ui.Drain();
        Assert.NotNull(Pane(window));
        window.Close();
        Assert.StartsWith("Bottom;Bottom;", harness.ViewModel.Preferences.Values[SessionViewModel.EditorClaudePaneKey]);

        var again = new SettingsEditorWindow { DataContext = editor, Width = 1300, Height = 800 };
        again.Show();
        Ui.Drain();
        Assert.Equal(EditorPanePlacement.Bottom, again.ClaudeDock!.Placement);
        again.ClaudeDock.Close();
        Assert.Equal(EditorPanePlacement.Closed, again.ClaudeDock.Placement);
        again.Close();
        Assert.StartsWith("Closed;", harness.ViewModel.Preferences.Values[SessionViewModel.EditorClaudePaneKey]);

        // Closed last time: a new editor window has no dock until Ask Claude.
        var third = new SettingsEditorWindow { DataContext = editor, Width = 1300, Height = 800 };
        third.Show();
        Ui.Drain();
        Assert.Null(third.ClaudeDock);
        third.Close();
    }

    [AvaloniaFact]
    public async Task The_pane_floats_from_the_editor_and_comes_back()
    {
        var (harness, tab, _) = await StartAsync();
        await using var _ = harness;
        var window = EditorWindow(tab, harness);
        ((SettingsEditorViewModel)window.DataContext!).AskClaudeCommand.Execute(null);
        Ui.Drain();
        var dock = window.ClaudeDock!;
        dock.Float();
        Ui.Drain();
        Assert.Equal(EditorPanePlacement.Floating, dock.Placement);
        dock.Present(); // its window comes to the front
        dock.Dock(EditorPanePlacement.Right);
        Ui.Drain();
        Assert.Equal(EditorPanePlacement.Right, dock.Placement);
        Assert.Empty(dock.Root.Windows ?? []);
        window.Close();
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
        var server = new AmudMcpServer(snapshot, simulator: host.CreateSimulator());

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
