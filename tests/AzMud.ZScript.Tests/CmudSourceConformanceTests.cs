using AzMud.Core.Model;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Tests;

/// <summary>
/// Behaviour checked against the cMUD source and Zugg's release regression script (2026-11-30). Each test names what
/// cMUD does.
/// </summary>
public sealed class CmudSourceConformanceTests : ScriptTestBase
{
    private static readonly string DataDir = Path.Combine(Path.GetTempPath(), "azmud-cmudsource-tests");

    public CmudSourceConformanceTests() : base(new ZScriptOptions { DataDirectory = Prep(), Random = new Random(42), YieldInterval = TimeSpan.FromDays(1) }) { }

    private static string Prep()
    {
        Directory.CreateDirectory(DataDir);
        return DataDir;
    }

    // ------------------------------------------------------------------ #VARFUNC and Auto variables

    [Fact]
    public void Varfunc_without_delimiters_is_evaluated_when_it_looks_like_an_expression()
    {
        Run("#VAR A 1;#VARFUNC B @A+1");
        Assert.Equal("2", EchoOf("#SAY @B"));
        Run("#VAR A 2");
        Assert.Equal("3", EchoOf("#SAY @B"));
        Run("#VARFUNC C @B+10");
        Assert.Equal("13", EchoOf("#SAY @C"));
        Assert.Equal(VariableType.Auto, Profile.All<Variable>().Single(v => v.Name == "B").Type);
    }

    [Fact]
    public void Varfunc_type_follows_its_delimiters()
    {
        Run("#VARFUNC e {x@a};#VARFUNC l \"x@a\";#VARFUNC n (1+2)");
        var vars = Profile.All<Variable>().ToDictionary(v => v.Name);
        Assert.Equal(VariableType.ExpandedString, vars["e"].Type);
        Assert.Equal(VariableType.String, vars["l"].Type);
        Assert.Equal(VariableType.Integer, vars["n"].Type);
        Assert.Equal("1+2", vars["n"].Value);
        Assert.Equal("3", EchoOf("#SAY @n"));
        Assert.Equal("x@a", EchoOf("#SAY @l"));
    }

    [Fact]
    public void Braced_varfunc_with_parameters_is_expanded_not_evaluated()
    {
        Run("#VARFUNC D {%1+20}");
        Assert.Equal("2+20", EchoOf("#SAY @D(2)"));
        Run("#VARFUNC D {%eval(%1+20)}");
        Assert.Equal("22", EchoOf("#SAY @D(2)"));
    }

    [Fact]
    public void Unbraced_varfunc_with_parameters_is_evaluated()
    {
        Run("#VARFUNC exp %eval(%right(%repeat({*%1},%2),1))");
        Assert.Equal("64", EchoOf("#SAY @exp(4,3)"));
    }

    [Theory]
    [InlineData("5-3", "2")]
    [InlineData("100/4", "25")]
    [InlineData("12 apples", "12 apples")]
    [InlineData("-5", "-5")]
    [InlineData("a|b|c", "a|b|c")]
    [InlineData("hello", "hello")]
    public void Auto_variables_follow_cmuds_read_rule(string stored, string read)
    {
        var v = new Variable { Name = "zv", Value = stored };
        Profile.Root.Add(v);
        Assert.Equal(read, EchoOf("#SAY @zv"));
    }

    [Fact]
    public void Auto_variable_with_references_after_a_letter_is_expanded()
    {
        Run("#VAR who Zugg");
        Profile.Root.Add(new Variable { Name = "greet", Value = "hi @who" });
        Assert.Equal("hi Zugg", EchoOf("#SAY @greet"));
    }

    [Fact]
    public void Quoted_values_stay_literal()
    {
        Run("#VAR temp 5;#VAR temp2 \"100/@temp\"");
        Assert.Equal("100/@temp", EchoOf("#SAY @temp2"));
    }

