using AMud.Core.Mapping;

namespace AMud.ZScript.Tests;

/// <summary>
/// Behaviour seen in the real cMUD 3.34 when the same zScript ran through cMUD and aMUD side by side (2026-10-17). Each
/// test names what cMUD did; docs/reference marks these points as verified.
/// </summary>
public sealed class CmudDifferentialTests : ScriptTestBase
{
    [Fact]
    public void An_underscore_after_a_separator_starts_a_statement()
    {
        // `_` is punctuation to Unicode but starts a name: not a smiley.
        Run("k = 1;_k = 3");
        Assert.Equal("1", Var("k"));
        Assert.Equal("3", Var("_k"));
    }

    [Fact]
    public void Exec_of_a_braced_command_keeps_its_inner_braces()
    {
        Run("#EXEC {#VAR v {two words}}");
        Assert.Equal("two words", Var("v"));
        SetVar("w", "x");
        Run("#EXEC {#VAR v2 {@w y}}");
        Assert.Equal("x y", Var("v2"));
    }

    [Fact]
    public void Reversedir_gives_the_reverse_direction_command()
    {
        Assert.Equal("sw", EvalText("%reversedir(ne)"));
        Assert.Equal("se", EvalText("%reversedir(nw)"));
        Assert.Equal("d", EvalText("%reversedir(u)"));
        Assert.Equal("s", EvalText("%reversedir(north)"));
    }

    [Fact]
    public void Wildcards_work_inside_a_trigger_range()
    {
        Run("#TRIGGER {^PT1 ([%w ]) end$} {got = %1}");
        Host.ReceiveLine("PT1 ab cd end");
        Assert.Equal("ab cd", Var("got"));
    }

    [Fact]
    public void Database_functions_without_a_database_give_empty_and_the_line_goes_on()
    {
        Run("#SAY [%find(b,\"a|b\")] [%numrec()];#SAY after");
        Assert.Equal(["[] []", "after"], Host.Echoes);
    }

    [Fact]
    public void Var_takes_extra_words_as_the_default_and_class()
    {
        Run("zr = old;#VAR zr 1 and 0");
        Assert.Equal("1", Var("zr"));
        Run("#VAR zr2 hello world foo");
        Assert.Equal("hello", Var("zr2"));
        Assert.Equal("1", EvalText("%class(foo)"));
    }

    [Fact]
    public void Pathexpand_keeps_a_later_leading_command()
    {
        Assert.Equal("n|n|n|.(port aylor)|e|e", EvalText("%pathexpand(.3n;.(port aylor)2e)"));
        Assert.Equal("n|n|n|e|e", EvalText("%pathexpand(.3n2e)"));
        // Walking such a path sends the command, not the text.
        Input(".2n;.(port aylor)e");
        Assert.Equal(["n", "n", "port aylor", "e"], Host.Sent);
    }

    [Fact]
    public void Path_functions_start_with_the_speedwalk_character()
    {
        Assert.Equal(".2n", EvalText("%pathcompress(n|n)"));
        Assert.Equal(".2ne", EvalText("%pathcompress(\"n|n|e\")"));
        Assert.Equal(".2w3s", EvalText("%pathreverse(.3n2e)"));
    }

    [Fact]
    public void Roomexit_lists_unlinked_exits()
    {
        var map = new FakeMap();
        map.AddRoom(1, "Beach", (Direction.North, "n", 2), (Direction.East, "e", -1), (Direction.South, "s", -2));
        map.AddRoom(2, "Dunes", (Direction.South, "s", 1));
        map.CurrentRoomId = 1;
        Host.FakeMap = map;
        Assert.Equal("n|e|s", EvalText("%roomexit(1)"));
    }

