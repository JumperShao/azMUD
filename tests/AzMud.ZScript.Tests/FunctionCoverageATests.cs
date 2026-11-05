using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>
/// Function coverage, A to C: forms, optional parameters and edge cases, checked against the examples in
/// pages/reference/functions and docs/reference/zscript-functions.md. Expected values are those documented examples.
/// </summary>
public sealed class FunctionCoverageATests : ScriptTestBase
{
    [Theory]
    [InlineData("%abs(-5)", "5")]
    [InlineData("%abs(0)", "0")]
    [InlineData("%additem(\"kill orc\",{kill orc|kill goblin})", "killorc|killgoblin|kill orc")] // cMUD 3.34: a braced list argument loses its spaces in an expression
    [InlineData("%additem(x,\"\")", "x")]
    [InlineData("%addkey(\"Name=Zugg\",Level,20)", "Name=Zugg|Level=20")]
    [InlineData("%addkey(\"\",Name,Zugg,Race,Dwarf)", "Name=Zugg|Race=Dwarf")]
    [InlineData("%addkey(\"Name=Zugg\",Name,Bob)", "Name=Bob")]
    [InlineData("%addkey(\"A=1\",\"B=2|C=3\")", "A=1|B=2|C=3")]
    [InlineData("%ascii(\"A\")", "65")]
    [InlineData("%ascii(\"\")", "")]
    [InlineData("%ascii(\"ab\")", "97")]
    [InlineData("%begins(\"Hello\",\"he\")", "0")] // case-sensitive (cMUD 3.34)
    [InlineData("%begins(\"Hello\",\"\")", "1")] // an empty prefix matches (cMUD 3.34 gives 0: a compatibility switch)
    [InlineData("%begins(\"Hello\",\"lo\")", "0")]
    [InlineData("%bitand(7,1)", "1")]
    [InlineData("%bitand(2,4)", "0")]
    [InlineData("%bitor(1,2)", "3")]
    [InlineData("%bitor(5,4)", "5")]
    [InlineData("%bitxor(6,3)", "5")]
    [InlineData("%bitxor(5,5)", "0")]
    [InlineData("%bitnot(0)", "-1")]
    [InlineData("%bitnot(5)", "-6")]
    [InlineData("%bitset(0,3)", "4")]
    [InlineData("%bitset(255,3,0)", "251")]
    [InlineData("%bitset(0,1)", "1")]
    [InlineData("%bitshift(2,1)", "4")]
    [InlineData("%bitshift(2,-1)", "1")]
    [InlineData("%bitshift(1,4)", "16")]
    [InlineData("%bitshift(-8,-1)", "9223372036854775804")] // a logical shift in cMUD 3.34 (which prints this number as 9223372036854772G00)
    [InlineData("%bittest(4,3)", "1")]
    [InlineData("%bittest(0,3)", "0")]
    [InlineData("%bittest(5,1)", "1")]
    [InlineData("%bittest(5,2)", "0")]
    [InlineData("%case(2,\"one\",\"two\",\"three\")", "two")]
    [InlineData("%case(1,\"one\",\"two\")", "one")]
    [InlineData("%case(0,\"one\",\"two\")", "")]
    [InlineData("%case(-1,\"one\",\"two\")", "")]
    [InlineData("%case(9,\"one\",\"two\")", "")]
    [InlineData("%case(10,a,b,c,d,e,f,g,h,i,j)", "j")]
    [InlineData("%char(97)", "a")]
    [InlineData("%concat(a,b)", "ab")]
    [InlineData("%concat(a,b,c,d,e)", "abcde")]
    [InlineData("%copy(\"abcdef\",2,3)", "bcd")]
    [InlineData("%copy(\"abcdef\",0,2)", "ab")]
    [InlineData("%countlist({kill orc|kill goblin|kill orc})", "kill orc=2|kill goblin=1")]
    [InlineData("%countlist({Orc|orc|ORC})", "Orc=3")]
    [InlineData("%countlist(\"\")", "")]
    public void Values(string expression, string expected) => Assert.Equal(expected, EvalText(expression));

