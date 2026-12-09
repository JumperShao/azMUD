using System.Text;
using AzMud.App.Scripting;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Lua;
using AzMud.ZScript;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// The script engines wired into the app: real <see cref="ZScriptEngine"/> and <see cref="LuaScriptEngine"/> on a real
/// client session connected to the in-process <see cref="AzMud.App.Session.LoopbackMud"/>, driven through the main view
/// model as the user would.
/// </summary>
public class ScriptingTests
{
    private static List<string> Lines(MainWindowViewModel vm)
    {
        var list = new List<string>();
        for (var i = vm.Output.FirstIndex; i < vm.Output.EndIndex; i++) list.Add(vm.Output[i].Text);
        return list;
    }

    private static Task WaitForLine(MainWindowViewModel vm, string text, int timeoutMs = 5000) =>
        Ui.WaitUntil(() => Lines(vm).Any(l => l.Contains(text, StringComparison.Ordinal)), timeoutMs, $"output line '{text}'");

    private static List<string> Sent(LoopbackHarness h) => h.Mud.Received.Where(c => c.Length > 0).ToList();

    private static void Receive(LoopbackHarness h, string text) => h.Client.ReceiveData(Encoding.UTF8.GetBytes(text));

    private static string Var(LoopbackHarness h, string name) => h.Profile.FindVariable(name)?.Value ?? "<none>";

    private static List<string> Errors(MainWindowViewModel vm) => Lines(vm).Where(l => l.StartsWith("Error: ", StringComparison.Ordinal)).ToList();

    // ------------------------------------------------------------------ wiring

