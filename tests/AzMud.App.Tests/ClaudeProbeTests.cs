using System.Text.Json.Nodes;
using AzMud.App.Claude;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Client;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// Claude's <c>probe</c> in a real session (the loopback transport, a fake Claude): one Allow covers the commands and the
/// temporary watchers; Deny sends and installs nothing; the tool waits for the MUD's reply (to the prompt) and returns
/// what the watchers caught; afterwards no watcher is left on the session and the settings are as they were; the
/// user's triggers still fire, gag and substitute; Cancel and a disconnect end the probe and remove its watcher; results
/// stay in their conversation only; proposals are unaffected.
/// </summary>
public class ClaudeProbeTests
{
    private static readonly byte[] GoAhead = [255, 249]; // IAC GA: the prompt

    private sealed class Rig : IAsyncDisposable
    {
        private Rig(TransportHarness harness, SessionViewModel tab, FakeClaudeRunner runner)
        {
            Harness = harness;
            Tab = tab;
            Runner = runner;
        }

        public TransportHarness Harness { get; }
        public SessionViewModel Tab { get; }
        public FakeClaudeRunner Runner { get; }
        public ClaudeChatViewModel Chat => Tab.ClaudeChat;
        public Profile Profile => Tab.Session!.Profile;
        public ClientSession Client => Tab.Client!.Client;
        public string Sent => Harness.Sent(Tab);
        public List<string> Answers { get; } = [];

        public static async Task<Rig> StartAsync()
        {
            var harness = TransportHarness.Create();
            var runner = new FakeClaudeRunner();
            harness.ViewModel.Claude = runner.Integration();
            var tab = await harness.ConnectAsync("Aardwolf", p =>
            {
                var gear = p.Root.Add(new ClassFolder { Name = "Gear" });
                gear.Add(new Trigger { Pattern = "^You are using:", Script = "#SUB {You wear:}" });
                gear.Add(new Trigger { Pattern = "^<worn on feet>", Script = "#GAG" });
                gear.Add(new Trigger { Pattern = "^<worn on head>", Script = "#ADD hits 1" });
                gear.Add(new Variable { Name = "hits", Value = "0" });
            });
            harness.Transport(tab).ClearWritten();
            Ui.Drain();
            return new Rig(harness, tab, runner);
        }

        /// <summary>The next turn calls <paramref name="tool"/> with <paramref name="arguments"/> and keeps azMUD's answer.</summary>
        public void Next(string tool, string arguments) =>
            Runner.Turn = (request, _, _) =>
            {
                var (text, _) = FakeClaudeRunner.Call(request.Server, tool, JsonNode.Parse(arguments)!.AsObject());
                lock (Answers) Answers.Add(text);
                return Task.FromResult(new ClaudeRunResult(true, "done", null));
            };

        public async Task<ChatConfirmationViewModel> CardAsync()
        {
            await Ui.WaitUntil(() => Chat.Items.OfType<ChatConfirmationViewModel>().Any(c => c.IsPending), what: "the probe's card");
            return Chat.Items.OfType<ChatConfirmationViewModel>().Last();
        }

        public string LastAnswer
        {
            get
            {
                lock (Answers) return Answers[^1];
            }
        }

        public async ValueTask DisposeAsync() => await Harness.DisposeAsync();
    }

    private const string GearProbe = """
        {"commands":["eq"],"reason":"to see what you wear",
         "watch":[{"name":"worn","pattern":"^<worn on (%w)> (*)$"},{"name":"header","pattern":"^You are using:","capture":"first"}]}
        """;

    /// <summary>The settings tree as text: what a probe must leave as it was.</summary>
    private static string Tree(Profile profile) =>
        string.Join("\n", profile.Root.Descendants().Select(i => $"{i.Kind} {i.Name} {(i as Trigger)?.Pattern} {(i as Variable)?.Value}"));

