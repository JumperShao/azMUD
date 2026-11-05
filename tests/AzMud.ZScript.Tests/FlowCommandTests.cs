namespace AzMud.ZScript.Tests;

/// <summary>Conditionals, loops and flow control. Most cases are the examples from the cMUD help.</summary>
public sealed class FlowCommandTests : ScriptTestBase
{
    [Fact]
    public void If_Examples()
    {
        Run("#var autosplit 1;#var gold 100;#IF (@autosplit) {split @gold}");
        Assert.Equal(["split 100"], Host.Sent);
        Run("#var gold 5;#IF (@gold < 100000) {emote is poor} {emote is RICH!}");
        Assert.Equal("emote is poor", Host.Sent.Last());
        Run("#IF (\"You receive 25 coins\" =~ \"You receive (%d) coins\") {split %pat(1)}");
        Assert.Equal("split 25", Host.Sent.Last());
    }

    [Fact]
    public void If_WithoutParenthesesAndBareBranches()
    {
        Run("#if %begins(abc,a) {yes} {no}");
        Assert.Equal("yes", Host.Sent.Single());
    }

    [Fact]
    public void ElseIfChain()
    {
        foreach (var (value, expected) in new[] { ("1", "one"), ("2", "two"), ("3", "other") })
        {
            Host.Sent.Clear();
            Run($"#var x {value}\n#if (@x = 1) {{one}}\n#elseif (@x = 2) {{two}}\n#else {{other}}");
            Assert.Equal(expected, Host.Sent.Single());
        }
    }

    [Fact]
    public void MultiLineIf()
    {
        Run("#var x 1\n#if (@x = 1) {\n  #say first\n  #say second\n} {\n  #say else\n}\n#say done");
        Assert.Equal(["first", "second", "done"], Host.Echoes);
    }

    [Fact]
    public void Case_Examples()
    {
        Run("#CASE 2 {first command} {second command} {third command}");
        Assert.Equal("second command", Host.Sent.Last());
        Run("#CASE 5 {a} {b} {c} {d}");
        Assert.Equal("a", Host.Sent.Last());
        Run("#var joincmd 4;#CASE @joincmd {join} {rescue}");
        Assert.Equal("rescue", Host.Sent.Last());
        Run("#CASE %random {Hello} {Hi there} {Hiya} {Hi}");
        Assert.Contains(Host.Sent.Last(), new[] { "Hello", "Hi there", "Hiya", "Hi" });
    }

    [Fact]
    public void Switch_Example()
    {
        foreach (var (a, expected) in new[] { ("1", "a is one"), ("-5", "a is negative"), ("10", "a is ten"), ("20", "a is ge ten"), ("5", "nothing matched") })
        {
            Host.Sent.Clear();
            Run($"#var a {a};#SWITCH (@a=1) {{a is one}} (@a < 0) {{a is negative}} (@a=10) {{a is ten}} (@a >= 10) {{a is ge ten}} {{nothing matched}}");
            Assert.Equal(expected, Host.Sent.Single());
        }
    }

    [Fact]
    public void Switch_ValueShortcutAndMultiLine()
    {
        Run("#var a blueberries\n#switch (@a) (0) {zero}\n  (\"blueberries\") {berries}\n  (\"\") {empty}\n  {nothing}");
        Assert.Equal("berries", Host.Sent.Single());
    }

    [Fact]
    public void While_Example()
    {
        Run("#VAR A 3;#WHILE (@A <> 0) {#SHOW @A;#ADD A -1}");
        Assert.Equal(["3", "2", "1"], Host.Shown);
    }

    [Fact]
    public void Until_Example()
    {
        Run("#VAR A 3;#UNTIL (@A = 0) {#SHOW @A;#ADD A -1}");
        Assert.Equal(["3", "2", "1"], Host.Shown);
        Host.Shown.Clear();
        Run("#VAR A 0;#UNTIL (@A = 0) {#SHOW body}");
        Assert.Equal(["body"], Host.Shown); // runs at least once
    }

    [Fact]
    public void Loop_Ranges()
    {
        Run("#LOOP 5,1 {#SHOW %i}");
        Assert.Equal(["5", "4", "3", "2", "1"], Host.Shown);
        Host.Shown.Clear();
        Run("#LOOP -3 {#SHOW %i}");
        Assert.Equal(["-1", "-2", "-3"], Host.Shown);
        Host.Shown.Clear();
        Run("#var num 2;#LOO @num {eat bread}");
        Assert.Equal(["eat bread", "eat bread"], Host.Sent);
        Host.Shown.Clear();
        Run("#LOOP 0 {#SHOW never}");
        Assert.Empty(Host.Shown);
    }

