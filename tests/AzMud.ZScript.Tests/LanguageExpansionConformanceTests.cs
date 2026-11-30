using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>
/// Expansion (substitution) as cMUD defines it (docs/reference/zscript-language.md §4 and §6,
/// pages/docs/scripting/zscript-basics.md and variables.md): variables, delimited and indirect names, locals and their
/// scope, parameters in aliases, functions and triggers, loop counters, escapes, and what braces, quotes and bare text
/// do to expansion. Complements <see cref="ExpansionTests"/>.
/// </summary>
public sealed class LanguageExpansionConformanceTests : ScriptTestBase
{
    // ---- @variables ----

    [Theory]
    [InlineData("#SAY @{hp}left", "100left")]
    [InlineData("#SAY @hp@mana", "10050")]
    [InlineData("#SAY [@hp]", "[100]")]
    [InlineData("#SAY (@hp)", "100")] // cMUD 3.34: a (...) word is worked out
    [InlineData("#SAY @hp,@mana", "100,50")]
    [InlineData("#SAY @HP", "100")]
    [InlineData("#SAY @hp-@mana", "100-50")]
    [InlineData("#SAY {@hp/@mana}", "100/50")]
    [InlineData("#SAY %upper(@name)", "ZUGG")]
    public void Variable_names_end_at_the_first_non_name_character(string script, string expected)
    {
        // §4: "A name is letters, digits and _. It ends at the first other character, except that . continues a record-key path."
        SetVar("hp", "100");
        SetVar("mana", "50");
        SetVar("name", "Zugg");
        Assert.Equal(expected, EchoOf(script));
    }

    [Fact]
    public void Underscores_and_digits_belong_to_the_name()
    {
        SetVar("max_hp2", "7");
        SetVar("max", "x");
        Assert.Equal("7 x_", EchoOf("#SAY @max_hp2 @{max}_"));
    }

    [Fact]
    public void Indirect_name_from_the_docs()
    {
        // variables.md: "#VAR slot gold; #VAR @slot 250" sets gold; "if n holds 2, @{item@n} reads the variable item2".
        Run("#VAR slot gold;#VAR @slot 250");
        Assert.Equal("250", Var("gold"));
        Run("item2 = sword;n = 2");
        Assert.Equal("sword", EchoOf("#SAY @{item@n}"));
    }

    [Fact]
    public void Nested_indirection()
    {
        Run("c = 42;b = c;a = b");
        Assert.Equal("42", EchoOf("#SAY @{@{@a}}"));
    }

    [Fact]
    public void Expanded_values_are_not_expanded_again()
    {
        // cMUD compiles scripts: a value is inserted as a value, so @ and % inside it stay as they are.
        Run("b = secret;a = \"@b\"");
        Assert.Equal("@b", EchoOf("#SAY @a"));
        Run("p = \"%1 and $x\"");
        Assert.Equal("%1 and $x", EchoOf("#SAY @p"));
    }

    [Fact]
    public void A_value_with_a_separator_stays_one_command()
    {
        Run("x = \"a;b\"");
        Run("say @x");
        Assert.Equal(["say a;b"], Host.Sent);
    }

    // ---- $locals ----

    [Fact]
    public void Locals_are_visible_in_nested_blocks_and_changes_persist()
    {
        // §7.1: "scoped to the script block ({}) in which they are defined, and are visible in nested blocks."
        Assert.Equal("2", EchoOf("$n = 1;#IF (1) {$n = 2};#SAY $n"));
        Assert.Equal("in", EchoOf("$n = out;#IF (1) {#IF (1) {#SAY in}}"));
        Assert.Equal("deep out", EchoOf("$n = out;#IF (1) {#IF (1) {#SAY deep $n}}"));
    }

    [Fact]
    public void Local_loop_accumulator_from_the_docs()
    {
        // variables.md: #ALIAS total {#LOCAL $n;$n = 0;#LOOP 5 {$n = $n + %i};#ECHO $n}; typing total shows 15.
        Run("#ALIAS total {\n  #LOCAL $n\n  $n = 0\n  #LOOP 5 {$n = $n + %i}\n  #ECHO $n\n}");
        Input("total");
        Assert.Equal("15", Host.Echoes.Single());
        AssertNoErrors();
    }