    [AvaloniaFact]
    public async Task Denied_nothing_is_sent_and_no_watcher_is_installed()
    {
        await using var rig = await Rig.StartAsync();
        var before = Tree(rig.Profile);
        rig.Next("probe", GearProbe);
        var turn = rig.Chat.SendAsync("what am I wearing?");
        var card = await rig.CardAsync();
        Assert.True(card.IsProbe);
        Assert.Contains("read the MUD's reply", card.Heading);
        Assert.Equal("eq", card.Actions[0].Command);
        Assert.Contains(card.Actions, a => a.Command == "^<worn on (%w)> (*)$" && a.Description.Contains("temporary", StringComparison.Ordinal));
        Assert.Contains("removed afterwards", card.Notice);
        Assert.Equal(0, rig.Client.LineObserverCount); // nothing until Allow
        await Task.Delay(200);
        Ui.Drain();
        Assert.False(turn.IsCompleted);
        Assert.Equal("", rig.Sent);

        card.DenyCommand.Execute(null);
        await turn;
        Assert.Contains("denied this probe", rig.LastAnswer);
        Assert.Equal("", rig.Sent);
        Assert.Equal(0, rig.Client.LineObserverCount);
        Assert.Equal(before, Tree(rig.Profile));
        Assert.Contains("nothing was sent or watched", card.Outcome);
    }

    [AvaloniaFact]
    public async Task Allowed_it_waits_for_the_reply_returns_the_captures_and_leaves_nothing_behind()
    {
        await using var rig = await Rig.StartAsync();
        var before = Tree(rig.Profile);
        var events = new List<string>();
        rig.Client.EventRaised += (_, e) => events.Add(e.Name);
        rig.Next("probe", GearProbe);
        var turn = rig.Chat.SendAsync("what am I wearing?");
        (await rig.CardAsync()).AllowCommand.Execute(null);
        await rig.Harness.WaitSent(rig.Tab, "eq\r\n");
        Assert.Equal(1, rig.Client.LineObserverCount); // the probe's watcher, while it reads
        await Task.Delay(100);
        Assert.False(turn.IsCompleted); // the reply has not come yet: it waits

        rig.Harness.ServerSend(rig.Tab, "You are using:\r\n<worn on head> a shiny helmet\r\n<worn on feet> old boots\r\n");
        rig.Harness.ServerSend(rig.Tab, "<100hp> ");
        rig.Harness.ServerSend(rig.Tab, GoAhead);
        await turn;

        var answer = rig.LastAnswer;
        Assert.Contains("Stopped: the MUD's prompt after the last command", answer);
        Assert.Contains("%1=\"head\" %2=\"a shiny helmet\"", answer);
        Assert.Contains("%1=\"feet\" %2=\"old boots\"", answer); // gagged by the user's trigger: the probe still sees it
        Assert.Contains("#1: You are using:", answer); // as the MUD sent it, before the user's #SUB

        // Nothing left behind: no watcher, no setting, nothing saved; the user's triggers worked as always.
        Assert.Equal(0, rig.Client.LineObserverCount);
        Assert.Equal("1", rig.Profile.FindVariable("hits")!.Value); // fired once, by the user's trigger
        Assert.Equal(before.Replace("hits  0", "hits  1", StringComparison.Ordinal), Tree(rig.Profile));
        var shown = TransportHarness.Lines(rig.Tab);
        Assert.Contains("You wear:", shown); // the user's #SUB
        Assert.DoesNotContain(shown, l => l.Contains("old boots", StringComparison.Ordinal)); // the user's #GAG
        Assert.DoesNotContain(events, e => e.Contains("probe", StringComparison.OrdinalIgnoreCase) || e.StartsWith("onTrigger", StringComparison.Ordinal));

        // The results stay in this conversation: the next turn reads them again without sending anything.
        rig.Harness.Transport(rig.Tab).ClearWritten();
        rig.Next("get_probe_results", """{"id":"p1","include_lines":true}""");
        await rig.Chat.SendAsync("show me the lines");
        Assert.Contains("old boots", rig.LastAnswer);
        Assert.Contains("> <100hp>", rig.LastAnswer);
        Assert.Equal("", rig.Sent);

        // A new conversation does not see them.
        rig.Chat.NewChatCommand.Execute(null);
        await rig.Chat.SendAsync("and now?");
        Assert.Contains("no probe results", rig.LastAnswer);
    }

