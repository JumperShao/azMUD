namespace AMud.ZScript.Tests;

/// <summary>
/// cMUD sends an <c>@name</c> that is no variable as it is: <c>say someone@example.com</c> sends just that (the user
/// checked it in cMUD, October 2026). A variable that exists is expanded anywhere in the text, and a #command's
/// arguments still expand an undefined one to nothing.
/// </summary>
public class UndefinedVariableHintTests : ScriptTestBase
{
    [Fact]
    public void Text_to_the_MUD_keeps_an_at_name_that_is_no_variable()
    {
        Input("say someone@example.com");
        Input("someone@example.com");
        Input("tell @who hi @who.name");
        Assert.Equal(["say someone@example.com", "someone@example.com", "tell @who hi @who.name"], Host.Sent);
        Assert.Empty(Host.Echoes); // nothing to warn about
    }

    [Fact]
    public void Variables_and_functions_that_exist_still_expand_in_text()
    {
        SetVar("target", "orc");
        Input("kill @target");
        Run("#FUNCTION hello {#RETURN hi}");
        Input("say @hello()");
        Input("someone~@example.com"); // the escape still works
        Run("#ALIAS greet {say @nobody to @target}"); // an alias body's text too
        Input("greet");
        Assert.Equal(["kill orc", "say hi", "someone@example.com", "say @nobody to orc"], Host.Sent);
    }

    [Fact]
    public void A_commands_arguments_still_expand_an_undefined_variable_to_nothing()
    {
        Run("#SEND {say [@nobody]}");
        Assert.Equal(["say []"], Host.Sent);
    }
}
