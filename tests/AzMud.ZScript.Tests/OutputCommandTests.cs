using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Tests;

/// <summary>Display, colouring, substitution, gagging and sending commands.</summary>
public sealed class OutputCommandTests : ScriptTestBase
{
    private LineContext Line(string text) => new(new StyledLine(text));

    private void RunOn(LineContext line, string script, int matchStart = 0, int matchLength = 0)
    {
        line.MatchStart = matchStart;
        line.MatchLength = matchLength;
        Engine.Execute(script, new ScriptContext { Line = line, Args = [line.Line.Text] });
        Host.Drain();
    }

    [Fact]
    public void SayEchoPrint()
    {
        Assert.Equal("You have 5 coins", EchoOf("#var gold 5;#SA You have @gold coins"));
        Assert.Equal("x", EchoOf("#echo x"));
        Assert.Equal("You have 5 coins", EchoOf("#PRINT You have @gold coins"));
        Assert.Equal("Sanc out in window Test", EchoOf("#ECHO {Sanc out in window %window}"));
    }

    [Fact]
    public void SayStripsQuotesOfPieces()
    {
        var ctx = new ScriptContext { Named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["spellNo"] = "12", ["duration"] = "30" } };
        Run("#say \"onSpellOn(spellNo, duration): \"$spellNo, $duration", ctx);
        Assert.Equal("onSpellOn(spellNo, duration): 12, 30", Host.Echoes.Single());
        // Like cMUD, the pieces are joined with the space written between them.
        Run("$toplevel = \"main\"\n#SHOW \"Outer level: \" $toplevel");
        Assert.Equal("Outer level:  main", Host.Shown.Single());
    }

    [Fact]
    public void SayInsideTriggerGoesAfterTheLine()
    {
        var line = Line("aura fades");
        RunOn(line, "#SA SANC IS OUT!!!!");
        Assert.Equal("SANC IS OUT!!!!", line.InsertAfter.Single().Text);
        Assert.Empty(Host.EchoLines);
    }

    [Fact]
    public void AnsiColorsAreStyled()
    {
        Run("#SA %ansi(red)SANC IS OUT!!!!");
        var run = Host.EchoLines.Single().Runs.Single();
        Assert.Equal("SANC IS OUT!!!!", run.Text);
        Assert.Equal(Colors.Dos[4], run.Style.Foreground);
        Host.EchoLines.Clear();
        Run("#show %ansi(high,red)Hello %ansi(blink,blue,white)World");
        Assert.Equal("\u001b[1;31mHello \u001b[5;34;47mWorld", Host.Shown.Single());
    }

    [Fact]
    public void MxpTagsInEcho()
    {
        Run("#say <color red>Hello</color>, <b>world</b> <send 'look'>click</send>");
        var line = Host.EchoLines.Single();
        Assert.Equal("Hello, world click", line.Text);
        Assert.Equal(new RgbColor(255, 0, 0), line.StyleAt(0).Foreground);
        Assert.True(line.StyleAt(7).Has(TextAttributes.Bold));
        Assert.Equal("mxp:send?cmd=look", line.StyleAt(13).Link);
        Run("#say <notatag> stays");
        Assert.Equal("<notatag> stays", Host.Echoes.Last());
    }

    [Fact]
    public void Show_FiresTriggers()
    {
        Run("#trigger {^Hp: (%d)} {#VAR hitpoints %1}");
        Run("#SH Hp: 100");
        Assert.Equal("100", Var("hitpoints"));
    }

    [Fact]
    public void Color_WholeLine_And_Cw_MatchedText()
    {
        var line = Line("Zugg tells the group hi");
        RunOn(line, "#COLOR red");
        Assert.All(line.Line.Runs, r => Assert.Equal(Colors.Dos[4], r.Style.Foreground));

        var line2 = Line("Zugg tells the group hi");
        RunOn(line2, "#CW high,blue", 0, 4);
        Assert.Equal(Colors.Dos[9], line2.Line.StyleAt(0).Foreground);
        Assert.Equal(RgbColor.Default, line2.Line.StyleAt(5).Foreground);

        var line3 = Line("xyz");
        RunOn(line3, "#CW $FF8000", 0, 3);
        Assert.Equal(new RgbColor(255, 128, 0), line3.Line.StyleAt(1).Foreground);

        var line4 = Line("xyz");
        RunOn(line4, "#CO 159");
        // cMUD's help: "set color of last line received to bold white on blue background" (128 is bold, not blink).
        Assert.Equal(Colors.Dos[15], line4.Line.StyleAt(0).Foreground);
        Assert.Equal(Colors.Dos[1], line4.Line.StyleAt(0).Background);
        Assert.Equal(TextAttributes.Bold, line4.Line.StyleAt(0).Attributes);

        // %color's help: hi + blink + rev + blue on grey "colors the last line ... in a flashy manner".
        var line5 = Line("xyz");
        RunOn(line5, "#COLOR %eval(%color(hi)+%color(blink)+%color(rev)+%color(blue,grey))");
        Assert.Equal(Colors.Dos[9], line5.Line.StyleAt(0).Foreground);
        Assert.Equal(Colors.Dos[7], line5.Line.StyleAt(0).Background);
        Assert.Equal(TextAttributes.Blink | TextAttributes.Reverse, line5.Line.StyleAt(0).Attributes);
        var line6 = Line("xyz");
        RunOn(line6, "#COLOR %eval(%color(red)+%color(under))");
        Assert.Equal(TextAttributes.Underline, line6.Line.StyleAt(0).Attributes);
    }

    [Fact]
    public void Color_PatternFormCreatesTrigger()
    {
        Run("#CO {tells the group} red");
        var t = Profile.All<Trigger>().Single();
        Assert.Equal("tells the group", t.Pattern);
        Assert.Equal("#CW {red}", t.Script);
        var line = Host.ReceiveLine("Zugg tells the group hi");
        Assert.Equal(Colors.Dos[4], line.Line.StyleAt(5).Foreground);
        Assert.Equal(RgbColor.Default, line.Line.StyleAt(0).Foreground);
    }

    [Fact]
    public void Highlight_And_PCol()
    {
        var line = new LineContext(new StyledLine("hello", new TextStyle(Colors.Dos[4], RgbColor.Default)));
        RunOn(line, "#HI");
        Assert.True(line.Line.StyleAt(0).Has(TextAttributes.Bold));
        Assert.Equal(Colors.Dos[12], line.Line.StyleAt(0).Foreground);

        var pcol = Line("abcdefgh");
        RunOn(pcol, "#PCOL red 3 5");
        Assert.Equal(RgbColor.Default, pcol.Line.StyleAt(1).Foreground);
        Assert.Equal(Colors.Dos[4], pcol.Line.StyleAt(2).Foreground);
        Assert.Equal(Colors.Dos[4], pcol.Line.StyleAt(4).Foreground);
        Assert.Equal(RgbColor.Default, pcol.Line.StyleAt(5).Foreground);
    }

    [Fact]
    public void Substitute_Examples()
    {
        Run("#TRIGGER {(*) tells you,} {#SUB {%1:}}");
        var line = Host.ReceiveLine("Zugg tells you, hello");
        Assert.Equal("Zugg: hello", line.Line.Text);

        Run("#SUB Darker CMUD-Guru");
        var line2 = Host.ReceiveLine("I am Darker.");
        Assert.Equal("I am CMUD-Guru.", line2.Line.Text);

        Run("#SUB {lt(%w)} {%lower(%1)}");
        Assert.Equal("say ABC", Host.ReceiveLine("say ltABC").Line.Text.Replace("abc", "ABC"));
    }

    [Fact]
    public void Substitute_WithMxpLink()
    {
        // Clickable URLs package: #SUB {<A 'mailto:%1'>%1</A>}
        Run(@"#regex {\b([\w\d._%+\-]+@[\w\d.\-]+\.[\w]{2,4})\b} {#SUB {<A 'mailto:%1'>%1</A>}}");
        var line = Host.ReceiveLine("mail zugg@zuggsoft.com now");
        Assert.Equal("mail zugg@zuggsoft.com now", line.Line.Text);
        Assert.Equal("mxp:url?href=" + Uri.EscapeDataString("mailto:zugg@zuggsoft.com"), line.Line.StyleAt(6).Link);
        Assert.Null(line.Line.StyleAt(0).Link);
    }

    [Fact]
    public void PSub_Example()
    {
        Run("#TRIGGER {(%w) tells you} {#PSUB {[%1]} %x1}");
        var line = Host.ReceiveLine("Someone tells you hi");
        Assert.Equal("[Someone] tells you hi", line.Line.Text);
    }

    [Fact]
    public void Gag_Forms()
    {
        Run("#TRIGGER {chat} {#GAG}");
        Assert.True(Host.ReceiveLine("chat: hi").Gagged);
        Run("#GA Zugg");
        Assert.True(Host.ReceiveLine("Zugg is here").Gagged);
        Run("#TRIGGER {Hidden} {#GAG};#TRIGGER {tells you} {#UNGAG}");
        Assert.False(Host.ReceiveLine("Hidden tells you").Gagged);
        var line = Line("x");
        RunOn(line, "#GAGSPACE");
        Assert.True(line.Gagged);
    }

    [Fact]
    public void Sounds_And_Screen()
    {
        Run("#BEEP;#PLAY start.wav;#CLR");
        Assert.Equal([null, "start.wav"], Host.Sounds);
        Assert.Equal(1, Host.Clears);
    }

    [Fact]
    public void Send_Forms()
    {
        Run("#SEND \"hello there\"");
        Assert.Equal("hello there", Host.Sent.Last());
        Run("#send recall");
        Assert.Equal("recall", Host.Sent.Last());
        Run("#CR");
        Assert.Equal("", Host.Sent.Last());
        Run("#SENDRAW %char(3);#sendprompt c");
        Assert.Equal(["\u0003", "c"], Host.SentRaw);
        Run("#send %cr");
        Assert.Equal("", Host.Sent.Last());
        // The text is expanded once (checking for a #SEND filename prefix suffix does not call the functions again).
        Run("l = {a|b|c};#send %pop(l);#send %pop(l) now");
        Assert.Equal(["a", "b now"], Host.Sent.TakeLast(2));
        Assert.Equal("c", Var("l"));
    }

    [Fact]
    public void Window_And_Mxp_And_Message()
    {
        Run("#WIN tell {Zugg tells you hi};#WINDOW Zugg \"Hello Zugg\"");
        Assert.Equal(("azMUD.WindowText", "tell", "Zugg tells you hi"), (Host.Events[0].Name, Host.Events[0].Args[0], Host.Events[0].Args[1]));
        Assert.Equal("Hello Zugg", Host.Events[1].Args[1]);
        Run("#MXP 1 %concat(\"<color red>\",\"Hello\",\"</color>\")");
        Assert.Equal("<color red>Hello</color>", Host.Mxp.Single());
        Run("#MESS 5 \"Quick message\"");
        Assert.Equal(("azMUD.Message", "Quick message", "5"), (Host.Events.Last().Name, Host.Events.Last().Args[0], Host.Events.Last().Args[1]));
    }

    [Fact]
    public void Style_UsedByColor()
    {
        Run("#STYLE MyStyle fore:white,back:blue,italic");
        var line = Line("Status: ok");
        RunOn(line, "#COLOR MyStyle");
        var s = line.Line.StyleAt(0);
        Assert.Equal(new RgbColor(255, 255, 255), s.Foreground);
        Assert.Equal(new RgbColor(0, 0, 255), s.Background);
        Assert.True(s.Has(TextAttributes.Italic));
    }

    [Fact]
    public void Version_And_Help()
    {
        Assert.Contains("cMUD 3.34", EchoOf("#VERSION"));
        Assert.StartsWith("#ALIAS (#AL)", EchoOf("#HELP alias"));
        Assert.StartsWith("%copy(", EchoOf("#HELP copy"));
    }

    [Fact]
    public void SayAdd_AppendsToTheLine()
    {
        var line = Line("You see a sword");
        RunOn(line, "#SAYADD { (worth 10)}");
        Assert.Equal("You see a sword (worth 10)", line.Line.Text);
    }

    [Fact]
    public void Status_Function_Echo()
    {
        Run("#say %cr%ansi(4)\"[ \"%ansi(12)\"No Results\"%ansi(4)\" ]\"");
        Assert.Equal(["", "[ No Results ]"], Host.Echoes);
        // A colour number is the whole colour: after the bright %ansi(12), %ansi(4) is plain red again (not bold).
        var runs = Host.EchoLines[^1].Runs;
        Assert.True(runs.Single(r => r.Text.Contains("No Results")).Style.Has(AzMud.Core.Text.TextAttributes.Bold));
        Assert.False(runs.Single(r => r.Text.Contains(" ]")).Style.Has(AzMud.Core.Text.TextAttributes.Bold));
    }

    [Fact]
    public void A_colour_number_resets_what_an_earlier_one_turned_on_so_each_word_is_highlighted()
    {
        // The user's cMUD function: the first letter of each word in colour 4, the rest in 4 xor 8 = 12.
        Run("#FUNCTION ansiHighlight(Input,Color) {#RETURN %subregex($Input,\"\\b(\\w)\",%concat(%ansi($Color),\"\\1\",%ansi(%bitxor($Color,8))))}");
        Run("#say @ansiHighlight(\"Hello World\", 4)");
        var runs = Host.EchoLines[^1].Runs.Where(r => r.Text.Length > 0).ToList();
        Assert.Equal(["H", "ello ", "W", "orld"], runs.Select(r => r.Text));
        Assert.Equal([false, true, false, true], runs.Select(r => r.Style.Has(AzMud.Core.Text.TextAttributes.Bold)));
    }
}

public sealed class FireCommandTests : ScriptTestBase
{
    [Fact]
    public void Fire_RunsTriggersWithoutDisplay()
    {
        Run("#TRIGGER {Hp: (%d)} {#VAR hitpoints %1}");
        Run("#FIRE \"Hp: 100\"");
        Assert.Equal("100", Var("hitpoints"));
        Assert.Empty(Host.Shown);
        Assert.Empty(Host.EchoLines);
    }
}
