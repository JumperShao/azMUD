using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using AzMud.ZScript.Patterns;

namespace AzMud.ZScript.Tests;

/// <summary>
/// The engine's side of the host contract: CompilePattern, SettingsChanged, host-provided captures and positions,
/// trigger control, the IClientUi (with asynchronous dialogs), Run/Abort and the mapper.
/// </summary>
public sealed class CoreModelRuntimeTests : ScriptTestBase
{
    // ------------------------------------------------------------------ CompilePattern

    [Fact]
    public void CompilePattern_ReportsDependenciesAndCaptures()
    {
        SetVar("max", "100");
        var p = Engine.CompilePattern("^HP: &hp/@max &%d{char.Gold}", TriggerPatternType.ZMud, caseSensitive: false);
        Assert.Equal(["max"], p.VariableDependencies);
        Assert.Equal("hp", p.VariableCaptures[PatternCompiler.EncodeCaptureVariable("hp")]);
        Assert.Equal("char.Gold", p.VariableCaptures[PatternCompiler.EncodeCaptureVariable("char.Gold")]);
        var m = p.Regex.Match("HP: 42/100 7");
        Assert.True(m.Success);
        Assert.Equal("42", m.Groups[1].Value);
        Assert.Equal("7", m.Groups[PatternCompiler.EncodeCaptureVariable("char.Gold")].Value);

        var r = Engine.CompilePattern("^(?hp:\\d+) of @max$", TriggerPatternType.Regex, caseSensitive: true);
        Assert.Equal(["max"], r.VariableDependencies);
        Assert.Equal("hp", r.VariableCaptures.Single().Value);
        Assert.Empty(Engine.CompilePattern("plain", TriggerPatternType.ZMud, false).VariableCaptures);
    }

    [Fact]
    public void CompilePattern_IsRecompiledWhenAVariableChanges()
    {
        Run("targets = {orc|troll}");
        var before = Engine.CompilePattern("^kill @targets$", TriggerPatternType.ZMud, false);
        Assert.Same(before, Engine.CompilePattern("^kill @targets$", TriggerPatternType.ZMud, false)); // cached
        Assert.Matches(before.Regex, "kill orc");
        Run("targets = {elf}");
        Assert.Matches(Engine.CompilePattern("^kill @targets$", TriggerPatternType.ZMud, false).Regex, "kill elf");
        // The host is told about the variable only: it recompiles the patterns that depend on it.
        Assert.DoesNotContain(null, Host.ChangedSettings);
        Assert.Contains(Host.ChangedSettings, s => s is Variable { Name: "targets" });
    }

    [Fact]
    public void SettingsChanged_DropsPatternsOfVariablesChangedElsewhere()
    {
        Run("targets = {orc|troll}");
        Assert.Matches(Engine.Compile("^kill @targets$", TriggerPatternType.ZMud, false), "kill orc");
        var v = Profile.All<Variable>().Single();
        v.Value = "elf"; // changed by the host, the UI or another engine
        Engine.SettingsChanged(v);
        var after = Engine.Compile("^kill @targets$", TriggerPatternType.ZMud, false);
        Assert.Matches(after, "kill elf");
        Assert.DoesNotMatch(after, "kill orc");
    }

    [Fact]
    public void SettingsChanged_InvalidatesTheAliasAndVariableIndexes()
    {
        Input("warmup");
        Assert.Equal("", EvalText("@late"));
        var alias = Profile.Root.Add(new Alias { Name = "fresh", Script = "say fresh" });
        var late = Profile.Root.ResolveClass("Late", create: true)!.Add(new Variable { Name = "late", Value = "1" });
        Engine.SettingsChanged(alias);
        Engine.SettingsChanged(late);
        Input("fresh");
        Assert.Equal("say fresh", Host.Sent.Last());
        Assert.Equal("1", EvalText("@late"));
        var fn = Profile.Root.Add(new FunctionSetting { Name = "ff", Script = "#RETURN 5" });
        Engine.SettingsChanged(fn);
        Assert.Equal("5", EvalText("@ff()"));
    }

    [Fact]
    public void SettingsChanged_DoesNotCallTheHostBack()
    {
        var before = Host.SettingsChanges;
        Engine.SettingsChanged(null);
        Engine.SettingsChanged(new Variable { Name = "x" });
        Engine.SettingsChanged(new DirectionSetting { Character = "q" });
        Assert.Equal(before, Host.SettingsChanges);
    }

