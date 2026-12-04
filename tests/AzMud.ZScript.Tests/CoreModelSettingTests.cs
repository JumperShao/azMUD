using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.ZScript.Patterns;

namespace AzMud.ZScript.Tests;

/// <summary>Settings the commands create in the Core model: functions, aliases, events, triggers, classes, keys, directions...</summary>
public sealed class CoreModelSettingTests : ScriptTestBase
{
    // ------------------------------------------------------------------ #FUNCTION / #VARFUNC

    [Fact]
    public void Function_CreatesFunctionSetting()
    {
        Run("#FUNCTION MySum($a,$b) {#RETURN ($a+$b)} Math");
        var fn = Profile.All<FunctionSetting>().Single();
        Assert.Equal("MySum", fn.Name);
        Assert.Equal(["$a", "$b"], fn.Parameters);
        Assert.Equal("#RETURN ($a+$b)", fn.Script);
        Assert.Equal(ScriptLanguage.ZScript, fn.Language);
        Assert.Equal("Math", fn.Parent!.Name);
        Assert.Empty(Profile.All<Variable>());
        Assert.Equal("4", EvalText("@MySum(1,3)"));
        Assert.Equal(7, Engine.CallUserFunction("MySum", [3, 4]).AsInteger());

        Run("#FUNCTION MySum($x) {#RETURN ($x*10)}");
        Assert.Equal(["$x"], Assert.Single(Profile.All<FunctionSetting>()).Parameters);
        Assert.Equal("20", EvalText("@MySum(2)"));
    }

    [Fact]
    public void Function_ListsFunctionSettings()
    {
        Run("#FUNCTION twice($n) {#RETURN ($n*2)};#VAR plain 1");
        Run("#FUNCTION");
        Assert.Equal(["twice($n) = #RETURN ($n*2)"], Host.Echoes);
        Run("#FUNCTION twice");
        Assert.Equal("twice($n) = #RETURN ($n*2)", Host.Echoes.Last());
    }

    [Fact]
    public void Function_TakesPrecedenceOverAVariableOfTheSameName()
    {
        Profile.Root.Add(new Variable { Name = "f", Type = VariableType.ExpandedString, Value = "variable" });
        Run("#FUNCTION f {#RETURN \"function\"}");
        Assert.Equal("function", EvalText("@f()"));
    }

    [Fact]
    public void Function_OtherLanguageBodyRunsThroughThatEngine()
    {
        var lua = new FakeEngine(ScriptLanguage.Lua) { Result = (_, ctx) => (long)ctx.Args.Count * 100 + ctx.Named["a"].Length };
        Host.OtherEngine = lua;
        var fn = Profile.Root.Add(new FunctionSetting { Name = "luafn", Language = ScriptLanguage.Lua, Script = "return 42" });
        fn.Parameters.Add("$a");
        Engine.SettingsChanged(fn);
        Assert.Equal("303", EvalText("@luafn(xyz,2)")); // %0 %1 %2, and $a = "xyz"
        Assert.Equal("return 42", lua.Runs.Single().Code);
        Assert.Same(fn, lua.Runs.Single().Context.Source);
        lua.Result = (_, _) => 2.5;
        Assert.Equal("5", EvalText("@luafn(1)*2"));
        lua.Result = (_, _) => null;
        Assert.Equal("", EvalText("@luafn(1)"));
    }

    [Fact]
    public void VarFunc_CreatesExpandedStringVariableWithParameters()
    {
        Run("#VARFUNC MySum($a,$b) {$a+$b}");
        var v = Profile.All<Variable>().Single();
        Assert.Equal("MySum", v.Name);
        Assert.Equal(VariableType.ExpandedString, v.Type);
        Assert.Equal(["$a", "$b"], v.Parameters);
        Assert.Equal("$a+$b", v.Value);
        Assert.Empty(Profile.All<FunctionSetting>());
        Assert.Equal("3", EvalText("@MySum(1,2)"));
        Run("#SHOW @MySum(1,2)");
        Assert.Equal("1+2", Host.Shown.Last());
        Assert.Equal("string", EvalText("%vartype(MySum)"));
    }

