namespace AzMud.ZScript.Tests;

/// <summary>Function coverage, F to L: conversions, lists, globals and the platform-specific functions.</summary>
public sealed class FunctionCoverageGTests : ScriptTestBase
{
    [Theory]
    [InlineData("%float(7)/2", "3.5")]
    [InlineData("%float(abc)", "0")]
    [InlineData("%hexcolor(%colorname(gold))", "#FFD700")]
    [InlineData("%hexcolor(%rgb(255,0,0))", "#FF0000")]
    [InlineData("%hexcolor(%rgb(0,0,0))", "#000000")]
    [InlineData("%hexnum(\"FF\")", "255")]
    [InlineData("%hexnum(\"ff\")", "255")]
    [InlineData("%hexnum(\"10\")", "16")]
    [InlineData("%hexnum(\"xyz\")", "0")] // no hex digits (cMUD 3.34 counts each as -1: a compatibility switch)
    [InlineData("%hexstr(255)", "FF")]
    [InlineData("%hexstr(10,4)", "000A")]
    [InlineData("%hexstr(0)", "0")]
    [InlineData("%htmldecode(\"Tom &amp; Jerry\")", "Tom & Jerry")]
    [InlineData("%htmldecode(\"&lt;a&gt;\")", "<a>")]
    [InlineData("%htmldecode(plain)", "plain")]
    [InlineData("%htmlencode(\"a < b & c\")", "a &lt; b &amp; c")]
    [InlineData("%htmlencode(\"a > b\")", "a &gt; b")]
    [InlineData("%htmlencode(plain)", "plain")]
    [InlineData("%insert(\",\",1234,2)", "1,234")]
    [InlineData("%insert(X,abc,1)", "Xabc")]
    [InlineData("%int(10.0 / 4)", "2")]
    [InlineData("%int(3.9)", "3")]
    [InlineData("%int(-3.9)", "-3")]
    [InlineData("%int(\"3.9\")", "3")]
    [InlineData("%int(\"12 apples\")", "0")]
    [InlineData("%isfloat(3.5)", "1")]
    [InlineData("%isfloat(3)", "0")]
    [InlineData("%isfloat(abc)", "0")]
    [InlineData("%leftback(\"abcdef\",2)", "abcd")]
    [InlineData("%leftback(\"abcdef\",0)", "abcdef")]
    [InlineData("%leftback(\"abcdef\",9)", "")]
    [InlineData("%lower(\"this IS a test.\")", "this is a test.")]
    [InlineData("%lower(\"ABC123-X\")", "abc123-x")]
    [InlineData("%lower(\"\")", "")]
    [InlineData("%isvalue(\"Name=Bob|Race=Dwarf\",Dwarf)", "2")]
    [InlineData("%getglobal(neverset)", "")]
    public void Values(string expression, string expected) => Assert.Equal(expected, EvalText(expression));

    [Fact]
    public void List_BuildsAListOrRecord()
    {
        Run("#VAR s \"item1|item2|item3\"");
        Run("#VAR l %list(@s)");
        Assert.Equal("[\"item1\",\"item2\",\"item3\"]", EvalText("%json(@l)"));
        Assert.Equal("3", EvalText("%numitems(%list(\"word1    word2   word3\",\" \",1))"));
        // A value that is already a list comes back unchanged.
        Assert.Equal("a|b", EvalText("%list(%list(\"a|b\"))"));
    }

    [Fact]
    public void Globals_AreStoredAndReadBack()
    {
        Run("#CALL %setglobal(lastzone,\"Aylor\")");
        Assert.Equal("Aylor", EvalText("%getglobal(lastzone)"));
        Assert.Equal("", EvalText("%getglobal(otherzone)"));
        Run("#CALL %setglobal(lastzone,\"Elsewhere\")");
        Assert.Equal("Elsewhere", EvalText("%getglobal(lastzone)"));
    }

    [Fact]
    public void Gsl_IsNotSupported_WarnsOnceAndIsEmpty()
    {
        // pages/reference/functions/gsl.md: Simutronics GSL codes are not available in azMUD.
        Assert.Equal("", EvalText("%gsl(X)"));
        Assert.Single(Host.Errors, e => e.Contains("%gsl is not supported on this platform"));
        Assert.Equal("", EvalText("%gsl(Y)"));
        Assert.Single(Host.Errors, e => e.Contains("%gsl is not supported on this platform"));
    }

    [Fact]
    public void Connected_ReflectsTheSession()
    {
        // azMUD extension: 1 if the session is connected.
        Assert.Equal(Host.IsConnected ? "1" : "0", EvalText("%connected"));
    }
}
