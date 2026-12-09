using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Tests;

/// <summary>
/// cMUD's display commands outside and around triggers (help: #COLOR, #GAG, #FIRE, #ECHO, #MXP, #BEEP, #STYLE,
/// %btncol, #GAUGE, #MXPTRIG's %mxp record).
/// </summary>
public sealed class DisplayFidelityTests : ScriptTestBase
{
    private FakeUi UseUi() => Host.FakeUi = new FakeUi { AnswerImmediately = true };

    [Fact]
    public void Color_WithoutATrigger_ColoursTheLastLineReceived()
    {
        // #COLOR: "If the pattern parameter is left out, this command changes the color of the last line received from the MUD."
        var ui = UseUi();
        Host.Recent.Add(new StyledLine("You are hungry."));
        Host.Recent.Add(new StyledLine("> look") { IsLocal = true }); // a local echo is not received from the MUD
        Run("#CO red");
        Assert.Equal((2, "You are hungry."), Assert.Single(ui.ReplacedLines));
        Assert.Equal(Colors.Dos[4], ui.Replacements.Single().StyleAt(0).Foreground);
        Run("#CW red"); // #CW colours what a trigger matched: nothing outside one
        Assert.Single(ui.ReplacedLines);
    }

    [Fact]
    public void Gag_WithoutATrigger_RemovesTheLastLineReceived()
    {
        // #GAG: "If the pattern is omitted, this command deleted the last line received from the MUD."
        var ui = UseUi();
        Host.Recent.Add(new StyledLine("Spam line"));
        Host.Recent.Add(new StyledLine("note") { IsLocal = true });
        Run("#GA");
        Assert.Contains("RemoveLine 2", ui.Calls);
    }

    [Fact]
    public void Fire_ActsOnTheCurrentTextOnTheScreen()
    {
        // #FIRE: triggers "that act on this text (like #color, #sub, #cw, etc) will effect the current text on the screen".
        var ui = UseUi();
        Run("#TRIGGER {Hp: (%d)} {#VAR hitpoints %1;#COLOR red;#SAY fired}");
        Host.Recent.Add(new StyledLine("You are standing in a field."));
        Run("#FIRE \"Hp: 100\"");
        Assert.Equal("100", Var("hitpoints"));
        Assert.Equal("You are standing in a field.", ui.ReplacedLines.Single().Text);
        Assert.Equal(Colors.Dos[4], ui.Replacements.Single().StyleAt(0).Foreground);
        Assert.Equal(["fired"], Host.Echoes); // what the fired trigger #SAYs is shown
        Assert.Empty(Host.Shown);

        // In a trigger, the current text is the line that fired it.
        var line = new LineContext(new StyledLine("The glow fades."));
        Engine.Execute("#FIRE \"Hp: 50\"", new ScriptContext { Line = line, Args = [line.Line.Text] });
        Host.Drain();
        Assert.Equal("50", Var("hitpoints"));
        Assert.Equal(Colors.Dos[4], line.Line.StyleAt(0).Foreground);
        Assert.Equal("The glow fades.", line.Line.Text);
        Assert.Equal("fired", line.InsertAfter.Single().Text);
    }

    [Fact]
    public void Echo_GoesToTheFocusedWindow_SayToItsOwn()
    {
        // #ECHO: "Using ECHO it will echo to the window the user is currently viewing."
        var ui = UseUi();
        ui.OtherWindowFocused = true;
        Run("#ECHO Sanc is out");
        Run("#SAY in my window");
        Run("#PRINT printed");
        Assert.Equal(["Sanc is out"], ui.FocusedWindowLines);
        Assert.Equal(["in my window", "printed"], Host.Echoes);
        ui.OtherWindowFocused = false;
        Run("#ECHO here");
        Assert.Equal("here", Host.Echoes.Last());
    }

    [Fact]
    public void Mxp_ModeZeroTurnsSecureModeOff()
    {
        // #MXP: "1 enables secure mode, 0 disables it. If mode isn't specified, secure mode defaults to on."
        Run("#MXP 0 <send look>look</send>");
        Assert.Equal("<send look>look</send>", Host.Shown.Single());
        Assert.Empty(Host.Mxp);
        Run("#MXP <b>bold</b>");
        Assert.Equal("<b>bold</b>", Host.Mxp.Single());
    }