    [Fact]
    public void ExpandedStringVariableIsExpandedAsTextWhenRead()
    {
        Profile.Root.Add(new Variable { Name = "greet", Type = VariableType.ExpandedString, Value = "hi @who, %upper(x)" });
        SetVar("who", "Zugg");
        Assert.Equal("hi Zugg, X", EvalText("@greet"));
        Assert.Equal("say hi Zugg, X", EchoOf("#say say @greet"));
    }

    [Fact]
    public void LegacyExpressionVariableWithParametersInTheName()
    {
        Profile.Root.Add(new Variable { Name = "double($x)", Type = VariableType.Expression, Value = "$x*2" });
        Assert.Equal("10", EvalText("@double(5)"));
    }

    [Fact]
    public void VarType_GivesCmudNames_AndTakesCodesOrNames()
    {
        Run("a = 1;b = \"@a+1\";#VARFUNC c {1}");
        // cMUD 3.34 returns the type names of its XML files: auto, literal, record...
        Assert.Equal("auto", EvalText("%vartype(a)"));
        Assert.Equal("literal", EvalText("%vartype(b)"));
        Assert.Equal("string", EvalText("%vartype(c)"));
        Assert.Equal("", EvalText("%vartype(nosuch)"));
        Run("#CALL %vartype(a,2)");
        Assert.Equal(VariableType.ExpandedString, Find("a").Type);
        Run("#CALL %vartype(a,3)");
        Assert.Equal(VariableType.String, Find("a").Type);
        Run("#CALL %vartype(a,6)");
        Assert.Equal(VariableType.Array, Find("a").Type);
        Assert.Equal("array", EvalText("%vartype(a)"));
        Run("#CALL %vartype(a,8)");
        Assert.Equal("com", EvalText("%vartype(a)"));
        Run("#CALL %vartype(a,stringlist)");
        Assert.Equal(VariableType.StringList, Find("a").Type);
        Find("a").Type = VariableType.Json;
        Assert.Equal("record", EvalText("%vartype(a)"));
        Find("a").Type = VariableType.Expression;
        Assert.Equal("string", EvalText("%vartype(a)"));
    }

    private Variable Find(string name) => Profile.All<Variable>().Single(v => v.Name == name);

    // ------------------------------------------------------------------ alias parameters

    [Fact]
    public void Alias_ParametersAreKeptOutOfTheName()
    {
        Run("#ALIAS kk($target,$n) {kill $target $n}");
        var kk = Profile.All<Alias>().Single();
        Assert.Equal("kk", kk.Name);
        Assert.Equal(["$target", "$n"], kk.Parameters);
        Input("kk orc 2");
        Assert.Equal("kill orc 2", Host.Sent.Last());
        Run("#ALIAS");
        Assert.Equal("kk($target,$n) = kill $target $n", Host.Echoes.Last());
        Run("#ALIAS kk {kill %1}");
        Assert.Empty(Profile.All<Alias>().Single().Parameters);
    }

    [Fact]
    public void Alias_ParametersWithoutDollarAreBoundToo()
    {
        var a = Profile.Root.Add(new Alias { Name = "hit", Script = "kick $who" });
        a.Parameters.Add("who");
        Input("hit orc");
        Assert.Equal("kick orc", Host.Sent.Single());
    }

    [Fact]
    public void Alias_LegacyParameterListInTheNameStillWorks()
    {
        Profile.Root.Add(new Alias { Name = "old($x)", Script = "say $x" });
        Input("old hello");
        Assert.Equal("say hello", Host.Sent.Single());
    }

    [Fact]
    public void Alias_AutoAppendAddsUnusedArguments()
    {
        Profile.Root.Add(new Alias { Name = "k", Script = "kill", AutoAppend = true });
        Profile.Root.Add(new Alias { Name = "kk", Script = "kill %1", AutoAppend = true });
        Profile.Root.Add(new Alias { Name = "kn", Script = "kill %1" });
        var named = Profile.Root.Add(new Alias { Name = "kp", Script = "kill $t", AutoAppend = true });
        named.Parameters.Add("$t");
        Profile.Root.Add(new Alias { Name = "ka", Script = "kill %-1", AutoAppend = true });
        Input("k orc now");
        Input("kk orc fast");
        Input("kn orc fast");
        Input("kp troll quickly");
        Input("ka all of them");
        Input("k");
        Assert.Equal(["kill orc now", "kill orc fast", "kill orc", "kill troll quickly", "kill all of them", "kill"], Host.Sent);
    }