    // ------------------------------------------------------------------ %t and %x from host data

    [Fact]
    public void StateCaptures_NumberTheGroupsOfAllFiredStates()
    {
        var ctx = new ScriptContext
        {
            Args = ["c", "c"],
            StateCaptures = [["a b", "a", "b"], [], ["c d", "c", "d"]],
        };
        Run("#say %t1 %t2 %t3 %t4 [%t5]", ctx);
        Assert.Equal("a b c d []", Host.Echoes.Single());
    }

    [Fact]
    public void StateCaptures_ReachCalledAliases()
    {
        Run("#alias show {#say %t2}");
        Engine.Execute("show", new ScriptContext { StateCaptures = [["x", "1"], ["y", "2"]] });
        Assert.Equal("2", Host.Echoes.Single());
    }

    [Fact]
    public void GroupSpans_GiveTheCapturePositions()
    {
        Run("#TRIGGER {aa (aa)} {#var pos %x1;#var whole %x0}");
        Host.ReceiveLine("aa aa");
        Assert.Equal("4 5", Var("pos")); // a text search would find the first "aa"
        var line = new LineContext(new StyledLine("0123456789")) { GroupSpans = [new MatchSpan(0, 10), new MatchSpan(2, 3), MatchSpan.None] };
        Run("#var x1 %x1;#var x2 {[%x2]}", new ScriptContext { Args = ["0123456789", "234", ""], Line = line });
        Assert.Equal("3 5", Var("x1"));
        Assert.Equal("[]", Var("x2"));
    }

    [Fact]
    public void PartialSubstitutionUsesTheSpans()
    {
        Run("#TRIGGER {(%w) tells (%w)} {#PSUB {<%2>} %x2}");
        var ctx = Host.ReceiveLine("Bob tells Bob");
        Assert.Equal("Bob tells <Bob>", ctx.Line.Text);
    }

    // ------------------------------------------------------------------ trigger control

    [Fact]
    public void Ignore_TogglesTriggerProcessing()
    {
        Run("#IGNORE");
        Assert.True(Host.IgnoreTriggers);
        Run("#IGNORE");
        Assert.False(Host.IgnoreTriggers);
        Run("#IG 1");
        Assert.True(Host.IgnoreTriggers);
        Run("#TRIGGER {hello} {#var seen 1}");
        Host.ReceiveLine("hello");
        Assert.Equal("", Var("seen"));
        Run("#IG 0");
        Host.ReceiveLine("hello");
        Assert.Equal("1", Var("seen"));
    }

    [Fact]
    public void GagCommandsUseTheTriggerControl()
    {
        Run("#GAGON;#GAGON");
        Assert.Equal(2, Host.GagLevel);
        Run("#GAGOFF");
        Assert.Equal(1, Host.GagLevel);
        Run("#GAGON;#GAGOFF 1");
        Assert.Equal(0, Host.GagLevel);
        Run("#GAGBLOCK");
        Assert.True(Host.GagBlock);
        Run("#GAGON;#GAGOFF");
        Assert.False(Host.GagBlock);
        Assert.Empty(Profile.All<Trigger>());
    }

    [Fact]
    public void GagLog_ExcludesTheLineFromTheLog()
    {
        Run("#TRIGGER {secret} {#GAGLOG}");
        var ctx = Host.ReceiveLine("a secret line");
        Assert.True(ctx.ExcludeFromLog);
        Assert.False(ctx.Gagged);
        Assert.False(Host.ReceiveLine("public").ExcludeFromLog);
    }

    [Fact]
    public void InternalTriggersAreTransient()
    {
        Run("#C+ temp;#SETPROMPT \"<\" hp");
        Run("#WAITFOR {ready}");
        var internals = Profile.Root.Children.OfType<Trigger>().ToList();
        Assert.Equal(3, internals.Count);
        Assert.All(internals, t => Assert.True(t.Transient));
        Host.ReceiveLine("ready");
    }

    // ------------------------------------------------------------------ IClientUi

    private FakeUi UseUi()
    {
        var ui = new FakeUi();
        Host.FakeUi = ui;
        return ui;
    }

