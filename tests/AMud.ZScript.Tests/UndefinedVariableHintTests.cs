namespace AMud.ZScript.Tests;

/// <summary>
/// cMUD expands <c>@name</c> anywhere on the command line, also inside an e-mail address, and an undefined variable
/// expands to nothing (the cMUD help's %expand example: <c>zugg@zuggsoft</c> shows <c>zuggZugg's virtual home.</c>).
/// aMUD keeps that, and can say so: <see cref="ZScriptEngine.WarnUndefinedVariables"/>.
/// </summary>
public class UndefinedVariableHintTests : ScriptTestBase
{
    [Fact]
    public void Undefined_variables_expand_to_nothing_as_in_cmud_and_say_nothing_by_default()
    {
        Input("someone@example.com");
        Assert.Equal(["amud.com"], Host.Sent);
        Assert.Empty(Host.Echoes);
    }

    [Fact]
    public void With_the_preference_a_hint_shows_the_escape()
    {
        Engine.WarnUndefinedVariables = true;
        Input("someone@example.com");
        Assert.Equal(["amud.com"], Host.Sent); // the behaviour does not change
        var hint = Assert.Single(Host.Echoes);
        Assert.Equal("@example is not a variable, so it expanded to nothing. To send a literal @, type ~@: someone~@example.com", hint);
        Assert.True(Host.EchoLines[0].Runs.All(r => r.Style.Has(AMud.Core.Text.TextAttributes.Italic)));
    }

    [Fact]
    public void Several_undefined_variables_are_listed_once()
    {
        Engine.WarnUndefinedVariables = true;
        Input("tell @who hi @who and @other");
        Assert.Equal("@who, @other are not variables, so they expanded to nothing. To send a literal @, type ~@: tell ~@who hi ~@who and ~@other",
            Assert.Single(Host.Echoes));
    }

    [Fact]
    public void No_hint_for_defined_variables_escapes_functions_or_alias_bodies()
    {
        Engine.WarnUndefinedVariables = true;
        SetVar("target", "orc");
        Input("kill @target");
        Input("someone~@example.com");
        Run("#FUNCTION hello {#RETURN hi}");
        Input("say @hello()");
        Run("#ALIAS greet {say @nobody}"); // an alias body is a script, not typed text
        Input("greet");
        Assert.Equal(["kill orc", "someone@example.com", "say hi", "say "], Host.Sent);
        Assert.Empty(Host.Echoes);
    }
}
