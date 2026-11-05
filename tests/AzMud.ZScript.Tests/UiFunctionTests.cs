using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;

namespace AzMud.ZScript.Tests;

/// <summary>User-interface, session and string functions, predefined variables and thread commands (help examples).</summary>
public sealed class UiFunctionTests : ScriptTestBase
{
    private FakeUi UseUi() => Host.FakeUi = new FakeUi { AnswerImmediately = true };

    // ================================================================== user-interface functions

    [Fact]
    public void Clip_ReadsAndSetsTheClipboard()
    {
        var ui = UseUi();
        ui.Clipboard = "copied";
        Assert.Equal("copied", EvalText("%clip()"));
        Run("#CALL %clip(\"new text\")");
        Assert.Equal("new text", ui.Clipboard);
    }

    [Fact]
    public void IconStateAndAutoHide()
    {
        var ui = UseUi();
        Assert.Equal("1", EvalText("%iconstate()"));
        Run("#CALL %iconstate(3)"); // "sets the application icon to red"
        Assert.Equal("3", EvalText("%iconstate()"));
        Assert.Contains("SetIconState 3", ui.Calls);
        Assert.Equal("1", EvalText("%autohide(Tells)"));
        Run("#CALL %autohide(Tells,0)");
        Assert.Equal("0", EvalText("%autohide(Tells)"));
    }

    [Fact]
    public void ButtonColourAndImage()
    {
        // %btncol help: #BUTTON 1 "Test button" {button clicked};#CALL %btncol(1,blue,green)
        Run("#BUTTON 1 \"Test button\" {button clicked};#CALL %btncol(1,blue,green)");
        var button = Profile.All<Button>().Single();
        Assert.Equal("blue", button.GetExtension("button.textColor"));
        Assert.Equal("green", button.GetExtension("button.color"));
        Assert.Equal((1 + 16 * 2).ToString(), EvalText("%btncol(1)"));
        Run("newcol = %color(green)+%color(hi)+%color(0,blue);#CALL %btncol(1,@newcol)");
        Assert.Equal("10", button.GetExtension("button.textColor")); // bright green
        Assert.Equal("1", button.GetExtension("button.color")); // blue
        // %btnimage help: #CALL %btnimage(1,"protect.bmp") ... #CALL %btnimage(1,"")
        Run("#CALL %btnimage(1,\"protect.bmp\")");
        Assert.Equal("protect.bmp", EvalText("%btnimage(1)"));
        Run("#CALL %btnimage(1,\"\")");
        Assert.Null(button.GetExtension("button.image"));
    }

    [Fact]
    public void ColorSyntax_UsesTheMudColourCodes()
    {
        // %colorsyntax help: with red as ^FR, %colorsyntax(%concat(%ansi(red),"Red text")) gives ^FRRed text.
        Profile.Options["pref.colsyxFore"] = "^FF";
        Profile.Options["pref.colstxFore12"] = "R";
        Assert.Equal("^FRRed text", EvalText("%colorsyntax(%concat(%ansi(high,red),\"Red text\"))"));
        // Without the preferences: the profile's MUD colour codes (Aardwolf style @R).
        Profile.Options.Clear();
        Assert.Equal("@RRed text", EvalText("%colorsyntax(%concat(%ansi(high,red),\"Red text\"))"));
    }

    [Fact]
    public void Mcp_ReturnsTheLastMessage()
    {
        Host.McpValues["mcp-negotiate"] = new Dictionary<string, string> { ["list"] = "dns-org-mud-moo-simpleedit|mcp-negotiate" };
        Host.McpValues["dns-org-mud-moo-simpleedit-content"] = new Dictionary<string, string> { ["name"] = "note", ["content"] = "text" };
        Assert.Equal("dns-org-mud-moo-simpleedit|mcp-negotiate", EvalText("%db(%mcp(\"mcp-negotiate\"),list)"));
        Assert.Equal("name: note\ncontent: text", EchoOf("#SHOWDB %mcp(\"dns-org-mud-moo-simpleedit-content\")"));
        Assert.Equal("", EvalText("%mcp(unknown)"));
    }

    [Fact]
    public void Packages_WithoutAUiListTheModules()
    {
        Run("#MODULE Combat;#MODULE Chat;#MODULE 0");
        Assert.Equal("Combat|Chat", EvalText("%packages()"));
    }

    // ================================================================== strings

