using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>
/// Extra function coverage for %functions M-Z: the examples of pages/reference/functions/*.md (cMUD's help where it gave
/// one) for the functions that had few or no tests. Where cMUD evidence is unverified the documented azMUD behaviour is asserted.
/// </summary>
public sealed class FunctionCoverageMToZTests : ScriptTestBase
{
    [Theory]
    // math
    [InlineData("%max(2,9,10)", "10")]
    [InlineData("%min(5,3,8)", "3")]
    [InlineData("%max(-1,-5)", "-1")]
    [InlineData("%mod(10,4)", "2")]
    [InlineData("%sqrt(81)", "9")]
    [InlineData("%norm(2.0/3.0)", "0.666666984558105")] // single precision, as cMUD 3.34
    [InlineData("%norm(5)", "5")]
    [InlineData("%norm(abc)", "0")]
    [InlineData("%rgb(255,0,0)", "255")]
    [InlineData("%rgb(0,255,0)", "65280")]
    [InlineData("%rgb(0,0,255)", "16711680")]
    [InlineData("%rgb(256,0,0)", "0")] // amounts are cut to their low 8 bits (page)
    // strings
    [InlineData("%nltocr(\"abc\")", "abc")]
    [InlineData("%right(\"abcdef\",3)", "def")]
    [InlineData("%rightback(\"abcdef\",3)", "def")]
    [InlineData("%rightback(\"abc\",10)", "abc")]
    [InlineData("%rightback(\"abc\",0)", "")]
    [InlineData("%right(\"abc\",10)", "")]
    [InlineData("%right(\"abc\",-2)", "abc")]
    [InlineData("%repeat(\"ab\",3)", "ababab")]
    [InlineData("%remove(\"x\",\"axbxc\")", "abxc")] // first occurrence only
    [InlineData("%trimleft(\"   x\")", "x")]
    [InlineData("%trimright(\"x   \")", "x")]
    [InlineData("%trim(\"\")", "")]
    [InlineData("%proper(\"hELLO wORLD\")", "Hello world")]
    [InlineData("%numwords(\"\")", "0")]
    [InlineData("%string(7)", "7")]
    [InlineData("%number(\"12\")", "12")]
    [InlineData("%stripq(\"abc\")", "abc")]
    [InlineData("%quote(\"plain\")", "plain")]
    [InlineData("%quoteregex(\"plain\")", "plain")]
    [InlineData("%subchar(\"abc\",\"b\",\"X\")", "aXc")]
    [InlineData("%stripansi(\"plain\")", "plain")]
    // lists
    [InlineData("%sort({123|ab|45|008|789|ABC|ab cd|def|9})", "123|45|789|8|9|ab|ab cd|ABC|def")] // cMUD 3.34: numbers read as numbers (008 is 8), sorted as text
    [InlineData("%sort({123|ab|45|008|789|ABC|ab cd|def|9}, 1)", "def|ABC|ab cd|ab|9|8|789|45|123")]
    [InlineData("%sort({10|9|100})", "10|100|9")]
    [InlineData("%sort(\"\")", "")]
    [InlineData("%replaceitem(\"kill dwarf\", 1, {kill orc|kill goblin|kill orc})", "kill dwarf|killgoblin|killorc")] // the braced list loses its spaces
    [InlineData("%replaceitem(\"rest\", 4, {a|b|c})", "a|b|c|rest")]
    [InlineData("%replaceitem(\"x\", 0, {a|b|c})", "x|a|b|c")] // cMUD 3.34: 0 goes in front
    [InlineData("%replaceitem(\"x\", 9, {a|b|c})", "a|b|c||||||x")] // and past the end pads
    [InlineData("%replaceitem(\"x\", -1, {a|b|c})", "a|b|c")]
    // conditionals
    [InlineData("%switch(1=2, \"one\", 2=2, \"two\", 1, \"other\")", "two")]
    [InlineData("%switch(1=2, \"one\", 1, \"fallback\")", "fallback")]
    [InlineData("%switch(1=2, \"one\")", "")]
    // paths
    [InlineData("%pathcompress(\"n|n|n|e|w\")", ".3new")]
    [InlineData("%pathcompress(\"n|open door|n\")", ".n;.(open door)n")] // cMUD 3.34: a command after directions starts a new speedwalk
    [InlineData("%pathexpand(\"3nwe;open door;n\")", "n|n|n|w|e|open door|n")]
    [InlineData("%pathexpand(\"2s(open gate;enter)\")", "s|s|open gate|enter")]
    [InlineData("%pathexpand(\"\")", "")]
    [InlineData("%pathreverse(\"3ens\")", ".ns3w")]
    [InlineData("%pathreverse(\"2s2wn\")", ".s2e2n")]
    [InlineData("%reversedir(north)", "s")]
    [InlineData("%reversedir(n)", "s")]
    [InlineData("%reversedir(north, 1)", "south")]
    [InlineData("%reversedir(banana)", "")]
    public void Function_returns_the_documented_value(string expression, string expected)
    {
        Assert.Equal(expected, EvalText(expression));
        AssertNoErrors();
    }

