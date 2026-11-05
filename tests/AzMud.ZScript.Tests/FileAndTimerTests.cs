using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>#FILE slots, #READ, #SEND of files (confined to the data directory) and the tick timer.</summary>
public sealed class FileAndTimerTests : ScriptTestBase, IDisposable
{
    private static readonly string DataDir = Directory.CreateTempSubdirectory("azmud-zscript-").FullName;

    public FileAndTimerTests() : base(new ZScriptOptions { DataDirectory = DataDir }) { }

    public void Dispose()
    {
        foreach (var f in Directory.GetFiles(DataDir)) File.Delete(f);
    }

    private static string Write(string name, params string[] lines)
    {
        File.WriteAllLines(Path.Combine(DataDir, name), lines);
        return name;
    }

    [Fact]
    public void Send_File()
    {
        Write("notes.txt", "line one", "line two");
        Run("#SEND notes.txt");
        Assert.Equal(["line one", "line two"], Host.Sent);
    }

    [Fact]
    public void Send_File_PrefixAndSuffix()
    {
        // "Each line of the file is prefixed by the prefix string before being sent and the suffix is appended".
        Write("notes.txt", "line one", "line two");
        Run("#SEND notes.txt {tell zugg } {!}");
        Assert.Equal(["tell zugg line one!", "tell zugg line two!"], Host.Sent);
    }

    [Fact]
    public void Read_ScriptFile()
    {
        Write("mud.txt", "#say %1 one", "", "two;three");
        Run("#READ mud.txt zugg");
        Assert.Equal(["zugg one"], Host.Echoes);
        Assert.Equal(["two", "three"], Host.Sent);
    }

    [Fact]
    public void FilesOutsideTheDataDirectoryAreRefused()
    {
        Run("#READ ../../etc/passwd");
        Assert.Contains(Host.Errors, e => e.Contains("data directory"));
        Run("#FILE 1 ../outside.txt");
        Assert.Equal("1", EvalText("%ioresult"));
        Run("#FILE 2 evil.exe");
        Assert.Equal("1", EvalText("%ioresult"));
    }

    [Fact]
    public void TextFileSlots()
    {
        Run("#FILE 1 log.txt;#WRI 1 {logged onto Dark Castle};#WRITE 1 second");
        Assert.Equal("0", EvalText("%ioresult"));
        Assert.Equal(["logged onto Dark Castle", "second"], File.ReadAllLines(Path.Combine(DataDir, "log.txt")));
        Assert.Equal("2", EvalText("%filesize(1)"));
        Assert.Equal("logged onto Dark Castle", EvalText("%read(1)"));
        Assert.Equal("second", EvalText("%read(1)"));
        Run("#RESET 1");
        Assert.Equal("logged onto Dark Castle", EvalText("%read(1,0)"));
        Assert.Equal("second", EvalText("%read(1,2)"));
        Run("#TYPE 1 second");
        Assert.Equal("second", Host.Echoes[^1]);
        Run("#CLOSE 1");
        Assert.Equal("", EvalText("%read(1)"));
        Assert.Equal("", EvalText("%filesize(1)")); // a closed slot (cMUD 3.34)
        // cMUD 3.34 shows what #FILE and #CLOSE did.
        Assert.Equal($"Opened {Path.Combine(DataDir, "log.txt")} as file 1", Host.Echoes[0]);
        Assert.Equal($"Closed {Path.Combine(DataDir, "log.txt")} on file 1", Host.Echoes[^1]);
    }

    [Fact]
    public void RecordFileSlots()
    {
        Run("#FILE 6 rec.fil;#WRI 6 {this is record 3} 3;#WRI 6 {record one} 1");
        Assert.Equal("this is record 3", EvalText("%read(6,3)"));
        Assert.Equal("record one", EvalText("%read(6,1)"));
        Assert.Equal("3", EvalText("%filesize(6)"));
        Assert.Equal("new", EvalText("%write(6,new,2)"));
        Assert.Equal("new", EvalText("%read(6,2)"));
    }

    [Fact]
    public void ReadExecutesALineFromASlot()
    {
        Write("cmds.txt", "north", "#say %1 here");
        Run("#FILE 1 cmds.txt;#READ 1;#READ 1 2 \"zugg\"");
        Assert.Equal(["north"], Host.Sent);
        Assert.Equal("zugg here", Host.Echoes[^1]);
    }

    [Fact]
    public void Grep()
    {
        Write("nums.txt", Enumerable.Range(1, 20).Select(i => i.ToString()).ToArray());
        Run("#FILE 1 nums.txt");
        Assert.Equal("3|5|13|15", EvalText("%grep(1,\"[35]$\")"));
    }

    [Fact]
    public void Erase()
    {
        Write("old.log", "x");
        Run("#FILE 1 old.log;#ERA 1");
        Assert.False(File.Exists(Path.Combine(DataDir, "old.log")));
    }

