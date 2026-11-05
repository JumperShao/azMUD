using System.Text;
using System.Text.Json.Nodes;
using AzMud.App.Claude;
using AzMud.App.Tests.Support;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// The permission model's two halves. The sandbox (<see cref="ClaudeSimulator"/>, the <c>simulate</c> tool) runs settings
/// against pretend MUD lines with the real engines and never touches the live session: not its transport, not its profile.
/// The live gate (<see cref="ClaudeLiveSession"/>, <c>send_to_mud</c> and <c>run_in_session</c>) runs nothing without the
/// user's Allow, every time, and then exactly what was shown, in order.
/// </summary>
public class ClaudeSandboxTests
{
    private static ClaudeContextSnapshot Snapshot(string target = "") => new() { Session = ClaudeSessionInfo.Offline("Test"), TargetClass = target };

    private static Profile LiveProfile()
    {
        var profile = new Profile { Name = "Live", Password = "s3cretpass" };
        var food = profile.Root.Add(new ClassFolder { Name = "Food" });
        food.Add(new Alias { Name = "eb", Script = "get bread bag;eat bread" });
        profile.Root.Add(new Variable { Name = "hp", Value = "10" });
        return profile;
    }

    [Fact]
    public void A_simulation_runs_the_real_engines_and_shows_what_would_be_sent()
    {
        var profile = LiveProfile();
        var server = new AzMudMcpServer(Snapshot("Food"), simulator: new ClaudeSimulator(ClaudeSimulator.CopyForSandbox(profile), secrets: [profile.Password]));
        SimulationResult? shown = null;
        server.SimulationRan += r => shown = r;

        var (text, isError) = FakeClaudeRunner.Call(server, "simulate", JsonNode.Parse("""
            {"settings":[{"kind":"trigger","pattern":"^You are hungry","script":"eb;#VAR hp 99;#ECHO Ate!","explanation":"Eats."}],
             "steps":[{"mud":"You are hungry."},{"type":"say s3cretpass"},{"mud":"The weather is fine."}]}
            """)!.AsObject());
        Assert.False(isError, text);
        Assert.Contains("MUD>   You are hungry.", text);
        Assert.Contains("SENT>  get bread bag", text);     // the session's own alias ran, from the proposed trigger
        Assert.Contains("SENT>  eat bread", text);
        Assert.Contains("SHOWN: Ate!", text);              // #ECHO in the virtual scrollback
        Assert.Contains("SENT>  say " + ScrollbackMasker.Mask, text); // the saved password never shows
        Assert.DoesNotContain("s3cretpass", text);
        Assert.Contains("MUD>   The weather is fine.", text);
        Assert.NotNull(shown); // the chat pane shows it too
        Assert.Contains(shown!.Lines, l => l is { Kind: SimulationLineKind.Sent, Text: "eat bread" });

        // The live profile is untouched: no trigger was added, and the sandbox's #VAR did not reach it.
        Assert.Empty(profile.All<Trigger>());
        Assert.Equal("10", profile.FindVariable("hp")!.Value);
    }

    [Fact]
    public void Without_settings_the_last_accepted_proposal_is_simulated()
    {
        var server = new AzMudMcpServer(Snapshot(), simulator: new ClaudeSimulator(ClaudeSimulator.CopyForSandbox(new Profile { Name = "S" })));
        Assert.False(FakeClaudeRunner.Call(server, "propose_settings", JsonNode.Parse("""
            {"settings":[{"kind":"alias","name":"hi","script":"say hello","explanation":"Hi."}]}
            """)!.AsObject()).IsError);
        var (text, _) = FakeClaudeRunner.Call(server, "simulate", JsonNode.Parse("""{"typed_input":["hi"]}""")!.AsObject());
        Assert.Contains("SENT>  say hello", text);
        Assert.True(FakeClaudeRunner.Call(server, "simulate", new JsonObject()).IsError); // nothing to simulate
        Assert.True(FakeClaudeRunner.Call(server, "simulate", JsonNode.Parse("""{"settings":[{"kind":"alias","explanation":"x"}],"typed_input":["x"]}""")!.AsObject()).IsError);
    }

