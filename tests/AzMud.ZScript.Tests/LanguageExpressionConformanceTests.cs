using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Tests;

/// <summary>
/// Conformance of expression evaluation with cMUD (docs/reference/zscript-language.md §5, pages/docs/scripting/expressions.md):
/// precedence and associativity, integer and float arithmetic, numeric and text comparison, pattern matching, logic,
/// short-circuit evaluation and truthiness. Complements <see cref="ExpressionTests"/>, which covers the basic table.
/// </summary>
public sealed class LanguageExpressionConformanceTests : ScriptTestBase
{
    [Theory]
    // §5.1 level 1 (unary) binds tighter than level 2 (* / \).
    [InlineData("-2*3", "-6")]
    [InlineData("2*-3", "-6")]
    [InlineData("-2+5", "3")]
    [InlineData("-(-2)", "2")]
    // Level 2 groups left to right: * / and \ share one level.
    [InlineData("100/10/2", "5")]
    [InlineData("2*3\\4", "2")]
    [InlineData("17\\5*2", "4")]
    [InlineData("12/4*3", "9")]
    [InlineData("12/(4*3)", "1")]
    // Level 3 groups left to right and is below level 2.
    [InlineData("2-3-4", "-5")]
    [InlineData("10-2+3", "11")]
    [InlineData("1+2*3-4", "3")]
    [InlineData("1+7\\4", "4")]
    // Level 4 (comparison) is below arithmetic.
    [InlineData("1+2=3", "1")]
    [InlineData("3=1+2", "1")]
    [InlineData("2*3>5", "1")]
    [InlineData("2*3<5", "0")]
    [InlineData("10-5<>5", "0")]
    // Level 5 (AND) binds tighter than level 6 (OR).
    [InlineData("1 or 1 and 0", "1")]
    [InlineData("0 and 1 or 1", "1")]
    [InlineData("1 || 0 && 0", "1")]
    [InlineData("(1 || 0) && 0", "0")]
    [InlineData("1=1 and 2=2", "1")]
    [InlineData("1=2 or 2=2", "1")]
    [InlineData("1<2 && 3>4", "0")]
    // Level 1 NOT binds tighter than comparison: (not 1) = 0.
    [InlineData("not 1 = 0", "1")]
    [InlineData("!(1=0)", "1")]
    [InlineData("!0 and !0", "1")]
    [InlineData("!!5", "1")]
    [InlineData("not not 0", "0")]
    // XOR binds tighter than AND and OR (cMUD 3.34, though §5.1 lists it after OR).
    [InlineData("1 xor 1 or 1", "1")]
    [InlineData("0 or 1 xor 1", "0")]
    [InlineData("1 xor 0 and 0", "0")]
    [InlineData("0 xor 0", "0")]
    // Parentheses override everything.
    [InlineData("((1+2)*(3+4))", "21")]
    [InlineData("(((7)))", "7")]
    public void Precedence_and_associativity(string expression, string expected) => Assert.Equal(expected, EvalText(expression));

    [Theory]
    // "If all parameters of the operation are numeric, then a numeric operation is used" and integer division discards the fraction.
    [InlineData("6/3", "2")]
    [InlineData("1/3", "0")]
    [InlineData("5/2", "2")]
    [InlineData("-5/2", "-2")]
    [InlineData("5/-2", "-2")]
    [InlineData("10/4.0", "2.5")]
    [InlineData("1.0/4", "0.25")]
    [InlineData("2.5*2", "5")]
    [InlineData(".5+.5", "1")]
    [InlineData("1.25+1", "2.25")]
    [InlineData("3-0.5", "2.5")]
    [InlineData("1e3+1", "1001")]
    // \ is the remainder (expressions.md: "7\3 is 1, -7\3 is -1").
    [InlineData("-7\\3", "-1")]
    [InlineData("7\\-3", "1")]
    [InlineData("9\\3", "0")]
    [InlineData("0\\5", "0")]
    // 64-bit integers ("64-bit integers" help).
    [InlineData("4294967296*2", "8589934592")]
    [InlineData("3000000000+3000000000", "6000000000")]
    [InlineData("-9223372036854775807-1", "-9223372036854775808")]
    // A quoted literal is text, never a number (cMUD 3.34): it counts as 0, and + joins it.
    [InlineData("\"2\"*\"3\"", "0")] // cMUD 3.34: quoted literals are text, never numbers
    [InlineData("\"10\"*\"4\"", "0")] // a quoted literal is 0 in arithmetic ("10"/"4" divides by zero)
    [InlineData("\"1.5\"+1", "1.51")]
    public void Arithmetic(string expression, string expected) => Assert.Equal(expected, EvalText(expression));