    [Fact]
    public void NestedLoops_IAndJ()
    {
        // cMUD 3.34: %i is the outermost loop's counter and %j the next one in.
        Run("#loop 2 {#loop 3 {#show %i.%j}}");
        Assert.Equal(["1.1", "1.2", "1.3", "2.1", "2.2", "2.3"], Host.Shown);
        Host.Shown.Clear();
        Run("#forall {a|b} {#loop 2 {#show %i.%j}}");
        Assert.Equal(["a.1", "a.2", "b.1", "b.2"], Host.Shown);
    }

    [Fact]
    public void Break_Example()
    {
        Run("#LOOP 10 {#IF (%i = 5) {#BREAK};#SHOW %i};#SHOW after");
        Assert.Equal(["1", "2", "3", "4", "after"], Host.Shown);
    }

    [Fact]
    public void Continue_Example()
    {
        Run("#LOOP 10 {#IF (%i = 5) {#CONTINUE};#SHOW %i};#SHOW after");
        Assert.Equal(["1", "2", "3", "4", "6", "7", "8", "9", "10", "after"], Host.Shown);
    }

    [Fact]
    public void Exit_Examples()
    {
        Run("#LOOP 10 {#IF (%i = 5) {#EXIT};#SHOW %i};#SHOW after");
        Assert.Equal(["1", "2", "3", "4"], Host.Shown);
        Host.Shown.Clear();
        Run("#ALIAS example {#LOOP 10 {#IF (%i = 5) {#EXIT};#SHOW %i}}");
        Input("example;#SHOW after");
        Assert.Equal(["1", "2", "3", "4", "after"], Host.Shown);
    }

    [Fact]
    public void Abort_Examples()
    {
        Input("get all corpse;#ABORT;split");
        Assert.Equal(["get all corpse"], Host.Sent);
        Host.Sent.Clear();
        Run("#var Name Zugg;#IF (@Name=\"Zugg\") {Command 1;#abort;Command 2};Command 3");
        Assert.Equal(["Command 1", "Command 3"], Host.Sent);
        Host.Sent.Clear();
        Run("#IF (@Name=\"Zugg\") {Command 1;#abort all;Command 2};Command 3");
        Assert.Equal(["Command 1"], Host.Sent);
    }

    [Fact]
    public void Abort_InALoopBodyEndsTheLoop()
    {
        // DB: "Within a script it aborts the current block, such as the current #IF or #LOOP block."
        Run("#LOOP 5 {#SHOW %i;#IF (%i = 2) {#SHOW in-if};#IF (%i = 3) {#ABORT}};#SHOW after");
        Assert.Equal(["1", "2", "in-if", "3", "4", "5", "after"], Host.Shown); // in an #IF only the #IF ends
        Host.Shown.Clear();
        Run("#LOOP 5 {#SHOW %i;#ABORT;#SHOW never};#SHOW after");
        Assert.Equal(["1", "after"], Host.Shown);
        Host.Shown.Clear();
        Run("n = 0;#WHILE (@n < 5) {#ADD n 1;#SHOW @n;#ABORT};#SHOW after");
        Assert.Equal(["1", "after"], Host.Shown);
        Host.Shown.Clear();
        Run("#FORALL {a|b|c} {#SHOW %i;#ABORT};#SHOW after");
        Assert.Equal(["a", "after"], Host.Shown);
        Host.Shown.Clear();
        Run("#3 {#SHOW %i;#ABORT};#SHOW after");
        Assert.Equal(["1", "after"], Host.Shown);
    }

    [Fact]
    public void AbortAllAlsoStopsCallers()
    {
        Run("#alias inner {one;#abort all;two}");
        Input("inner;three");
        Assert.Equal(["one"], Host.Sent);
    }

    [Fact]
    public void Repeat_Forms()
    {
        Run("#REPEAT 3 {kill mound}");
        Assert.Equal(3, Host.Sent.Count);
        Host.Sent.Clear();
        Run("#3 kill %repeatnum");
        Assert.Equal(["kill 1", "kill 2", "kill 3"], Host.Sent);
        Host.Sent.Clear();
        Run("#2 {n;e}");
        Assert.Equal(["n", "e", "n", "e"], Host.Sent);
    }

    [Fact]
    public void ForAll_Example()
    {
        Run("list=\"sword|ring|shield\";#FORALL @list {repair %i}");
        Assert.Equal(["repair sword", "repair ring", "repair shield"], Host.Sent);
        Host.Sent.Clear();
        Run("#forall {a|b} {#exec %i}");
        Assert.Equal(["a", "b"], Host.Sent);
    }