    [Fact]
    public void Telnet_negotiation_is_not_a_command()
    {
        byte[] bytes = [255, 251, 31, .. Encoding.ASCII.GetBytes("look\r\n"), 255, 250, 31, 0, 80, 0, 24, 255, 240, .. Encoding.ASCII.GetBytes("say a\r\n")];
        Assert.Equal(["look", "say a"], ClaudeSimulator.SentCommands(bytes, Encoding.ASCII));
    }

    [AvaloniaFact]
    public async Task A_simulation_never_writes_to_the_live_transport()
    {
        await using var harness = TransportHarness.Create();
        var tab = await harness.ConnectAsync("Live", p => p.Root.Add(new Alias { Name = "eb", Script = "eat bread" }));
        harness.Transport(tab).ClearWritten();
        var server = new AzMudMcpServer(Snapshot(), simulator: new ClaudeSimulator(ClaudeSimulator.CopyForSandbox(tab.Session!.Profile)));
        var (text, _) = await Task.Run(() => FakeClaudeRunner.Call(server, "simulate", JsonNode.Parse("""{"typed_input":["eb","look"]}""")!.AsObject()));
        Assert.Contains("SENT>  eat bread", text);
        Assert.Contains("SENT>  look", text);
        Ui.Drain();
        Assert.Empty(harness.Transport(tab).Written);
    }

    // ------------------------------------------------------------------ the live gate

    /// <summary>A live session that records what it was asked to do.</summary>
    private sealed class RecordingHost : ILiveSessionHost
    {
        public bool IsConnected { get; set; } = true;
        public bool IsPasswordMode { get; set; }
        public List<LiveAction> Executed { get; } = [];

        public (LiveAction? Action, string? Error) Resolve(LiveActionRequest request) => request.Kind switch
        {
            LiveActionKind.Alias when request.Text != "eb" => (null, $"There is no enabled alias \"{request.Text}\"."),
            LiveActionKind.Alias => (new LiveAction(LiveActionKind.Alias, "Run the alias eb", "eb", "eat bread"), null),
            _ => (new LiveAction(request.Kind, request.Kind.ToString(), request.Text, null, request.Lua), null),
        };

        /// <summary>What the pretend MUD answers to each command sent while a probe's tap is on (null: nothing).</summary>
        public Func<string, IEnumerable<(string Line, bool Prompt)>>? Replies { get; set; } =
            command => [("You eat the bread.", false), ("<100hp> ", true)];

        /// <summary>Taps put on and still on (a probe must leave none).</summary>
        public int Taps { get; private set; }

        public int ActiveTaps { get; private set; }

        private Action<AzMud.Client.ObservedLine>? _onLine;

        public Action? OnDisconnected { get; private set; }

        public void Execute(LiveAction action)
        {
            Executed.Add(action);
            if (_onLine is { } onLine && Replies?.Invoke(action.Command) is { } replies)
                foreach (var (line, prompt) in replies) onLine(new AzMud.Client.ObservedLine(new AzMud.Core.Text.StyledLine(line), prompt, false));
        }

        public ILiveLineTap? Tap(Action<AzMud.Client.ObservedLine> onLine, Action onDisconnected)
        {
            Taps++;
            ActiveTaps++;
            _onLine = onLine;
            OnDisconnected = onDisconnected;
            return new FakeTap(this);
        }

        /// <summary>A line from the pretend MUD, now (as the session's thread would report it).</summary>
        public void MudSends(string line, bool prompt = false) =>
            _onLine?.Invoke(new AzMud.Client.ObservedLine(new AzMud.Core.Text.StyledLine(line), prompt, false));

        private sealed class FakeTap(RecordingHost host) : ILiveLineTap
        {
            private bool _disposed;

