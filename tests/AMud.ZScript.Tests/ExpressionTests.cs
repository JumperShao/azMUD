using AMud.ZScript.Runtime;

namespace AMud.ZScript.Tests;

/// <summary>Operators, precedence and value semantics (docs/reference/zscript-language.md §5).</summary>
public sealed class ExpressionTests : ScriptTestBase
{
    [Theory]
    // arithmetic
    [InlineData("1+2", "3")]
    [InlineData("10-4-3", "3")]
    [InlineData("2*3+4", "10")]
    [InlineData("2+3*4", "14")]
    [InlineData("(2+3)*4", "20")]
    [InlineData("7/2", "3")]
    [InlineData("-7/2", "-3")]
    [InlineData("7.0/2", "3.5")]
    [InlineData("7/2.0", "3.5")]
    [InlineData("7\\3", "1")]
    [InlineData("8\\4", "0")]
    [InlineData("-5", "-5")]
    [InlineData("--5", "5")]
    [InlineData("-(2+3)", "-5")]
    [InlineData("1.5+1.5", "3")]
    [InlineData("0.1+0.2", "0.3")]
    [InlineData("019+1", "20")]
    [InlineData("9223372036854775807", "9223372036854775807")]
    [InlineData("2147483647+1", "2147483648")]
    // string concatenation
    [InlineData("\"abc\"+\"def\"", "abcdef")]
    [InlineData("abc+1", "abc1")]
    [InlineData("1+\"2\"", "3")]
    // comparisons
    [InlineData("1=1", "1")]
    [InlineData("1==1", "1")]
    [InlineData("1=2", "0")]
    [InlineData("1<>2", "1")]
    [InlineData("1!=1", "0")]
    [InlineData("2>1", "1")]
    [InlineData("2<1", "0")]
    [InlineData("2>=2", "1")]
    [InlineData("3<=2", "0")]
    [InlineData("10>9", "1")]
    [InlineData("\"10\">\"9\"", "1")]
    [InlineData("abc=ABC", "1")]
    [InlineData("\"abc\"<\"abd\"", "1")]
    [InlineData("b>a", "1")]
    [InlineData("1.0=1", "1")]
    // logic
    [InlineData("1 and 0", "0")]
    [InlineData("1 AND 2", "1")]
    [InlineData("1 && 1", "1")]
    [InlineData("0 or 0", "0")]
    [InlineData("0 || 3", "1")]
    [InlineData("1 xor 1", "0")]
    [InlineData("1 XOR 0", "1")]
    [InlineData("!0", "1")]
    [InlineData("!5", "0")]
    [InlineData("not 1", "0")]
    [InlineData("NOT 0", "1")]
    [InlineData("(2 AND 4)", "1")]
    [InlineData("1 or 0 and 0", "1")]
    [InlineData("!1 = 0", "1")]
    [InlineData("1+1=2 and 2*2=4", "1")]
    // constants
    [InlineData("true", "1")]
    [InlineData("yes", "1")]
    [InlineData("on", "1")]
    [InlineData("false", "0")]
    [InlineData("no", "0")]
    [InlineData("off", "0")]
    // words
    [InlineData("hello", "hello")]
    [InlineData("3n2e", "3n2e")]
    [InlineData("\"a\"\"b\"", "a\"b")]
    [InlineData("{a|b}", "a|b")]
    public void Evaluates(string expression, string expected) => Assert.Equal(expected, EvalText(expression));

    [Fact]
    public void IntegerAndFloatTypes()
    {
        Assert.Equal(ZValueKind.Integer, Eval("5/2").Kind);
        Assert.Equal(ZValueKind.Float, Eval("5.0/2").Kind);
        Assert.Equal(ZValueKind.Integer, Eval("2*3").Kind);
    }

    [Fact]
    public void VariablesInExpressions()
    {
        SetVar("a", "10");
        SetVar("name", "Zugg");
        Assert.Equal("11", EvalText("@a+1"));
        Assert.Equal("1", EvalText("@name = \"zugg\""));
        Assert.Equal("1", EvalText("@a > 9"));
        Assert.Equal("1", EvalText("@hp < 100")); // "" vs 100: string comparison
        Assert.Equal("1", EvalText("%null(@undefined)"));
    }

    [Fact]
    public void ShortCircuit()
    {
        // The right side of AND is not evaluated when the left is false (no error for the undefined function).
        Assert.Equal("0", EvalText("0 and %nosuchfunction()"));
        Assert.Empty(Host.Errors);
        Assert.Equal("1", EvalText("1 or %nosuchfunction()"));
        Assert.Empty(Host.Errors);
    }

    [Fact]
    public void PatternMatchOperator()
    {
        Run("#if (\"Zugg is here\" =~ \"(%w) is here\") {#show %pat(1)}");
        Assert.Equal("Zugg", Host.Shown.Single());
        Assert.Equal("1", EvalText("\"You receive 10 coins\" LIKE \"You receive (%d) coins\""));
        Assert.Equal("0", EvalText("\"abc\" =~ \"^b\""));
        Assert.Equal("1", EvalText("\"abc\" !~ \"^b\""));
    }

    [Fact]
    public void AdjacentOperandsConcatenate()
    {
        SetVar("first", "Zugg");
        SetVar("last", "Soft");
        Assert.Equal("1", EvalText("@first\" \"@last = \"zugg soft\""));
    }

    [Fact]
    public void DivisionByZeroIsAnError()
    {
        Run("#var x (1/0)");
        Assert.Contains(Host.Errors, e => e.Contains("Division by zero"));
    }

    [Fact]
    public void FunctionsInExpressions()
    {
        Assert.Equal("4", EvalText("%abs(7-3)"));
        Assert.Equal("1", EvalText("%len(\"ab de\") = 5"));
        Assert.Equal("green", EvalText("%if(4\\2=0,green,\"blue,bold\")"));
    }

    [Fact]
    public void EvaluateUsedByHost()
    {
        SetVar("hp", "50");
        Assert.Equal("1", Engine.Evaluate("@hp < 100", new AMud.Core.Scripting.ScriptContext()));
        Assert.Equal("hello world", Engine.Evaluate("hello world", new AMud.Core.Scripting.ScriptContext()));
    }

    [Fact]
    public void ZMudLogicalOperatorsOption()
    {
        var engine = new ZScriptEngine(new ZScriptOptions { ZMudLogicalOperators = true });
        engine.Initialize(new FakeClientHost());
        Assert.Equal("1", engine.EvaluateExpression("1 | 0").AsString());
        Assert.Equal("0", engine.EvaluateExpression("1 & 0").AsString());
        // Without the option, | is text (string lists).
        Assert.Equal("a|b", EvalText("a|b"));
    }
}