    [Fact]
    public void Beep_PlaysTheWindowsEventSoundOfItsNumber()
    {
        // #BEEP: "If you specify a numeric value, then the corresponding windows event is played instead. The default
        // beep sound has a value of zero."
        Run("#BEEP 16;#BEEP 0;#BEEP");
        Assert.Equal([16], Host.Beeps);
        Assert.Equal([null, null], Host.Sounds);
    }

    [Fact]
    public void Style_EolFilled()
    {
        // #STYLE: "eolfilled background color fills until the end of line".
        Run("#STYLE Bar fore:white,back:blue,eolfilled");
        var line = new LineContext(new StyledLine("Status: ok"));
        Engine.Execute("#COLOR Bar", new ScriptContext { Line = line, Args = [line.Line.Text] });
        Assert.True(line.Line.StyleAt(0).Has(TextAttributes.EolFilled));
    }

    [Fact]
    public void BtnCol_ChangesAGauge()
    {
        // %btncol: "You can also use %btncol to change the color of a gauge."
        Run("#GAUGE hp \"hp\" @hp @maxhp");
        Run("#CALL %btncol(hp,blue,green)");
        var gauge = Profile.All<Gauge>().Single();
        Assert.Equal("blue", gauge.GetExtension("button.textColor"));
        Assert.Equal("green", gauge.GetExtension("gauge.backColor"));
        Assert.Equal((1 + 16 * 2).ToString(), EvalText("%btncol(hp)"));
        Run("#CALL %btncol(hp,red)");
        Assert.Equal("red", gauge.GetExtension("gauge.backColor"));
    }

    [Fact]
    public void Gauge_QuotedCaptionKeepsItsVariables_BracesExpandThem()
    {
        // The caption is a String argument: {} expands it when #GAUGE runs, "" keeps it as written, and the gauge
        // expands it whenever it is drawn (#BUTTON's help: "use quotes instead of braces if variable or function
        // references are used").
        Run("#VAR hp 100;#GAUGE hp \"HP @hp\" @hp @maxhp");
        Assert.Equal("HP @hp", Profile.All<Gauge>().Single().Caption);
        Run("#GAUGE hp {HP @hp}");
        Assert.Equal("HP 100", Profile.All<Gauge>().Single().Caption);
    }