    [Fact]
    public void Ui_ReceivesWindowTextMessagesAndCommands()
    {
        var ui = UseUi();
        Run("#WINDOW tell {Zugg tells you hi};#WINDOW empty;#MESSAGE 5 Quick message;#INPUT {get @item} 1;#URL http://x.org/;#CMD Aliases;#CMD Frobnicate");
        Assert.Equal([("tell", (string?)"Zugg tells you hi"), ("empty", null)], ui.WindowLines);
        Assert.Equal(("Quick message", TimeSpan.FromSeconds(5)), ui.Messages.Single());
        Assert.Equal(("get ", true), ui.CommandLines.Single());
        Assert.Equal(["http://x.org/"], ui.Urls);
        Assert.Equal(["Aliases", "Frobnicate"], ui.Commands);
        Assert.Contains(Host.Errors, e => e.Contains("Frobnicate"));
        Assert.Empty(Host.Events);
    }

    [Fact]
    public void Ui_CaptureSendsTheStyledLine()
    {
        var ui = UseUi();
        Run("#TRIGGER {tells you} {#CAP tell;#GAG}");
        Host.ReceiveLine("Bob tells you hi");
        Run("#C+ log");
        Host.ReceiveLine("captured");
        Run("#C-");
        Host.ReceiveLine("not captured");
        Assert.Equal([("tell", (string?)"Bob tells you hi"), ("log", "captured")], ui.WindowLines);
    }

    [Fact]
    public void Ui_LoggingAndSaving()
    {
        var ui = UseUi();
        Run("#LOG test.txt new");
        Assert.Equal(("test.txt", false), ui.LogStarts.Single());
        Run("#LOG");
        Assert.Equal(1, ui.LogStops);
        Run("#LOG");
        Assert.Equal((null, true), ui.LogStarts.Last());
        Run("#LOG other.txt");
        Assert.Equal(("other.txt", true), ui.LogStarts.Last());
        Run("#WRITELOG \"This is a test\";#SAVE");
        Assert.Equal(["This is a test"], ui.LogLines);
        Assert.Equal(1, ui.Saves);
        Assert.Empty(Host.Events);
    }

    [Fact]
    public void Ui_StatusItems()
    {
        var ui = UseUi();
        Run("#var gold 5;#STATUS {Gold: @gold} \"\" goldbar;#STWIN {HP: 10}");
        Assert.Equal([("goldbar", "Gold: 5"), ("stwin", "HP: 10")], ui.StatusItems);
        // The status line is made of the #STATUS items; the #STWIN text goes to the status window item.
        Assert.Equal("Gold: 5", Host.Statuses.Last());
    }

    [Fact]
    public void Prompt_WaitsForTheAnswer()
    {
        var ui = UseUi();
        Run("tank = Bob;#PROMPT tank \"Enter the tank\";#say tank is @tank");
        Assert.Equal(("Enter the tank", (string?)"Bob", false), ui.Prompts.Single());
        Assert.Empty(Host.Echoes);
        ui.CompletePrompt("Zugg");
        Assert.Equal(["tank is Zugg"], Host.Echoes);
        Run("#PROMPT password \"Password\" \"*\";#say done");
        Assert.True(ui.Prompts.Last().Password);
        ui.CompletePrompt(null); // cancelled: nothing is assigned, the script goes on
        Assert.Equal("done", Host.Echoes.Last());
        Assert.Equal("", Var("password"));
    }

    [Fact]
    public void Pick_RunsTheSelectedCommands()
    {
        var ui = UseUi();
        Run("#PICK {p:Select an action:} {o:1} {kill:kill orc} {*stun:stun orc} {look}");
        var (caption, items, multiple) = ui.Picks.Single();
        Assert.Equal("Select an action:", caption);
        Assert.False(multiple);
        Assert.Equal(["kill", "stun", "look"], items.Select(i => i.Caption));
        Assert.Equal([false, true, false], items.Select(i => i.Selected));
        ui.CompletePick(1, 2);
        Assert.Equal(["stun orc", "look"], Host.Sent);

        Run("mob = troll;#VAR Actions \"p:Pick|kill @mob|kick @mob\";#PICK {@Actions}");
        Assert.Equal(["kill troll", "kick troll"], ui.Picks.Last().Items.Select(i => i.Caption));
        Assert.True(ui.Picks.Last().Multiple);
        ui.CompletePick(null);
        Assert.Equal(2, Host.Sent.Count);
    }