    [Theory]
    [InlineData("6/3", ZValueKind.Integer)]
    [InlineData("2.5*2", ZValueKind.Float)]
    [InlineData("1+1.0", ZValueKind.Float)]
    [InlineData("7\\3", ZValueKind.Integer)]
    [InlineData("\"2\"+\"3\"", ZValueKind.String)]
    [InlineData("1=1", ZValueKind.Integer)]
    [InlineData("1 and 1", ZValueKind.Integer)]
    public void Result_kinds(string expression, ZValueKind kind) => Assert.Equal(kind, Eval(expression).Kind);

    [Theory]
    // "+ (numeric add, or string concatenation if either operand is non-numeric)", evaluated left to right.
    [InlineData("\"a\"+\"b\"+\"c\"", "abc")]
    [InlineData("1+2+abc", "3abc")]
    [InlineData("abc+1+2", "abc12")] // left to right (cMUD 3.34 folds it to abc3: its switch)
    [InlineData("1+abc+1", "1abc1")]
    [InlineData("\"\"+5", "5")]
    [InlineData("\"x\"+\"\"", "x")]
    [InlineData("\"hello \"+\"world\"", "hello world")]
    [InlineData("\"say \"\"hi\"\"\"", "say \"hi\"")]
    public void Concatenation(string expression, string expected) => Assert.Equal(expected, EvalText(expression));

    [Theory]
    // Both numeric: numeric comparison.
    [InlineData("2=2.0", "1")]
    [InlineData("\"2\"=2.0", "0")] // text: "2" against 2.0 as written
    [InlineData("\"10\"<\"9\"", "1")]
    [InlineData("-1<0", "1")]
    [InlineData("1.5>1", "1")]
    [InlineData("019=19", "1")]
    // Otherwise text comparison, case-sensitive (cMUD 3.34; expressions.md says "ignoring case").
    [InlineData("\"a\"<\"B\"", "1")] // case is ignored (cMUD 3.34 sees case: its switch)
    [InlineData("\"B\">\"a\"", "1")]
    [InlineData("abc<>ABC", "0")]
    [InlineData("abc!=abd", "1")]
    [InlineData("\"Zugg\"==\"zUGG\"", "1")]
    [InlineData("\"10\"<\"9a\"", "1")]
    [InlineData("\"abc\">=\"abc\"", "1")]
    [InlineData("\"abc\"<=\"abb\"", "0")]
    [InlineData("\"\"<\"a\"", "1")]
    [InlineData("\"\"=\"\"", "1")]
    [InlineData("\"\"=0", "0")]
    public void Comparison(string expression, string expected) => Assert.Equal(expected, EvalText(expression));

    [Theory]
    // Logic results are always 1 or 0; 0 and the empty string are false, anything else is true.
    [InlineData("5 and 7", "1")]
    [InlineData("0 or 7", "1")]
    [InlineData("abc and 1", "1")]
    [InlineData("\"\" and 1", "")] // cMUD 3.34: the left side when it decides
    [InlineData("\"\" or \"\"", "0")]
    [InlineData("!\"\"", "1")]
    [InlineData("!\"abc\"", "0")]
    [InlineData("!0.0", "1")]
    [InlineData("!0.5", "0")]
    [InlineData("!-1", "0")]
    [InlineData("1 xor abc", "0")]
    [InlineData("\"\" xor abc", "1")]
    [InlineData("1 AnD 1", "1")]
    [InlineData("0 Or 1", "1")]
    [InlineData("NoT 0", "1")]
    public void Logic(string expression, string expected) => Assert.Equal(expected, EvalText(expression));