    [Fact]
    public void Alias_WithoutArgumentParsingGetsTheWholeTextAsParameterOne()
    {
        Profile.Root.Add(new Alias { Name = "s", Script = "say [%1] [%2]", ParseArguments = false });
        Input("s hello there  world");
        Assert.Equal("say [hello there  world] []", Host.Sent.Single());
    }

    [Fact]
    public void Rename_DropsTheLegacyParameterSuffix()
    {
        Profile.Root.Add(new Alias { Name = "kk($t)", Script = "kill $t" });
        Run("#RENAME kk kx");
        var a = Profile.All<Alias>().Single();
        Assert.Equal("kx", a.Name);
        Assert.Equal(["$t"], a.Parameters);
        Input("kx orc");
        Assert.Equal("kill orc", Host.Sent.Single());
        Run("#ALIAS go($dir) {$dir};#RENAME go walk");
        Assert.Equal("walk", Profile.All<Alias>().Last().Name);
        Assert.Equal(["$dir"], Profile.All<Alias>().Last().Parameters);
    }

    // ------------------------------------------------------------------ events

    [Fact]
    public void Event_NameIsTheEventAndIdIsSeparate()
    {
        Run("#EVENT onFoo($a,$b) {#show $a-$b}");
        var e = Profile.All<EventSetting>().Single();
        Assert.Equal("onFoo", e.EventName);
        Assert.Equal("", e.Name);
        Assert.Equal(["$a", "$b"], e.Parameters);
        Run("#RAISEEVENT onFoo 1 2");
        Assert.Equal("1-2", Host.Shown.Last());

        Profile.Root.Add(new EventSetting { Name = "myid", EventName = "onBar", Script = "#show bar" });
        Run("#EVENT onBar {#show second}");
        Assert.Equal(2, Profile.All<EventSetting>().Count(x => x.EventName == "onBar"));
        Run("#T- myid");
        Assert.False(Profile.All<EventSetting>().Single(x => x.Name == "myid").Enabled);
        Assert.Equal("0", EvalText("%class(myid,event)"));
        Assert.Equal("1", EvalText("%defined(onFoo,event)"));
        Run("#UNEVENT myid");
        Assert.DoesNotContain(Profile.All<EventSetting>(), x => x.Name == "myid");
        Run("#UNEVENT onBar;#UNEVENT onFoo");
        Assert.Empty(Profile.All<EventSetting>());
    }

    // ------------------------------------------------------------------ triggers

    [Fact]
    public void Trigger_TypeIsSetByEveryCreator()
    {
        Run("#TRIGGER {plain} {x}");
        Run("#TRIGGER (@a = 1) {x}");
        Run("#ONINPUT {^h$} {x}");
        Run("#MXPTRIG {send} {x}");
        Run("#TRIGGER {Room.Info} {x} \"\" gmcp");
        Run("#TRIGGER {Char} {x} \"\" {telnet|param=201}");
        Run("#TRIGGER (@b > 2) {x} \"\" LoopExp|param=3");
        Run("#REGEX {^(\\d+)$} {x}");
        var t = Profile.All<Trigger>().ToList();
        Assert.Equal(TriggerConditionType.Pattern, t[0].TriggerType);
        Assert.Equal(TriggerConditionType.Expression, t[1].TriggerType);
        Assert.Equal(TriggerConditionType.CommandInput, t[2].TriggerType);
        Assert.True(t[2].Has(TriggerFlags.OnInput));
        Assert.True(t[2].IsInputTrigger);
        Assert.Equal(TriggerConditionType.Mxp, t[3].TriggerType);
        Assert.Equal(TriggerConditionType.Gmcp, t[4].TriggerType);
        Assert.Equal(TriggerConditionType.Telnet, t[5].TriggerType);
        Assert.Equal(201, t[5].Param);
        Assert.Equal(TriggerConditionType.LoopExpression, t[6].TriggerType);
        Assert.Equal(3, t[6].Param);
        Assert.Equal(TriggerConditionType.Pattern, t[7].TriggerType);
        Assert.Equal(TriggerPatternType.Regex, t[7].PatternType);
    }

