using System.Text;
using System.Text.Json.Nodes;
using AMud.App.Claude;
using AMud.App.Tests.Support;
using AMud.Core.Model;
using Avalonia.Headless.XUnit;

namespace AMud.App.Tests;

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
        var server = new AmudMcpServer(Snapshot("Food"), simulator: new ClaudeSimulator(ClaudeSimulator.CopyForSandbox(profile), secrets: [profile.Password]));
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
        var server = new AmudMcpServer(Snapshot(), simulator: new ClaudeSimulator(ClaudeSimulator.CopyForSandbox(new Profile { Name = "S" })));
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
        var server = new AmudMcpServer(Snapshot(), simulator: new ClaudeSimulator(ClaudeSimulator.CopyForSandbox(tab.Session!.Profile)));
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

        public void Execute(LiveAction action) => Executed.Add(action);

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

    private static (AmudMcpServer Server, RecordingHost Host, FakeUser User) Live(bool allow)
    {
        var host = new RecordingHost();
        var user = new FakeUser(allow);
        var live = new ClaudeLiveSession(host, user, a =>
        {
            a();
            return Task.CompletedTask;
        });
        return (new AmudMcpServer(Snapshot(), simulator: new ClaudeSimulator(new Profile { Name = "S" }), live: live), host, user);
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
        ["list_settings"] = "{}",
        ["get_setting"] = """{"name":"eb"}""",
        ["check_script"] = """{"script":"#SEND look"}""",
        ["check_pattern"] = """{"pattern":"look","test_lines":["look"]}""",
        ["simulate"] = """{"settings":[{"kind":"alias","name":"x","script":"#SEND look;#RAISEEVENT boom","explanation":"x"}],"typed_input":["x"]}""",
        ["send_to_mud"] = """{"commands":["look"],"reason":"x","wait_ms":1}""",
        ["run_in_session"] = """{"actions":[{"type":"input","text":"look"},{"type":"macro","name":"F1"},{"type":"button","name":"Go"},{"type":"menu","name":"M"},{"type":"event","name":"onX"},{"type":"function","name":"f"},{"type":"script","text":"look"}],"reason":"x","wait_ms":1}""",
        ["propose_settings"] = """{"settings":[{"kind":"alias","name":"x","script":"#SEND look","explanation":"x"}]}""",
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_tool_that_acts_on_the_live_session_goes_through_the_user_and_no_other_does(bool allow)
    {
        Assert.Equal(AmudMcpServer.ToolNames.Order(), ToolArguments.Keys.Order()); // a new tool must join this sweep
        var (server, host, user) = Live(allow);
        foreach (var tool in AmudMcpServer.ToolNames)
        {
            var asked = user.Asked.Count;
            var executed = host.Executed.Count;
            FakeClaudeRunner.Call(server, tool, JsonNode.Parse(ToolArguments[tool])!.AsObject());
            var live = AmudMcpServer.LiveToolNames.Contains(tool);
            Assert.Equal(asked + (live ? 1 : 0), user.Asked.Count);
            // Something ran in the live session only after the user was asked, and only when they allowed it.
            Assert.Equal(live && allow, host.Executed.Count > executed);
            if (live && allow) Assert.Equal(user.Asked[^1].Actions, host.Executed.Skip(executed));
        }
    }
}
