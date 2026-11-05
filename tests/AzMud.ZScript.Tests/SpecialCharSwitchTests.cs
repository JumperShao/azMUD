using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Tests;

/// <summary>cMUD's special-character switches (<c>ComCharEn</c>, <c>SepCharEn</c>...): each one can be switched off on the command line.</summary>
public class SpecialCharSwitchTests : ScriptTestBase
{
    private void Off(string id) => Profile.Options["pref." + id] = "0";

    [Fact]
    public void Everything_is_on_by_default()
    {
        Assert.All(ZScriptEngine.SpecialCharSwitches, id => Assert.True(Engine.SpecialCharEnabled(id)));
        SetVar("hp", "10");
        Input("say @hp;#echo done");
        Assert.Equal(["say 10"], Host.Sent);
        Assert.Contains("done", Host.Echoes);
    }

    [Fact]
    public void Command_character_off_sends_hash_lines_to_the_mud()
    {
        Off("ComCharEn");
        Input("#hello there");
        Assert.Equal(["#hello there"], Host.Sent);
    }

    [Fact]
    public void Separator_off_keeps_the_line_whole()
    {
        Off("SepCharEn");
        Input("say a;b");
        Assert.Equal(["say a;b"], Host.Sent);
    }

    [Fact]
    public void Variable_and_parameter_characters_off_are_plain_text()
    {
        SetVar("hp", "10");
        Off("VarCharEn");
        Off("ParamCharEn");
        Input("say @hp is 100%len");
        Assert.Equal(["say @hp is 100%len"], Host.Sent);
    }

    [Fact]
    public void Quote_character_off_is_plain_text()
    {
        Off("QuoteCharEn");
        Input("say ~hi");
        Assert.Equal(["say ~hi"], Host.Sent);
    }

    [Fact]
    public void Speedwalk_character_off_sends_the_line()
    {
        Input(".2n");
        Assert.Equal(["n", "n"], Host.Sent);
        Host.Sent.Clear();
        Off("MoveCharEn");
        Input(".2n");
        Assert.Equal([".2n"], Host.Sent);
    }

    [Fact]
    public void History_and_map_direction_characters_off_are_sent()
    {
        Input("look");
        Off("HistCharEn");
        Off("MapDirCharEn");
        Host.Sent.Clear();
        Input("!!");
        Input(">enter");
        Assert.Equal(["!!", ">enter"], Host.Sent);
    }

    [Fact]
    public void Class_character_off_ends_the_variable_name_at_the_slash()
    {
        SetVar("hp", "10");
        Input("say @hp/max");
        Assert.NotEqual("say 10/max", Assert.Single(Host.Sent)); // @hp/max: the variable max in the class hp
        Host.Sent.Clear();
        Off("ClassCharEn");
        Input("say @hp/max");
        Assert.Equal(["say 10/max"], Host.Sent);
        Run("#send @hp/max"); // stored scripts keep it
        Assert.NotEqual("10/max", Host.Sent[^1]);
    }

    [Fact]
    public void Database_character_off_is_plain_text()
    {
        static bool HasField(ParsedScript script) =>
            script.Root.Statements is [TextStatement text] && text.Template.Parts.OfType<ExprPart>().Any(p => p.Expression is DbFieldExpr);
        Assert.True(HasField(Engine.Parse("say &Name", commandLine: true)));
        Off("DBCharEn");
        Assert.False(HasField(Engine.Parse("say &Name", commandLine: true)));
        Assert.True(HasField(Engine.Parse("say &Name"))); // stored scripts keep it
    }

    [Fact]
    public void Line_quote_character_off_parses_the_line()
    {
        Input("`#hello there");
        Assert.Equal(["#hello there"], Host.Sent);
        Host.Sent.Clear();
        Off("LineQuoteCharEn");
        SetVar("hp", "10");
        Input("`say @hp");
        Assert.Equal(["`say 10"], Host.Sent);
    }

    [Fact]
    public void Stored_scripts_keep_the_characters()
    {
        Off("ComCharEn");
        Off("SepCharEn");
        Run("#send one;#send two");
        Assert.Equal(["one", "two"], Host.Sent);
    }
}