    [Fact]
    public void Alias_ExpandsWithoutRunning()
    {
        Run("#ALIAS bs {backstab %1 %2}");
        Assert.Equal("backstab  ", EvalText("%alias(bs)"));
        Assert.Equal("backstab cat dagger", EvalText("%alias(bs,cat,dagger)"));
        Assert.Equal("", EvalText("%alias(nosuchalias)"));
        Run("#ALIAS all {say %0}");
        Assert.Equal("say a b", EvalText("%alias(all,a,b)"));
    }

    [Fact]
    public void Arrays_ArrHigh_ArrGet_ArrSet()
    {
        Run("#VAR a %array(1,2,3)");
        Assert.Equal("2", EvalText("%arrhigh(a)"));
        Assert.Equal("2", EvalText("%arrget(a,1)"));
        Assert.Equal("", EvalText("%arrget(a,7)"));
        Run("#VAR e %array()");
        Assert.Equal("-1", EvalText("%arrhigh(e)"));
        Run("#VAR b %array(1,\"test\",\"hello\")");
        Run("#CALL %arrset(b,5,\"new\")");
        Assert.Equal("5", EvalText("%arrhigh(b)"));
        Assert.Equal("new", EvalText("%arrget(b,5)"));
        Assert.Equal("", EvalText("%arrget(b,3)"));
        Assert.Equal("hello", EvalText("%arrget(b,2)"));
        Assert.Equal("x", EvalText("%arrset(b,-3,x)"));
        Assert.Equal("x", EvalText("%arrget(b,0)"));
    }

    [Fact]
    public void Array_BuildsArray()
    {
        // cMUD 3.34: %array makes a COM array, which reads <Array> and is one item to the list functions.
        Assert.Equal("<Array>", EvalText("%array(a,b,c)"));
        Assert.Equal("1", EvalText("%numitems(%array(a,b,c))"));
        Assert.Equal("", EvalText("%item(%array(a,b,c),2)"));
    }

    [Fact]
    public void BtnEnable_ReadsAndSetsAButton()
    {
        // %btnenable(button [, value]): the number counts from 1, or the ID; 0 disables; no such button gives "" (cMUD 3.34).
        Run("#BUTTON 1 North {n}");
        Run("#BUTTON 2 South {s}");
        Assert.Equal("2", EvalText("%numbuttons"));
        Assert.Equal("", EvalText("%btnenable(9)"));
        Assert.Equal("", EvalText("%btnenable(Nope)"));
        Assert.Equal("1", EvalText("%btnenable(1)"));
        Assert.Equal("0", EvalText("%btnenable(1,0)"));
        Assert.False(Profile.All<Button>().First().Enabled);
        Assert.Equal("0", EvalText("%btnenable(1)"));
        Assert.Equal("1", EvalText("%btnenable(1,1)"));
        Assert.True(Profile.All<Button>().First().Enabled);
        Assert.Equal("1", EvalText("%btnenable(1,5)"));
    }

    [Fact]
    public void BtnEnable_AcceptsAButtonId()
    {
        Run("#BUTTON North {n}");
        Assert.Equal("0", EvalText("%btnenable(North,0)"));
        Assert.Equal("0", EvalText("%btnenable(north)"));
        Assert.Equal("1", EvalText("%btnenable(NORTH,1)"));
        AssertNoErrors();
    }

    [Fact]
    public void CrToNl_TurnsLoneCarriageReturnsIntoCrLf()
    {
        // pages/reference/functions/crtonl.md: a lone CR becomes CR+LF; an existing CR+LF is left alone.
        SetVar("t", "a\rb");
        Assert.Equal("a\r\nb", EvalText("%crtonl(@t)"));
        SetVar("t", "a\r\nb");
        Assert.Equal("a\r\nb", EvalText("%crtonl(@t)"));
        SetVar("t", "a\rb\rc\r");
        Assert.Equal("a\r\nb\r\nc\r\n", EvalText("%crtonl(@t)"));
        SetVar("t", "abc");
        Assert.Equal("abc", EvalText("%crtonl(@t)"));
        Assert.Equal("", EvalText("%crtonl(\"\")"));
        SetVar("t", "a\rb");
        Assert.Equal("a\r\nb", EvalText("%crtonl(%crtonl(@t))"));
    }
}
