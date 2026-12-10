using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;

namespace AzMud.ZScript.Tests;

/// <summary>
/// The user-interface, window, history, debugger, telnet and file commands (examples from the cMUD 3.34 help).
/// </summary>
public sealed class UiCommandTests : ScriptTestBase, IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("azmud-ui").FullName;

    public UiCommandTests() : base(new ZScriptOptions { Random = new Random(42), DataDirectory = Path.GetTempPath(), YieldInterval = TimeSpan.FromDays(1) })
    {
    }

    public void Dispose() => Directory.Delete(_dir, true);

    private FakeUi UseUi() => Host.FakeUi = new FakeUi { AnswerImmediately = true };

    private ZScriptEngine EngineIn(string dir, out FakeClientHost host)
    {
        host = new FakeClientHost();
        var engine = new ZScriptEngine(new ZScriptOptions { DataDirectory = dir });
        host.Engine = engine;
        engine.Initialize(host);
        return engine;
    }

    // ================================================================== history

    [Fact]
    public void History_RecallsCommands()
    {
        // #HISTORY help: "!! executes the last command again", "!3 executes the third command", "!k ... beginning with k".
        Input("kill rat");
        Input("look");
        Input("say hi");
        Input("!!");
        Assert.Equal("say hi", Host.Sent[^1]);
        Input("!1");
        Assert.Equal("kill rat", Host.Sent[^1]);
        Input("!lo");
        Assert.Equal("look", Host.Sent[^1]);
        Host.EchoLines.Clear();
        Input("#HISTORY");
        Assert.Equal(["1: kill rat", "2: look", "3: say hi", "4: kill rat", "5: look", "6: #HISTORY"], Host.Echoes);
        Input("!nothing-like-this");
        Assert.Contains(Host.Errors, e => e.Contains("No command in the history matches"));
    }

    [Fact]
    public void HMinusAndHPlus_WalkTheHistory()
    {
        // H- example: test1, test2, #H- retrieves test1... (the #H- line itself is not a history entry yet when it runs).
        var ui = UseUi();
        Input("test1");
        Input("test2");
        Run("#H-");
        Run("#H-");
        Run("#H+");
        Assert.Equal(["test2", "test1", "test2"], ui.CommandLines.Select(c => c.Text));
    }

    [Fact]
    public void HistSaveAndHistLoad()
    {
        var engine = EngineIn(_dir, out var host);
        engine.ProcessInput("north");
        engine.ProcessInput("south");
        engine.Execute("#HISTSAVE myhistory.txt", new ScriptContext());
        Assert.Equal(["north", "south"], File.ReadAllLines(Path.Combine(_dir, "myhistory.txt")));
        engine.History.Clear();
        engine.ProcessInput("east");
        engine.Execute("#HISTLOAD myhistory.txt 1", new ScriptContext()); // append
        Assert.Equal(["east", "north", "south"], engine.History.Items);
        engine.Execute("#HISTLOAD myhistory.txt", new ScriptContext()); // replace
        Assert.Equal(["north", "south"], engine.History.Items);
        Assert.Empty(host.Errors);
    }

    // ================================================================== windows and sessions

    [Fact]
    public void FocusPrefix_SendsToAnotherSession()
    {
        var ui = UseUi();
        ui.OtherSessions.Add("tank");
        Input("tank:kill rabbit");
        Input(":tank:rest");
        Assert.Equal([("tank", "kill rabbit", true), ("tank", "rest", false)], ui.WindowCommands);
        Assert.Empty(Host.Sent);
        Input("::look");
        Assert.Contains("FocusWindow (main)", ui.Calls);
        Assert.Equal(["look"], Host.Sent);
        // Not a window name: ordinary text.
        Input("say time:now");
        Input("ooc:hello");
        Assert.Equal(["look", "say time:now", "ooc:hello"], Host.Sent);
    }

    [Fact]
    public void FocusPrefix_ChildWindowOfThisSession()
    {
        var ui = UseUi();
        Run("#WINDOW Tells");
        Input("Tells:#SAY private");
        Assert.Contains(("Tells", "private"), ui.WindowLines);
        Input("Test:#SAY here"); // the session's own window name
        Assert.Equal(["here"], Host.Echoes);
    }

    [Fact]
    public void ExecWin_RoutesToSessionsAndChildWindows()
    {
        var ui = UseUi();
        ui.OtherSessions.Add("mage");
        Run("#EXECWIN mage {cast heal;rest}");
        Assert.Equal(("mage", "cast heal;rest", false), ui.WindowCommands.Single());
        Run("#EXECWIN Chat {#SAY hello;#CLR}");
        Assert.Contains(("Chat", "hello"), ui.WindowLines);
        Assert.Contains("ClearWindow Chat", ui.Calls);
        Assert.Equal(0, Host.Clears);
        Run("$w = Chat;#EXECWIN $w {#SHOW shown}");
        Assert.Contains(("Chat", "shown"), ui.WindowLines);
        Assert.Empty(Host.Shown);
    }

    [Fact]
    public void All_SendsToEverySession()
    {
        var ui = UseUi();
        Run("#ALL {quit}");
        Assert.Equal(["quit"], Host.Sent); // only this session
        ui.MultipleSessions = true;
        Run("#ALL {quit}");
        Assert.Equal(["quit"], ui.AllSessionCommands);
        Assert.Single(Host.Sent);
    }

    [Fact]
    public void Session_OpensThroughTheUi()
    {
        var ui = UseUi();
        Run("#SES Zugg;#SES jitter.rahul.net 6666");
        Assert.Equal(["OpenSession Zugg", "OpenSession jitter.rahul.net 6666"], ui.Calls);
        Assert.Empty(Host.Connects);
    }

    [Fact]
    public void Session_ThirdArgument_UsesTheCurrentWindow()
    {
        // DB p3: "If present, use current window for new session, otherwise create new window."
        var ui = UseUi();
        Run("#SES jitter.rahul.net 6666 1");
        Assert.DoesNotContain(ui.Calls, call => call.StartsWith("OpenSession", StringComparison.Ordinal));
        Assert.Equal(("jitter.rahul.net", 6666), Host.Connects.Single());
    }

    [Fact]
    public void Name_WindowFunctionsAndNames()
    {
        var ui = UseUi();
        Run("#NAME tank;#WIN Test");
        Assert.Contains("RenameWindow tank", ui.Calls);
        Assert.Equal("tank", EvalText("%window"));
        Assert.Equal("1", EvalText("%window(Te)")); // partial match
        Assert.Equal("0", EvalText("%window(Nope)"));
        Assert.Equal("tank|Test", EvalText("%names"));
        // DB: "If a number is specified, the function returns the name of the numbered window."
        Assert.Equal("Test", EvalText("%window(2)"));
        Assert.Equal("", EvalText("%window(3)"));
        Run("#CLOSE Test");
        Assert.Contains("CloseWindow Test", ui.Calls);
        Assert.Equal("0", EvalText("%window(Test)"));
    }

    [Fact]
    public void MakeWindow_OpenRedirectClose()
    {
        var ui = UseUi();
        Run("#MAKEWINDOW Tells open \"scrolling=yes|left=50%|top=0|width=50%|height=30%|persistant\"");
        Run("#MAKEWINDOW Tells Redirect;#MAKEWINDOW _previous Redirect;#MAKEWINDOW Tells close");
        Assert.Equal(["OpenWindow Tells scrolling=yes|left=50%|top=0|width=50%|height=30%|persistant",
            "RedirectOutput Tells", "RedirectOutput (main)", "CloseWindow Tells"], ui.Calls);
    }

    [Fact]
    public void Capture_CopiesLinesToAWindow()
    {
        // #TRIGGER {tells you} {#CAP tell;#GAG}
        var ui = UseUi();
        Run("#TRIGGER {tells you} {#CAP tell;#GAG}");
        var line = Host.ReceiveLine("Zugg tells you hi");
        Assert.True(line.Gagged);
        Assert.Contains(("tell", "Zugg tells you hi"), ui.WindowLines);

        Host.Recent.AddRange([new StyledLine("one"), new StyledLine("two"), new StyledLine("three")]);
        Run("#CAPTURE 2 log");
        Assert.Equal(["two", "three"], ui.WindowLines.Where(w => w.Window == "log").Select(w => w.Text));
        Run("#CAPTURE -1 all");
        Assert.Equal(3, ui.WindowLines.Count(w => w.Window == "all"));
        Run("#CAPTURE");
        Assert.Equal("three", ui.CommandLines[^1].Text); // no window: the command line (cMUD's editor)
    }

    [Fact]
    public void Scroll_ShowsMatchingLines()
    {
        Host.Recent.AddRange(new[] { "Zugg says a", "other", "Zugg says b", "Zugg says c" }.Select(t => new StyledLine(t)));
        Assert.Equal("Zugg says a\nZugg says b\nZugg says c", EchoOf("#SC Zugg"));
        Assert.Equal("Zugg says a\nZugg says b", EchoOf("#SC Zugg 2"));
        Assert.Equal("Zugg says c\nZugg says b", EchoOf("#SC Zugg 2 1"));
    }

    // ================================================================== prompts and display

    [Fact]
    public void PromptEchoCommands()
    {
        Run("#SAYP test;#SAYP hello;#ECHOP more;#SHOWP {<100hp> }");
        Assert.Equal(["test", "hello", "more"], Host.EchoPrompts);
        Assert.Equal(["<100hp> "], Host.ShownPrompts);
    }

    [Fact]
    public void FreezeWrapImageLaunchEditor()
    {
        var ui = UseUi();
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "azmud-image.gif"), "x");
        Run("#FR 1;#FR;#WRAP;#WRAP 80;#IM azmud-image.gif;#IM;#LAUNCH notepad.exe test.txt");
        Run("#ALIAS test {hello};#EDITOR test");
        Assert.Equal(["SetFrozen True", "SetFrozen False", "SetWordWrap False 0", "SetWordWrap True 80", "ShowImage azmud-image.gif",
            "ShowImage (close)", "LaunchProgram notepad.exe test.txt", "EditSetting test"], ui.Calls);
        Run("#IM ../../etc/passwd");
        Assert.Contains(Host.Errors, e => e.Contains("inside the data directory"));
    }

    [Fact]
    public void ShowPic_ShowsAnImageInsideTheDataDirectory()
    {
        var ui = UseUi();
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "azmud-showpic.png"), "x");
        Run("#SHOWPIC azmud-showpic.png");
        Assert.Equal(["ShowPicture azmud-showpic.png"], ui.Calls);
        Run("#SHOWPIC");
        Assert.Equal(["ShowPicture azmud-showpic.png", "ShowPicture (close)"], ui.Calls);
        Run("#SHOWPIC ../../etc/passwd");
        Assert.Contains(Host.Errors, e => e.Contains("inside the data directory"));
    }

    [Fact]
    public void InsertPic_PassesUrlAndLocalFileToTheUi()
    {
        var ui = UseUi();
        // A network URL is passed through untouched (the UI decides to inject <IMAGE url>).
        Run("#INSERTPIC https://example.com/pic.png?x=1&y=2");
        Assert.Equal(["InsertPicture https://example.com/pic.png?x=1&y=2"], ui.Calls);

        // A local picture inside the data directory is accepted (the UI resolves it to a real file).
        var local = Path.Combine(Path.GetTempPath(), "azmud-insertpic.png");
        File.WriteAllText(local, "x");
        try
        {
            Run($"#INSERTPIC \"{local}\"");
            Assert.Equal(["InsertPicture https://example.com/pic.png?x=1&y=2", $"InsertPicture {local}"], ui.Calls);
        }
        finally { File.Delete(local); }
    }

    [Fact]
    public void InsertPic_RejectsLocalFilesOutsideTheDataDirectory()
    {
        var ui = UseUi();
        Run("#INSERTPIC ../../etc/passwd");
        Assert.Contains(Host.Errors, e => e.Contains("inside the data directory"));
        Assert.Empty(ui.Calls); // a rejected source never reaches the UI
    }

    [Fact]
    public void InsertPic_WithoutArgumentDoesNothing()
    {
        var ui = UseUi();
        Run("#INSERTPIC");
        Assert.Empty(ui.Calls);
    }

    [Fact]
    public void PkuFullme_PassesTheFilenameToTheUi()
    {
        var ui = UseUi();
        Run("#PKU_FULLME 1796092866859753");
        Assert.Equal(["PkuFullme 1796092866859753"], ui.Calls);
    }

    [Fact]
    public void UiCommandsWithoutAUiRaiseTheUiEvent()
    {
        Run("#FREEZE;#NAME tank;#INSERTPIC https://example.com/p.png");
        Assert.Contains(Host.Events, e => e.Name == ZScriptEvents.Ui && e.Args is ["SetFrozen", "1"]);
        Assert.Contains(Host.Events, e => e.Name == ZScriptEvents.Ui && e.Args is ["RenameWindow", "tank"]);
        Assert.Contains(Host.Events, e => e.Name == ZScriptEvents.Ui && e.Args is ["InsertPicture", "https://example.com/p.png"]);
    }

    [Fact]
    public void Afk_LocksWithThePassword()
    {
        var ui = UseUi();
        Run("#AFK test");
        Assert.Equal("test", ui.UnlockPassword);
        ui.PromptAnswer = "secret";
        Run("#AFK");
        Assert.Equal("secret", ui.UnlockPassword);
        Assert.Contains(ui.Prompts, p => p.Password);
    }

    [Fact]
    public void AfkDefaultLockAsksUntilThePasswordMatches()
    {
        var ui = new DefaultLockUi();
        Host.CustomUi = ui;
        Run("#AFK test;#SAY unlocked");
        Assert.Equal(["wrong", "test"], ui.Answers);
        Assert.Equal(["unlocked"], Host.Echoes);
    }

    [Fact]
    public void SystemStylesGoToTheUi()
    {
        var ui = UseUi();
        Run("#STYLE 0 back:red,font:Courier,size:12,bold");
        Assert.Equal("SetSystemStyle 0 back:red,font:Courier,size:12,bold:1", ui.Calls.Single());
        Run("#STYLE MyStyle fore:white,back:blue,italic;#TRIGGER {Status:} {#COLOR MyStyle}");
        var line = Host.ReceiveLine("Status: ok");
        Assert.Equal(new RgbColor(255, 255, 255), line.Line.StyleAt(0).Foreground);
        Assert.True(line.Line.StyleAt(0).Has(TextAttributes.Italic));
    }

    // ================================================================== gags and line edits

    [Fact]
    public void GagCounts()
    {
        // #TRIGGER {chat} {#GAG 2} removes the line and the next; {#GAG -1} removes the line before.
        var ui = UseUi();
        Run("#TRIGGER {chat} {#GAG 2}");
        var line = Host.ReceiveLine("chat: hi");
        Assert.True(line.Gagged);
        Assert.Equal(1, Host.GagNextLines);
        Run("#UNTRIGGER chat;#TRIGGER {prior} {#GAG -1}");
        line = Host.ReceiveLine("prior");
        Assert.False(line.Gagged);
        Assert.Contains("RemoveLines 1", ui.Calls);
        Run("#TRIGGER {spaces} {#GAGSPACE}");
        Assert.True(Host.ReceiveLine("spaces").Gagged);
        Assert.True(Host.GagBlankLines);
    }

    [Fact]
    public void PcolAndPsubOnPreviousLines()
    {
        var ui = UseUi();
        Host.Recent.AddRange([new StyledLine("older line"), new StyledLine("previous line")]);
        Run("#TRIGGER {current} {#PCOL red 1 5 1;#PSUB {[X]} 1 3 0 1}");
        var line = Host.ReceiveLine("current line");
        Assert.Equal("[X]rent line", line.Line.Text);
        Assert.Contains((1, "[X]vious line"), ui.ReplacedLines);
        Assert.Contains(ui.ReplacedLines, r => r is (1, "previous line"));
    }

    [Fact]
    public void FireUsesTheHostTriggerProcessor()
    {
        Host.HostProcessesFire = true;
        Run("#TRIGGER {Hp: (%d)} {#VAR hitpoints %1};#FIRE \"Hp: 100\"");
        Assert.Equal(["Hp: 100"], Host.FiredLines);
        Assert.Equal("100", Var("hitpoints"));
    }

    // ================================================================== debugger, telnet, media, packages

    [Fact]
    public void DebugAndWatch()
    {
        var ui = UseUi();
        Run("#DEBUG \"This is a test message\";#DEBUG \"-\";#DEBUG;#DEBUG 0;#DEBUG hidden;#DEBUG 1");
        Assert.Equal(["This is a test message", "-"], ui.DebugLines);
        Assert.Contains("ShowDebugger toggle", ui.Calls);
        ui.DebugLines.Clear();
        Run("hp = 10;#WATCH @hp*2");
        Assert.Equal(["@hp*2 = 20"], ui.DebugLines);
        Run("hp = 15");
        Assert.Equal(["@hp*2 = 20", "@hp*2 = 30"], ui.DebugLines);
        Run("#UNWATCH @hp*2;hp = 1");
        Assert.Equal(2, ui.DebugLines.Count);
    }

    [Fact]
    public void DebugFileAndRawReplay()
    {
        var engine = EngineIn(_dir, out var host);
        engine.Execute("#DEBUGFILE testraw.txt test.txt;#DEBUGFILE", new ScriptContext());
        Assert.Equal([(Path.Combine(_dir, "testraw.txt"), Path.Combine(_dir, "test.txt")), (null, null)],
            host.DebugFiles.Select(d => (d.Raw is null ? null : Path.GetFullPath(d.Raw), d.Readable is null ? null : Path.GetFullPath(d.Readable))).ToList()!);
        File.WriteAllBytes(Path.Combine(_dir, "testraw.txt"), [104, 105, 13, 10]);
        engine.Execute("#READ testraw.txt raw", new ScriptContext());
        Assert.Equal([104, 105, 13, 10], host.Replays.Single());
    }

    [Fact]
    public void SendSbPuebloAndMedia()
    {
        Run("#SENDSB 200 \"test\";#PUEBLO;#MEDIA next");
        Assert.Equal((200, "test"), Host.Subnegotiations.Single());
        Assert.Matches("^PUEBLOCLIENT 2\\.01 md5=\"[0-9a-f]{32}\"\r\n$", Host.SentRaw.Single());
        Assert.Equal(["next"], Host.MediaCommands);
        Run("#SENDSB 300 x");
        Assert.Contains(Host.Errors, e => e.Contains("not a telnet option number"));
    }

    [Fact]
    public void Packages()
    {
        var ui = UseUi();
        Run("#LOAD combat.pkg;#UNLOAD \"English Keypad\"");
        Assert.Equal(["LoadPackage combat.pkg", "UnloadPackage English Keypad"], ui.Calls);
        ui.Packages = ["Base", "Mapper"];
        Assert.Equal("Base|Mapper", EvalText("%packages(%curwin)"));
        Run("$templist = %packages(%curwin);#ADDITEM $templist NewPackage;#CALL %packages(%curwin,$templist)");
        Assert.Equal(["Base", "Mapper", "NewPackage"], ui.Packages);
    }

    [Fact]
    public void NotApplicableCommands()
    {
        Run("#SS \"VBScript\" x=0;#SCRIPT {x=0};#FTP open host;#PLUGIN Sample 0;#TEST");
        Assert.Contains(Host.Errors, e => e.Contains("#SS is not supported on this platform"));
        Assert.Contains(Host.Errors, e => e.Contains("#SCRIPT is not supported on this platform"));
        Assert.Contains(Host.Errors, e => e.Contains("#FTP is not supported on this platform: not implemented in cMUD 3.34 either"));
        Assert.Contains(Host.Errors, e => e.Contains("#PLUGIN is not supported on this platform"));
        Assert.Contains(Host.Errors, e => e.Contains("#TEST is not supported on this platform"));
        Assert.Empty(Host.Sent);
    }

    // ================================================================== settings-related commands

    [Fact]
    public void KillAll_KeepsModulesUnlessAll()
    {
        Run("#ALIAS a {x};#MODULE lib;#ALIAS b {y};#MODULE 0;#KILLALL");
        Assert.Null(Profile.All<Alias>().FirstOrDefault(x => x.Name == "a"));
        Assert.NotNull(Profile.All<Alias>().FirstOrDefault(x => x.Name == "b"));
        Run("#MODULE lib;#ALIAS c {z};#KILLALL");
        Assert.DoesNotContain(Profile.All<Alias>(), x => x.Parent?.Name == "lib");
        Assert.NotNull(Profile.Root.FindClass("lib"));
        Run("#ALIAS d {w};#KILLALL all");
        Assert.Empty(Profile.Root.Children);
    }

    [Fact]
    public void Module_ListsModules()
    {
        Run("#MODULE Combat;#MODULE Chat;#MODULE 0");
        Assert.Equal("Combat\nChat", EchoOf("#MODULE"));
    }

    [Fact]
    public void Default_SetsTheHistoryFocusAndMapDirCharacters()
    {
        Run("#DEF {xxx?xx;x>}");
        Assert.Equal('?', Engine.HistoryChar);
        Assert.Equal(';', Engine.FocusChar);
        Run("#NODEF");
        Assert.Equal('!', Engine.HistoryChar);
        Assert.Equal(':', Engine.FocusChar);
    }

    [Fact]
    public void Default_SetsTheClassCharacterOfTheCommandLine()
    {
        // Position 11 is the class character (cMUD: 10 is the database character): typed paths use it, and / is plain text.
        Run("#CLASS Combat;#VAR hp 5;#CLASS 0");
        Run("#DEF {xxxxxxxxxx\\}");
        Assert.Equal('\\', Engine.ClassChar);
        Input("#SAY @Combat\\hp @Combat/hp");
        Assert.Equal("5 /hp", Host.Echoes.Last());
        Input("Combat\\hp = 7");
        Assert.Equal("7", Var("Combat/hp"));
        Assert.Equal("92", EvalText("%pref(iClassChar)")); // cMUD 3.34 gives the character code
        Run("#NODEF");
        Assert.Equal('/', Engine.ClassChar);
        Input("#SAY @Combat/hp");
        Assert.Equal("7", Host.Echoes.Last());
    }

    [Fact]
    public void MapDirectionCharacter()
    {
        Input(">enter>e");
        Assert.Equal(["enter", "e"], Host.Sent);
    }

    [Fact]
    public void StatusLineJoinsItemsAndFollowsVariables()
    {
        // #STATUS help: items of separate definitions are joined with a space; updated when a variable changes.
        var ui = UseUi();
        Run("gold = 1234;tank = Zugg;#ST {Gold: @gold} \"\" g;#ST {Tank: @tank} \"\" t");
        Assert.Equal("Gold: 1234 Tank: Zugg", Host.Statuses[^1]);
        Run("gold = 5");
        Assert.Equal("Gold: 5 Tank: Zugg", Host.Statuses[^1]);
        Host.ReceiveLine("x"); // variables changed by the host are followed too
        Profile.FindVariable("tank")!.Value = "Bob";
        Host.NotifySettingsChanged(Profile.FindVariable("tank"));
        Host.Drain();
        Assert.Equal("Gold: 5 Tank: Bob", Host.Statuses[^1]);
        Assert.Contains(("t", "Tank: Bob"), ui.StatusItems);
    }

    [Fact]
    public void StatusWindowOnOffAndAppend()
    {
        var ui = UseUi();
        Run("hp = 10;#STW {Hp: @hp};#STW + Amazing");
        Assert.Equal(("stwin", "Hp: 10\rAmazing"), ui.StatusItems[^1]);
        Run("#STW off");
        Assert.Equal(("stwin", ""), ui.StatusItems[^1]);
        Run("#STW on");
        Assert.Equal(("stwin", "Hp: 10\rAmazing"), ui.StatusItems[^1]);
    }

    [Fact]
    public void TickTimerIsRemeasuredByTsetWithoutAValue()
    {
        // "#TS 60 ... When a tick actually arrives, enter #TS without a parameter to fine tune the timer interval."
        var time = new ManualTime();
        var host = new FakeClientHost();
        var engine = new ZScriptEngine(new ZScriptOptions { Time = time });
        host.Engine = engine;
        engine.Initialize(host);
        engine.Execute("#TS 60", new ScriptContext());
        time.Advance(TimeSpan.FromSeconds(55));
        engine.Execute("#TS", new ScriptContext());
        Assert.Equal("55", engine.CallFunction("pref", ["TickTime"]).AsString());
        Assert.Equal(55, engine.GetPredefined("tick").AsInteger());
    }

    // ================================================================== #VAR values and interruptible loops

    [Fact]
    public void BareConstantWordsAreValues()
    {
        Run("#VAR c yes;d = on;#VAR e {yes};#VAR f (yes)");
        Assert.Equal("yes", Var("c"));
        Assert.Equal("on", Var("d"));
        Assert.Equal("yes", Var("e"));
        Assert.Equal("yes", Var("f"));
        // cMUD 3.34 has only true and false as constants: yes, no, on and off are words everywhere.
        Assert.Equal("yes", EchoOf("#IF (@c = yes) {#SAY yes}"));
        Assert.Equal("", EchoOf("#IF (@d = true) {#SAY on}"));
        Assert.Equal("", EchoOf("#IF (@d = off) {#SAY off}"));
        Assert.Equal("on", EvalText("on"));
        Assert.Equal("0", EvalText("1 = yes"));
        Assert.Equal("yes1", EvalText("yes + 1"));
        Run("#VAR g true;h = FALSE");
        Assert.Equal("1", Var("g"));
        Assert.Equal("0", Var("h"));
    }

    [Fact]
    public void LongLoopsYieldAndCanBeAborted()
    {
        var engine = EngineWith(new ZScriptOptions { YieldInterval = TimeSpan.FromMilliseconds(5) }, out var host);
        engine.Execute("x = 0;#WHILE (1) {#ADD x 1}", new ScriptContext());
        // The loop gave the host's thread back instead of running to the iteration limit.
        Assert.Equal(1, engine.PendingScripts);
        Assert.True(engine.GetVariable("x").AsInteger() > 0);
        Assert.True(host.PendingActions > 0); // the continuation is scheduled on the host's thread
        engine.Abort(); // ESC, processed by the UI while the script is yielding
        host.Drain();
        Assert.Equal(0, engine.PendingScripts);
        var stopped = engine.GetVariable("x").AsInteger();
        host.Drain();
        Assert.Equal(stopped, engine.GetVariable("x").AsInteger());
        Assert.DoesNotContain(host.Errors, e => e.Contains("iterations"));
    }

    [Fact]
    public void FunctionsDoNotYield()
    {
        var engine = EngineWith(new ZScriptOptions { YieldInterval = TimeSpan.Zero }, out var host);
        engine.Execute("#FUNCTION count() {#LOCAL $n;$n = 0;#WHILE ($n < 500) {$n = $n + 1};#RETURN $n}", new ScriptContext());
        host.Drain();
        Assert.Equal("500", engine.EvaluateExpression("@count()").AsString());
    }

    private static ZScriptEngine EngineWith(ZScriptOptions options, out FakeClientHost host)
    {
        host = new FakeClientHost();
        var engine = new ZScriptEngine(options);
        host.Engine = engine;
        engine.Initialize(host);
        return engine;
    }

    // ================================================================== helpers

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    /// <summary>A UI that only implements PromptAsync, so #AFK uses the default LockAsync.</summary>
    private sealed class DefaultLockUi : IClientUi
    {
        private readonly Queue<string> _answers = new(["wrong", "test"]);
        public List<string> Answers { get; } = new();

        public Task<string?> PromptAsync(string caption, string? defaultValue = null, bool password = false)
        {
            var answer = _answers.Dequeue();
            Answers.Add(answer);
            return Task.FromResult<string?>(answer);
        }
    }
}