    [Fact]
    public void A_local_does_not_clash_with_a_global_of_the_same_name()
    {
        Run("x = global");
        Assert.Equal("global local", EchoOf("$x = local;#SAY @x $x"));
        Assert.Equal("global", Var("x"));
    }

    [Fact]
    public void Locals_do_not_survive_the_script()
    {
        Run("$keep = 1");
        Assert.Null(Profile.All<Variable>().FirstOrDefault(v => v.Name.Equals("keep", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void LOCAL_in_a_nested_block_shadows_the_outer_local()
    {
        // #LOCAL declares a new local in the block that holds it; the outer one is untouched.
        Assert.Equal("inner\nouter", EchoOf("$x = outer;#IF (1) {#LOCAL $x;$x = inner;#SAY $x};#SAY $x"));
    }

    [Fact]
    public void Whole_argument_string_in_0()
    {
        // zscript-functions.md §2: %0 is the whole argument string (UNVERIFIED details; azMUD joins the arguments with spaces).
        Run("#ALIAS zz {#SAY [%0]}");
        Input("zz a b");
        Assert.Equal("[a b]", Host.Echoes.Single());
        Run("#FUNCTION z {#RETURN [%0]}");
        Assert.Equal("[a b]", EvalText("@z(a,b)"));
    }

    [Fact]
    public void Local_declared_with_LOCAL_starts_empty()
    {
        Assert.Equal("[][]", EchoOf("#LOCAL $a $b;#SAY [$a][$b]"));
        AssertNoErrors();
    }

    [Fact]
    public void Locals_build_settings_with_their_value()
    {
        // §4: "$spell="heal";#ALIAS $spell {cast $spell} creates alias heal with the script cast heal". The forum
        // confirms it for #TRIGGER, #ALIAS, #FUNCTION and #EVENT.
        Run("$spell = \"heal\";#ALIAS $spell {cast $spell}");
        Assert.Equal("cast heal", Profile.FindAlias("heal")?.Script);
        Run("$mob = orc;#TRIGGER {$mob arrives} {kill $mob}");
        var trigger = Assert.Single(Profile.All<Trigger>());
        Assert.Equal("orc arrives", trigger.Pattern);
        Host.ReceiveLine("An orc arrives from the north.");
        Assert.Equal("kill orc", Host.Sent.Last());
    }

    [Fact]
    public void Locals_build_settings_in_a_loop()
    {
        // variables.md: "Use that to build settings in a loop. It replaces zMUD's <...> syntax."
        Run("#FORALL {fire|ice} {$s = %i;#ALIAS cast$s {cast $s}}");
        Assert.Equal("cast fire", Profile.FindAlias("castfire")?.Script);
        Assert.Equal("cast ice", Profile.FindAlias("castice")?.Script);
    }

    // ---- %parameters ----

    [Fact]
    public void Alias_parameters_split_on_spaces_with_groups()
    {
        Run("#ALIAS t {#SAY [%1] [%2] [%3] [%numparam]}");
        Input("t a {b c} \"d e\"");
        Assert.Equal("[a] [b c] [d e] [3]", Host.Echoes.Single());
    }

    [Fact]
    public void Alias_without_arguments()
    {
        Run("#ALIAS t {#SAY [%1] [%-1] [%numparam]}");
        Input("t");
        Assert.Equal("[] [] [0]", Host.Echoes.Single());
    }

    [Fact]
    public void Rest_of_the_parameters_from_n()
    {
        // §4: "%-1 = all arguments, %-2 = from the second argument on."
        Run("#ALIAS t {#SAY [%-1] [%-2] [%-3] [%-4]}");
        Input("t one two three");
        Assert.Equal("[one two three] [two three] [three] []", Host.Echoes.Single());
    }

    [Fact]
    public void Named_alias_parameters_are_locals_and_numbered_too()
    {
        // §6: "#ALIAS kk($target,$n) {kill $target}" - the names create locals.
        Run("#ALIAS kk($target,$n) {kill $target;#SAY [%1] [$n] [%2]}");
        Input("kk orc 2");
        Assert.Equal("kill orc", Host.Sent.Single());
        Assert.Equal("[orc] [2] [2]", Host.Echoes.Single());
        Host.EchoLines.Clear();
        Input("kk goblin");
        Assert.Equal("[goblin] [] []", Host.Echoes.Single());
        AssertNoErrors();
    }

    [Fact]
    public void Each_alias_call_has_its_own_parameters()
    {
        Run("#ALIAS inner {#SAY inner:%1};#ALIAS outer {inner %2;#SAY outer:%1}");
        Input("outer a b");
        Assert.Equal(["inner:b", "outer:a"], Host.Echoes);
    }

    [Fact]
    public void Function_parameters()
    {
        Run("#FUNCTION f {#RETURN %numparam:%1:%2:%3}");
        Assert.Equal("2:a:b:", EvalText("@f(a,b)"));
        Run("#FUNCTION g($a) {#RETURN [$a][%1][%2]}");
        Assert.Equal("[x][x][y]", EvalText("@g(x,y)"));
    }

    [Fact]
    public void A_function_called_from_an_alias_sees_its_own_parameters()
    {
        Run("#FUNCTION f {#RETURN [%1]};#ALIAS a {#SAY %1 @f(z)}");
        Input("a outer");
        Assert.Equal("outer [z]", Host.Echoes.Single());
    }

    [Fact]
    public void Trigger_captures_and_named_captures()
    {
        // §9.1: (pattern) captures into %1..%99, numbered by counting ( from the left; ($name:pattern) into $name.
        // A trigger's #SAY text is inserted after the line that fired it.
        Run("#TRIGGER {^(%w) tells you '(*)'$} {#SAY %1/%2}");
        var line = Host.ReceiveLine("Zugg tells you 'hello there'");
        Assert.Equal("Zugg/hello there", Assert.Single(line.InsertAfter).Text);
        Run("#TRIGGER {^(($who:%w) (%d))$} {#SAY [%1] [%2] [$who] [%3]}");
        line = Host.ReceiveLine("Bob 12");
        Assert.Equal("[Bob 12] [Bob] [Bob] [12]", Assert.Single(line.InsertAfter).Text);
    }

    [Fact]
    public void Parameters_inside_quotes_are_not_expanded()
    {
        // help, "Quotes around %1..%99": #VAR message "%1" stores the literal %1.
        Run("#ALIAS m {#VAR message \"%1\";#VAR message2 %1}");
        Input("m hello");
        Assert.Equal("%1", Var("message"));
        Assert.Equal("hello", Var("message2"));
    }

    // ---- loop counters ----

    [Fact]
    public void Repeat_counter_in_repeatnum_and_i()
    {
        // zscript-functions.md: %repeatnum is "the current index during repeating commands"; %i is "same as %repeatnum".
        Run("#3 {#SAY %repeatnum=%i}");
        Assert.Equal(["1=1", "2=2", "3=3"], Host.Echoes);
        Host.EchoLines.Clear();
        Run("#REPEAT 2 {#SAY %repeatnum}");
        Assert.Equal(["1", "2"], Host.Echoes);
    }

    [Fact]
    public void Loop_counter_with_ranges()
    {
        Run("#LOOP 3,1 {#SAY %i}");
        Assert.Equal(["3", "2", "1"], Host.Echoes);
    }

    [Fact]
    public void Forall_counter_and_delimited_form()
    {
        Run("#FORALL {sword|shield} {get %{i}s}");
        Assert.Equal(["get swords", "get shields"], Host.Sent);
    }

    // ---- predefined variables ----

    [Fact]
    public void Predefined_variable_versus_function()
    {
        // §4: a name that is both a variable and a function is the variable when written without (.
        // %null is a predefined variable (the empty value) and a function (is its argument empty?).
        Assert.Equal("Zugg", EchoOf("#SAY %char"));
        Assert.Equal("1", EvalText("%null(\"\")"));
        Assert.Equal("0", EvalText("%null(abc)"));
        Assert.Equal("[]", EchoOf("#SAY [%null]"));
    }

    [Fact]
    public void Functions_without_arguments_need_no_parentheses()
    {
        // §4: "With no arguments the parentheses are optional: %random."
        Run("#ALIAS t {#SAY %numparam %numparam()}");
        Input("t a b");
        Assert.Equal("2 2", Host.Echoes.Single());
    }

    // ---- braces, quotes, bare ----

    [Theory]
    [InlineData("#SAY @a", "2")]
    [InlineData("#SAY {@a}", "2")]
    [InlineData("#SAY \"@a\"", "@a")]
    [InlineData("#SAY {@a + 1}", "2 + 1")]
    [InlineData("#SAY (@a + 1)", "3")] // cMUD 3.34 (checked 2026-11-30)
    [InlineData("#SAY {a;b}", "a;b")]
    [InlineData("#SAY \"a;b\"", "a;b")]
    [InlineData("#SAY \"%len(abc)\"", "%len(abc)")]
    [InlineData("#SAY {%len(abc)}", "3")]
    [InlineData("#SAY %len(abc)", "3")]
    public void How_each_argument_form_expands(string script, string expected)
    {
        SetVar("a", "2");
        Assert.Equal(expected, EchoOf(script));
    }

    [Fact(Skip = "UNVERIFIED: cMUD's Mapper package builds {\"[Name] like '\"%params\"%'\"} and relies on quotes inside braces being removed, as azMUD does; whether cMUD keeps them for a list item holding a bar is not documented")]
    public void Quotes_inside_braces_are_kept()
    {
        // §3.3: braces are removed and the content is "variable-expanded but not evaluated"; only a "..." argument has
        // its own quotes removed. Same root cause as the quoted list/record literal skips in LanguageTypesConformanceTests.
        Assert.Equal("He said \"hi\"", EchoOf("#SAY {He said \"hi\"}"));
        Run("x = {say \"hi\" there}");
        Assert.Equal("say \"hi\" there", Var("x"));
    }

    [Fact]
    public void Five_ways_from_zscript_basics()
    {
        // zscript-basics.md: after these five lines @b is 3, @c is 2+1, @d is @a+1 and @e is 3.
        Run("#VAR a 2\n#VAR b @a+1\n#VAR c {@a+1}\n#VAR d \"@a+1\"\n#VAR e (@a+1)");
        Assert.Equal(["3", "2+1", "@a+1", "3"], new[] { Var("b"), Var("c"), Var("d"), Var("e") });
    }

    [Fact]
    public void Script_block_braces_expand_when_the_code_runs()
    {
        Run("a = 1;#ALIAS show {#SAY @a}");
        Assert.Equal("#SAY @a", Profile.FindAlias("show")?.Script);
        Run("a = 2");
        Input("show");
        Assert.Equal("2", Host.Echoes.Single());
    }

    // ---- ~ escapes ----

    [Theory]
    [InlineData("#SAY ~$x", "$x")]
    [InlineData("#SAY ~(a~)", "(a)")]
    [InlineData("#SAY a~,b", "a,b")]
    [InlineData("#SAY ~\"q~\"", "\"q\"")]
    [InlineData("#SAY 100~%", "100%")]
    [InlineData("#SAY ~%char", "%char")]
    public void Quote_character_makes_the_next_character_literal(string script, string expected)
    {
        // §4: "~ before @, %, ;, {, }, $, (, ), ~ or any other special character makes it literal."
        Run("$x = local");
        SetVar("a", "1");
        Assert.Equal(expected, EchoOf(script));
    }

    [Fact]
    public void Escape_example_from_the_docs()
    {
        // zscript-basics.md: "#ECHO ~@hp costs ~%1 ~; ~{free~} ~~" shows "@hp costs %1 ; {free} ~".
        SetVar("hp", "5");
        Assert.Equal("@hp costs %1 ; {free} ~", EchoOf("#ECHO ~@hp costs ~%1 ~; ~{free~} ~~"));
    }

    [Fact]
    public void Escaped_separator_is_sent_as_one_command()
    {
        Input("say a~;b");
        Assert.Equal(["say a;b"], Host.Sent);
    }

    [Fact]
    public void Escaped_command_character_is_sent_to_the_mud()
    {
        Input("~#say hi");
        Assert.Equal(["#say hi"], Host.Sent);
        Assert.Empty(Host.Echoes);
    }

    // ---- text sent to the MUD ----

    [Fact]
    public void Text_for_the_mud_expands_variables_and_functions()
    {
        // functions.md: "say %upper(@target) is here" sends "say ORC is here" when @target is orc.
        SetVar("target", "orc");
        Run("say %upper(@target) is here");
        Assert.Equal("say ORC is here", Host.Sent.Single());
    }

    [Fact]
    public void Unknown_at_name_in_mud_text_is_kept()
    {
        // zscript-basics.md: "An @name that is not a variable is sent as it is in text for the MUD, so
        // say mail zugg@example.com works as typed."
        Run("say mail zugg@example.com");
        Assert.Equal("say mail zugg@example.com", Host.Sent.Single());
    }
}