    [Fact]
    public void Braced_values_are_expanded_strings_as_in_cmud()
    {
        // Observed in cMUD 3.34 itself (2026-11-30).
        Run("#VAR zv 5;#VAR bx {a@zv};#VAR zv 9");
        Assert.Equal("[a5] [string]", EchoOf("#SAY [@bx] [%vartype(bx)]"));
        Run("#VAR bt {%concat(\"@\",\"zv\")}");
        Assert.Equal("[9] [string]", EchoOf("#SAY [@bt] [%vartype(bt)]"));
        Run("#VAR bs {5-3};#MATH r @bs*2");
        Assert.Equal("[5-3] [string] [0] [2]", EchoOf("#SAY [@bs] [%vartype(bs)] [@r] [%eval(@bs)]"));
        Run("bq = {5-3};#VAR bl {x|@zv};#VAR lit \"a@zv\"");
        Assert.Equal("[5-3] [string] [x|9] [stringlist] [a@zv] [literal]",
            EchoOf("#SAY [@bq] [%vartype(bq)] [@bl] [%vartype(bl)] [@lit] [%vartype(lit)]"));
    }

    [Fact]
    public void Alias_function_expands_the_body_and_parentheses_show_their_value()
    {
        // Observed in cMUD 3.34 itself (2026-11-30).
        Run("#ALIAS hw2 {say %1 and %2};#VAR who Zugg;#ALIAS hw3 {tell @who %1}");
        Assert.Equal("[say  and ]", EchoOf("#SAY [%alias(hw2)]"));
        Assert.Equal("[tell Zugg x]", EchoOf("#SAY [%alias(hw3,x)]"));
        Input("#SHOW (@zz+1)");
        Assert.Equal("1", Host.Shown.Last());
    }

    [Theory]
    [InlineData("#SHOW (1+2)", "3")]
    [InlineData("#SHOW (@a + 1)", "3")]
    [InlineData("#SHOW a (1+2) b", "a 3 b")]
    [InlineData("#SHOW \"T: \" (5-2) ms", "T:  3 ms")]
    [InlineData("#SHOW (abc)", "abc")]
    [InlineData("#SHOW (hello world)", "hello world")]
    [InlineData("#SHOW {(1+2)}", "(1+2)")]
    [InlineData("#SHOW \"(1+2)\"", "(1+2)")]
    [InlineData("#SHOW %concat((1+2),x)", "3x")]
    public void Parenthesised_words_in_command_text_are_worked_out(string script, string shown)
    {
        // Observed in cMUD 3.34 itself (2026-11-30).
        Run("#VAR a 2");
        Input(script);
        Assert.Equal(shown, Host.Shown.Last());
    }

    [Fact]
    public void Parenthesised_words_sent_to_the_mud_stay_as_typed()
    {
        Input("say (1+2)");
        Assert.Equal("say (1+2)", Host.Sent.Last());
        Input("#SEND (1+2)");
        Assert.Equal("3", Host.Sent.Last());
        Assert.Equal("3", EchoOf("#SAY (1+2)"));
    }

    [Fact]
    public void Trigger_captures_read_by_cmuds_rules()
    {
        // Observed in cMUD 3.34 itself (2026-11-30): #VAR x %1 is Auto (10/20 reads as 0), #VAR x {%1} is a string.
        Run("#TRIGGER {^HP (*)$} {#VAR hpt %1};#TRIGGER {^XP (*)$} {#VAR xpt {%1}}");
        Host.ReceiveLine("HP 10/20");
        Host.ReceiveLine("XP 10/20");
        Assert.Equal("[0] [auto] [10/20] [string]", EchoOf("#SAY [@hpt] [%vartype(hpt)] [@xpt] [%vartype(xpt)]"));
    }

    // ------------------------------------------------------------------ %expand

    [Fact]
    public void Expand_level_counts_variable_lookups()
    {
        Run("a=1;#VARFUNC b @a;#VARFUNC c @b");
        Assert.Equal("@b", EvalText("%expand(@c,1)"));
        Assert.Equal("@a", EvalText("%expand(@c,2)"));
        Assert.Equal("1", EvalText("%expand(@c)"));
        Assert.Equal("1", EvalText("%expand(@c,0)"));
        Run("#VAR temp 5;#VARFUNC temp2 100/@temp");
        Assert.Equal("100/@temp", EvalText("%expand(@temp2,1)"));
    }

    // ------------------------------------------------------------------ alias arguments

    [Fact]
    public void Parenthesised_alias_arguments_are_evaluated()
    {
        Run("#ALIAS sh {#SHOW {%1 %2}};a=123;b=456");
        Input("sh (@a+1) (@b+1)");
        Assert.Equal("124 457", Host.Shown.Last());
        Input("sh {@a+1} {@b+1}");
        Assert.Equal("123+1 456+1", Host.Shown.Last());
        Input("sh \"@a\" \"@b\"");
        Assert.Equal("@a @b", Host.Shown.Last());
        Run("hpmax=100");
        Input("sh ((@HpMax/2)<101)AND(true) x");
        Assert.Equal("1 x", Host.Shown.Last());
    }