            public IReadOnlyList<ClaudeScrollbackLine> Mask(IReadOnlyList<(AzMud.Core.Text.StyledLine Line, bool PasswordMode)> lines) =>
                ScrollbackMasker.Prepare(lines, ["s3cretpass"], _ => null, maxLines: int.MaxValue);

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                host.ActiveTaps--;
                host._onLine = null;
                host.OnDisconnected = null;
            }
        }

        public ILiveCapture Capture() => new FixedCapture();

        private sealed class FixedCapture : ILiveCapture
        {
            public IReadOnlyList<string> Lines => ["You eat the bread."];
            public void Dispose() { }
        }
    }

    /// <summary>The user: answers every request the same way, and remembers what was asked.</summary>
    private sealed class FakeUser(bool allow) : ILiveConfirmation
    {
        public List<LiveRequest> Asked { get; } = [];

        public Task<bool> ConfirmAsync(LiveRequest request, CancellationToken cancellationToken)
        {
            Asked.Add(request);
            return Task.FromResult(allow);
        }
    }

    private static (AzMudMcpServer Server, RecordingHost Host, FakeUser User) Live(bool allow)
    {
        var host = new RecordingHost();
        var user = new FakeUser(allow);
        var live = new ClaudeLiveSession(host, user, a =>
        {
            a();
            return Task.CompletedTask;
        });
        return (new AzMudMcpServer(Snapshot(), simulator: new ClaudeSimulator(new Profile { Name = "S" }), live: live), host, user);
    }

    private static readonly string SendArgs = """{"commands":["look","say hi"],"reason":"to see the room","wait_ms":1}""";

    [Fact]
    public void Denied_nothing_is_sent_and_Claude_is_told()
    {
        var (server, host, user) = Live(allow: false);
        var (text, isError) = FakeClaudeRunner.Call(server, "send_to_mud", JsonNode.Parse(SendArgs)!.AsObject());
        Assert.True(isError);
        Assert.Contains("The user denied this. Nothing was sent", text);
        Assert.Empty(host.Executed);
        // The user saw exactly the commands and the reason.
        var asked = Assert.Single(user.Asked);
        Assert.Equal(["look", "say hi"], asked.Actions.Select(a => a.Command));
        Assert.Equal("to see the room", asked.Reason);
    }

    [Fact]
    public void Allowed_exactly_the_listed_commands_run_in_order_and_the_output_comes_back()
    {
        var (server, host, user) = Live(allow: true);
        var (text, isError) = FakeClaudeRunner.Call(server, "send_to_mud", JsonNode.Parse(SendArgs)!.AsObject());
        Assert.False(isError, text);
        Assert.Equal([(LiveActionKind.Send, "look"), (LiveActionKind.Send, "say hi")], host.Executed.Select(a => (a.Kind, a.Command)));
        Assert.Contains("You eat the bread.", text);
        Assert.Single(user.Asked);

        // Each request is asked again: there is no "always allow".
        FakeClaudeRunner.Call(server, "run_in_session", JsonNode.Parse("""{"actions":[{"type":"alias","name":"eb"},{"type":"script","text":"#VAR hp 1"}],"reason":"test","wait_ms":1}""")!.AsObject());
        Assert.Equal(2, user.Asked.Count);
        Assert.Equal(["look", "say hi", "eb", "#VAR hp 1"], host.Executed.Select(a => a.Command));
        Assert.Equal("eat bread", user.Asked[1].Actions[0].Script); // the alias's script was shown
    }

    [Fact]
    public void Not_connected_password_mode_and_unknown_settings_are_refused_without_asking()
    {
        var (server, host, user) = Live(allow: true);
        host.IsConnected = false;
        Assert.Contains("not connected", FakeClaudeRunner.Call(server, "send_to_mud", JsonNode.Parse(SendArgs)!.AsObject()).Text);
        host.IsConnected = true;
        host.IsPasswordMode = true;
        Assert.Contains("asking for a password", FakeClaudeRunner.Call(server, "send_to_mud", JsonNode.Parse(SendArgs)!.AsObject()).Text);
        host.IsPasswordMode = false;
        Assert.Contains("no enabled alias \"heal\"", FakeClaudeRunner.Call(server, "run_in_session", JsonNode.Parse("""{"actions":[{"type":"alias","name":"heal"}],"reason":"x"}""")!.AsObject()).Text);
        Assert.Contains("type must be", FakeClaudeRunner.Call(server, "run_in_session", JsonNode.Parse("""{"actions":[{"type":"shell","text":"rm"}],"reason":"x"}""")!.AsObject()).Text);
        Assert.Empty(user.Asked);
        Assert.Empty(host.Executed);
    }

    /// <summary>Plausible arguments for every tool, so a sweep can call each one.</summary>
    private static readonly Dictionary<string, string> ToolArguments = new()
    {
        ["get_reference"] = """{"topic":"#SEND"}""",
        ["get_session_info"] = "{}",
        ["get_scrollback"] = "{}",
        ["get_variables"] = "{}",
        ["search_settings"] = """{"query":"look"}""",
        ["list_settings"] = "{}",
        ["get_setting"] = """{"name":"eb"}""",
        ["check_script"] = """{"script":"#SEND look"}""",
        ["check_pattern"] = """{"pattern":"look","test_lines":["look"]}""",
        ["simulate"] = """{"settings":[{"kind":"alias","name":"x","script":"#SEND look;#RAISEEVENT boom","explanation":"x"}],"typed_input":["x"]}""",
        ["send_to_mud"] = """{"commands":["look"],"reason":"x","wait_ms":1}""",
        ["run_in_session"] = """{"actions":[{"type":"input","text":"look"},{"type":"macro","name":"F1"},{"type":"button","name":"Go"},{"type":"menu","name":"M"},{"type":"event","name":"onX"},{"type":"function","name":"f"},{"type":"script","text":"look"}],"reason":"x","wait_ms":1}""",
        ["probe"] = """{"commands":["eq"],"watch":[{"name":"w","pattern":"bread"}],"reason":"x","timeout_ms":300}""",
        ["get_probe_results"] = """{"id":"p1"}""",
        ["propose_settings"] = """{"settings":[{"kind":"alias","name":"x","script":"#SEND look","explanation":"x"}]}""",
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_tool_that_acts_on_the_live_session_goes_through_the_user_and_no_other_does(bool allow)
    {
        Assert.Equal(AzMudMcpServer.ToolNames.Order(), ToolArguments.Keys.Order()); // a new tool must join this sweep
        var (server, host, user) = Live(allow);
        foreach (var tool in AzMudMcpServer.ToolNames)
        {
            var asked = user.Asked.Count;
            var executed = host.Executed.Count;
            FakeClaudeRunner.Call(server, tool, JsonNode.Parse(ToolArguments[tool])!.AsObject());
            var live = AzMudMcpServer.LiveToolNames.Contains(tool);
            Assert.Equal(asked + (live ? 1 : 0), user.Asked.Count);
            // Something ran in the live session only after the user was asked, and only when they allowed it.
            Assert.Equal(live && allow, host.Executed.Count > executed);
            if (live && allow) Assert.Equal(user.Asked[^1].Actions, host.Executed.Skip(executed));
        }
        Assert.Equal(0, host.ActiveTaps); // a probe leaves no watcher behind
    }

    // ------------------------------------------------------------------ probes

    private static (string Text, bool IsError) Call(AzMudMcpServer server, string tool, string arguments) =>
        FakeClaudeRunner.Call(server, tool, JsonNode.Parse(arguments)!.AsObject());

    private const string GearProbe = """
        {"commands":["eq","score"],"reason":"to see your gear",
         "watch":[{"name":"worn","pattern":"^<worn on (%w)> (*)$"},
                  {"name":"gold","pattern":"You have (%d) gold","capture":"first"},
                  {"name":"stats","pattern":"^Str: (?<str>\\d+) Dex: (?<dex>\\d+)","pattern_type":"regex","capture":"values"}]}
        """;

    private static IEnumerable<(string, bool)> GearReplies(string command) => command switch
    {
        "eq" => [("You are using:", false), ("<worn on head> a shiny helmet", false), ("<worn on feet> old boots", false), ("<100hp> ", true)],
        "score" => [("You have 120 gold coins.", false), ("You have 5 gold in the bank.", false), ("Str: 18 Dex: 12", false), ("<100hp> ", true)],
        _ => [],
    };

    [Fact]
    public void A_denied_probe_sends_nothing_and_installs_no_watcher()
    {
        var (server, host, user) = Live(allow: false);
        var (text, isError) = Call(server, "probe", GearProbe);
        Assert.True(isError);
        Assert.Contains("denied this probe", text);
        Assert.Empty(host.Executed);
        Assert.Equal(0, host.Taps);
        // One card for the whole probe: the commands, the watchers, when it stops.
        var asked = Assert.Single(user.Asked);
        Assert.Equal(["eq", "score"], asked.Actions.Select(a => a.Command));
        Assert.Equal(LiveActionKind.Send, asked.Actions[0].Kind); // as send_to_mud: as they are
        Assert.NotNull(asked.Probe);
        Assert.Equal(["worn", "gold", "stats"], asked.Probe!.Watchers.Select(w => w.Name));
        Assert.Contains("prompt after the last of the 2 commands", asked.Probe.Until);
        Assert.Equal("to see your gear", asked.Reason);
        // The card says it all under one Allow.
        var card = new AzMud.App.ViewModels.ChatConfirmationViewModel(asked);
        Assert.True(card.IsProbe);
        Assert.Equal(6, card.Actions.Count); // 2 commands, 3 watchers, the stop
        Assert.Contains("temporary", card.Notice);
        Assert.Contains("removed afterwards", card.Notice);
    }

    [Fact]
    public void An_allowed_probe_waits_for_the_reply_and_returns_each_watchers_captures()
    {
        var (server, host, user) = Live(allow: true);
        host.Replies = GearReplies;
        var (text, isError) = Call(server, "probe", GearProbe);
        Assert.False(isError, text);
        Assert.Single(user.Asked);
        Assert.Equal(["eq", "score"], host.Executed.Select(a => a.Command));
        Assert.Contains("Probe p1", text);
        Assert.Contains("Stopped: the MUD's prompt after the last command", text);
        Assert.Contains("Lines seen: 8 (2 prompts)", text);
        Assert.Contains("Watcher \"worn\"", text);
        Assert.Contains("#2: <worn on head> a shiny helmet  → %1=\"head\" %2=\"a shiny helmet\"", text);
        Assert.Contains("%1=\"feet\" %2=\"old boots\"", text);
        Assert.Contains("Watcher \"gold\" (first", text);
        Assert.Contains("1 match\n", text.ReplaceLineEndings("\n"));
        Assert.Contains("%1=\"120\"", text);
        Assert.DoesNotContain("%1=\"5\"", text); // first: only the first
        Assert.Contains("#7: %1=\"18\" %2=\"12\" str=\"18\" dex=\"12\"", text); // values: the captures only
        Assert.Equal(0, host.ActiveTaps);

        // Kept in the conversation: read again without sending, page by page.
        var again = Call(server, "get_probe_results", """{"id":"p1","watcher":"worn","include_lines":true}""");
        Assert.False(again.IsError);
        Assert.Contains("old boots", again.Text);
        Assert.DoesNotContain("Watcher \"gold\"", again.Text);
        Assert.Contains("   8> <100hp>", again.Text);
        Assert.Contains("more", Call(server, "get_probe_results", """{"id":"p1","include_lines":true,"limit":3}""").Text);
        Assert.Equal(2, host.Executed.Count); // nothing more sent
        Assert.True(Call(server, "get_probe_results", """{"id":"p9"}""").IsError);

        // Another conversation (another store) does not see it.
        var other = new AzMudMcpServer(Snapshot(), live: new ClaudeLiveSession(host, user, a => { a(); return Task.CompletedTask; }), probes: new ClaudeProbeStore());
        Assert.Contains("no probe results", Call(other, "get_probe_results", """{"id":"p1"}""").Text);
    }

    [Fact]
    public void A_probe_stops_at_its_timeout_its_line_cap_its_pattern_or_quiet_and_on_a_disconnect()
    {
        var (server, host, _) = Live(allow: true);

        // No prompt comes: the timeout (and Claude is told what to try).
        host.Replies = _ => [("You see nothing special.", false)];
        var started = DateTime.UtcNow;
        var timedOut = Call(server, "probe", """{"commands":["look"],"reason":"x","timeout_ms":300}""").Text;
        Assert.Contains("timed out after 0.3 s", timedOut);
        Assert.Contains("quiet:", timedOut);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));

        // A flood: max_lines.
        host.Replies = _ => Enumerable.Range(0, 50).Select(i => ($"line {i}", false));
        var capped = Call(server, "probe", """{"commands":["spam"],"reason":"x","max_lines":10,"include_lines":true}""").Text;
        Assert.Contains("max_lines (10) reached", capped);
        Assert.Contains("Lines seen: 10", capped);
        Assert.DoesNotContain("line 10", capped);

        // A pattern ends it.
        host.Replies = _ => [("a", false), ("END OF LIST", false), ("after", false)];
        var pattern = Call(server, "probe", """{"commands":["list"],"reason":"x","until":"^END OF"}""").Text;
        Assert.Contains("a line matched the stop pattern", pattern);
        Assert.Contains("Lines seen: 2", pattern);

        // Quiet.
        host.Replies = _ => [("one", false)];
        Assert.Contains("the MUD went quiet", Call(server, "probe", """{"commands":["x"],"reason":"x","until":"quiet:150"}""").Text);

        // A disconnect while waiting.
        host.Replies = _ =>
        {
            host.OnDisconnected!();
            return [];
        };
        Assert.Contains("the session disconnected", Call(server, "probe", """{"commands":["quit"],"reason":"x"}""").Text);
        Assert.Equal(0, host.ActiveTaps);

        // Wrong arguments: nothing asked.
        var bad = Call(server, "probe", """{"commands":[],"watch":[{"name":"x","pattern":"([a-","pattern_type":"regex"}],"reason":"x"}""");
        Assert.True(bad.IsError);
        Assert.Contains("at least one command", bad.Text);
        Assert.Contains("does not compile", bad.Text);
    }

    [Fact]
    public void A_cancelled_run_ends_the_probe_and_removes_its_watcher()
    {
        var host = new RecordingHost { Replies = null };
        using var cancel = new CancellationTokenSource();
        var live = new ClaudeLiveSession(host, new FakeUser(allow: true), a => { a(); return Task.CompletedTask; });
        var server = new AzMudMcpServer(Snapshot(), live: live, cancellation: cancel.Token);
        cancel.CancelAfter(200);
        var text = Call(server, "probe", """{"commands":["look"],"reason":"x","timeout_ms":20000}""").Text;
        Assert.Contains("the run was cancelled", text);
        Assert.Equal(0, host.ActiveTaps);
    }

    [Fact]
    public void Simulate_runs_a_probes_watchers_over_the_lines_given()
    {
        var server = new AzMudMcpServer(Snapshot(), simulator: new ClaudeSimulator(LiveProfile()));
        var (text, isError) = Call(server, "simulate", """
            {"mud_lines":["<worn on head> a shiny helmet","You are hungry."],"watch":[{"name":"worn","pattern":"^<worn on (%w)> (*)$"}]}
            """);
        Assert.False(isError, text);
        Assert.Contains("Watcher \"worn\" (lines): 1 match", text);
        Assert.Contains("%1=\"head\" %2=\"a shiny helmet\"", text);
        Assert.True(Call(server, "simulate", """{"mud_lines":["x"],"watch":[{"pattern":"([a-","pattern_type":"regex"}]}""").IsError);
    }
}
