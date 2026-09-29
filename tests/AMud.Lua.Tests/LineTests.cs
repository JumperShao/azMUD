using AMud.Core.Scripting;
using AMud.Core.Text;

namespace AMud.Lua.Tests;

public sealed class LineTests : LuaTestBase
{
    private static ScriptContext Hit() =>
        // "An orc hits you." with the trigger match on "orc" (index 3, length 3)
        TriggerContext("An orc hits you.", 3, 3, "orc", "orc");

    [Fact]
    public void Line_is_nil_outside_triggers()
    {
        Assert.Equal(true, Run("return amud.line == nil"));
        Assert.Contains("only available in triggers", RunError("amud.gag() "));
    }

    [Fact]
    public void Line_properties()
    {
        Assert.Equal("An orc hits you.|16|4|3|orc|false", Run(
            "local l = amud.line return table.concat({l.text, l.length, l.matchstart, l.matchlength, l.matchtext, tostring(l.prompt)}, '|')", Hit()));
        Assert.Equal("An orc hits you.", Run("return tostring(amud.line)", Hit()));
        Assert.Contains("no property", RunError("return amud.line.nope", Hit()));
    }

    [Fact]
    public void Gag_hides_the_line()
    {
        var ctx = Hit();
        Run("amud.line:gag()", ctx);
        Assert.True(ctx.Line!.Gagged);
        Run("amud.line:gag(false)", ctx);
        Assert.False(ctx.Line.Gagged);
        Run("amud.gag()", ctx);
        Assert.True(ctx.Line.Gagged);
    }

    [Fact]
    public void Stop_prevents_further_trigger_processing()
    {
        var ctx = Hit();
        Run("amud.line:stop()", ctx);
        Assert.True(ctx.Line!.StopProcessing);
    }

    [Fact]
    public void Sub_replaces_the_match_and_keeps_its_style()
    {
        var ctx = Hit();
        Run("amud.line:sub('ORC')", ctx);
        Assert.Equal("An ORC hits you.", ctx.Line!.Line.Text);
        Run("amud.sub('big orc')", ctx);
        Assert.Equal("An big orc hits you.", ctx.Line.Line.Text);
        Assert.Equal(7, ctx.Line.MatchLength);
        Run("amud.line:sub('A', 1, 2)", ctx);
        Assert.Equal("A big orc hits you.", ctx.Line.Line.Text);
        Run("amud.line:replace('Something else')", ctx);
        Assert.Equal("Something else", ctx.Line.Line.Text);
    }

    [Fact]
    public void Color_recolours_the_match_or_a_range()
    {
        var ctx = Hit();
        Run("amud.line:color('bold yellow', 'red')", ctx);
        var line = ctx.Line!.Line;
        Assert.Equal("An ", line.Runs[0].Text);
        Assert.Equal("orc", line.Runs[1].Text);
        Assert.Equal("#CDCD00", line.Runs[1].Style.Foreground.ToHex());
        Assert.Equal("#CD0000", line.Runs[1].Style.Background.ToHex());
        Assert.True(line.Runs[1].Style.Has(TextAttributes.Bold));
        Assert.True(line.Runs[0].Style.Foreground.IsDefault);
        Run("amud.line:color('green', nil, 8, 4)", ctx);
        Assert.Equal("#00CD00", line.StyleAt(7).Foreground.ToHex());
        Run("amud.line:colorall('blue')", ctx);
        Assert.All(line.Runs, r => Assert.Equal("#0000EE", r.Style.Foreground.ToHex()));
    }

    [Fact]
    public void Insert_adds_lines_after_the_current_one()
    {
        var ctx = Hit();
        Run("amud.line:insert('(he looks angry)', 'red')", ctx);
        var inserted = ctx.Line!.InsertAfter.Single();
        Assert.Equal("(he looks angry)", inserted.Text);
        Assert.Equal("#CD0000", inserted.Runs[0].Style.Foreground.ToHex());
    }

    [Fact]
    public void Styles_returns_the_runs()
    {
        var line = new StyledLine();
        line.Append("red ", new TextStyle(RgbColor.FromHex("#ff0000"), RgbColor.Default, TextAttributes.Bold));
        line.Append("plain", TextStyle.Default);
        var ctx = new ScriptContext { Line = new LineContext(line) };
        Assert.Equal("red |#FF0000|true|1;plain|default|false|5", Run(
            "local out = {} for _, r in ipairs(amud.line:styles()) do out[#out+1] = table.concat({r.text, r.fg, tostring(r.bold), r.start}, '|') end return table.concat(out, ';')", ctx));
    }

    [Fact]
    public void Zs_fallback_gag_and_sub_act_on_the_line()
    {
        var ctx = Hit();
        Run("zs.cmd.sub('troll') zs.gag()", ctx);
        Assert.Equal("An troll hits you.", ctx.Line!.Line.Text);
        Assert.True(ctx.Line.Gagged);
    }

    [Fact]
    public void Line_callbacks_from_trigger_settings_see_the_line()
    {
        Run("amud.trigger('hits you', function() amud.line:color('red') amud.line:insert('ouch') end)");
        var trigger = Profile.All<AMud.Core.Model.Trigger>().Single();
        var ctx = TriggerContext("An orc hits you.", 7, 8, "hits you");
        Engine.Execute(trigger.Script, new ScriptContext { Args = ctx.Args, Line = ctx.Line, Source = trigger });
        Assert.Equal("ouch", ctx.Line!.InsertAfter.Single().Text);
        Assert.Equal("#CD0000", ctx.Line.Line.StyleAt(8).Foreground.ToHex());
    }
}