    [Fact]
    public void Range_parameters_are_the_parsed_arguments_joined_by_spaces()
    {
        Run("#ALIAS tl {#SHOW {[%-2]}}");
        Input("tl Parser \"wield sword\"");
        Assert.Equal("[wield sword]", Host.Shown.Last());
        Input("tl a   b    c");
        Assert.Equal("[b c]", Host.Shown.Last());
    }

    [Fact]
    public void Unparsed_alias_keeps_its_text()
    {
        Run("#ALIAS raw {#SHOW {[%-1]}}");
        Profile.FindAlias("raw")!.ParseArguments = false;
        Input("raw \"a\"   b");
        Assert.Equal("[\"a\"   b]", Host.Shown.Last());
    }

    // ------------------------------------------------------------------ parameter levels

    [Fact]
    public void Double_percent_reaches_the_creating_scripts_parameter()
    {
        Run("#ALIAS make {#ALIAS %1 {cast %%1 %1}}");
        Assert.Equal("#ALIAS %1 {cast %%1 %1}", Profile.FindAlias("make")!.Script);
        Input("make heal");
        Assert.Equal("cast heal %1", Profile.FindAlias("heal")!.Script);
        Input("heal Zugg");
        Assert.Equal("cast heal Zugg", Host.Sent.Last());
    }

    [Fact]
    public void Single_percent_in_a_nested_block_belongs_to_the_new_setting()
    {
        Run("#TRIGGER {^(%w) tells you} {#ALIAS reply {tell %1 hi}}");
        Host.ReceiveLine("Bob tells you");
        Assert.Equal("tell %1 hi", Profile.FindAlias("reply")!.Script);
        Run("#TRIGGER {^(%w) waves} {#ALIAS wave2 {wave %%1}}");
        Host.ReceiveLine("Ann waves");
        Assert.Equal("wave Ann", Profile.FindAlias("wave2")!.Script);
    }

    [Fact]
    public void Command_blocks_inside_a_stored_block_add_no_level()
    {
        Run("#ALIAS mk {#ALIAS g {#IF (1) {say %%1}}}");
        Input("mk hi");
        Assert.Equal("#IF (1) {say hi}", Profile.FindAlias("g")!.Script);
    }

    [Fact]
    public void Named_parameters_and_locals_still_build_settings()
    {
        Run("#ALIAS make($spell) {#ALIAS $spell($target) {cast $spell $target}}");
        Input("make heal");
        Input("heal Zugg");
        Assert.Equal("cast heal Zugg", Host.Sent.Last());
        Run("$outer=123;#alias c($spell,$target) {$local=1;cast $spell $target $outer $local}");
        Input("c heal zugg");
        Assert.Equal("cast heal zugg 123 1", Host.Sent.Last());
    }

    [Fact]
    public void Zmud_parameters_switch_restores_zmuds_delayed_expansion()
    {
        Profile.Options[ZScriptEngine.ZMudParamsOption] = "1";
        Run("#ALIAS make {#ALIAS %1 {cast %1 %%1}}");
        Assert.Equal("#ALIAS %1 {cast %1 %%1}", Profile.FindAlias("make")!.Script);
        Input("make heal");
        Assert.Equal("cast heal %1", Profile.FindAlias("heal")!.Script);
        Input("heal Zugg");
        Assert.Equal("cast heal Zugg", Host.Sent.Last());
        Run("#ALIAS hunt {#TEMP {%1 arrives} {kill %1}}");
        Input("hunt orc");
        var t = Profile.All<Trigger>().Single();
        Assert.Equal("orc arrives", t.Pattern);
        Assert.Equal("kill orc", t.Script);
    }

    // ------------------------------------------------------------------ trigger patterns

    [Fact]
    public void Percent_number_in_a_pattern_is_a_wildcard()
    {
        Run("#TRIGGER {%1 follows you} {#VAR ok %1}");
        Host.ReceiveLine("Zugg follows you");
        Assert.Equal("Zugg", Var("ok"));
        Run("#TRIGGER {^x %3 y} {#VAR ok3 {[%1][%3]}}");
        Host.ReceiveLine("x abc y");
        Assert.Equal("[][abc]", Var("ok3"));
    }