    [Fact]
    public void Expand_Levels()
    {
        // %expand help: #VAR zuggsoft "Zugg's virtual home.";#VAR email "zugg@zuggsoft"
        Run("#VAR zuggsoft \"Zugg's virtual home.\";#VAR email \"zugg@zuggsoft\"");
        Assert.Equal("zugg@zuggsoft", EvalText("%expand(@email,1)"));
        Assert.Equal("zuggZugg's virtual home.", EvalText("%expand(@email)"));
        Run("hp = 5");
        // cMUD 3.34 has no <> and [] expansions any more: -1 and -3 expand the references once and keep the brackets in an
        // expression, and change nothing in text.
        Assert.Equal("hp is <5> and [5+2]", EvalText("%expand(\"hp is <@hp> and [@hp+2]\",-1)"));
        Assert.Equal("hp is <5> and [5+2]", EvalText("%expand(\"hp is <@hp> and [@hp+2]\",-3)"));
        Assert.Equal("[hp is <@hp> and [@hp+2]]", EchoOf("#say {[%expand(\"hp is <@hp> and [@hp+2]\",-1)]}"));
    }

    [Fact]
    public void SubRegex_AdvancedSubstitutions()
    {
        // "Advanced substitutions" help examples.
        Assert.Equal("12c34f", EvalText("%subregex(\"abcdef\",\"(a|b|d|e)\",\"(?MEMBER:1)\")"));
        Assert.Equal("[1] [2] [3] gold", EvalText("%subregex(\"a b c gold\",\"\\b\\w\\b(?= )\",\"[(?INSTANCE)]\")"));
        Assert.Equal("a,b,c=a|b|c", EvalText("%subregex(\"a,b,c\",\"(\\w)\",\"\\1(?($)=(?LIST:1:$))\")"));
        Assert.Equal("x1x2y", EvalText("%subregex(\"abc\",\"(\\w)\",\"(?(<3)x(?INSTANCE)|y)\")"));
        // Instances of references: \'1:-1' is the previous match's capture.
        Assert.Equal("aab", EvalText("%subregex(\"ab\",\"(\\w)\",\"\\'1:-1'\\1\")"));
        // The basic %subregex examples keep working.
        Assert.Equal("110 gold, 210 silver", EvalText("%subregex(\"100 gold, 200 silver\", \"(\\d+)\", \"%eval(\\1+10)\")"));
        Assert.Equal("110 gold, 210 silver", EvalText("%subregex(\"100 gold, 200 silver\", \"(?<n>\\d+)\", \"%eval(\\n+10)\")"));
        Assert.Equal("1000 gold, 2000 silver", EvalText("%subregex(\"100 gold, 200 silver\", \"(\\d+)\", \"\\'1'0\")"));
        Assert.Equal("\"AHello", EvalText("%subregex(\"Hello\", \"^\", \"\\042\\x41\")"));
        Assert.Equal("\\z gold, \\z silver", EvalText("%subregex(\"100 gold, 200 silver\", \"(?<n>\\d+)\", \"\\z\")"));
    }

    [Fact]
    public void Exp_ReturnsSubExpressions()
    {
        // %exp help: a=123;b=999;#IF ((@a) AND (@b)) {#SHOW %exp %exp(1) %exp(2)} displays "1 123 999".
        Host.ShowFiresTriggers = false;
        Run("a=123;b=999;#IF ((@a) AND (@b)) {#SHOW %exp %exp(1) %exp(2)}");
        Assert.Equal("1 123 999", Host.Shown.Single());
        // With OR the second sub-expression is not evaluated: "123 123" (and %exp(2) is null): OR gives its left side.
        Run("#IF ((@a) OR (@b)) {#SHOW %exp %exp(1) %exp(2)}");
        Assert.Equal("123 123 ", Host.Shown[^1]);
    }

    [Fact]
    public void Ref_IsALiveReference()
    {
        // %ref help: a = 123;b = %ref(a);b = 999;#SHOW @a displays 999.
        Run("a = 123;b = %ref(a);b = 999");
        Assert.Equal("999", Var("a"));
        Assert.Equal("999", Var("b"));
        Run("a = 5");
        Assert.Equal("5", EvalText("@b"));
        Assert.Equal("<ref @a>", Profile.FindVariable("b")!.Value);
        Run("c = 1;b = %ref(c);b = 2");
        Assert.Equal("2", Var("c"));
        Assert.Equal("5", Var("a"));
    }