    [Fact]
    public void Trigger_LineColorVerbatimAndNoTrig()
    {
        Run("#TRIGGER {a*b} {#var hit 1} \"\" {verbatim|notrig|line=red}");
        var t = Profile.All<Trigger>().Single();
        Assert.Equal("a*b", t.Pattern);
        Assert.True(t.Has(TriggerFlags.Verbatim));
        Assert.True(t.Has(TriggerFlags.NoTriggerOnTrigger));
        Assert.Equal("red", t.LineColor);
        Host.ReceiveLine("axxb");
        Assert.Equal("", Var("hit"));
        Host.ReceiveLine("xa*b");
        Assert.Equal("1", Var("hit"));
        Run("#TRIGGER {a*b} {x}");
        Assert.Null(Profile.All<Trigger>().Single().LineColor);
        Assert.False(Profile.All<Trigger>().Single().Has(TriggerFlags.Verbatim));
    }

    [Fact]
    public void Condition_LineColorAndParam()
    {
        Run("#TRIGGER {start} {x};#COND {next} {y} {within|param=3|line=blue}");
        var c = Profile.All<Trigger>().Single().Conditions.Single();
        Assert.Equal(TriggerConditionType.WithinLines, c.ConditionType);
        Assert.Equal(3, c.Param);
        Assert.Equal("blue", c.LineColor);
    }

    [Fact]
    public void Trigger_AlarmTypeCreatesAnAlarm()
    {
        Run("#TRIGGER {*5} {#say tick} \"\" alarm");
        Run("#TEMP tid {+3} {#say once} Timers alarm");
        Assert.Empty(Profile.All<Trigger>());
        var alarms = Profile.All<Alarm>().ToList();
        Assert.Equal(2, alarms.Count);
        Assert.Equal("*5", alarms[0].TimeSpec);
        Assert.Equal("#say tick", alarms[0].Script);
        Assert.False(alarms[0].Temporary);
        Assert.Equal("tid", alarms[1].Name);
        Assert.True(alarms[1].Temporary);
        Assert.Equal("Timers", alarms[1].Parent!.Name);
    }

    [Fact]
    public void Trigger_VariableCapturesAreAssignedByTheHostEvenWithoutAScript()
    {
        Run("#TRIGGER {^HP: &hp/&{maxhp}} {} Stats");
        var t = Profile.All<Trigger>().Single();
        Assert.Equal("", t.Script);
        Host.ReceiveLine("HP: 42/100");
        Assert.Equal("42", Var("hp"));
        Assert.Equal("100", Var("maxhp"));
        Assert.All(Profile.All<Variable>(), v => Assert.Equal("Stats", v.Parent!.Name));
        Run("#TRIGGER {^Gold: &%d{char.Gold}} {#var seen %1}");
        Host.ReceiveLine("Gold: 7");
        Assert.Equal("7", Engine.GetVariable("char.Gold").AsString());
        Assert.Equal("7", Var("seen"));
    }

    [Fact]
    public void Trigger_VariableCaptureGroupsAreNotPassedAsNamedCaptures()
    {
        Run("#TRIGGER {^&who says ($msg:*)} {#var named %numparam;#var said $msg}");
        Host.ReceiveLine("Bob says hi");
        Assert.Equal("Bob", Var("who"));
        Assert.Equal("hi", Var("said"));
        Assert.Equal("2", Var("named"));
    }

    [Fact]
    public void Execute_NoLongerAssignsNamedCapturesItself()
    {
        var named = new Dictionary<string, string> { [PatternCompiler.EncodeCaptureVariable("hp")] = "5" };
        Run("#noop", new ScriptContext { Named = named });
        Assert.Empty(Profile.All<Variable>());
    }

