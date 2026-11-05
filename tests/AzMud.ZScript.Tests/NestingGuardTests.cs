namespace AzMud.ZScript.Tests;

/// <summary>
/// A stack overflow cannot be caught in .NET: it ends the whole application. Deeply nested text typed on the command
/// line (or received and expanded) must give a script error instead. If one of these tests regresses, the test host
/// crashes with "Stack overflow".
/// </summary>
public class NestingGuardTests : ScriptTestBase
{
    [Fact]
    public void Deeply_nested_braces_are_a_syntax_error()
    {
        Input("#VAR z " + new string('{', 20_000) + "1" + new string('}', 20_000));
        Assert.Contains(Host.Errors, e => e.Contains("nesting too deep", StringComparison.Ordinal));
        Input("#SHOW still alive");
        Assert.Contains("still alive", Host.Shown);
    }

    [Fact]
    public void Deeply_nested_parentheses_are_an_error()
    {
        Input("#SHOW %eval(" + new string('(', 20_000) + "1" + new string(')', 20_000) + ")");
        Assert.Contains(Host.Errors, e => e.Contains("nesting too deep", StringComparison.Ordinal));
    }

    [Fact]
    public void Deeply_nested_function_calls_are_an_error()
    {
        Input("#SHOW " + string.Concat(Enumerable.Repeat("%len(", 10_000)) + "x" + new string(')', 10_000));
        Assert.Contains(Host.Errors, e => e.Contains("nesting too deep", StringComparison.Ordinal));
    }

    [Fact]
    public void Deeply_nested_expressions_do_not_crash_host_evaluations()
    {
        // Expression triggers and gauges are evaluated by the host (IScriptEngine.Evaluate).
        // Returning at all is the point: an invalid expression evaluates to its text there.
        var text = new string('(', 20_000) + "1" + new string(')', 20_000);
        Assert.NotEqual("1", Engine.Evaluate(text, new AzMud.Core.Scripting.ScriptContext()));
    }

    [Fact]
    public void Moderate_nesting_still_works()
    {
        Input("#SHOW %eval(" + new string('(', 200) + "1+1" + new string(')', 200) + ")");
        AssertNoErrors();
        Assert.Contains("2", Host.Shown);
    }
}
