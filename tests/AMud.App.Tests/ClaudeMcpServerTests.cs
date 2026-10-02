using System.Text.Json.Nodes;
using AMud.App.Claude;
using AMud.App.Tests.Support;
using AMud.Core.Model;
using AMud.Core.Text;

namespace AMud.App.Tests;

/// <summary>
/// aMUD's MCP server for Claude (<see cref="AmudMcpServer"/>), fed JSON-RPC as Claude Code sends it: the handshake, the
/// tool list, and each tool's answer: the reference, the session, the scrollback (capped, passwords masked), the variables
/// (capped, secrets hidden), the settings, the real script and pattern checks, and propose_settings with its validation.
/// </summary>
public class ClaudeMcpServerTests
{
    private static ClaudeContextSnapshot Snapshot(IReadOnlyList<ClaudeScrollbackLine>? scrollback = null, IReadOnlyList<ClaudeVariableInfo>? variables = null,
        IReadOnlyList<ClaudeSettingInfo>? settings = null) => new()
    {
        Session = new ClaudeSessionInfo("Aardwolf", "aardmud.org", 4000, true, true, [new("char.vitals", """{"hp":100}""")], false, '#', ';', '@', false),
        Scrollback = scrollback ?? [],
        Variables = variables ?? [],
        Settings = settings ?? [],
        Classes = ["Combat", "Combat/Healing"],
        TargetClass = "Combat",
    };