    [Theory]
    [InlineData("1", "yes")]
    [InlineData("-1", "yes")]
    [InlineData("0.5", "yes")]
    [InlineData("\"abc\"", "yes")]
    [InlineData("\" \"", "yes")]
    [InlineData("0", "no")]
    [InlineData("0.0", "no")]
    [InlineData("\"\"", "no")]
    [InlineData("@undefinedvar", "no")]
    [InlineData("@zero", "no")]
    [InlineData("@word", "yes")]
    [InlineData("@empty", "no")]
    public void Truthiness_in_if(string condition, string expected)
    {
        SetVar("zero", "0");
        SetVar("word", "abc");
        SetVar("empty", "");
        Assert.Equal(expected, EchoOf("#IF (" + condition + ") {#SAY yes} {#SAY no}"));
    }

    [Fact]
    public void And_skips_the_right_side_when_the_left_is_false()
    {
        // help, "Expression optimization": AND/OR stop once the result is known.
        Run("#FUNCTION bump() {#ADD calls 1;#RETURN 1}");
        Run("calls = 0");
        Assert.Equal("0", EvalText("0 and @bump()"));
        Assert.Equal("0", EvalText("0 && @bump()"));
        Assert.Equal("0", Var("calls"));
        Assert.Equal("1", EvalText("1 and @bump()"));
        Assert.Equal("1", Var("calls"));
    }

    [Fact]
    public void Or_skips_the_right_side_when_the_left_is_true()
    {
        Run("#FUNCTION bump() {#ADD calls 1;#RETURN 0}");
        Run("calls = 0");
        Assert.Equal("1", EvalText("1 or @bump()"));
        Assert.Equal("abc", EvalText("abc || @bump()")); // cMUD 3.34: the left side itself
        Assert.Equal("0", Var("calls"));
        Assert.Equal("0", EvalText("0 or @bump()"));
        Assert.Equal("1", Var("calls"));
    }

    [Fact]
    public void Xor_always_evaluates_both_sides()
    {
        Run("#FUNCTION bump() {#ADD calls 1;#RETURN 1}");
        Run("calls = 0");
        Assert.Equal("0", EvalText("1 xor @bump()"));
        Assert.Equal("1", EvalText("0 xor @bump()"));
        Assert.Equal("2", Var("calls"));
    }

    [Fact]
    public void Short_circuit_in_an_if_condition_protects_a_missing_record()
    {
        // expressions.md: "(@pet AND @pet.hp < 10) is safe even when @pet is empty."
        Assert.Equal("no", EchoOf("#IF (@pet AND @pet.hp < 10) {#SAY yes} {#SAY no}"));
        Run("pet = {name=rex|hp=5}");
        Assert.Equal("yes", EchoOf("#IF (@pet AND @pet.hp < 10) {#SAY yes} {#SAY no}"));
        AssertNoErrors();
    }

    [Theory]
    // =~ / LIKE use zScript patterns: unanchored unless ^ or $, case-insensitive.
    [InlineData("\"abc\" =~ \"b\"", "2")] // the position of the match
    [InlineData("\"ABC\" =~ \"abc\"", "1")]
    [InlineData("\"abc\" =~ \"^abc$\"", "1")]
    [InlineData("\"abcd\" =~ \"^abc$\"", "0")]
    [InlineData("\"hp 50\" =~ \"hp %d\"", "1")]
    [InlineData("\"hp x\" =~ \"hp %d\"", "0")]
    [InlineData("\"a b\" =~ \"a*b\"", "1")]
    [InlineData("\"abc\" like \"a?c\"", "1")]
    [InlineData("\"north\" =~ \"{north|south}\"", "1")]
    [InlineData("\"east\" =~ \"^{north|south}$\"", "0")]
    // Lower precedence than + (level 4): the left side is joined first.
    [InlineData("\"ab\"+\"c\" =~ \"^abc$\"", "1")]
    public void Pattern_match(string expression, string expected) => Assert.Equal(expected, EvalText(expression));