    // ------------------------------------------------------------------ keys and classes

    [Fact]
    public void Key_OptionsBecomeMacroOptions()
    {
        Run("#KEY F1 {eat bread} {} {append|nosend}");
        Run("#KEY F2 {drink} \"\" chain");
        Run("#KEY F3 {look}");
        var keys = Profile.All<Macro>().ToDictionary(m => m.Key, m => m.Options);
        Assert.Equal(MacroOptions.Append, keys["F1"]);
        Assert.Equal(MacroOptions.DaisyChain | MacroOptions.Send, keys["F2"]);
        Assert.Equal(MacroOptions.Default, keys["F3"]);
        Run("#KEY F1 {eat bread}");
        Assert.Equal(MacroOptions.Default, Profile.All<Macro>().Single(m => m.Key == "F1").Options);
    }

    [Fact]
    public void Class_OptionsBecomeClassFlags()
    {
        Run("#CLASS Opts {enable|disable|remove|hidden|menu|setdef}");
        var opts = Profile.FindClassByName("Opts")!;
        Assert.Equal(ClassFlags.EnableOnConnect | ClassFlags.DisableOnConnect | ClassFlags.Remove | ClassFlags.Hidden | ClassFlags.SubMenu | ClassFlags.SetDefault, opts.Flags);
        Run("#CLASS Opts {hidden|menu}");
        Assert.Equal(ClassFlags.Hidden | ClassFlags.SubMenu, opts.Flags);
        Run("#CLASS");
        Assert.Contains("Opts: enabled {hidden|menu}", Host.Echoes);
        Run("#CLASS Opts 0");
        Assert.False(opts.Enabled);
        Assert.Equal(ClassFlags.Hidden | ClassFlags.SubMenu, opts.Flags);
    }

    [Fact]
    public void Class_SetDefaultPutsNewSettingsInTheRunningSettingsClass()
    {
        Run("#CLASS Auto {setdef};#CLASS Plain 1");
        Profile.FindClassByName("Auto")!.Add(new Alias { Name = "mk", Script = "#ALIAS made {x};newvar = 1" });
        Profile.FindClassByName("Plain")!.Add(new Alias { Name = "mk2", Script = "#ALIAS made2 {x}" });
        Engine.InvalidateCaches();
        Input("mk;mk2");
        Assert.Equal("Auto", Profile.All<Alias>().Single(a => a.Name == "made").Parent!.Name);
        Assert.Equal("Auto", Profile.All<Variable>().Single(v => v.Name == "newvar").Parent!.Name);
        Assert.True(Profile.All<Alias>().Single(a => a.Name == "made2").Parent!.IsRoot);
    }

    [Fact]
    public void Module_IsAClassOfObjectTypeModule()
    {
        Run("#MODULE Lib");
        var lib = Profile.Root.FindClass("Lib")!;
        Assert.Equal(ClassObjectType.Module, lib.ObjectType);
        Assert.True(lib.IsObject);
        Assert.Equal(ClassFlags.None, lib.Flags);
    }

    // ------------------------------------------------------------------ transient and sorted variables

    [Fact]
    public void TempVarAndNoSaveMarkSettingsTransient()
    {
        Run("#TEMPVAR passwd secret");
        Assert.True(Find("passwd").Transient);
        Assert.False(Find("passwd").UseDefault);
        Run("myvar = 0;#NOSAVE myvar");
        Assert.True(Find("myvar").Transient);
        Run("#NOSAVE myvar 1");
        Assert.False(Find("myvar").Transient);
        Run("#alias a1 {x};#NOSAVE a1 0 alias");
        Assert.True(Profile.All<Alias>().Single().Transient);
        Run("#NOSAVE nothing");
        Assert.Contains(Host.Errors, e => e.Contains("nothing"));
    }