    private static JsonNode Rpc(AmudMcpServer server, string method, JsonObject? parameters = null, int id = 7)
    {
        var request = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method };
        if (parameters is not null) request["params"] = parameters;
        return JsonNode.Parse(server.HandleMessage(request.ToJsonString())!)!;
    }

    private static (string Text, bool IsError) Call(AmudMcpServer server, string tool, string? arguments = null) =>
        FakeClaudeRunner.Call(server, tool, arguments is null ? null : JsonNode.Parse(arguments)!.AsObject());

    [Fact]
    public void The_handshake_and_the_tool_list()
    {
        var server = new AmudMcpServer(Snapshot());
        var init = Rpc(server, "initialize", new JsonObject { ["protocolVersion"] = "2025-03-26", ["capabilities"] = new JsonObject(), ["clientInfo"] = new JsonObject { ["name"] = "claude-code" } });
        Assert.Equal(7, init["id"]!.GetValue<int>());
        Assert.Equal("2025-03-26", init["result"]!["protocolVersion"]!.GetValue<string>()); // the client's, when aMUD knows it
        Assert.NotNull(init["result"]!["capabilities"]!["tools"]);
        Assert.Equal("amud", init["result"]!["serverInfo"]!["name"]!.GetValue<string>());
        Assert.Equal("2025-06-18", Rpc(server, "initialize", new JsonObject { ["protocolVersion"] = "1999-01-01" })["result"]!["protocolVersion"]!.GetValue<string>());

        // Notifications are not answered; unknown methods are errors; ping is empty.
        Assert.Null(server.HandleMessage("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));
        Assert.Equal(-32601, Rpc(server, "resources/subscribe")["error"]!["code"]!.GetValue<int>());
        Assert.Equal(-32700, JsonNode.Parse(server.HandleMessage("{oops")!)!["error"]!["code"]!.GetValue<int>());
        Assert.Empty(Rpc(server, "ping")["result"]!.AsObject());

        var tools = Rpc(server, "tools/list")["result"]!["tools"]!.AsArray();
        Assert.Equal(AmudMcpServer.ToolNames, tools.Select(t => t!["name"]!.GetValue<string>()));
        Assert.All(tools, t => Assert.Equal("object", t!["inputSchema"]!["type"]!.GetValue<string>()));
        Assert.Equal(-32602, Rpc(server, "tools/call", new JsonObject { ["name"] = "Bash", ["arguments"] = new JsonObject() })["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public void The_reference_has_an_overview_topics_and_search()
    {
        var server = new AmudMcpServer(Snapshot());
        var overview = Call(server, "get_reference").Text;
        Assert.Contains("Writing aMUD settings", overview);
        Assert.Contains("## Commands", overview); // the contents
        var trigger = Call(server, "get_reference", """{"topic":"#trig"}""").Text;
        Assert.StartsWith("# #TRIGGER", trigger);
        Assert.True(trigger.Length <= ClaudeReference.MaxTopicLength + 200);
        Assert.StartsWith("# %left", Call(server, "get_reference", """{"topic":"left"}""").Text);
        Assert.Contains("Pattern syntax", Call(server, "get_reference", """{"search":"pattern matching"}""").Text);
        // The Lua API is there too.
        Assert.Contains("(Lua)", Call(server, "get_reference", """{"search":"zs.var"}""").Text);
    }

    [Fact]
    public void The_scrollback_is_masked_capped_and_newest_last()
    {
        var lines = new List<(StyledLine, bool)>
        {
            (new StyledLine("What is your name?"), false),
            (new StyledLine("Password: hunter2secret"), false),          // a MUD without echo off, local echo on
            (new StyledLine("hunter2secret") { IsLocal = true }, true),  // shown while the MUD hid input
            (new StyledLine("Welcome back, hunter2secret!"), false),     // the saved password, anywhere
        };
        var red = new StyledLine();
        red.Runs.Add(new TextRun("You are ", TextStyle.Default));
        red.Runs.Add(new TextRun("hungry", new TextStyle(RgbColor.FromHex("#800000"), RgbColor.Default)));
        lines.Add((red, false));
        var palette = AMud.Client.Ansi.AnsiPalette.ZMud;
        var masked = ScrollbackMasker.Prepare(lines, ["hunter2secret"], c => ScrollbackMasker.ColorName(c, Enumerable.Range(0, 16).Select(i => palette[i]).ToList()));
        var server = new AmudMcpServer(Snapshot(masked));

        var text = Call(server, "get_scrollback").Text;
        Assert.DoesNotContain("hunter2", text);
        Assert.Contains("Password: " + ScrollbackMasker.Mask, text);
        Assert.Contains(ScrollbackMasker.HiddenLine, text);
        Assert.Contains("Welcome back, " + ScrollbackMasker.Mask + "!", text);
        Assert.EndsWith("You are hungry", text.TrimEnd()); // newest last
        Assert.Contains("You are [red]hungry[/]", Call(server, "get_scrollback", """{"colors":true}""").Text);
        Assert.Contains("1 line", Call(server, "get_scrollback", """{"lines":1}""").Text);
        Assert.Contains("What is your name?", Call(server, "get_scrollback", """{"filter":"NAME"}""").Text);

        // At most MaxLines lines are taken, and the text is cut to MaxScrollbackChars (the oldest go).
        var many = Enumerable.Range(0, 2500).Select(i => (new StyledLine($"line {i} " + new string('x', 60)), false)).ToList();
        var prepared = ScrollbackMasker.Prepare(many, [], _ => null);
        Assert.Equal(ScrollbackMasker.MaxLines, prepared.Count);
        Assert.StartsWith("line 1500 ", prepared[0].Text);
        var big = Call(new AmudMcpServer(Snapshot(prepared)), "get_scrollback", """{"lines":1000}""").Text;
        Assert.True(big.Length <= AmudMcpServer.MaxScrollbackChars + 100);
        Assert.EndsWith("line 2499 " + new string('x', 60), big.TrimEnd());

        // The preference off: no scrollback at all.
        var off = new ClaudeContextSnapshot { Session = Snapshot().Session, Scrollback = null };
        Assert.Contains("does not let Claude see the scrollback", Call(new AmudMcpServer(off), "get_scrollback").Text);
    }

    [Fact]
    public void Variables_settings_and_the_session()
    {
        var hp = new Variable { Name = "hp", Value = "100" };
        var settings = new List<ClaudeSettingInfo>
        {
            ClaudeContextSnapshot.Describe(new Alias { Name = "eb", Script = "eat bread" }, "Food"),
            ClaudeContextSnapshot.Describe(new Trigger { Pattern = "You are hungry", Script = "eb" }, "Food"),
            ClaudeContextSnapshot.Describe(new Variable { Name = "mypassword", Value = "letmein" }, ""),
        };
        var variables = Enumerable.Range(0, 400).Select(i => new ClaudeVariableInfo($"v{i}", new string('y', 1000), "Auto", "")).Prepend(
            new ClaudeVariableInfo(hp.Name, hp.Value, "Integer", "Stats")).ToList();
        var server = new AmudMcpServer(Snapshot(variables: variables, settings: settings));

        var vars = Call(server, "get_variables").Text;
        Assert.Contains("@hp (Integer) [Stats] = 100", vars);
        Assert.Contains("more (use filter)", vars); // capped
        Assert.True(vars.Length < AmudMcpServer.MaxVariablesChars + 2000);
        Assert.DoesNotContain(new string('y', AmudMcpServer.MaxValueLength + 1), vars);
        Assert.Contains("@hp", Call(server, "get_variables", """{"filter":"HP"}""").Text);

        var list = Call(server, "list_settings").Text;
        Assert.Contains("class Combat/Healing", list);
        Assert.Contains("alias eb  [Food]", list);
        Assert.Contains("trigger You are hungry  [Food]", list);
        Assert.DoesNotContain("alias", Call(server, "list_settings", """{"kind":"triggers"}""").Text);
        var alias = Call(server, "get_setting", """{"name":"EB"}""");
        Assert.False(alias.IsError);
        Assert.Contains("eat bread", alias.Text);
        Assert.Contains("value: (hidden)", Call(server, "get_setting", """{"name":"mypassword"}""").Text); // a secret's value
        Assert.True(Call(server, "get_setting", """{"name":"nothing"}""").IsError);

        var info = Call(server, "get_session_info").Text;
        Assert.Contains("MUD: aardmud.org:4000", info);
        Assert.Contains("GMCP: on", info);
        Assert.Contains("char.vitals", info);
        Assert.Contains("Mapper open: no", info);
        Assert.Contains("New settings go in: Combat", info);
    }

    [Fact]
    public void Scripts_and_patterns_are_checked_by_aMUDs_compilers()
    {
        var server = new AmudMcpServer(Snapshot());
        Assert.Equal(("No problems.", false), Call(server, "check_script", """{"script":"#IF (@hp < 50) {quaff heal}"}"""));
        var broken = Call(server, "check_script", """{"script":"look\n#IF (@hp < 50) {quaff heal"}""");
        Assert.True(broken.IsError);
        Assert.Contains("error: line 2", broken.Text);
        Assert.True(Call(server, "check_script", """{"script":"if x then","language":"lua"}""").IsError);
        Assert.False(Call(server, "check_script", """{"script":"zs.send('look')","language":"lua"}""").IsError);

        var pattern = Call(server, "check_pattern", """{"pattern":"^You are (%w).$","test_lines":["You are hungry.","You are not hungry."]}""").Text;
        Assert.Contains("Compiles", pattern);
        Assert.Contains("MATCH:     You are hungry.  → %1=\"hungry\"", pattern);
        Assert.Contains("no match:  You are not hungry.", pattern);
        Assert.True(Call(server, "check_pattern", """{"pattern":"([a-","regex":true}""").IsError);
    }

    [Fact]
    public void A_proposal_is_validated_and_errors_go_back_to_Claude()
    {
        var existing = ClaudeContextSnapshot.Describe(new Alias { Name = "eb", Script = "eat bread" }, "Food");
        var server = new AmudMcpServer(Snapshot(settings: [existing]));
        ProposalResult? proposed = null;
        server.Proposed += p => proposed = p;

        var bad = Call(server, "propose_settings", """
            {"settings":[
              {"kind":"trigger","pattern":"You are hungry","script":"#IF (1) {eb","explanation":"Eats."},
              {"kind":"alias","script":"look","explanation":"No name."},
              {"kind":"spell","name":"x","explanation":"?"}
            ]}
            """);
        Assert.True(bad.IsError);
        Assert.Contains("settings[0] (trigger \"You are hungry\"): script", bad.Text);
        Assert.Contains("settings[1] (alias ): an alias needs a \"name\"", bad.Text);
        Assert.Contains("kind \"spell\" is not one of", bad.Text);
        Assert.Null(server.Proposal);
        Assert.Null(proposed);
        Assert.Equal(3, server.LastProposalErrors.Count);

        var good = Call(server, "propose_settings", """
            {"summary":"Eat when hungry.","settings":[
              {"kind":"trigger","pattern":"^You are hungry","script":"eb","explanation":"Eats when the MUD says you are hungry.","options":{"prompt":true}},
              {"kind":"alias","name":"eb","script":"get bread bag;eat bread","class":"Food/Meals","explanation":"Eats bread."}
            ]}
            """);
        Assert.False(good.IsError);
        Assert.Contains("Accepted (2 to add)", good.Text);
        Assert.Contains("There is already a alias \"eb\" in Food", good.Text); // a duplicate is a warning
        Assert.Same(server.Proposal, proposed);
        Assert.Equal("Eat when hungry.", proposed!.Summary);
        Assert.Equal(["Combat", "Food/Meals"], proposed.Settings.Select(s => s.ClassPath)); // the target class unless one is named
        Assert.Empty(server.LastProposalErrors);
    }

    [Fact]
    public void A_run_gets_a_limited_number_of_tool_calls()
    {
        var server = new AmudMcpServer(Snapshot());
        for (var i = 0; i < AmudMcpServer.MaxToolCalls; i++) Assert.False(Call(server, "get_session_info").IsError);
        var over = Call(server, "get_session_info");
        Assert.True(over.IsError);
        Assert.Contains("Call propose_settings now", over.Text);
        // The answer still gets through.
        Assert.False(Call(server, "propose_settings", """{"settings":[{"kind":"alias","name":"x","script":"look","explanation":"Looks."}]}""").IsError);
    }

    [Fact]
    public void Without_a_simulator_or_a_live_session_those_tools_say_so()
    {
        var server = new AmudMcpServer(Snapshot());
        Assert.Contains("not available", Call(server, "simulate", """{"typed_input":["look"]}""").Text);
        Assert.Contains("not available", Call(server, "send_to_mud", """{"commands":["look"],"reason":"x"}""").Text);
        Assert.Contains("not available", Call(server, "run_in_session", """{"actions":[{"type":"input","text":"look"}],"reason":"x"}""").Text);
    }
}