    [Fact]
    public void Pattern_match_captures_are_read_with_pat()
    {
        // %pat(n) replaces zMUD's %%1.
        Run("#IF (\"You receive 25 coins from Bob\" =~ \"You receive (%d) coins from (%w)\") {#SAY %pat(1) %pat(2)}");
        Assert.Equal("25 Bob", Host.Echoes.Single());
        Run("$line = \"Zugg tells you: hello\";#IF ($line =~ \"^(%w) tells you: (*)$\") {#SAY [%pat(1)] [%pat(2)]}");
        Assert.Equal("[Zugg] [hello]", Host.Echoes.Last());
        AssertNoErrors();
    }

    [Fact]
    public void Pattern_match_against_a_variable_and_a_list()
    {
        Run("targets = {orc|goblin}");
        Assert.Equal("1", EvalText("\"a goblin is here\" =~ \"a {@targets} is here\""));
        Assert.Equal("0", EvalText("\"a troll is here\" =~ \"a {@targets} is here\""));
    }

    [Theory]
    // Constants: true = 1 and false = 0, in any case. cMUD 3.34 has no yes/no/on/off constants: they are words.
    [InlineData("TRUE", "1")]
    [InlineData("FALSE", "0")]
    [InlineData("true+1", "2")]
    [InlineData("Yes", "Yes")]
    [InlineData("ON", "ON")]
    [InlineData("yes+1", "yes1")]
    [InlineData("1 = yes", "0")]
    [InlineData("%if(1,yes,no)", "yes")]
    public void Constants(string expression, string expected) => Assert.Equal(expected, EvalText(expression));

    [Fact]
    public void Words_that_are_not_constants_compare_as_text()
    {
        // expressions.md says "(@autoloot = on) is true when the variable holds on, yes, true or 1"; in cMUD 3.34 on is
        // only the word on.
        SetVar("autoloot", "on");
        Assert.Equal("1", EvalText("@autoloot = on"));
        SetVar("autoloot", "yes");
        Assert.Equal("0", EvalText("@autoloot = on"));
        Run("#IF (no) {#SAY taken} {#SAY not taken}");
        Assert.Equal("taken", Host.Echoes.Last()); // "no" is a non-empty word: true
        Run("#VAR autoloot on");
        Assert.Equal("on", Var("autoloot"));
        Run("autoloot = true");
        Assert.Equal("1", Var("autoloot"));
    }

    [Fact]
    public void There_is_no_not_match_operator()
    {
        // cMUD 3.34 has no !~ (the line does not compile).
        Assert.NotEqual("1", EvalText("\"abc\" !~ \"z\""));
    }

    [Theory]
    // §5.2 assignment table (help, "#VAR command"): bare and (...) values are evaluated, {...} expanded, "..." literal.
    [InlineData("b = @a+1", "3")]
    [InlineData("b = (@a+1)", "3")]
    [InlineData("b = {@a+1}", "2+1")]
    [InlineData("b = \"@a+1\"", "@a+1")]
    [InlineData("#VAR b @a+1", "3")]
    [InlineData("#VAR b (@a+1)", "3")]
    [InlineData("#VAR b {@a+1}", "2+1")]
    [InlineData("#VAR b \"@a+1\"", "@a+1")]
    [InlineData("b = @a*@a", "4")]
    [InlineData("b = 5/2", "2")]
    [InlineData("b = 5.0/2", "2.5")]
    [InlineData("b = (1+2)*3", "9")]
    [InlineData("b = %eval(@a*10)", "20")]
    [InlineData("b = abc", "abc")]
    [InlineData("b = @a", "2")]
    public void Assignment_evaluation(string script, string expected)
    {
        SetVar("a", "2");
        Run(script);
        Assert.Equal(expected, Var("b"));
    }