    [Fact]
    public void Pref_EnginePreferencesTakeEffect()
    {
        var ui = UseUi();
        // cMUD 3.34 returns the value after the call, and character preferences are character codes.
        Assert.Equal("20", EvalText("%pref(HistoryNum,20)"));
        Assert.Equal(20, Engine.History.Capacity);
        Assert.Equal("36", EvalText("%pref(iHistChar,36)"));
        Assert.Equal('$', Engine.HistoryChar);
        // Others go to the UI and are kept in the profile options.
        Run("#CALL %pref(clock,0)");
        Assert.Equal("0", ui.Preferences["clock"]);
        Assert.Equal("0", EvalText("%pref(clock)"));
    }

    [Fact]
    public void Pref_CharacterPreferencesAreCharacterCodes()
    {
        // cMUD 3.34: %pref(iClassChar) is 47, and %pref(iHistChar,"$") leaves the character as it was (33, "!").
        Assert.Equal("47", EvalText("%pref(iClassChar)"));
        Assert.Equal("33", EvalText("%pref(iHistChar,\"$\")"));
        Assert.Equal('!', Engine.HistoryChar);
    }

    [Fact]
    public void Pref_TheUiAnswersFirst_AndThenOwnsThePreference()
    {
        // The app's preferences registry answers first: a preference it knows is its own, so the engine neither changes
        // its state nor keeps a pref.id copy.
        var ui = UseUi();
        ui.Preferences["iHistChar"] = "!";
        Assert.Equal("$", EvalText("%pref(iHistChar,\"$\")")); // the value after the call
        Assert.Equal("$", ui.Preferences["iHistChar"]);
        Assert.Equal('!', Engine.HistoryChar);
        Assert.False(Profile.Options.ContainsKey("pref.iHistChar"));
    }

