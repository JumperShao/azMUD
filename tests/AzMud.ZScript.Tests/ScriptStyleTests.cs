using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Tests;

/// <summary>cMUD's pretty-printing spellings (<c>ppCapCom</c>, <c>ppExpandCom</c>, <c>ppLowerFunc</c>, <c>ppSpaceBefore</c>).</summary>
public class ScriptStyleTests : ScriptTestBase
{
    private static CommandStatement Command(string script) => Assert.IsType<CommandStatement>(Assert.Single(ScriptParser.Parse(script).Root.Statements));

    [Theory]
    [InlineData("#tr {x} {y}", false, false, "tr")]
    [InlineData("#tr {x} {y}", true, false, "trigger")]
    [InlineData("#Tr {x} {y}", true, false, "TRIGGER")]
    [InlineData("#tr {x} {y}", false, true, "TR")]
    [InlineData("#sHoW hi", false, true, "SHOW")]
    [InlineData("#sh hi", true, true, "SHOW")]
    public void Command_names_are_expanded_and_capitalised(string script, bool expand, bool capitalize, string expected) =>
        Assert.Equal(expected, ScriptStyle.CommandName(Command(script), expand, capitalize));

    [Fact]
    public void An_expanded_name_is_the_same_command()
    {
        var command = Command("#va hp 10");
        var name = ScriptStyle.CommandName(command, expand: true, capitalize: false);
        Assert.Same(command.Command, Command("#" + name + " hp 10").Command);
        Assert.Equal("nosuchword", ScriptStyle.CommandWord("nosuchword", true, true));
        Assert.Equal("ELSE", ScriptStyle.CommandWord("else", true, true));
    }

    [Theory]
    [InlineData("#show %concat(a,b)", true, true, "#show %concat( a, b)")]
    [InlineData("#show %concat( a , b )", false, false, "#show %concat(a,b)")]
    [InlineData("#show %CONCAT(%Upper(x),\"a,B\")", true, false, "#show %concat(%upper(x),\"a,B\")")]
    [InlineData("#show %Time", true, true, "#show %time")]
    [InlineData("say \"%CONCAT(a,b)\" ~%Upper(x) %%Len(y)", true, false, "say \"%CONCAT(a,b)\" ~%Upper(x) %%Len(y)")]
    [InlineData("say %crHello and %NoSuch(a,b)", true, false, "say %crHello and %NoSuch(a,b)")]
    [InlineData("#show %time()", false, true, "#show %time()")]
    public void Functions_are_respelled_but_quoted_text_escapes_and_unknown_names_are_not(string text, bool lower, bool space, string expected) =>
        Assert.Equal(expected, ScriptStyle.RewriteFunctions(text, lower, space));

    [Fact]
    public void A_respelled_script_does_the_same()
    {
        const string script = "#show %Concat( %Upper(a) , %Len(\"b,c\"))";
        var respelled = ScriptStyle.RewriteFunctions(script, lowercase: true, spaceBefore: false);
        Assert.Equal("#show %concat(%upper(a),%len(\"b,c\"))", respelled);
        Assert.Equal(EchoOf(script), EchoOf(respelled));
    }
}