    [Fact]
    public void Braced_local_in_a_pattern_is_filled_in_when_the_trigger_is_made()
    {
        Run("a=123");
        Run("$locala=@a;#TRIGGER {${locala}test} {#VAR OK 1}");
        Assert.Equal("123test", Profile.All<Trigger>().Single().Pattern);
        Host.ReceiveLine("123test");
        Assert.Equal("1", Var("OK"));
        Run("#UNTRIG {123test}");
        Assert.Empty(Profile.All<Trigger>());
    }

    [Fact]
    public void Dollar_without_a_local_is_still_the_end_anchor()
    {
        Run("#TRIGGER {this is a test$} {#VAR ok 1}");
        Host.ReceiveLine("this is a test ok");
        Assert.Equal("", Var("ok"));
        Host.ReceiveLine("hello this is a test");
        Assert.Equal("1", Var("ok"));
    }

    // ------------------------------------------------------------------ files

    [Fact]
    public void Reading_by_number_moves_the_position_and_writing_rewinds()
    {
        var path = Path.Combine(DataDir, "pos.txt");
        File.Delete(path);
        Run("#FILE 1 pos.txt");
        Run("#WRITE 1 \"Line 1\";#WRITE 1 \"Line 2\";#WRITE 1 \"Line 3\"");
        Assert.Equal("Line 2", EvalText("%read(1,2)"));
        Assert.Equal("Line 3", EvalText("%read(1,3)"));
        Assert.Equal("Line 1", EvalText("%read(1,1)"));
        Assert.Equal("Line 2", EvalText("%read(1,0)"));
        Run("#WRITE 1 \"Line 4\"");
        Assert.Equal("Line 1", EvalText("%read(1,0)"));
        Run("#CLOSE 1");
    }

    [Fact]
    public void Read_and_grep_fill_in_their_extra_arguments()
    {
        var path = Path.Combine(DataDir, "args.txt");
        File.Delete(path);
        Run("#FILE 1 args.txt");
        Run("#WRITE 1 \"Line 3\";#WRITE 1 \"Passed: %3 %4\"");
        Assert.Equal("Passed: abc xxx", EvalText("%read(1,2,\"abc\",\"xxx\")"));
        Run("#WRITE 1 \"other\"");
        Assert.Equal("Line 3|Passed: abc def", EvalText("%grep(1,\"3\",abc,def)"));
        Assert.Equal("", EvalText("%grep(1,\"Hello\")"));
        Run("#CLOSE 1");
    }

    // ------------------------------------------------------------------ special characters

    [Fact]
    public void Char_maps_every_special_character()
    {
        Assert.Equal("!", EvalText("%char(\"!\")"));
        Run("#DEF \"xxx|xxxxx\"");
        Assert.Equal("|", EvalText("%char(\"!\")"));
        Run("#NODEF");
        Assert.Equal("&", EvalText("%char(\"&\")"));
        Assert.Equal("x", EvalText("%char(\"x\")"));
        Run("#DEF \"xxxxxxxxx$\"");
        Assert.Equal("$", EvalText("%char(\"&\")"));
        Run("#NODEF");
        Assert.Equal("#;@!%.:~>&/`", EvalText("%def"));
    }

    // ------------------------------------------------------------------ #READ

    [Fact]
    public void Read_runs_each_line_by_default()
    {
        File.WriteAllLines(Path.Combine(DataDir, "lines.txt"), ["#VAR one 1", "", "#VAR two 2"]);
        Run("#READ lines.txt");
        Assert.Equal("1", Var("one"));
        Assert.Equal("2", Var("two"));
    }

    [Fact]
    public void Read_with_the_cmud_switch_joins_blocks_and_scopes_locals()
    {
        Profile.Options["pref." + ZScriptEngine.CmudBugs.ReadStatements] = "1";
        File.WriteAllLines(Path.Combine(DataDir, "stmts.txt"),
            ["; a comment line", "#ALIAS foo {", "  #SAY one", "}", "$x=1", "#VAR got {[$x]}"]);
        Run("#READ stmts.txt");
        Assert.NotNull(Profile.FindAlias("foo"));
        Input("foo");
        Assert.Equal("one", Host.Echoes.Last());
        Assert.Equal("[$x]", Var("got")); // $x is not a local of that statement
        Assert.Single(Profile.All<Alias>());
    }
}