    [Fact]
    public void Sort_SetsTheSortedFlag()
    {
        Run("List = {Zugg|Darker|Chiara};#SORT List");
        Assert.Equal("Chiara|Darker|Zugg", Var("List"));
        Assert.True(Find("List").Sorted);
        Run("#ADDITEM List Fang");
        Assert.Equal("Chiara|Darker|Fang|Zugg", Var("List"));
        Run("#SORT List 0;#ADDITEM List ABC");
        Assert.False(Find("List").Sorted);
        Assert.Equal("Chiara|Darker|Fang|Zugg|ABC", Var("List"));
        Find("List").Sorted = true; // e.g. imported with sorted="1"
        Run("#ADDITEM List Bob");
        Assert.Equal("Bob|Chiara|Darker|Fang|Zugg|ABC", Var("List"));
    }

    // ------------------------------------------------------------------ directions

    [Fact]
    public void Dir_CreatesDirectionSettingsAndMaterialisesTheStockDirections()
    {
        Run("#DIR ns \"n|north\" n");
        var dirs = Profile.All<DirectionSetting>().ToList();
        Assert.Equal(10, dirs.Count);
        var n = dirs.Single(d => d.Character == "n");
        Assert.Equal("s", n.ReverseCharacter);
        Assert.Equal(["n", "north"], n.Commands);
        Assert.Equal(Direction.North, n.MapDirection);
        Run("#DIR q \"quit\" none Extra");
        var q = Profile.All<DirectionSetting>().Single(d => d.Character == "q");
        Assert.Null(q.MapDirection);
        Assert.Null(q.ReverseCharacter);
        Assert.Equal("Extra", q.Parent!.Name);
        Run("#DIR z \"zap\" upwards");
        Assert.Equal(Direction.Other, Profile.All<DirectionSetting>().Single(d => d.Character == "z").MapDirection);
        Input(".2n3q");
        Assert.Equal(["n", "n", "quit", "quit", "quit"], Host.Sent);
        Assert.Equal("1", EvalText("%defined(q,dir)"));
    }

    [Fact]
    public void Speedwalk_UsesTheProfilesDirectionSettings()
    {
        Profile.Root.Add(new DirectionSetting { Character = "f", ReverseCharacter = "b", MapDirection = Direction.North, Commands = { "forward", "fw" } });
        Profile.Root.Add(new DirectionSetting { Character = "b", ReverseCharacter = "f", MapDirection = Direction.South, Commands = { "back" } });
        var hidden = Profile.Root.ResolveClass("Off", create: true)!;
        hidden.Add(new DirectionSetting { Character = "x", Commands = { "xyzzy" } });
        hidden.SetEnabledTree(false); // a folder toggle writes its whole subtree
        Engine.SettingsChanged(null);
        Input(".2fb");
        Assert.Equal(["forward", "forward", "back"], Host.Sent);
        Assert.Null(Engine.Directions.Get('n'));
        Assert.Null(Engine.Directions.Get('x'));
        Assert.Equal(".f2b", EvalText("%pathreverse(2fb)"));
        var t = Engine.Compile("^go %t$", TriggerPatternType.ZMud, false);
        Assert.Matches(t, "go fw");
        Assert.DoesNotMatch(t, "go north");
    }

    [Fact]
    public void Directions_FallBackToTheStockDirectionsWithoutSettings()
    {
        Input(".hj");
        Assert.Equal(["nw", "ne"], Host.Sent);
        Assert.Empty(Profile.All<DirectionSetting>());
        Assert.Matches(Engine.Compile("^%t$", TriggerPatternType.ZMud, false), "north");
    }

    [Fact]
    public void Directions_PatternCacheFollowsDirectionChanges()
    {
        var before = Engine.Compile("^go %t$", TriggerPatternType.ZMud, false);
        Assert.DoesNotMatch(before, "go forward");
        Run("#DIR f forward");
        AssertNoErrors();
        Assert.Equal(["forward"], Engine.Directions.Get('f')!.Commands);
        Assert.Matches(Engine.Compile("^go %t$", TriggerPatternType.ZMud, false), "go forward");
    }