    [Fact]
    public void Float_typed_variable_forces_float_arithmetic()
    {
        // variables.md: "#VAR a 1;#CALL %vartype(a,7);#EVALUATE @a / 2" shows 0.5; an integer variable gives 0.
        // The page's example omits the parentheses, which expressions.md says #EVALUATE needs for a spaced expression
        // (azMUD shows "1 / 2" for the unparenthesised form, consistent with expressions.md).
        Run("#VAR a 1;#CALL %vartype(a,7)");
        Assert.Equal("0.5", EchoOf("#EVALUATE (@a / 2)"));
        Assert.Equal("0.5", EvalText("@a/2"));
        Run("#VAR i 1");
        Assert.Equal("0", EvalText("@i / 2"));
    }

    [Fact]
    public void Evaluate_without_parentheses_takes_words_one_by_one()
    {
        // expressions.md: "#EVALUATE 7 / 2 would work out 7, / and 2 one by one and show 7 / 2".
        Assert.Equal("7 / 2", EchoOf("#EVALUATE 7 / 2"));
        Assert.Equal("3", EchoOf("#EVALUATE (7 / 2)"));
        Assert.Equal("3.5", EchoOf("#EVALUATE (7.0 / 2)"));
        Assert.Equal("abcdef", EchoOf("#EVALUATE (\"abc\" + \"def\")"));
    }

    [Fact]
    public void Quoted_text_in_an_expression_is_literal()
    {
        // expressions.md: "#EVALUATE ("Hello " + @name)" shows Hello Zugg; "#EVALUATE "Hello @name"" shows Hello @name.
        Run("#VAR name Zugg");
        Assert.Equal("Hello Zugg", EchoOf("#EVALUATE (\"Hello \" + @name)"));
        Assert.Equal("Hello @name", EchoOf("#EVALUATE \"Hello @name\""));
    }

    [Fact]
    public void Expressions_in_conditions_from_the_docs()
    {
        SetVar("hp", "40");
        SetVar("mana", "30");
        SetVar("class", "Cleric");
        Assert.Equal("cast heal", RunAndSend("#IF (@hp < 50 && @mana > 20) {cast heal}"));
        // Text comparison ignores case (as cMUD's help says; cMUD 3.34 itself sees case, a compatibility switch).
        Assert.Equal("cast sanctuary", RunAndSend("#IF (@class = \"mage\" || @class = \"cleric\") {cast sanctuary}"));
        Assert.Equal("cast sanctuary", RunAndSend("#IF (@class = \"mage\" || @class = \"Cleric\") {cast sanctuary}"));
        Run("fighting = 0");
        Assert.Equal("rest", RunAndSend("#IF (!@fighting) {rest}"));
        Run("word = apple");
        Assert.Equal("long A word", EchoOf("#IF (%len(@word) > 3 && %upper(%left(@word,1)) = \"A\") {#ECHO long A word}"));
    }

    [Fact]
    public void Variables_holding_numbers_compare_numerically()
    {
        SetVar("a", "10");
        SetVar("b", "9");
        Assert.Equal("1", EvalText("@a > @b"));
        SetVar("b", "9x");
        Assert.Equal("0", EvalText("@a > @b")); // text: "10" < "9x"
    }

    [Fact]
    public void Single_bar_and_ampersand_are_not_operators_in_cmud()
    {
        // help, "AND OR operators changed": | is the string-list separator; use || / && / OR / AND.
        Assert.Equal("1|0", EvalText("1|0"));
        Assert.Equal("yes", EchoOf("#IF (1 || 0) {#SAY yes} {#SAY no}"));
    }

    private string RunAndSend(string script)
    {
        Host.Sent.Clear();
        Run(script);
        return string.Join("\n", Host.Sent);
    }
}