    [Fact]
    public void Variables_holding_numbers_are_numbers_but_quoted_literals_are_text()
    {
        Run("zn = \"5\"");
        Assert.Equal("6", EvalText("@zn+1"));
        Assert.Equal("1", EvalText("@zn = 5"));
        Assert.Equal("0", EvalText("@zn > 10"));
        Assert.Equal("51", EvalText("\"5\"+1"));
        Run("zn = 5");
        Assert.Equal("1", EvalText("@zn > \"10\"")); // text: "5" > "10"
        Run("#IF (\"0\") {#SAY true} {#SAY false}");
        Assert.Equal("false", Host.Echoes.Last());
    }

    [Fact]
    public void Text_comparison_is_case_sensitive_in_conditions()
    {
        Run("#VAR v1 hello");
        Run("#IF (@v1 = HELLO) {#SAY then} {#SAY else}");
        Assert.Equal("else", Host.Echoes.Last());
        Run("#IF (@v1 = hello) {#SAY then} {#SAY else}");
        Assert.Equal("then", Host.Echoes.Last());
    }

    [Fact]
    public void Xor_binds_tighter_than_and_and_or()
    {
        Assert.Equal("0", EvalText("1 xor 0 and 0"));
        Assert.Equal("1", EvalText("1 or 1 xor 1"));
        Assert.Equal("1", EvalText("1 xor (0 and 0)"));
    }

    [Fact]
    public void Unquoted_function_arguments_lose_their_spaces_except_in_a_bare_command_argument()
    {
        Assert.Equal("AB", EvalText("%upper(a b)"));
        Assert.Equal("Helloworld", EvalText("%proper(hELLO wORLD)"));
        Assert.Equal("ab", EvalText("%quote(a b)"));
        Assert.Equal("A B", EvalText("%upper(\"a b\")"));
        Assert.Equal("A B", EvalText("%upper({a b})"));
        Run("#SAY {[%upper(a b)] [%len(a b)] [%concat(a b,c)]}");
        Assert.Equal("[AB] [2] [abc]", Host.Echoes.Last());
        Run("zr = %upper(a b)");
        Assert.Equal("AB", Var("zr"));
        Run("zr = %additem(x,{kill orc|b c})");
        Assert.Equal("killorc|bc|x", Var("zr"));
        Run("#VAR zr %additem(x,{kill orc|b c})");
        Assert.Equal("kill orc|b c|x", Var("zr"));
        Run("#VAR zr %upper(a b)");
        Assert.Equal("A B", Var("zr"));
        Run("zv = \"a b\";zr = %upper(@zv)");
        Assert.Equal("A B", Var("zr"));
    }

    [Fact]
    public void String_and_number_functions_follow_cmud()
    {
        Assert.Equal("2", EvalText("%round(2.5)"));
        Assert.Equal("4", EvalText("%round(3.5)"));
        Assert.Equal("-2", EvalText("%round(-2.5)"));
        Assert.Equal("0", EvalText("%isnumber(1.5)"));
        Assert.Equal("1", EvalText("%isnumber(-3)"));
        Assert.Equal("1", EvalText("%isnumber(1e3)"));
        Assert.Equal("4", EvalText("%numwords(\"a b  c\")"));
        Assert.Equal("2", EvalText("%numwords(\" a b\")"));
        Assert.Equal("", EvalText("%word(\"a  b\",2)"));
        Assert.Equal("1", EvalText("%ends(\"Hello\",\"\")"));
        Assert.Equal("10|100|9", EvalText("%sort({10|9|100})"));
    }

    [Fact]
    public void Time_without_a_format_gives_the_full_day_name()
    {
        Assert.Matches(@"^(Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday) \w+ \d+, \d{4} \d+:\d\d:\d\d (am|pm)$", EvalText("%time()"));
    }

    [Fact]
    public void Trigger_zero_is_the_captured_text()
    {
        Run("#TRIGGER {^PT2 (*)$} {got = {[%0][%1]}}");
        Run("#TRIGGER {^PT3 here$} {got3 = {[%0]}}");
        Host.ReceiveLine("PT2 xy z");
        Assert.Equal("[xy z][xy z]", Var("got"));
        Host.ReceiveLine("PT3 here");
        Assert.Equal("[]", Var("got3"));
    }
}
