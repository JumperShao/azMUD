using System.Text.Json.Nodes;
using AzMud.App.Claude;
using AzMud.App.Tests.Support;
using AzMud.Core.Model;
using AzMud.Core.Text;

namespace AzMud.App.Tests;

/// <summary>
/// azMUD's MCP server for Claude (<see cref="AzMudMcpServer"/>), fed JSON-RPC as Claude Code sends it: the handshake, the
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

    private static JsonNode Rpc(AzMudMcpServer server, string method, JsonObject? parameters = null, int id = 7)
    {
        var request = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method };
        if (parameters is not null) request["params"] = parameters;
        return JsonNode.Parse(server.HandleMessage(request.ToJsonString())!)!;
    }

    private static (string Text, bool IsError) Call(AzMudMcpServer server, string tool, string? arguments = null) =>
        FakeClaudeRunner.Call(server, tool, arguments is null ? null : JsonNode.Parse(arguments)!.AsObject());

    [Fact]
    public void The_handshake_and_the_tool_list()
    {
        var server = new AzMudMcpServer(Snapshot());
        var init = Rpc(server, "initialize", new JsonObject { ["protocolVersion"] = "2025-03-26", ["capabilities"] = new JsonObject(), ["clientInfo"] = new JsonObject { ["name"] = "claude-code" } });
        Assert.Equal(7, init["id"]!.GetValue<int>());
        Assert.Equal("2025-03-26", init["result"]!["protocolVersion"]!.GetValue<string>()); // the client's, when azMUD knows it
        Assert.NotNull(init["result"]!["capabilities"]!["tools"]);
        Assert.Equal("azmud", init["result"]!["serverInfo"]!["name"]!.GetValue<string>());
        Assert.Equal("2025-06-18", Rpc(server, "initialize", new JsonObject { ["protocolVersion"] = "1999-01-01" })["result"]!["protocolVersion"]!.GetValue<string>());

        // Notifications are not answered; unknown methods are errors; ping is empty.
        Assert.Null(server.HandleMessage("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));
        Assert.Equal(-32601, Rpc(server, "resources/subscribe")["error"]!["code"]!.GetValue<int>());
        Assert.Equal(-32700, JsonNode.Parse(server.HandleMessage("{oops")!)!["error"]!["code"]!.GetValue<int>());
        Assert.Empty(Rpc(server, "ping")["result"]!.AsObject());

        var tools = Rpc(server, "tools/list")["result"]!["tools"]!.AsArray();
        Assert.Equal(AzMudMcpServer.ToolNames, tools.Select(t => t!["name"]!.GetValue<string>()));
        Assert.All(tools, t => Assert.Equal("object", t!["inputSchema"]!["type"]!.GetValue<string>()));
        Assert.Equal(-32602, Rpc(server, "tools/call", new JsonObject { ["name"] = "Bash", ["arguments"] = new JsonObject() })["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public void The_reference_has_an_overview_topics_and_search()
    {
        var server = new AzMudMcpServer(Snapshot());
        var overview = Call(server, "get_reference").Text;
        Assert.Contains("Writing azMUD settings", overview);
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
        var palette = AzMud.Client.Ansi.AnsiPalette.ZMud;
        var masked = ScrollbackMasker.Prepare(lines, ["hunter2secret"], c => ScrollbackMasker.ColorName(c, Enumerable.Range(0, 16).Select(i => palette[i]).ToList()));
        var server = new AzMudMcpServer(Snapshot(masked));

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
        var big = Call(new AzMudMcpServer(Snapshot(prepared)), "get_scrollback", """{"lines":1000}""").Text;
        Assert.True(big.Length <= AzMudMcpServer.MaxScrollbackChars + 100);
        Assert.EndsWith("line 2499 " + new string('x', 60), big.TrimEnd());

        // The preference off: no scrollback at all.
        var off = new ClaudeContextSnapshot { Session = Snapshot().Session, Scrollback = null };
        Assert.Contains("does not let Claude see the scrollback", Call(new AzMudMcpServer(off), "get_scrollback").Text);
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
        var server = new AzMudMcpServer(Snapshot(variables: variables, settings: settings));

        var vars = Call(server, "get_variables").Text;
        Assert.Contains("@hp (Integer) [Stats] = 100", vars);
        // Capped (by count, here by length first), never hidden: the next offset is given.
        Assert.Matches(@"\(variables 1-9\d of 401\. 3\d\d more: call again with offset 9\d \(limit up to 500\), or narrow it", vars);
        Assert.Contains("(variables 1-5 of 401.", Call(server, "get_variables", """{"limit":5}""").Text);
        Assert.True(vars.Length < AzMudMcpServer.MaxVariablesChars + 2000);
        Assert.DoesNotContain(new string('y', AzMudMcpServer.MaxValueLength + 1), vars);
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
    public void Scripts_and_patterns_are_checked_by_azMUDs_compilers()
    {
        var server = new AzMudMcpServer(Snapshot());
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
        var server = new AzMudMcpServer(Snapshot(settings: [existing]));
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
        var server = new AzMudMcpServer(Snapshot());
        for (var i = 0; i < AzMudMcpServer.MaxToolCalls; i++) Assert.False(Call(server, "get_session_info").IsError);
        var over = Call(server, "get_session_info");
        Assert.True(over.IsError);
        Assert.Contains("Call propose_settings now", over.Text);
        // The answer still gets through.
        Assert.False(Call(server, "propose_settings", """{"settings":[{"kind":"alias","name":"x","script":"look","explanation":"Looks."}]}""").IsError);
    }

    [Fact]
    public void Without_a_simulator_or_a_live_session_those_tools_say_so()
    {
        var server = new AzMudMcpServer(Snapshot());
        Assert.Contains("not available", Call(server, "simulate", """{"typed_input":["look"]}""").Text);
        Assert.Contains("not available", Call(server, "send_to_mud", """{"commands":["look"],"reason":"x"}""").Text);
        Assert.Contains("not available", Call(server, "run_in_session", """{"actions":[{"type":"input","text":"look"}],"reason":"x"}""").Text);
    }

    // ------------------------------------------------------------------ finding settings in a large profile

    /// <summary>
    /// A profile with the session's own settings (Combat) and a loaded package (Mapper, from a package file), described as
    /// the session tab describes them.
    /// </summary>
    private static (ClaudeContextSnapshot Snapshot, Profile Profile) Packaged(int filler = 0)
    {
        var profile = new Profile();
        var combat = profile.Root.Add(new ClassFolder { Name = "Combat" });
        combat.Add(new Alias { Name = "kk", Script = "kill %1\nbash %1\n#SAY Attacking %1 now" });
        combat.Add(new Trigger { Pattern = "^You are stunned", Script = "stand" });
        combat.Add(new Variable { Name = "target", Value = "orc" });
        var mapper = profile.Root.Add(new ClassFolder { Name = "Mapper" });
        mapper.SetExtension(AzMud.App.Services.PackageLoader.PackageExtension, "/packages/Mapper.azmud");
        var rooms = mapper.Add(new ClassFolder { Name = "Rooms" });
        rooms.Add(new Trigger { Pattern = "^Exits: (*)$", Script = "#VAR exits %1" });
        rooms.Add(new Variable { Name = "exits", Value = "north|south|kill zone" });
        rooms.Add(new Alias { Name = "walkto", Script = "#WALK %1" });
        for (var i = 0; i < filler; i++) combat.Add(new Alias { Name = $"a{i}", Script = $"say {i}" });
        var snapshot = new ClaudeContextSnapshot
        {
            Session = ClaudeSessionInfo.Offline("Test"),
            Settings = profile.Root.Descendants().Where(i => i is not ClassFolder)
                .Select(i => ClaudeContextSnapshot.DescribeWithItem(i.Clone(newIds: false), i.ClassPath, ClaudeContextSnapshot.PackageOf(i))).ToList(),
            Variables = profile.All<Variable>().Select(v => new ClaudeVariableInfo(v.Name, v.Value, v.Type.ToString(), v.ClassPath, ClaudeContextSnapshot.PackageOf(v))).ToList(),
            Classes = profile.All<ClassFolder>().Select(c => c.FullPath).ToList(),
            Packages = profile.Root.Children.OfType<ClassFolder>().Where(ClaudeContextSnapshot.IsPackage).Select(c => c.Name).ToList(),
        };
        return (snapshot, profile);
    }

    [Fact]
    public void Search_finds_text_in_names_patterns_scripts_values_and_classes_with_the_package()
    {
        var (snapshot, profile) = Packaged();
        Assert.Equal("Mapper", ClaudeContextSnapshot.PackageOf(profile.Root.FindClass("Mapper")!.Children.OfType<ClassFolder>().Single().Children[0]));
        Assert.Equal("", ClaudeContextSnapshot.PackageOf(profile.Root.FindClass("Combat")!.Children[0]));
        var server = new AzMudMcpServer(snapshot);

        // "kill" is in a script (line 1) and in a variable's value (line 3 of a list? no: one line) in the package.
        var kill = Call(server, "search_settings", """{"query":"KILL"}""");
        Assert.False(kill.IsError);
        Assert.Contains("2 matches for \"KILL\"", kill.Text);
        Assert.Contains("alias kk  [Combat]  (package session)", kill.Text);
        Assert.Contains("    script line 1: kill %1", kill.Text);
        Assert.Contains("variable exits  [Mapper/Rooms]  (package Mapper)", kill.Text);
        Assert.Contains("    value: north|south|kill zone", kill.Text);

        // A pattern, a later script line, a class path.
        Assert.Contains("trigger ^Exits: (*)$", Call(server, "search_settings", """{"query":"exits:"}""").Text);
        Assert.Contains("script line 3: #SAY Attacking %1 now", Call(server, "search_settings", """{"query":"attacking"}""").Text);
        Assert.Contains("class Mapper/Rooms  (package Mapper)", Call(server, "search_settings", """{"query":"rooms","kind":"class"}""").Text);
        Assert.Contains("alias walkto", Call(server, "search_settings", """{"query":"^#walk","regex":true}""").Text);
        Assert.True(Call(server, "search_settings", """{"query":"([a-","regex":true}""").IsError);

        // Filters: kind, class, package (a package's name, or "session").
        Assert.DoesNotContain("alias kk", Call(server, "search_settings", """{"query":"kill","package":"Mapper"}""").Text);
        Assert.DoesNotContain("exits", Call(server, "search_settings", """{"query":"kill","package":"session"}""").Text);
        Assert.DoesNotContain("exits", Call(server, "search_settings", """{"query":"kill","kind":"aliases"}""").Text);
        Assert.Contains("variable exits", Call(server, "search_settings", """{"query":"kill","class":"Mapper"}""").Text);
        Assert.Contains("Try without kind, class or package", Call(server, "search_settings", """{"query":"kill","kind":"button"}""").Text);
        Assert.Contains("Nothing matches", Call(server, "search_settings", """{"query":"zzz"}""").Text);

        // get_setting says the package too.
        Assert.Contains("(package Mapper)", Call(server, "get_setting", """{"name":"walkto"}""").Text);
    }

    [Fact]
    public void Long_lists_are_capped_and_say_how_to_get_the_rest()
    {
        var (snapshot, _) = Packaged(filler: 400);
        var server = new AzMudMcpServer(snapshot);

        // search_settings: 50 by default, the next page by offset, at most 200 at once.
        var say = Call(server, "search_settings", """{"query":"say"}""").Text;
        Assert.Contains("401 matches", say);
        Assert.Contains("(results 1-50 of 401. 351 more: call again with offset 50 (limit up to 200), or narrow it", say);
        var page = Call(server, "search_settings", """{"query":"say","offset":50,"limit":500}""").Text;
        Assert.Contains("(results 51-250 of 401. 151 more: call again with offset 250, or narrow it", page);

        // list_settings: 300 rows by default (classes first), the package on each of the package's settings.
        var list = Call(server, "list_settings").Text;
        Assert.Contains("class Mapper  (a package)", list);
        Assert.Contains("(rows 1-300 of 409.", list);
        Assert.Contains("offset 300", list);
        var mapper = Call(server, "list_settings", """{"package":"Mapper"}""").Text;
        Assert.Contains("alias walkto  [Mapper/Rooms]  (package Mapper)", mapper);
        Assert.DoesNotContain("alias kk", mapper);
        Assert.DoesNotContain("of ", mapper); // all of it: no paging note
        var rest = Call(server, "list_settings", """{"offset":300,"limit":2000}""").Text;
        Assert.Contains("(rows 301-409 of 409.)", rest);

        // A whole package in full: each setting's fields and script.
        var full = Call(server, "list_settings", """{"package":"Mapper","full":true}""").Text;
        Assert.Contains("#VAR exits %1", full);
        Assert.Contains("value: north|south|kill zone", full);

        // get_variables: names (filter), names and values (search), a package.
        Assert.Contains("@exits [Mapper/Rooms] (package Mapper) = north|south|kill zone", Call(server, "get_variables", """{"search":"KILL"}""").Text);
        Assert.DoesNotContain("@target", Call(server, "get_variables", """{"search":"kill"}""").Text);
        Assert.DoesNotContain("@exits", Call(server, "get_variables", """{"package":"session"}""").Text);
        Assert.Contains("@target", Call(server, "get_variables", """{"filter":"targ"}""").Text);
        Assert.Contains("No variables match", Call(server, "get_variables", """{"filter":"nothing"}""").Text);
    }
}