    [Fact]
    public void YesNo_RunsTheCommandsOfTheButtonPressed()
    {
        var ui = UseUi();
        Run("#YESNO \"Sac the corpse?\" {sac corpse}");
        var (question, buttons) = ui.Questions.Single();
        Assert.Equal("Sac the corpse?", question);
        Assert.Equal([new DialogButton("Yes", true), new DialogButton("No")], buttons);
        ui.CompleteYesNo(0);
        Assert.Equal(["sac corpse"], Host.Sent);

        Run("#YESNO \"Where?\" {Temple:say temple} {*Guild:say guild} {Home:say home}");
        Assert.Equal([new DialogButton("Temple"), new DialogButton("Guild", true), new DialogButton("Home")], ui.Questions.Last().Buttons);
        ui.CompleteYesNo(1);
        Assert.Equal("say guild", Host.Sent.Last());
        Run("#YESNO \"Again?\" {say yes} {say no}");
        ui.CompleteYesNo(null);
        Assert.Equal(2, Host.Sent.Count);
    }

    [Fact]
    public void DialogCommandsWithoutUiWarn()
    {
        Run("#PROMPT x;#YESNO q {y}");
        Assert.Contains(Host.Errors, e => e.Contains("#PROMPT") && e.Contains("user interface"));
        Assert.Contains(Host.Errors, e => e.Contains("#YESNO") && e.Contains("user interface"));
    }

    [Fact]
    public void PromptFunction_SuspendsTheStatementUntilAnswered()
    {
        var ui = UseUi();
        Run("#var x %prompt(500,\"How many?\");#say x=@x");
        Assert.Equal(("How many?", (string?)"500", false), ui.Prompts.Single());
        Assert.Empty(Host.Echoes);
        ui.CompletePrompt("7");
        Assert.Equal(["x=7"], Host.Echoes);
        Assert.Single(ui.Prompts);
        Assert.Equal(0, Engine.PendingScripts);
    }

    [Fact]
    public void YesNoFunction_InAnIf()
    {
        var ui = UseUi();
        Run("#if (%yesno(\"Quit?\")) {#say yes} {#say no}");
        ui.CompleteYesNo(0);
        Run("#if (%yesno(\"Quit?\")) {#say yes} {#say no}");
        ui.CompleteYesNo(1);
        Run("#if (%yesno(\"Quit?\")) {#say yes} {#say no}");
        ui.CompleteYesNo(null);
        Assert.Equal(["yes", "no", "no"], Host.Echoes);
        // Without buttons cMUD shows Yes, No and Cancel; Cancel is false, as No is.
        Assert.All(ui.Questions, q => Assert.Equal(["Yes", "No", "Cancel"], q.Buttons.Select(b => b.Caption)));
        Run("#if (%yesno(\"Quit?\")) {#say yes} {#say no}");
        ui.CompleteYesNo(2);
        Assert.Equal("no", Host.Echoes.Last());
        Run("#say %yesno(\"Where?\",\"a\",\"b\",\"c\")");
        ui.CompleteYesNo(2);
        Assert.Equal("3", Host.Echoes.Last());
    }

    [Fact]
    public void DialogFunctions_SeveralInOneStatementAreShownOnce()
    {
        var ui = UseUi();
        Run("#say %prompt(\"\",\"A\") and %prompt(\"\",\"B\")");
        ui.CompletePrompt("1");
        Assert.Empty(Host.Echoes);
        ui.CompletePrompt("2");
        Assert.Equal(["1 and 2"], Host.Echoes);
        Assert.Equal(["A", "B"], ui.Prompts.Select(p => p.Caption));
    }

    [Fact]
    public void DialogFunctions_InsideAFunctionBody()
    {
        var ui = UseUi();
        Run("#FUNCTION ask($q) {#RETURN %prompt(\"\",$q)};#say [@ask(Name?)]");
        Assert.Equal("Name?", ui.Prompts.Single().Caption);
        ui.CompletePrompt("Zugg");
        Assert.Equal(["[Zugg]"], Host.Echoes);
    }

    [Fact]
    public void DialogFunctions_InsideLoopsAndBlocks()
    {
        var ui = UseUi();
        Run("#loop 2 {#say %i:%prompt(\"\",\"Q\")};#say end");
        ui.CompletePrompt("a");
        ui.CompletePrompt("b");
        Assert.Equal(["1:a", "2:b", "end"], Host.Echoes);
    }