    [Fact]
    public void Globals_AreKeptInTheGlobalsFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"azmud-globals-{Guid.NewGuid():N}.ini");
        try
        {
            var host = new FakeClientHost();
            var engine = new ZScriptEngine(new ZScriptOptions { GlobalsFile = file });
            host.Engine = engine;
            engine.Initialize(host);
            engine.Execute("#CALL %setglobal(\"MyName\",\"Zugg\")", new ScriptContext());
            Assert.Equal("Zugg", engine.EvaluateExpression("%getglobal(\"MyName\")").AsString());
            // cMUD: "The data is not actually written to the INI file on disk until CMUD exits ... The #SAVE command can
            // be used to force the INI file contents to be saved."
            Assert.False(File.Exists(file));
            engine.Execute("#SAVE", new ScriptContext());
            Assert.Equal(["[User]", "MyName=Zugg"], File.ReadAllLines(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void CharNotesAndComments()
    {
        // %charcomment help: two comments are appended as lines; "" clears the notes.
        Run("#CALL %charcomment(\"This is my first comment\");#CALL %charcomment(\"This is the second line\")");
        Assert.Equal("This is my first comment\nThis is the second line", EvalText("%charcomment()"));
        Run("#CALL %charnotes(\"replaced\")");
        Assert.Equal("replaced", EvalText("%charnotes()"));
        Run("#CALL %charcomment(\"\")");
        Assert.Equal("", EvalText("%charnotes()"));
    }

    [Fact]
    public void Arrays_HelpExamples()
    {
        Run("#VAR a %array(1,2,3)");
        Assert.Equal("2", EvalText("%arrhigh(a)"));
        Run("#VAR a %array(1,\"test\",\"hello\")");
        Assert.Equal("test", EvalText("%arrget(a,1)"));
        Assert.Equal("", EvalText("%arrget(a,9)"));
        Assert.Equal("a = <Array: 1, \"test\", \"hello\">", EchoOf("#VAR a"));
    }

    // ================================================================== screen lines and predefined variables

    [Fact]
    public void LineFunctionAndPreviousLines()
    {
        Host.Recent.AddRange([new StyledLine("first"), new StyledLine("local echo") { IsLocal = true }, new StyledLine("second")]);
        Assert.Equal("second", EvalText("%line(0)"));
        Assert.Equal("local echo", EvalText("%line(1)"));
        Assert.Equal("local echo", EvalText("%line2")); // cMUD 3.34 counts local lines too
        Assert.Equal("second", EvalText("%line"));
        Run("#TRIGGER {current} {#SAY %line(1) / %line2 / %line3}");
        var line = Host.ReceiveLine("current");
        // In a trigger %line(1) is the line shown before the triggering one; %line2/%line3 count local echoes as well.
        Assert.Equal("second / second / local echo", line.InsertAfter.Single().Text);
    }

    [Fact]
    public void PredefinedVariablesFromTheHostAndUi()
    {
        var ui = UseUi();
        ui.SelectedText = "sel";
        ui.ClickedLine = "the line";
        ui.ClickedWord = "line";
        ui.ClickedColumn = 5;
        ui.MenuCaption = "Look";
        ui.SessionNumber = 3;
        ui.ActiveWindow = "Other";
        Assert.Equal("sel|the line|line|5|Look|2|Other|Test", EvalText("%concat(%selected,\"|\",%selline,\"|\",%selword,\"|\",%selpos,\"|\",%caption,\"|\",%sessionnum,\"|\",%curwin,\"|\",%window)"));
        Host.MxpEntityValues["hp"] = "100";
        Assert.Equal("100", EvalText("%mud.hp"));
        Host.GmcpValues["Char.Vitals"] = "{\"hp\":5}";
        Host.GmcpValues["Char.Bad"] = "{not json";
        Assert.Equal("{not json", EvalText("%gmcp_errors.Char.Bad"));
        Assert.Equal("", EvalText("%gmcp_errors.Char.Vitals"));
        Host.ConnectedAtValue = DateTimeOffset.UtcNow.AddSeconds(-90);
        Assert.InRange(Eval("%ctime").AsInteger(), 89, 91);
        Assert.Matches(@"^\d+\.\d+\.\d+\.\d+$", EvalText("%ip"));
    }

    [Fact]
    public void MxpAttributesInAnMxpTrigger()
    {
        var ctx = new ScriptContext();
        ctx.Locals["%mxp"] = new Dictionary<string, string> { ["fore"] = "red" };
        Host.EchoLines.Clear();
        Run("#SAY %mxp.fore", ctx);
        Assert.Equal(["red"], Host.Echoes);
    }

    [Fact]
    public void LineColourAndAction()
    {
        Run("#TRIGGER {Zugg} {#SAY %linecol %action}");
        var line = new StyledLine();
        line.Append("Zugg", new TextStyle(new RgbColor(250, 10, 10), new RgbColor(0, 0, 130)));
        var ctx = Host.ReceiveLine(line);
        Assert.Equal($"{12 + 16 * 1} #SAY %linecol %action", ctx.InsertAfter.Single().Text); // bright red on blue
    }

    // ================================================================== threads and waits

    [Fact]
    public void Section_OneThreadAtATime()
    {
        // Two threads use the same named section; the second waits until the first has left it.
        Run("#THREAD t1 {#SECTION VarSection {#SAY t1 in;#WAIT 100;#SAY t1 out}};#THREAD t2 {#WAIT 10;#SECTION VarSection {#SAY t2 in}}");
        Host.AdvanceMs(50);
        Assert.Equal(["t1 in"], Host.Echoes);
        Assert.Equal("2", EvalText("%section(VarSection)")); // t1 inside, t2 waiting
        Host.AdvanceMs(100);
        Assert.Equal(["t1 in", "t1 out", "t2 in"], Host.Echoes);
        Assert.Equal("0", EvalText("%section(VarSection)"));
    }

    [Fact]
    public void WaitThread_SuspendFlag()
    {
        Run("#THREAD worker {#WAIT 1000;#SAY worker done};#THREAD watcher {#WAITTHREAD worker suspend;#SAY worker waits}");
        Host.Drain();
        Assert.Equal(["worker waits"], Host.Echoes);
        Run("#THREAD w2 {#SAY start;#WAIT 50;#SAY w2 done};#THREAD w3 {#WAITTHREAD w2;#SAY after w2}");
        Host.AdvanceMs(100);
        Assert.Contains("after w2", Host.Echoes);
        Assert.True(Host.Echoes.IndexOf("w2 done") < Host.Echoes.IndexOf("after w2"));
    }

    [Fact]
    public void WaitFor_CapturesAreAvailableThroughPat()
    {
        Run("#WAITFOR {You have (%d) gold} 1000 {#SAY got %pat(1) gold}");
        var line = Host.ReceiveLine("You have 250 gold");
        Assert.Equal("got 250 gold", line.InsertAfter.Single().Text);
    }
}