    [Fact]
    public void MxpRecord_ArgumentsCanBeAssigned()
    {
        // #MXPTRIG {color red} {%mxp.fore=Blue} "" "Prompt|NoCr": the script changes the open tag's argument.
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["fore"] = "red" };
        var context = new ScriptContext();
        context.Locals["%mxp"] = attributes;
        Engine.Execute("%mxp.fore=Blue", context);
        Host.Drain();
        Assert.Equal("Blue", attributes["fore"]);
        Assert.Empty(Host.Sent); // an assignment, not text for the MUD
        Run("#MXPTRIG {color red} {%mxp.fore=Blue} \"\" \"Prompt|NoCr\"");
        var t = Profile.All<Trigger>().Single();
        Assert.Equal(TriggerConditionType.Mxp, t.TriggerType);
        Assert.Equal(TriggerFlags.OnPrompt, t.Flags & (TriggerFlags.OnPrompt | TriggerFlags.OnLine));
    }

    // ------------------------------------------------------------------ $TOKEN$ colour aliases (local output only)

    [Theory]
    [InlineData("$BLK$", "\u001b[30m")]
    [InlineData("$RED$", "\u001b[31m")]
    [InlineData("$WHT$", "\u001b[37m")]
    [InlineData("$B_RED$", "\u001b[41m")]
    [InlineData("$B_WHT$", "\u001b[47m")]
    [InlineData("$HIK$", "\u001b[90m")]
    [InlineData("$HIR$", "\u001b[91m")]
    [InlineData("$HIW$", "\u001b[97m")]
    [InlineData("$NOR$", "\u001b[0m")]
    [InlineData("$BNK$", "\u001b[5m")]
    [InlineData("$REV$", "\u001b[7m")]
    [InlineData("$C8$", "\u001b[38;5;8m")]
    [InlineData("$CF4$", "\u001b[38;5;244m")]
    [InlineData("$C244$", "\u001b[38;5;244m")]
    [InlineData("$CFF$", "\u001b[38;5;255m")]
    [InlineData("$BC8$", "\u001b[48;5;8m")]
    [InlineData("$BCF4$", "\u001b[48;5;244m")]
    [InlineData("$BCFF$", "\u001b[48;5;255m")]
    public void MudColorAlias_TransformsToSgr(string alias, string sgr) =>
        Assert.Equal(sgr, MudColorAliases.Parse(alias));

    [Fact]
    public void MudColorAlias_LeavesUnknownTokensAndTrailingResetAlone()
    {
        Assert.Equal("$FOO$", MudColorAliases.Parse("$FOO$"));       // unrecognised: unchanged
        Assert.Equal("a\u001b[31mb", MudColorAliases.Parse("a$RED$b"));
        Assert.Equal("plain", MudColorAliases.Parse("plain"));       // no trailing RESET
        Assert.Equal("", MudColorAliases.Parse(""));
        Assert.Equal("$RED", MudColorAliases.Parse("$RED"));         // unterminated token: unchanged
    }

    [Fact]
    public void DisplayText_ExpandsAliasesIntoStyles()
    {
        var line = DisplayText.ToLine("$RED$hi$B_BLU$ there$NOR$ok");
        Assert.Equal("hi thereok", line.Text);
        Assert.Equal(Colors.Dos[4], line.StyleAt(0).Foreground);      // $RED$
        Assert.Equal(Colors.Dos[1], line.StyleAt(2).Background);      // $B_BLU$
        Assert.Equal(TextStyle.Default.Foreground, line.StyleAt(8).Foreground); // $NOR$ resets foreground
        Assert.Equal(RgbColor.Default, line.StyleAt(8).Background);   // and background
    }

    [Fact]
    public void DisplayText_ExpandsBlinkAndReverseAliasesIntoAttributes()
    {
        var line = DisplayText.ToLine("$BNK$$HIR$$REV$$HIW$alert$NOR$ok");
        Assert.Equal("alertok", line.Text);
        const TextAttributes flags = TextAttributes.Blink | TextAttributes.Reverse;
        Assert.Equal(flags, line.StyleAt(0).Attributes & flags);
        Assert.Equal(TextAttributes.None, line.StyleAt(5).Attributes & flags); // $NOR$ turns both off
    }

    [Fact]
    public void ScriptEcho_TransformsAliases()
    {
        UseUi();
        Run("#ECHO $RED$hi");
        // #ECHO goes through DisplayText: the SGR is parsed into the style, not left in the text.
        Assert.Equal("hi", Host.Echoes.Single());
        Assert.Equal(Colors.Dos[4], Host.EchoLines.Single().StyleAt(0).Foreground);
    }

    [Fact]
    public void MudColorAlias_SupportsTrueColourRgb()
    {
        Assert.Equal("\u001b[38;2;255;0;255m", MudColorAliases.Parse("$#FF00FF$"));
        Assert.Equal("\u001b[48;2;255;0;255m", MudColorAliases.Parse("$B#FF00FF$"));
        Assert.Equal("\u001b[38;2;255;0;255m", MudColorAliases.Parse("$#F0F$"));      // 3-digit shorthand
        Assert.Equal("\u001b[48;2;255;0;255m", MudColorAliases.Parse("$B#F0F$"));
        Assert.Equal("a\u001b[38;2;0;128;64mb", MudColorAliases.Parse("a$#008040$b"));
        Assert.Equal("$#GGGGGG$", MudColorAliases.Parse("$#GGGGGG$"));               // invalid: unchanged
        Assert.Equal("$#12345$", MudColorAliases.Parse("$#12345$"));                 // wrong length: unchanged
        Assert.Equal("$B#$", MudColorAliases.Parse("$B#$"));                         // empty RGB: unchanged
        Assert.Equal("\u001b[38;5;8m", MudColorAliases.Parse("$C8$"));              // 256-colour form still intact
    }

    [Fact]
    public void DisplayText_ExpandsRgbAliasesIntoStyles()
    {
        var line = DisplayText.ToLine("$#FF00FF$hi$B#00FF00$ there");
        Assert.Equal("hi there", line.Text);
        Assert.Equal(new RgbColor(255, 0, 255), line.StyleAt(0).Foreground);
        Assert.Equal(new RgbColor(0, 255, 0), line.StyleAt(2).Background);
    }
}
