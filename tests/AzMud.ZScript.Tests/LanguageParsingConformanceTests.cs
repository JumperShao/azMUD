using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>
/// How statements are recognised and run, as cMUD defines it (docs/reference/zscript-language.md §3, §6, §12, §17,
/// pages/docs/scripting/zscript-basics.md): separators, multiple commands, trailing arguments, alias expansion,
/// nested braces, speedwalks, repeat counts and zMUD compatibility mode. Complements <see cref="ParserTests"/> (the
/// syntax tree) and <see cref="CommandProcessorTests"/> (the command line).
/// </summary>
public sealed class LanguageParsingConformanceTests : ScriptTestBase
{
    // ---- statements ----

    [Fact]
    public void Commands_text_and_assignments_mix_on_one_line()
    {
        Input("n;#SAY moved;x = 5;e;#SAY @x");
        Assert.Equal(["n", "e"], Host.Sent);
        Assert.Equal(["moved", "5"], Host.Echoes);
    }

    [Fact]
    public void Spaces_around_the_separator_are_dropped()
    {
        // zscript-basics.md: "Spaces around a ; are dropped: n ; e sends n and e."
        Input("n ; e");
        Assert.Equal(["n", "e"], Host.Sent);
    }

    [Fact]
    public void Newlines_separate_statements_in_stored_scripts()
    {
        // zscript-basics.md: "kill orc / get all corpse / #ECHO looted" on separate lines.
        Run("kill orc\nget all corpse\n#ECHO looted");
        Assert.Equal(["kill orc", "get all corpse"], Host.Sent);
        Assert.Equal(["looted"], Host.Echoes);
    }

    [Fact]
    public void Two_statements_on_one_line_from_the_docs()
    {
        Input("kill orc;get all corpse");
        Assert.Equal(["kill orc", "get all corpse"], Host.Sent);
    }

    [Fact]
    public void Separator_inside_braces_and_quotes_does_not_split()
    {
        Run("#SAY {a;b};#SAY \"c;d\"");
        Assert.Equal(["a;b", "c;d"], Host.Echoes);
    }

    [Fact]
    public void Separator_inside_a_function_call_does_not_split()
    {
        Run("#SAY %if(1,\"a;b\",c)");
        Assert.Equal(["a;b"], Host.Echoes);
    }

    // ---- arguments ----

    [Fact]
    public void Trailing_words_fold_into_the_last_parameter()
    {
        // help, #VAR: "#VA people john mary joseph" means value=john, default=mary, class=joseph.
        Run("#VAR people john mary joseph");
        var v = Profile.All<Variable>().Single(x => x.Name == "people");
        Assert.Equal("john", v.Value);
        Assert.Equal("mary", v.DefaultValue);
        Assert.Equal("joseph", v.Parent!.Name);
        Run("#VAR people2 {john mary joseph}");
        Assert.Equal("john mary joseph", Var("people2"));
    }

    [Theory]
    [InlineData("#SHOW hello world", "hello world")]
    [InlineData("#SHOW   hello   world", "hello   world")]
    public void Rest_of_line_commands_take_the_whole_text(string script, string expected)
    {
        Run(script);
        Assert.Equal(expected, Host.Shown.Last());
    }

    [Fact]
    public void Argument_groups_count_as_one_argument()
    {
        Run("#ALIAS n3 {#SAY %numparam}");
        Input("n3 {a b} (c d) \"e f\"");
        Assert.Equal("3", Host.Echoes.Single());
    }

    // ---- command names ----

    [Theory]
    [InlineData("#VA x 1")]
    [InlineData("#var x 1")]
    [InlineData("#VARIABLE x 1")]
    [InlineData("#VaRiAbLe x 1")]
    public void Command_names_are_case_insensitive_and_abbreviate(string script)
    {
        Run(script);
        Assert.Equal("1", Var("x"));
    }

    [Fact]
    public void Unknown_command_is_not_sent_to_the_mud()
    {
        // zscript-basics.md: "A word that starts with # and is not a command is reported as an error ... and is never sent".
        // In cMUD 3.34 the line does not compile, so none of it runs.
        Run("#FROBNICATE now;#SAY after");
        Assert.Empty(Host.Sent);
        Assert.Empty(Host.Echoes);
        Assert.NotEmpty(Host.Errors);
    }

    [Fact]
    public void Repeat_count_prefix()
    {
        // zscript-basics.md: "#10 kill mound sends kill mound ten times".
        Run("#10 kill mound");
        Assert.Equal(Enumerable.Repeat("kill mound", 10), Host.Sent);
        Host.Sent.Clear();
        Run("#2 {n;e}");
        Assert.Equal(["n", "e", "n", "e"], Host.Sent);
    }

    // ---- nesting ----

    [Fact]
    public void Nested_braces()
    {
        Assert.Equal("b", EchoOf("#IF (1) {#IF (0) {#SAY a} {#IF (1) {#SAY b} {#SAY c}}}"));
        Assert.Equal("c", EchoOf("#IF (1) {#IF (0) {#SAY a} {#IF (0) {#SAY b} {#SAY c}}}"));
    }