    [AvaloniaFact]
    public async Task Without_a_prompt_it_times_out_and_the_line_cap_holds()
    {
        await using var rig = await Rig.StartAsync();
        rig.Next("probe", """{"commands":["look"],"reason":"x","timeout_ms":600,"max_lines":3,"watch":[{"pattern":"^line"}]}""");
        var turn = rig.Chat.SendAsync("look");
        (await rig.CardAsync()).AllowCommand.Execute(null);
        await rig.Harness.WaitSent(rig.Tab, "look\r\n");
        rig.Harness.ServerSend(rig.Tab, "line 1\r\n");
        await turn;
        Assert.Contains("timed out after 0.6 s", rig.LastAnswer);
        Assert.Equal(0, rig.Client.LineObserverCount);

        rig.Next("probe", """{"commands":["look"],"reason":"x","max_lines":3,"watch":[{"pattern":"^line"}]}""");
        turn = rig.Chat.SendAsync("again");
        (await rig.CardAsync()).AllowCommand.Execute(null);
        await rig.Harness.WaitSent(rig.Tab, "look\r\nlook\r\n");
        rig.Harness.ServerSend(rig.Tab, string.Concat(Enumerable.Range(1, 10).Select(i => $"line {i}\r\n")));
        await turn;
        Assert.Contains("max_lines (3) reached", rig.LastAnswer);
        Assert.Contains("3 matches", rig.LastAnswer);
        Assert.Equal(0, rig.Client.LineObserverCount);
    }

    [AvaloniaFact]
    public async Task Cancel_and_a_disconnect_end_the_probe_and_remove_its_watcher()
    {
        await using var rig = await Rig.StartAsync();
        rig.Next("probe", """{"commands":["eq"],"reason":"x","timeout_ms":20000,"watch":[{"pattern":"worn"}]}""");
        var turn = rig.Chat.SendAsync("eq");
        (await rig.CardAsync()).AllowCommand.Execute(null);
        await rig.Harness.WaitSent(rig.Tab, "eq\r\n");
        Assert.Equal(1, rig.Client.LineObserverCount);
        rig.Chat.CancelCommand.Execute(null);
        await turn;
        await Ui.WaitUntil(() => rig.Client.LineObserverCount == 0, what: "the watcher removed after Cancel");

        rig.Next("probe", """{"commands":["eq"],"reason":"x","timeout_ms":20000,"watch":[{"pattern":"worn"}]}""");
        turn = rig.Chat.SendAsync("eq again");
        (await rig.CardAsync()).AllowCommand.Execute(null);
        await rig.Harness.WaitSent(rig.Tab, "eq\r\neq\r\n");
        rig.Harness.ServerSend(rig.Tab, "<worn on head> a hat\r\n");
        rig.Harness.Transport(rig.Tab).ServerClose();
        await turn;
        Assert.Contains("the session disconnected", rig.LastAnswer);
        Assert.Contains("a hat", rig.LastAnswer); // what came before the disconnect
        Assert.Equal(0, rig.Client.LineObserverCount);
    }

    [AvaloniaFact]
    public async Task A_proposal_after_a_probe_is_a_proposal_as_ever_and_the_probe_added_no_setting()
    {
        await using var rig = await Rig.StartAsync();
        var triggers = rig.Profile.All<Trigger>().Count();
        rig.Runner.Turn = (request, _, _) =>
        {
            FakeClaudeRunner.Call(request.Server, "probe", JsonNode.Parse(GearProbe)!.AsObject());
            var (text, isError) = FakeClaudeRunner.Call(request.Server, "propose_settings", JsonNode.Parse("""
                {"settings":[{"kind":"trigger","pattern":"^<worn on (%w)> (*)$","script":"#VAR {worn.%1} {%2}","class":"Gear","explanation":"Keeps your gear."}]}
                """)!.AsObject());
            Assert.False(isError, text);
            return Task.FromResult(new ClaudeRunResult(true, "done", null));
        };
        var turn = rig.Chat.SendAsync("track my gear");
        (await rig.CardAsync()).AllowCommand.Execute(null);
        await rig.Harness.WaitSent(rig.Tab, "eq\r\n");
        rig.Harness.ServerSend(rig.Tab, "<worn on head> a hat\r\n<100hp> ");
        rig.Harness.ServerSend(rig.Tab, GoAhead);
        await turn;
        var card = Assert.Single(rig.Chat.Items.OfType<ChatProposalViewModel>());
        Assert.Single(card.Settings);
        Assert.Equal(triggers, rig.Profile.All<Trigger>().Count()); // nothing until Apply, and the probe made nothing
        Assert.Equal(0, rig.Client.LineObserverCount);
    }
}