    [Fact]
    public void Directions_LegacyProfileOptionIsMigratedToSettings()
    {
        Profile.Options["ZScript.Directions"] = "o\ti\tout|leave\tOut\nn\ts\tn|north\tNorth";
        Engine.InvalidateCaches();
        Assert.Equal(["out", "leave"], Engine.Directions.Get('o')!.Commands);
        Assert.False(Profile.Options.ContainsKey("ZScript.Directions"));
        Assert.Equal(2, Profile.All<DirectionSetting>().Count());
        Assert.Equal(Direction.Out, Profile.All<DirectionSetting>().First().MapDirection);
    }

    [Fact]
    public void UnDir_RemovesTheSettingAndKeepsTheOthers()
    {
        Run("#UNDIR h");
        Assert.Equal(9, Profile.All<DirectionSetting>().Count());
        Assert.Null(Engine.Directions.Get('h'));
        Assert.NotNull(Engine.Directions.Get('n'));
    }

    // ------------------------------------------------------------------ menus, tab words, locations

    [Fact]
    public void Menu_DefinesMenuItems()
    {
        Run("#MENU Kill {kill %selword}");
        Run("#MENU eat \"Eat\" {} \"\" \"MySubMenu\"");
        Run("#MENU 1 First {look}");
        var items = Profile.Root.Children.OfType<MenuItem>().ToList();
        Assert.Equal(["First", "Kill", "Eat"], items.Select(m => m.Caption));
        Assert.Equal("kill %selword", items[1].Script);
        Assert.Equal("eat", items[2].Name);
        Assert.Equal("MySubMenu", items[2].SubMenuClass);
        Assert.Equal("", items[0].Name);
        Run("#MENU Kill {kill @target}");
        Assert.Equal("kill @target", Profile.All<MenuItem>().Single(m => m.Caption == "Kill").Script);
        Run("#MENU");
        Assert.Contains("Kill = kill @target", Host.Echoes);
        Assert.Equal("1", EvalText("%defined(eat,menu)"));
        Run("#UNMENU Kill;#UNMENU eat");
        Assert.Equal(["First"], Profile.All<MenuItem>().Select(m => m.Caption));
    }

    [Fact]
    public void Menu_OneArgumentRunsAUiCommand()
    {
        Run("#MENU {File|Exit}");
        Assert.Equal(("azMUD.UiCommand", "File|Exit"), (Host.Events.Single().Name, Host.Events.Single().Args[0]));
        var ui = new FakeUi();
        Host.FakeUi = ui;
        Run("#MENU {File|Exit}");
        Assert.Equal(["File|Exit"], ui.Commands);
        Assert.Single(Host.Events);
    }

    [Fact]
    public void Tab_DefinesTabWords()
    {
        Run("#TAB zugg");
        Run("#TAB darker {Darker the Great} Words");
        var words = Profile.All<TabWord>().ToList();
        Assert.Equal(["zugg", "darker"], words.Select(w => w.Name));
        Assert.Null(words[0].Value);
        Assert.Equal("Darker the Great", words[1].Value);
        Assert.Equal("Words", words[1].Parent!.Name);
        Run("#TAB");
        Assert.Equal(["zugg", "darker = Darker the Great"], Host.Echoes);
        Assert.Equal("1", EvalText("%defined(zugg,tab)"));
        Run("#UNTAB zugg");
        Assert.Equal(["darker"], Profile.All<TabWord>().Select(w => w.Name));
    }

    [Fact]
    public void Location_CreatesLocationSettings()
    {
        var map = new FakeMap();
        map.AddRoom(1, "Temple", (Direction.North, "n", 2));
        map.AddRoom(2, "Market", (Direction.South, "s", 1));
        map.CurrentRoomId = 2;
        Host.FakeMap = map;
        Run("#LOC Dog");
        var dog = Profile.All<LocationSetting>().Single();
        Assert.Equal("Dog", dog.Name);
        Assert.Equal(2, dog.RoomId);
        Assert.Equal(new AzMud.Core.Text.RgbColor(0, 0, 255), dog.Color);
        Run("#LOC Dog 1 red");
        Assert.Equal(1, dog.RoomId);
        Assert.Equal(new AzMud.Core.Text.RgbColor(128, 0, 0), dog.Color);
        Run("#LOC Cat yellow");
        var cat = Profile.All<LocationSetting>().Single(l => l.Name == "Cat");
        Assert.Equal(2, cat.RoomId);
        Assert.Equal(new AzMud.Core.Text.RgbColor(255, 255, 0), cat.Color);
        Run("#WALK :Dog");
        Assert.Equal(["s"], Host.Sent);
        Assert.Equal("Temple", EvalText("%roomname(:Dog)"));
        Run("#LOC");
        Assert.Equal(["Dog: 1", "Cat: 2"], Host.Echoes);
        Assert.Equal("1", EvalText("%defined(Cat,location)"));
        Run("#UNLOC Cat");
        Assert.Single(Profile.All<LocationSetting>());
    }