    [AvaloniaFact]
    public async Task Session_HasBothEngines_ZScriptIsTheCommandProcessor()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var scripting = h.Scripting!;
        Assert.Same(scripting.ZScript, h.Client.CommandProcessor);
        Assert.Same(scripting.ZScript, h.Client.GetEngine(ScriptLanguage.ZScript));
        Assert.Same(scripting.Lua, h.Client.GetEngine(ScriptLanguage.Lua));
        Assert.Same(scripting.Bridge, scripting.Lua.Bridge);
        Assert.IsType<SessionUi>(h.Client.Ui);
        Assert.Equal(Path.Combine(h.Dir.Path, "sessions", "Loopback Town"), scripting.ProfileDirectory);
        Assert.Equal(Path.Combine(scripting.ProfileDirectory, "scripts"), scripting.Lua.Options.ScriptsDirectory);
        Assert.Equal(Path.Combine(scripting.ProfileDirectory, "data"), scripting.ZScript.Options.DataDirectory);
        Assert.Equal(Path.Combine(h.Dir.Path, "common"), scripting.CommonScriptsDirectory);
        Assert.Equal(scripting.CommonScriptsDirectory, Assert.Single(scripting.Lua.Options.AdditionalScriptDirectories!));
        Assert.True(Directory.Exists(scripting.CommonScriptsDirectory));
        Assert.All(new[] { "scripts", "logs", "sounds", "data" }, d => Assert.True(Directory.Exists(Path.Combine(scripting.ProfileDirectory, d))));
    }

    [AvaloniaFact]
    public async Task SharedCommonModules_AreVisibleToTheSession()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var scripting = h.Scripting!;
        File.WriteAllText(Path.Combine(scripting.CommonScriptsDirectory, "shared.lua"), "return { answer = 42 }");
        Assert.Equal(42L, scripting.Lua.Run("return require('shared').answer", new ScriptContext()));
    }

    [AvaloniaFact]
    public async Task Dispose_DisposesTheEngines()
    {
        var h = await LoopbackHarness.StartAsync(withMap: false);
        var scripting = h.Scripting!;
        var client = h.Client;
        h.ViewModel.Input.Submit("#LUA {azmud.trigger('^x$', function() end)}");
        Assert.Contains(h.Profile.All<Trigger>(), t => t.Transient);
        await h.DisposeAsync();
        Assert.Null(SessionScripting.For(client));
        Assert.False(scripting.Lua.IsInitialized);
        Assert.DoesNotContain(h.Profile.All<Trigger>(), t => t.Transient); // Lua callback settings removed
        Assert.Null(client.Ui);
    }

    [AvaloniaFact]
    public async Task ReloadLua_ResetsGlobalsAndRerunsOnLoad()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p =>
        {
            p.Root.Add(new EventSetting { EventName = "onLoad", Script = "#LUA {reload_probe = 7}" });
        });
        var lua = h.Scripting!.Lua;
        h.ViewModel.Input.Submit(
            "#LUA {reload_probe = 1; package.loaded.reload_probe = {answer = 1}; azmud.trigger('^reload-never$', function() end)}");
        await Ui.WaitUntil(() => lua.Run("return reload_probe", new ScriptContext()) is long n && n == 1,
            what: "Lua global set");
        Assert.Contains(h.Profile.All<Trigger>(), t => t.Transient);

        h.ViewModel.Input.Submit("#RELOADLUA");
        await Ui.WaitUntil(() => lua.Run("return reload_probe", new ScriptContext()) is long n && n == 7,
            what: "Lua reloaded and onLoad re-run");
        Assert.DoesNotContain(h.Profile.All<Trigger>(), t => t.Transient);
        Assert.Null(lua.Run("return package.loaded.reload_probe", new ScriptContext()));
    }

    // ------------------------------------------------------------------ command line

    [AvaloniaFact]
    public async Task Aliases_ExpandWhenTyped()
    {
        await using var h = await LoopbackHarness.StartAsync(configure: p =>
        {
            p.Root.Add(new Alias { Name = "ee", Script = "east" });
            p.Root.Add(new Alias { Name = "greet", Parameters = { "$who" }, Script = "say hello $who" });
        });
        h.ViewModel.Input.Submit("ee");
        h.ViewModel.Input.Submit("greet Bob");
        await Ui.WaitUntil(() => Sent(h).Contains("say hello Bob"), what: "alias sent");
        Assert.Equal(["east", "say hello Bob"], Sent(h).Where(c => c != "look").ToList());
        Assert.DoesNotContain("ee", Sent(h));
    }

    [AvaloniaFact]
    public async Task HashCommands_Run_AndAreNotSent()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false);
        h.ViewModel.Input.Submit("#VAR hp 42");
        h.ViewModel.Input.Submit("#ECHO hp is @hp");
        h.ViewModel.Input.Submit("#MATH double {@hp * 2}");
        await WaitForLine(h.ViewModel, "hp is 42");
        Assert.Equal("42", Var(h, "hp"));
        Assert.Equal("84", Var(h, "double"));
        Assert.Empty(Sent(h));
        Assert.Empty(Errors(h.ViewModel));
    }

    [AvaloniaFact]
    public async Task Speedwalk_SendsTheDirections_AndTheMapperFollows()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.ViewModel.Input.Submit(".3en");
        Assert.Equal(4, h.Mapper.Map!.Tracker.Queue.Count); // each step reported once, by zScript
        await Ui.WaitUntil(() => h.CurrentVnum == 1015, what: "arrival at the lighthouse");
        Assert.Equal(["e", "e", "e", "n"], Sent(h));
    }

    // ------------------------------------------------------------------ triggers

    [AvaloniaFact]
    public async Task ZScriptTriggers_Gag_Substitute_AndEcho()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p =>
        {
            p.Root.Add(new Trigger { Pattern = "^Secret stuff", Script = "#GAG" });
            p.Root.Add(new Trigger { Pattern = "^Hello (%w)$", Script = "#SUB {Goodbye %1}" });
            p.Root.Add(new Trigger { Pattern = "^Ping$", Script = "#ECHO pong from zScript" });
            p.Root.Add(new Trigger { Pattern = "^You have (%d) gold", Script = "#VAR gold %1" });
        });
        Receive(h, "\r\nSecret stuff here\r\nHello World\r\nPing\r\nYou have 250 gold coins.\r\nThe end\r\n");
        await WaitForLine(h.ViewModel, "The end");
        var lines = Lines(h.ViewModel);
        Assert.DoesNotContain(lines, l => l.Contains("Secret"));
        Assert.Contains("Goodbye World", lines);
        Assert.DoesNotContain("Hello World", lines);
        var ping = lines.IndexOf("Ping");
        Assert.True(ping >= 0);
        Assert.Equal("pong from zScript", lines[ping + 1]);
        Assert.Equal("250", Var(h, "gold"));
    }

    [AvaloniaFact]
    public async Task LuaTriggers_Work()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p =>
        {
            p.Root.Add(new Trigger
            {
                Pattern = @"^An (\w+) attacks you",
                PatternType = TriggerPatternType.Regex,
                Language = ScriptLanguage.Lua,
                Script = "azmud.echo(matches[1] .. ' is hostile!')\nzs.var.enemy = matches[1]\nazmud.line:gag()",
            });
        });
        Receive(h, "\r\nAn orc attacks you!\r\n");
        await WaitForLine(h.ViewModel, "orc is hostile!");
        Assert.DoesNotContain(Lines(h.ViewModel), l => l.Contains("attacks you"));
        Assert.Equal("orc", Var(h, "enemy"));
        Assert.Empty(Errors(h.ViewModel));
    }

    [AvaloniaFact]
    public async Task LuaPrint_IsTriggerable_And_UppercasePrint_IsNot()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p =>
        {
            p.Root.Add(new Trigger
            {
                Pattern = "^PRINT_PROBE$",
                Language = ScriptLanguage.Lua,
                Script = "zs.var.printHits = (tonumber(zs.var.printHits) or 0) + 1",
            });
        });

        h.ViewModel.Input.Submit("#LUA {print('PRINT_PROBE')}");
        await Ui.WaitUntil(() => Var(h, "printHits") == "1", what: "Lua print output to fire a trigger");

        h.ViewModel.Input.Submit("#LUA {Print('PRINT_PROBE')}");
        Ui.Drain();
        Assert.Equal("1", Var(h, "printHits"));
        Assert.Empty(Errors(h.ViewModel));
    }

    [AvaloniaFact]
    public async Task LuaPrint_InTrigger_WaitsForTheCurrentLine()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p =>
        {
            p.Root.Add(new Trigger
            {
                Pattern = "^OUTER$",
                Language = ScriptLanguage.Lua,
                Script = "zs.var.order = (zs.var.order or '') .. 'first;'; print('INNER'); zs.var.order = zs.var.order .. 'second;'",
            });
            p.Root.Add(new Trigger
            {
                Pattern = "^OUTER$",
                Language = ScriptLanguage.Lua,
                Script = "zs.var.order = zs.var.order .. 'outer;'",
            });
            p.Root.Add(new Trigger
            {
                Pattern = "^INNER$",
                Language = ScriptLanguage.Lua,
                Script = "zs.var.order = zs.var.order .. 'inner;'",
            });
        });

        Receive(h, "\r\nOUTER\r\nDONE\r\n");
        await WaitForLine(h.ViewModel, "DONE");
        Assert.Empty(Errors(h.ViewModel));
        Assert.Equal("first;second;outer;inner;", Var(h, "order"));
        var lines = Lines(h.ViewModel);
        Assert.True(lines.IndexOf("OUTER") < lines.IndexOf("INNER"));
        Assert.True(lines.IndexOf("INNER") < lines.IndexOf("DONE"));
    }

    [AvaloniaFact]
    public async Task LuaPrint_InInputTrigger_ShowsWhenNoInputBlocksTheCommand()
    {
        // print() queues into the trigger line; #NOINPUT used to skip the only flush point (Output()).
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p =>
        {
            p.Root.Add(new Trigger
            {
                Pattern = "^blockme$",
                PatternType = TriggerPatternType.Regex,
                Flags = TriggerFlags.OnInput,
                Language = ScriptLanguage.Lua,
                Script = "azmud.zscript('#NOINPUT'); print('PRINT_SURVIVES_NOINPUT'); Print('ECHO_SURVIVES_NOINPUT')",
            });
        });

        h.ViewModel.Input.Submit("blockme");
        await WaitForLine(h.ViewModel, "PRINT_SURVIVES_NOINPUT");
        Assert.DoesNotContain("blockme", Sent(h)); // command still blocked
        Assert.Contains("ECHO_SURVIVES_NOINPUT", Lines(h.ViewModel));
        Assert.Empty(Errors(h.ViewModel));
    }

    // ------------------------------------------------------------------ Lua ⇄ zScript

    [AvaloniaFact]
    public async Task LuaZsApi_ReachesZScript()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p =>
        {
            p.Root.Add(new FunctionSetting { Name = "twice", Parameters = { "$x" }, Script = "#RETURN ($x * 2)" });
            p.Root.Add(new FunctionSetting { Name = "luasq", Language = ScriptLanguage.Lua, Script = "local x = ... return x * x" });
        });
        var vm = h.ViewModel;
        vm.Input.Submit("#LUA {zs.cmd.var('fromlua', '7')}");
        Assert.Equal("7", Var(h, "fromlua"));

        // Commands that create a setting return it as an object.
        vm.Input.Submit("#LUA {local a = zs.cmd.alias('hi', 'say hi'); zs.var.aliasname = a.name}");
        Assert.Equal("hi", Var(h, "aliasname"));
        Assert.Contains(h.Profile.All<Alias>(), a => a.Name == "hi" && a.Script == "say hi");

        vm.Input.Submit("#LUA {zs.var.l = zs.func.len('hello'); zs.var.u = zs.func.upper('abc'); zs.var.w = zs.func.word('a b c', 2)}");
        Assert.Equal("5", Var(h, "l"));
        Assert.Equal("ABC", Var(h, "u"));
        Assert.Equal("b", Var(h, "w"));

        vm.Input.Submit("#LUA {zs.var.t = zs.execfunc('twice', 21); zs.var.e = azmud.eval('@fromlua + 1'); zs.var.h = zs.sys.host}");
        Assert.Equal("42", Var(h, "t"));
        Assert.Equal("8", Var(h, "e"));
        Assert.Equal(AzMud.App.Session.LoopbackMud.Host, Var(h, "h"));

        // zs.message(): command shorthand; a list result comes back as a Lua table.
        vm.Input.Submit("#LUA {local items = zs.func.additem('c', 'a|b'); zs.var.n = #items; zs.echo('from lua via zScript')}");
        Assert.Equal("3", Var(h, "n"));

        // A Lua-language #FUNCTION called from zScript, and #LUA printing.
        vm.Input.Submit("#ECHO square is @luasq(9)");
        vm.Input.Submit("#LUA {print('lua says', 1 + 2)}");
        await WaitForLine(vm, "lua says 3");
        Assert.Contains("square is 81", Lines(vm));
        Assert.Contains("from lua via zScript", Lines(vm));
        Assert.Empty(Errors(vm));
    }

    [AvaloniaFact]
    public void Bridge_ResolvesAbbreviations_AndConvertsValues()
    {
        var engine = new ZScriptEngine();
        var bridge = new ZScriptBridge(engine);
        Assert.True(bridge.HasCommand("echo"));
        Assert.True(bridge.HasCommand("var"));
        Assert.False(bridge.HasCommand("nosuchcommand"));
        Assert.True(bridge.HasFunction("additem"));
        Assert.False(bridge.HasFunction("nosuchfunction"));
        Assert.True(bridge.HasSystemVariable("cr"));
        var list = Assert.IsType<List<object?>>(ZScriptBridge.ToBridge(ZScriptBridge.FromBridge(new List<object?> { "a", 2L })));
        Assert.Equal(["a", "2"], list.Select(x => x?.ToString()));
        var record = Assert.IsType<Dictionary<string, object?>>(ZScriptBridge.ToBridge(
            ZScriptBridge.FromBridge(new Dictionary<string, object?> { ["hp"] = 5L })));
        Assert.Equal("5", record["hp"]?.ToString());
    }

    // ------------------------------------------------------------------ events

    [AvaloniaFact]
    public async Task OnLoad_And_OnConnect_RunZScriptAndLuaHandlers()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p =>
        {
            p.Root.Add(new EventSetting { EventName = "onLoad", Script = "#VAR loaded 1" });
            p.Root.Add(new EventSetting { EventName = "onConnect", Parameters = { "$win", "$host" }, Script = "#VAR zconn $host" });
            p.Root.Add(new EventSetting { EventName = "onConnect", Language = ScriptLanguage.Lua, Parameters = { "$win", "$host" }, Script = "zs.var.lconn = zs.param(1) .. '/' .. zs.param('host')" });
            p.Root.Add(new EventSetting { EventName = "onConnect", Language = ScriptLanguage.Lua, Script = "azmud.on('myEvent', function(x) zs.var.custom = x end)" });
        });
        await Ui.WaitUntil(() => Var(h, "lconn") != "<none>", what: "Lua onConnect handler");
        Assert.Equal("1", Var(h, "loaded"));
        Assert.Equal(AzMud.App.Session.LoopbackMud.Host, Var(h, "zconn"));
        Assert.Equal($"Loopback Town/{AzMud.App.Session.LoopbackMud.Host}", Var(h, "lconn"));

        // A Lua handler registered at runtime receives a zScript #RAISE.
        h.ViewModel.Input.Submit("#RAISE myEvent 99");
        Assert.Equal("99", Var(h, "custom"));
        Assert.Empty(Errors(h.ViewModel));
    }

    [AvaloniaFact]
    public async Task SettingsEditorEdits_InvalidateEngineCaches()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p => p.Root.Add(new Alias { Name = "old", Script = "#ECHO old alias" }));
        h.ViewModel.Input.Submit("old"); // builds zScript's alias index
        var editor = new SettingsEditorViewModel(h.Profile, h.ViewModel.Session!.NotifySettingsChanged, () => { });
        var node = Assert.IsType<AliasNodeViewModel>(editor.Nodes.Single(n => n.Model is Alias));
        node.Name = "renamed";
        node.Script = "#ECHO renamed alias";
        editor.Save(); // edits are drafts until Save
        Ui.Drain(); // NotifySettingsChanged is posted to the script thread
        h.ViewModel.Input.Submit("renamed");
        await WaitForLine(h.ViewModel, "renamed alias");
        Assert.Empty(Sent(h)); // "renamed" was an alias, not sent to the MUD
    }

    // ------------------------------------------------------------------ IClientUi

    [AvaloniaFact]
    public async Task Win_And_MxpDest_LandInNamedWindows()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false);
        var vm = h.ViewModel;
        vm.Input.Submit("#WIN tells {Bob tells you: hi}");
        vm.Input.Submit("#WIN Tells {second line}");
        vm.Input.Submit("#WIN empty");
        var tells = Assert.Single(vm.NamedWindows, w => w.Name == "tells");
        Assert.Equal(["Bob tells you: hi", "second line"], Enumerable.Range(0, tells.Output.Count).Select(i => tells.Output[tells.Output.FirstIndex + i].Text));
        Assert.Equal(0, vm.NamedWindows.Single(w => w.Name == "empty").Output.Count);
        Assert.True(vm.HasNamedWindows);
        Assert.Same(tells, vm.SelectedNamedWindow);

        h.Client.SetMxpEnabled(true);
        Receive(h, "\e[1z<DEST chat>Alice: hello</DEST>\r\nmain line\r\n");
        await WaitForLine(vm, "main line");
        var chat = Assert.Single(vm.NamedWindows, w => w.Name == "chat");
        Assert.Equal("Alice: hello", chat.Output[chat.Output.FirstIndex].Text);
        Assert.DoesNotContain(Lines(vm), l => l.Contains("Alice"));

        // The UI's window API (used by zScript's #CLOSE, %window...).
        var ui = h.Client.Ui!;
        Assert.Contains("chat", ui.WindowNames);
        ui.ClearWindow("CHAT");
        Assert.Equal(0, chat.Output.Count);
        ui.CloseWindow("empty");
        Assert.DoesNotContain(vm.NamedWindows, w => w.Name == "empty");

        // Closing the tab removes the window; the next #WIN creates it again.
        tells.CloseCommand.Execute(null);
        Assert.DoesNotContain(tells, vm.NamedWindows);
        vm.Input.Submit("#WIN tells again");
        Assert.Contains(vm.NamedWindows, w => w.Name == "tells" && w.Output.Count == 1);
    }

    [AvaloniaFact]
    public async Task Prompt_Pick_YesNo_UseTheDialogService()
    {
        var windows = new FakeWindowService();
        await using var h = await LoopbackHarness.StartAsync(withMap: false, windows: windows);
        var vm = h.ViewModel;

        windows.DialogAnswers.Enqueue("Gandalf");
        vm.Input.Submit("#PROMPT charname {Your name?}");
        await Ui.WaitUntil(() => Var(h, "charname") == "Gandalf", what: "#PROMPT answer");
        Assert.Equal(("prompt", "Your name?", ""), windows.Dialogs[0]);

        windows.DialogAnswers.Enqueue(null); // cancelled: the variable is unchanged
        vm.Input.Submit("#PROMPT charname {Again?}");
        Ui.Drain();
        Assert.Equal("Gandalf", Var(h, "charname"));

        windows.DialogAnswers.Enqueue((IReadOnlyList<int>)[1]);
        vm.Input.Submit("#VAR picked %pick(north, south, east)");
        await Ui.WaitUntil(() => Var(h, "picked") == "south", what: "%pick answer");

        windows.DialogAnswers.Enqueue(0);
        vm.Input.Submit("#IF (%yesno(Really?)) {#VAR sure {yes}} {#VAR sure {no}}");
        await Ui.WaitUntil(() => Var(h, "sure") != "<none>", what: "%yesno answer");
        Assert.Equal("yes", Var(h, "sure"));
        Assert.Equal(["prompt", "prompt", "pick", "yesno"], windows.Dialogs.Select(d => d.Kind));
        Assert.Empty(Errors(vm));
    }

    [AvaloniaFact]
    public async Task Gauge_And_Status_UpdateTheStrip_WhenVariablesChange()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false);
        var vm = h.ViewModel;
        vm.Input.Submit("#VAR hp 50;#VAR maxhp 200");
        vm.Input.Submit("#GAUGE hpbar HP @hp @maxhp 60 {} green red");
        vm.Input.Submit("#STATUS {HP: @hp of @maxhp}");
        await Ui.WaitUntil(() => vm.StatusStrip.Gauges.Count == 1 && vm.StatusStrip.Gauges[0].Value == 50, what: "gauge");
        var gauge = vm.StatusStrip.Gauges[0];
        Assert.Equal("hpbar", gauge.Id);
        Assert.Equal(200, gauge.Maximum);
        Assert.Equal("HP 50/200", gauge.Text);
        Assert.Equal(GaugeViewModel.BarWidth / 4, gauge.FillWidth);
        Assert.Equal(StatusStripViewModel.ParseColor("red"), ((Avalonia.Media.SolidColorBrush)gauge.Fill).Color); // at or below the low value
        Assert.Contains(vm.StatusStrip.Items, i => i.Text == "HP: 50 of 200");
        Assert.True(vm.HasStatusStrip);

        // A trigger changing the variable refreshes the strip (no timer tick needed).
        var before = vm.StatusStrip.RefreshCount;
        Receive(h, "\r\n");
        vm.Input.Submit("#VAR hp 150");
        await Ui.WaitUntil(() => gauge.Value == 150, 800, "gauge refreshed after #VAR");
        Assert.True(vm.StatusStrip.RefreshCount > before);
        Assert.Equal(StatusStripViewModel.ParseColor("green"), ((Avalonia.Media.SolidColorBrush)gauge.Fill).Color);
        Assert.Contains(vm.StatusStrip.Items, i => i.Text == "HP: 150 of 200");

        // Settings changed behind the engines' back are picked up by the timer.
        h.Profile.FindVariable("hp")!.Value = "10";
        await Ui.WaitUntil(() => gauge.Value == 10, 3000, "timer refresh");
    }

    [AvaloniaFact]
    public async Task Message_Input_Url_Cmd_Save_UseTheUi()
    {
        var windows = new FakeWindowService();
        var store = new MemoryProfileStore();
        await using var h = await LoopbackHarness.StartAsync(withMap: false, windows: windows);
        var vm = h.ViewModel;

        vm.Input.Submit("#MESSAGE {Level up!}");
        Assert.True(vm.IsMessageVisible);
        Assert.Equal("Level up!", vm.MessageText);

        vm.Input.Submit("#INPUT {cast heal}");
        Assert.Equal("cast heal", vm.Input.Text);

        vm.Input.Submit("#URL www.example.com");
        Assert.Equal("http://www.example.com/", Assert.Single(windows.OpenedUris).ToString());

        Assert.True(vm.ExecuteUiCommand("Clear"));
        Assert.False(vm.ExecuteUiCommand("NoSuchThing"));
        Assert.False(vm.IsMapperVisible);
        vm.Input.Submit("#CMD Mapper");
        Assert.True(vm.IsMapperVisible); // the map panel opens, docked at the right
        Assert.Empty(Errors(vm));
    }

    [AvaloniaFact]
    public async Task Log_StartsWritesAndStops()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false);
        var vm = h.ViewModel;
        vm.Input.Submit("#LOG session.txt");
        Assert.True(vm.IsLogging);
        Assert.True(h.Client.Ui!.IsLogging);
        var path = Path.Combine(h.Scripting!.LogDirectory, "session.txt");
        Assert.Equal(path, vm.LogPath);
        Receive(h, "A logged line\r\n");
        vm.Input.Submit("#WRITELOG {only in the log}");
        vm.Input.Submit("#LOG");
        Assert.False(vm.IsLogging);
        Assert.Null(h.Client.Log);
        var text = await File.ReadAllTextAsync(path);
        Assert.Contains("A logged line", text);
        Assert.Contains("only in the log", text);
        Assert.DoesNotContain(Lines(vm), l => l.Contains("only in the log"));

        // File › Log… asks for a file.
        h.Windows.SaveResult = h.Dir.File("menu.html");
        await vm.ToggleLogCommand.ExecuteAsync(null);
        Assert.True(vm.IsLogging);
        await vm.ToggleLogCommand.ExecuteAsync(null);
        Assert.False(vm.IsLogging);
        Assert.Contains("<html>", await File.ReadAllTextAsync(h.Dir.File("menu.html")));
    }

    // ------------------------------------------------------------------ keys

    [AvaloniaFact]
    public async Task Macros_Send_Append_AndDaisyChain()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p =>
        {
            p.Root.Add(new Macro { Key = "F1", Script = "look" });                                             // Send
            p.Root.Add(new Macro { Key = "F2", Script = "eat bread", Options = MacroOptions.Append });          // append, nosend
            p.Root.Add(new Macro { Key = "F3", Script = "#VAR both 1", Options = MacroOptions.Append | MacroOptions.Send });
            p.Root.Add(new Macro { Key = "F4", Script = "nothing", Options = MacroOptions.None });            // nosend
            p.Root.Add(new Macro { Key = "F5", Script = "go ", Options = MacroOptions.Append });
            p.Root.Add(new Macro { Key = "KEY_PAD8", Script = "north", Options = MacroOptions.Send | MacroOptions.DaisyChain });
        });
        var vm = h.ViewModel;
        var keys = vm.MacroHandler;

        Assert.True(keys.HandleKey("F1"));
        await Ui.WaitUntil(() => Sent(h).Contains("look"), what: "F1 sent");
        Assert.Equal("", vm.Input.Text);

        Assert.True(keys.HandleKey("F2"));
        Assert.Equal("eat bread", vm.Input.Text);
        vm.Input.SetText("");
        Assert.True(keys.HandleKey("F3"));
        Ui.Drain();
        Assert.Equal("#VAR both 1", vm.Input.Text);
        Assert.Equal("1", Var(h, "both"));
        vm.Input.SetText("");
        Assert.True(keys.HandleKey("F4"));
        Ui.Drain();
        Assert.Equal("", vm.Input.Text);
        Assert.DoesNotContain("nothing", Sent(h));

        // Daisy chain: F5 types "go ", the chained key completes the line and sends it.
        Assert.True(keys.HandleKey("F5"));
        Assert.Equal("go ", vm.Input.Text);
        Assert.True(keys.HandleKey("KEY_PAD8"));
        await Ui.WaitUntil(() => Sent(h).Contains("go north"), what: "daisy-chained command");
        Assert.Contains("go north", vm.Input.History.Items);
        // Without a trailing space the chained macro just sends its own command.
        vm.Input.SetText("go");
        Assert.True(keys.HandleKey("KEY_PAD8"));
        await Ui.WaitUntil(() => Sent(h).Contains("north"), what: "normal send");
        Assert.Equal("go", vm.Input.Text);
    }

    [AvaloniaFact]
    public async Task Keypad_GoesThroughTheCommandProcessor_WithOneMapperMove()
    {
        await using var h = await LoopbackHarness.StartAsync(configure: p => p.Root.Add(new Alias { Name = "east", Script = "#ECHO keypad east alias;e" }));
        h.Mud.ResponseDelay = TimeSpan.FromMilliseconds(300);
        Assert.True(h.ViewModel.MacroHandler.HandleKey("KEY_PAD6"));
        Assert.Single(h.Mapper.Map!.Tracker.Queue); // alias → "e", reported once
        await WaitForLine(h.ViewModel, "keypad east alias");
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "moved east");
        Assert.Equal(["e"], Sent(h));
    }

    [AvaloniaFact]
    public async Task MapperMoves_AreReportedOnce_ByTheCommandProcessor()
    {
        await using var h = await LoopbackHarness.StartAsync(configure: p => p.Root.Add(new Alias { Name = "ee", Script = "east;east" }));
        h.Mud.ResponseDelay = TimeSpan.FromSeconds(2);
        var queue = h.Mapper.Map!.Tracker.Queue;
        h.ViewModel.Input.Submit("east");
        Assert.Single(queue);
        h.ViewModel.Input.Submit("ee");
        Assert.Equal(3, queue.Count);
        h.ViewModel.Input.Submit("say hello;look");
        Assert.Equal(3, queue.Count); // not movements
        // cMUD #MOVE moves the marker along the map link without sending anything or queuing a move.
        h.ViewModel.Input.Submit("#MOVE w");
        Assert.Equal(3, queue.Count);
        Assert.Equal(h.Key(1010), h.Mapper.Map.CurrentRoomId);
        // The mapper's fallback (typed lines) is off: the engine is the command processor.
        Assert.NotNull(h.Client.CommandProcessor);
    }

    [AvaloniaFact]
    public async Task Escape_AbortsARunawayWhileLoop()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false);
        var vm = h.ViewModel;
        vm.Input.Submit("#VAR n 0;#WHILE (1) {#ADD n 1;#WAIT 10}");
        await Ui.WaitUntil(() => int.Parse(Var(h, "n")) >= 3, what: "the loop running");
        Assert.True(h.Scripting!.ZScript.PendingScripts > 0);
        vm.AbortScripts(); // what ESC does
        await Task.Delay(50);
        Ui.Drain();
        var stopped = Var(h, "n");
        await Task.Delay(150);
        Ui.Drain();
        Assert.Equal(stopped, Var(h, "n"));
        Assert.Equal(0, h.Scripting.ZScript.PendingScripts);

        // A loop without waits runs on the UI thread; ESC is safe from any thread (here a timer).
        using var timer = new Timer(_ => h.Session.AbortScripts(), null, 50, Timeout.Infinite);
        vm.Input.Submit("#VAR m 0;#WHILE (1) {#ADD m 1}");
        Assert.InRange(long.Parse(Var(h, "m")), 1, 999_999); // stopped by the abort, not by the iteration guard

        // Scripts started afterwards run normally.
        vm.Input.Submit("#VAR after ok");
        Assert.Equal("ok", Var(h, "after"));
    }

    // ------------------------------------------------------------------ real packages

    public static TheoryData<string> Packages => new() { "Packages/Mapper.pkg", "aardwolf/aardwolf.pkg" };

    [AvaloniaTheory]
    [MemberData(nameof(Packages))]
    public async Task RealCmudPackage_ImportsConnects_AndRunsWithoutErrors(string relative)
    {
        var path = FindReference(relative);
        if (path is null)
        {
            Assert.Skip($"testData/{relative} is not present");
            return;
        }
        var profile = AzMud.App.Session.LoopbackMud.CreateProfile();
        profile.Name = "Pkg " + Path.GetFileNameWithoutExtension(relative);
        var summary = await new AzMud.App.Services.CmudImportService().ImportSettingsAsync(path, profile);
        Assert.StartsWith("Imported", summary);
        profile.MapFile = null; // the package's map is not needed (and may not exist here)

        await using var h = await LoopbackHarness.StartAsync(profile: profile);
        var vm = h.ViewModel;
        // onLoad/onConnect handlers have run; exercise typed input, the prompt and a few MUD lines.
        vm.Input.Submit("look");
        vm.Input.Submit("east");
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "moved east");
        Receive(h, "\r\nYou are hungry.\r\nThe orc attacks you!\r\n\e[1;31mDanger\e[0m\r\n");
        vm.Input.Submit("#ECHO package test done");
        await WaitForLine(vm, "package test done");
        Ui.Drain();
        Assert.Empty(Errors(vm));
        Assert.NotEmpty(h.Profile.Root.Descendants());
    }

    [AvaloniaFact]
    public async Task LuaPrint_ExpandsColorAliases()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.ViewModel;

        vm.Input.Submit("#LUA {print('$RED$printprobe')}");
        await WaitForLine(vm, "printprobe");
        vm.Input.Submit("#LUA {Print('$GRN$printprobe2')}");
        await WaitForLine(vm, "printprobe2");

        var printLine = LastLine(vm, "printprobe");
        Assert.Equal("printprobe", printLine.Text); // token consumed, not shown literally
        Assert.NotEqual(AzMud.Core.Text.RgbColor.Default, printLine.StyleAt(0).Foreground);

        var print2Line = LastLine(vm, "printprobe2");
        Assert.Equal("printprobe2", print2Line.Text);
        Assert.NotEqual(AzMud.Core.Text.RgbColor.Default, print2Line.StyleAt(0).Foreground);
    }

    [AvaloniaFact]
    public async Task Show_ExpandsColorAliases_ButServerLinesDoNot()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.ViewModel;

        vm.Input.Submit("#SHOW $RED$showprobe");
        await WaitForLine(vm, "showprobe");
        var showLine = LastLine(vm, "showprobe");
        Assert.Equal("showprobe", showLine.Text);
        Assert.NotEqual(AzMud.Core.Text.RgbColor.Default, showLine.StyleAt(0).Foreground);

        // A line received from the MUD keeps the literal token: server lines bypass MudColorAliases.
        // (The loopback MUD prefixes a prompt, so match on the tail.)
        Receive(h, "\r\n$RED$serverprobe\r\n");
        await WaitForLine(vm, "serverprobe");
        var serverLine = LastLine(vm, "serverprobe");
        Assert.EndsWith("$RED$serverprobe", serverLine.Text);
        var redPos = serverLine.Text.IndexOf("$RED$", StringComparison.Ordinal);
        Assert.Equal(AzMud.Core.Text.RgbColor.Default, serverLine.StyleAt(redPos).Foreground);
    }

    private static AzMud.Core.Text.StyledLine LastLine(MainWindowViewModel vm, string text)
    {
        for (var i = vm.Output.FirstIndex; i < vm.Output.EndIndex; i++)
        {
            var line = vm.Output[i];
            if (line.Text.Contains(text, StringComparison.Ordinal)) return line;
        }
        throw new InvalidOperationException($"no output line containing '{text}'");
    }

    private static string? FindReference(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "testData", relative);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