    [Fact]
    public void ForAll_OverRecordValueWithQuotedList()
    {
        // Channels package: #forall {@//Channels/Data/channelData.$channel} {#Win %i {$text}}
        var data = Profile.Root.ResolveClass("Channels/Data", create: true)!;
        data.Add(new AzMud.Core.Model.Variable { Name = "channelData", Value = "newbie=Helper|clantalk=\"Personal|Clan\"", Type = AzMud.Core.Model.VariableType.Record });
        var ctx = new AzMud.Core.Scripting.ScriptContext
        {
            Named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["channel"] = "clantalk", ["text"] = "hello" },
        };
        Run("#forall {@//Channels/Data/channelData.$channel} {\n  #Win %i {$text}\n}", ctx);
        Assert.Equal([("azMUD.WindowText", "Personal", "hello"), ("azMUD.WindowText", "Clan", "hello")],
            Host.Events.Select(e => (e.Name, e.Args[0], e.Args[1])));
    }

    [Fact]
    public void LoopDb_Example()
    {
        Run("#ADDKEY db Name Zugg;#ADDKEY db Race Dwarf;#LOOPDB @db {#SHOW %key \"=\" %val}");
        Assert.Equal(["Name = Zugg", "Race = Dwarf"], Host.Shown);
    }

    [Fact]
    public void Local_Declarations()
    {
        Run("#LOCAL $temp1 $temp2;$temp1 = 5;#say [$temp1][$temp2]");
        Assert.Equal("[5][]", Host.Echoes.Single());
        Assert.Empty(Host.Errors);
        Run("#local $a, $b, $c;$c = 3;#say $c");
        Assert.Equal("3", Host.Echoes.Last());
    }

    [Fact]
    public void Functions_ReturnAndResult()
    {
        Run("#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}");
        Assert.Equal("4", EvalText("@MySum(1,3)"));
        Run("#FUNCTION MySum2 {$val=0;#LOOP %numparam {$val = $val + %param(%i)};#RETURN $val}");
        Assert.Equal("6", EvalText("@MySum2(1,2,3)"));
        Run("#FUNCTION Example {#RESULT \"a value\";#SAY \"a command\"}");
        Assert.Equal("a value", EvalText("@Example()"));
        Assert.Equal("a command", Host.Echoes.Last());
        Run("#FUNCTION AnotherExample($a,$b) {#IF (!$a or !$b) {#RETURN 0};#RETURN 1}");
        Assert.Equal("0", EvalText("@AnotherExample(1,0)"));
        Assert.Equal("1", EvalText("@AnotherExample(1,1)"));
    }

    [Fact]
    public void VarFunc_Example()
    {
        Run("#VARFUNC fact {%if(%1<=1,1,%1*@fact(%eval(%1-1)))}");
        Run("#EVAL @fact(5)");
        Assert.Equal("120", Host.Echoes.Last());
        Run("#VARFUNC MySum($a,$b) {$a+$b}");
        Assert.Equal("3", EvalText("@MySum(1,2)"));
    }

    [Fact]
    public void Execute_Examples()
    {
        Run("#EXEC {%concat(\"#say \",\"hi\")}");
        Assert.Equal("hi", Host.Echoes.Single());
        Run("#forall {n|e} {#exec %i}");
        Assert.Equal(["n", "e"], Host.Sent);
    }

    [Fact]
    public void Evaluate_Examples()
    {
        Run("#EVAL 100/4");
        Assert.Equal("25", Host.Echoes.Last());
        Run("#VAR a 100;#EVAL @a+1");
        Assert.Equal("101", Host.Echoes.Last());
    }

    [Fact]
    public void NoopAndCallRunFunctionsForSideEffects()
    {
        Run("List = {a|b|c};#CALL %pop(List)");
        Assert.Equal("b|c", Var("List"));
        Run("#NOOP %pop(List)");
        Assert.Equal("c", Var("List"));
    }

    [Fact]
    public void SectionAndPriorityRunTheirCommands()
    {
        Run("#SECTION VarSection {varname = 2};#PRIORITY {#say p}");
        Assert.Equal("2", Var("varname"));
        Assert.Equal("p", Host.Echoes.Single());
        Assert.Equal("0", EvalText("%section(VarSection)"));
    }

    [Fact]
    public void RunawayLoopIsAborted()
    {
        var engine = new ZScriptEngine(new ZScriptOptions { MaxLoopIterations = 50 });
        var host = new FakeClientHost { Engine = engine };
        engine.Initialize(host);
        engine.Execute("#while (1) {#noop}", new AzMud.Core.Scripting.ScriptContext());
        Assert.Contains(host.Errors, e => e.Contains("aborted after 50"));
    }

    [Fact]
    public void ElseWithoutIfReportsError()
    {
        Run("#else {x}");
        Assert.NotEmpty(Host.Errors);
    }

    [Fact]
    public void NotApplicableCommandWarnsOnce()
    {
        Run("#mss {x=1};#mss {y=2}");
        Assert.Single(Host.Errors, e => e.Contains("#MSS is not supported on this platform: the Microsoft Script Control"));
    }

    [Fact]
    public void UnknownCommandStopsTheLine()
    {
        Run("#frobnicate 1;#say ran");
        Assert.Single(Host.Errors, e => e.Contains("Unknown command #FROBNICATE"));
        Assert.Empty(Host.Sent);
        Assert.Empty(Host.Echoes);
    }
}