    // ------------------------------------------------------------------ buttons and gauges

    [Fact]
    public void Button_FullExportForm()
    {
        Run("#BUTTON 0 {Off} {cmd on} {On} {cmd off} {@state} {stateVar} {icon.bmp} {} {80} {24} {} {5} {10} {red} {green} {} {-1} {Buttons} {top} {The tip} {mybutton} {2}");
        var b = Profile.All<Button>().Single();
        Assert.Equal("mybutton", b.Name);
        Assert.Equal("Off", b.Caption);
        Assert.Equal("cmd on", b.Script);
        Assert.Equal("On", b.OffCaption);
        Assert.Equal("cmd off", b.OffScript);
        Assert.Equal(ButtonType.Toggle, b.Type);
        Assert.Equal("stateVar", b.Variable);
        Assert.Equal("The tip", b.ToolTip);
        Assert.Equal("Buttons", b.Parent!.Name);
        Assert.Equal("@state", b.GetExtension("button.value"));
        Assert.Equal("icon.bmp", b.GetExtension("button.image"));
        Assert.Null(b.GetExtension("button.autoSize"));
        Assert.Equal("80", b.GetExtension("button.width"));
        Assert.Equal("24", b.GetExtension("button.height"));
        Assert.Equal("5", b.GetExtension("button.top"));
        Assert.Equal("10", b.GetExtension("button.left"));
        Assert.Equal("red", b.GetExtension("button.offColor"));
        Assert.Equal("green", b.GetExtension("button.color"));
        Assert.Equal("-1", b.GetExtension("button.margin"));
        Assert.Equal("top", b.GetExtension("button.options"));
        Assert.Equal("2", b.GetExtension("button.panel"));
        Assert.Null(b.GetExtension("button.number"));
    }

    [Fact]
    public void Button_KindsAndNumber()
    {
        Run("#BUTTON 0 {} {} {} {} {} {} {} {} {} {} {} {} {} {} {} {Separ}");
        Run("#BUTTON 0 {HP} {} {} {} {@hp} {} {} {} {} {} {} {} {} {} {} {Gauge|red|blue|@maxhp|@low}");
        Run("#BUTTON 0 {Spells} {SpellMenu} {} {} {} {} {} {} {} {} {} {} {} {} {} {Menu}");
        Run("#BUTTON test {Test Button} {look}");
        var b = Profile.All<Button>().ToList();
        Assert.Equal([ButtonType.Separator, ButtonType.Gauge, ButtonType.Menu, ButtonType.Push], b.Select(x => x.Type));
        Assert.Equal("red|blue|@maxhp|@low", b[1].GetExtension("button.kind"));
        Run("#BUTTON 4 {Renamed} {look again}");
        Assert.Equal("Renamed", b[3].Caption);
        Assert.Equal("4", b[3].GetExtension("button.number"));
    }

    [Fact]
    public void Gauge_LowValueAndColours()
    {
        Run("#GAUGE hp \"hp\" @hp @maxhp (@maxhp/10) \"\" \"blue\" \"red\" \"black\"");
        var g = Profile.All<Gauge>().Single();
        Assert.Equal("(@maxhp/10)", g.LowExpression);
        Assert.Equal("blue", g.Color);
        Assert.Equal("red", g.GetExtension("gauge.lowColor"));
        Assert.Equal("black", g.GetExtension("gauge.backColor"));
    }
}