    [Fact]
    public void DialogFunctions_AnsweredImmediately()
    {
        var ui = UseUi();
        ui.AnswerImmediately = true;
        ui.PromptAnswer = "typed";
        ui.PickAnswer = [1, 2];
        ui.YesNoAnswer = 0;
        Assert.Equal("typed", EvalText("%prompt(\"d\",\"Q\",\"*\")"));
        Assert.True(ui.Prompts.Single().Password);
        Assert.Equal("bee|c", EvalText("%pick(\"p:Choose\",\"a\",\"b:bee\",\"c\")"));
        Assert.Equal("Choose", ui.Picks.Single().Caption);
        ui.PickAnswer = [0];
        Assert.Equal("a", EvalText("%pick(\"o:1\",\"a\",\"b\")"));
        Assert.False(ui.Picks.Last().Multiple);
        Assert.Equal("1", EvalText("%yesno(\"Sure?\")"));
        ui.PromptAnswer = null;
        Assert.Equal("", EvalText("%prompt()"));
    }

    [Fact]
    public void DialogFunctions_CannotWaitInHostEvaluations()
    {
        UseUi();
        Assert.Equal("", Engine.Evaluate("%prompt(\"\",\"Q\")", new ScriptContext()));
        Assert.Contains(Host.Errors, e => e.Contains("cannot wait"));
    }

    [Fact]
    public void Abort_CancelsAWaitingDialog()
    {
        var ui = UseUi();
        Run("#var x %prompt(\"\",\"Q\");#say after");
        Run("#PROMPT y;#say after2");
        Assert.Equal(2, ui.OpenDialogs);
        Engine.Abort();
        Assert.Empty(Host.Echoes);
        Assert.Equal(0, Engine.PendingScripts);
    }

    // ------------------------------------------------------------------ Run / Abort

    [Fact]
    public void Run_ReturnsTheResultAsADotNetValue()
    {
        Assert.Equal(42L, Engine.Run("#RETURN (%1*2)", Args("21")));
        Assert.Equal(1.5, Engine.Run("#RETURN 1.5", new ScriptContext()));
        Assert.Equal("abc", Engine.Run("#RESULT abc;#say side effect", new ScriptContext()));
        Assert.Equal("side effect", Host.Echoes.Single());
        Assert.Null(Engine.Run("#say no result", new ScriptContext()));
        Assert.Null(Engine.Run("#RETURN", new ScriptContext()));
        Assert.Equal("a|b", Engine.Run("#RETURN {a|b}", new ScriptContext()));
        var named = new ScriptContext { Named = new Dictionary<string, string> { ["who"] = "Zugg" } };
        Assert.Equal("hi Zugg", Engine.Run("#RETURN {hi $who}", named));
        Assert.Null(Engine.Run("#WAIT 10;#RETURN 1", new ScriptContext()));
        Host.AdvanceMs(20);
    }

    [Fact]
    public void Abort_StopsWaitsThreadsAndLoops()
    {
        Run("#WAIT 1000;#say after wait");
        Run("#WAITFOR {never} 0;#say after waitfor");
        Run("#WAITSIGNAL sig;#say after signal");
        Run("#THREAD worker {#while (1) {#wait 10;#add n 1}}");
        Host.AdvanceMs(55);
        var n = Var("n");
        Assert.NotEqual("", n);
        Engine.Abort();
        Host.AdvanceMs(2000);
        Run("#SIGNAL sig");
        Assert.Equal(n, Var("n"));
        Assert.Empty(Host.Echoes);
        Assert.Equal(0, Engine.PendingScripts);
        Assert.Empty(Profile.All<Trigger>());
        Run("#WAIT 10;#say fresh");
        Host.AdvanceMs(20);
        Assert.Equal(["fresh"], Host.Echoes);
    }

    // ------------------------------------------------------------------ mapper

    [Fact]
    public void Mapper_NoDirOkAndEverySentCommand()
    {
        var map = new FakeMap();
        map.AddRoom(1, "Temple", (Direction.Other, "enter portal", 2));
        map.CurrentRoomId = 1;
        Host.FakeMap = map;
        Input("look;n;enter portal;say hi");
        Assert.Equal(["look", "n", "enter portal", "say hi"], map.Notified);
        Assert.Equal(["n", "enter portal"], map.Moves);
        Run("#NODIR;#NODIR 1;#OK");
        Assert.Equal(1, map.Cancels);
        Assert.Equal(1, map.CancelAlls);
        Assert.Equal(1, map.Confirms);
    }
}