    [Fact]
    public void TickTimer()
    {
        Run("#TS 60");
        Assert.Equal("60", EvalText("%tick"));
        Host.AdvanceMs(55_000);
        Assert.Equal("TICK IN 5 SECONDS.", Host.Shown.Single());
        Assert.Contains(Host.Events, e => e.Name == "onTickWarning");
        Host.AdvanceMs(5_000);
        Assert.Contains(Host.Events, e => e.Name == "onTick");
        Assert.Equal("60", EvalText("%tick"));
        Run("#T?");
        Assert.Equal("60 secs", Host.Echoes.Last());
        Host.AdvanceMs(10_000);
        Run("#TZ");
        Assert.Equal("60", EvalText("%tick"));
        Run("#TIMER 0");
        Assert.Equal("", EvalText("%tick")); // cMUD 3.34: "" while the tick timer is off
        Run("#TIMER 1 {#say soon}");
        Host.AdvanceMs(55_000);
        Assert.Equal("soon", Host.Echoes.Last());
    }

    [Fact]
    public void GagOnOffAndBlock()
    {
        Run("#GAGON");
        Assert.True(Host.ReceiveLine("anything").Gagged);
        Run("#GAGOFF");
        Assert.False(Host.ReceiveLine("anything").Gagged);
        Run("#GAGBLOCK");
        Assert.True(Host.ReceiveLine("block line 1").Gagged);
        Assert.True(Host.ReceiveLine("block line 2").Gagged);
        Assert.False(Host.ReceiveLine("").Gagged);
        Assert.False(Host.ReceiveLine("after").Gagged);
    }

    [Fact]
    public void CaptureToWindow()
    {
        Run("#C+ temp");
        Host.ReceiveLine("hello");
        Run("#C-");
        Host.ReceiveLine("not captured");
        Assert.Equal([("azMUD.WindowText", "temp", "hello")], Host.Events.Select(e => (e.Name, e.Args[0], e.Args[1])));
    }

    [Fact]
    public void SetPrompt()
    {
        Run("#SETPROMPT \"<\" hp maxhp mana maxmana mv maxmv");
        Host.ReceiveLine("<100/150hp 50/60ma 90/100mv>", prompt: true);
        Assert.Equal("100 150 50 60 90 100", EchoOf("#say @hp @maxhp @mana @maxmana @mv @maxmv"));
    }

    [Fact]
    public void ModuleAndUpdate()
    {
        Run("#MODULE Combat;#alias hit {kill};#MODULE 0");
        var module = Profile.Root.FindClass("Combat")!;
        Assert.Equal(ClassObjectType.Module, module.ObjectType);
        Assert.Single(module.Children.OfType<Alias>());
        Run("#var gold 1;#ST {Gold: @gold} \"\" goldbar;#var gold 2;#UPDATE goldbar");
        Assert.Equal("Gold: 2", Host.Statuses.Last());
    }

    [Fact]
    public void LoggingEvents()
    {
        Run("#WRITELOG \"This is a test\";#LOG test.txt;#SAVE;#DEBUG hello");
        Assert.Equal(["azMUD.WriteLog", "azMUD.Log", "azMUD.Save", "azMUD.Debug"], Host.Events.Select(e => e.Name));
        Assert.Equal("This is a test", Host.Events[0].Args[0]);
    }
}

public sealed class MoreCommandTests : ScriptTestBase
{
    [Fact]
    public void RecordAlias()
    {
        Run("#REC");
        Input("n;w;open door");
        Run("#REC");
        Assert.Equal("Current alias: n;w;open door", Host.Echoes.Last());
        Run("#REC temple");
        Assert.Equal("n;w;open door", Profile.All<AzMud.Core.Model.Alias>().Single(a => a.Name == "temple").Script);
    }

    [Fact]
    public void Arrays()
    {
        Run("#VAR a %array(1,\"test\",\"hello\")");
        Assert.Equal("hello", EvalText("%arrget(a,2)"));
        Assert.Equal("2", EvalText("%arrhigh(a)"));
        Run("#CALL %arrset(a,5,\"new\");#SHOWARR a");
        // As the %arrset help shows it: <Array: 1, "test", "hello", "", "", "new">.
        Assert.Equal("a: <Array: 1, \"test\", \"hello\", \"\", \"\", \"new\">", Host.Echoes.Last());
        Assert.Equal("array", EvalText("%vartype(a)"));
        // An array is a COM object in cMUD 3.34: its value reads <Array> and list functions see one item.
        Assert.Equal("<Array>", EvalText("@a"));
        Assert.Equal("1", EvalText("%numitems(@a)"));
        Assert.Equal("", EvalText("%arrget(@a,0)"));
        Assert.Equal("", EvalText("%arrhigh(nosuch)"));
        Assert.Equal("", EvalText("%arrset(nosuch,1,x)"));
        Assert.Equal("", Var("nosuch"));
    }

    [Fact]
    public void MapQueryCommand()
    {
        var map = new FakeMap();
        map.AddRoom(1, "Main street");
        map.AddRoom(2, "Temple");
        Host.FakeMap = map;
        Run("#MAPQUERY {[Name] LIKE '%street%'}");
        Assert.Equal(["1: Main street"], Host.Echoes);
        Assert.Equal("0", EvalText("%roommode(1)"));
        Assert.Equal("1", EvalText("%roommode()"));
    }
}