    [Fact]
    public void Nested_braces_are_stored_verbatim()
    {
        Run("#ALIAS x {#IF (%1) {#SAY {yes}} {#SAY no}}");
        Assert.Equal("#IF (%1) {#SAY {yes}} {#SAY no}", Profile.FindAlias("x")?.Script);
        Input("x 1");
        Assert.Equal("yes", Host.Echoes.Last());
    }

    [Fact]
    public void Multi_line_alias_body()
    {
        // zscript-basics.md: #ALIAS rest { sit / sleep }
        Run("#ALIAS rest {\n  sit\n  sleep\n}");
        Input("rest");
        Assert.Equal(["sit", "sleep"], Host.Sent);
    }

    [Fact]
    public void Comments_are_ignored()
    {
        // zscript-basics.md: "// This line is a comment / #ECHO one   // so is the end of this line / /* block */ #ECHO two".
        Run("// This line is a comment\n#ECHO one   // so is the end of this line\n/* and so is\n   this block */\n#ECHO two");
        Assert.Equal(["one", "two"], Host.Echoes);
    }

    // ---- aliases ----

    [Fact]
    public void Alias_only_matches_the_first_word_of_a_statement()
    {
        // §6: "aliases are only translated if they are the first word in a command".
        Run("#ALIAS k {kill %1}");
        Input("say k orc;k orc");
        Assert.Equal(["say k orc", "kill orc"], Host.Sent);
    }

    [Fact]
    public void Aliases_expand_after_every_separator()
    {
        Run("#ALIAS k {kill %1}");
        Input("n;k orc;k rat");
        Assert.Equal(["n", "kill orc", "kill rat"], Host.Sent);
    }

    [Fact]
    public void Aliases_expand_in_stored_scripts_and_blocks()
    {
        Run("#ALIAS k {kill %1}");
        Run("#IF (1) {k orc}");
        Run("#LOOP 2 {k %i}");
        Assert.Equal(["kill orc", "kill 1", "kill 2"], Host.Sent);
    }

    [Fact]
    public void Alias_name_must_match_the_whole_word()
    {
        Run("#ALIAS k {kill %1}");
        Input("kk orc");
        Assert.Equal(["kk orc"], Host.Sent);
    }

    [Fact]
    public void Alias_names_are_case_insensitive()
    {
        Run("#ALIAS Greet {say hello %1}");
        Input("GREET bob");
        Assert.Equal(["say hello bob"], Host.Sent);
    }

    [Fact]
    public void Alias_with_auto_append_restores_zmud_behaviour()
    {
        // §6: "No auto-append in cMUD ... The per-alias Auto append option restores zMUD behaviour".
        Run("#ALIAS k {kill}");
        Profile.FindAlias("k")!.AutoAppend = true;
        Engine.InvalidateCaches();
        Input("k big orc");
        Assert.Equal(["kill big orc"], Host.Sent);
    }

    // ---- speedwalks ----

    [Fact]
    public void Speedwalk_example_from_the_help()
    {
        // §12: ".3n2w(unlock door;open door)s"
        Input(".3n2w(unlock door;open door)s");
        Assert.Equal(["n", "n", "n", "w", "w", "unlock door", "open door", "s"], Host.Sent);
    }

    [Theory]
    [InlineData(".n", new[] { "n" })]
    [InlineData(".ud", new[] { "u", "d" })]
    [InlineData(".2u3d", new[] { "u", "u", "d", "d", "d" })]
    [InlineData(".12e", new[] { "e", "e", "e", "e", "e", "e", "e", "e", "e", "e", "e", "e" })]
    [InlineData(".(say hi)n", new[] { "say hi", "n" })]
    [InlineData(".2hl", new[] { "nw", "nw", "se" })]
    public void Speedwalk_counts_and_steps(string input, string[] expected)
    {
        Input(input);
        Assert.Equal(expected, Host.Sent);
    }

    [Fact]
    public void Speedwalk_in_a_stored_script()
    {
        Run("#ALIAS go {.2s;#SAY there}");
        Input("go");
        Assert.Equal(["s", "s"], Host.Sent);
        Assert.Equal(["there"], Host.Echoes);
    }

    [Fact]
    public void Speedwalk_followed_by_more_commands()
    {
        Input(".2n;look");
        Assert.Equal(["n", "n", "look"], Host.Sent);
    }

    // ---- zMUD compatibility mode ----

    [Fact]
    public void ZMud_compat_keeps_the_cmud_operators_working()
    {
        Run("#CALL %pref(zMUDCompat,1)");
        Assert.Equal("1", EvalText("1 || 0"));
        Assert.Equal("0", EvalText("1 && 0"));
        Assert.Equal("1", EvalText("1 OR 0"));
        Assert.Equal("0", EvalText("1 AND 0"));
        Assert.Equal("1", EvalText("0 | 0 | 1"));
        Assert.Equal("1", EvalText("1 & 1 & 1"));
    }

    [Fact]
    public void ZMud_compat_does_not_change_text_or_braced_lists()
    {
        Run("#CALL %pref(zMUDCompat,1)");
        Run("list = {a|b|c}");
        Assert.Equal("3", EvalText("%numitems(@list)"));
        Run("say a|b");
        Assert.Equal("say a|b", Host.Sent.Last());
    }
}
