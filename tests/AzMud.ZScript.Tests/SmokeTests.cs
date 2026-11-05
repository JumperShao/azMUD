namespace AzMud.ZScript.Tests;

public sealed class SmokeTests : ScriptTestBase
{
    [Fact]
    public void Echo_Works()
    {
        Assert.Equal("hello world", EchoOf("#echo hello world"));
        AssertNoErrors();
    }

    [Fact]
    public void Var_And_Expansion()
    {
        Run("#var a 2;#var b @a+1;#show @b");
        Assert.Equal("3", Var("b"));
        Assert.Equal(["3"], Host.Shown);
        AssertNoErrors();
    }

    [Fact]
    public void If_Else()
    {
        Assert.Equal("big", EchoOf("#var x 10;#if (@x > 5) {#echo big} {#echo small}"));
        Assert.Equal("small", EchoOf("#var x 1;#if (@x > 5) {#echo big} {#echo small}"));
    }

    [Fact]
    public void Loop_And_Send()
    {
        Run("#loop 3 {kill %i}");
        Assert.Equal(["kill 1", "kill 2", "kill 3"], Host.Sent);
    }

    [Fact]
    public void Alias_With_Params()
    {
        Run("#alias kk {kill %1;kick %1}");
        Input("kk orc");
        Assert.Equal(["kill orc", "kick orc"], Host.Sent);
    }

    [Fact]
    public void Expression_Basics()
    {
        Assert.Equal(7L, Eval("1+2*3").AsInteger());
        Assert.Equal("2", EvalText("5/2"));
        Assert.Equal("2.5", EvalText("5.0/2"));
    }
}