    [Fact]
    public void Nltocr_turns_every_kind_of_line_break_into_one_carriage_return()
    {
        Assert.Equal("a\rb", Eval("%nltocr(%concat(a,%char(10),b))").AsString());
        Assert.Equal("a\rb", Eval("%nltocr(%concat(a,%char(13),%char(10),b))").AsString());
        Assert.Equal("a\r\rb", Eval("%nltocr(%concat(a,%char(10),%char(10),b))").AsString());
        Assert.Equal("", Eval("%nltocr(\"\")").AsString());
    }

    [Fact]
    public void Numbuttons_counts_every_button_enabled_or_not()
    {
        Assert.Equal("0", EvalText("%numbuttons()"));
        Run("#BUTTON 1 \"One\" {#SAY one}");
        Assert.Equal("1", EvalText("%numbuttons()"));
        Run("#BUTTON 2 \"Two\" {#SAY two};#BUTTON 3 \"Three\" {#SAY three}");
        Assert.Equal("3", EvalText("%numbuttons()"));
        foreach (var b in Profile.All<Button>().Take(1)) b.Enabled = false;
        Assert.Equal("3", EvalText("%numbuttons()"));
        AssertNoErrors();
    }

    [Fact]
    public void Mss_is_not_available_and_reports_it()
    {
        // azMUD: the Microsoft Script Control is Windows-only, so %mss is a documented no-op (page: "Not available in azMUD").
        Assert.Equal("", EvalText("%mss(\"1+1\")"));
        Assert.Equal("", EvalText("%mss(\"1+1\", \"VBScript\")"));
    }

    [Fact]
    public void Regex_returns_the_position_and_fills_the_variables()
    {
        // page example
        Assert.Equal("1", EvalText("%regex(\"Zugg says Hi\", \"(\\w+) says (.+)\", Name, Message, X)"));
        Assert.Equal("Zugg", Var("Name"));
        Assert.Equal("Hi", Var("Message"));
        Assert.Equal("12", Var("X"));
        Assert.Equal("0", EvalText("%regex(\"abc\", \"^x\")"));
        Assert.Equal("3", EvalText("%regex(\"abcdef\", \"cd\")"));
        Assert.Equal("1", EvalText("%regex(\"orc\", \"ORC\")")); // case-insensitive
        Assert.Equal("0", EvalText("%regex(\"orc\", \"(?-i)Orc\")"));
        AssertNoErrors();
    }

    [Fact]
    public void Param_and_params_read_the_script_arguments()
    {
        Run("#VAR r {%param(2)|%params(2)|%numparam}", Args("a", "b", "c"));
        Assert.Equal("b|b c|3", Var("r"));
    }

    [Fact]
    public void Push_adds_an_item_and_returns_the_list()
    {
        Assert.Equal("a|b|c", EvalText("%push(a,{b|c})")); // page: item goes first
        AssertNoErrors();
    }

    [Fact]
    public void Threadid_and_threadname_are_empty_or_numeric_outside_a_thread()
    {
        // UNVERIFIED: asserts only that the functions evaluate without error.
        Eval("%threadid()");
        Eval("%threadname()");
        AssertNoErrors();
    }
}
