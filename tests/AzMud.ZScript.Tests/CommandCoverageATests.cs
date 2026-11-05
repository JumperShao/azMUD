using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>Command coverage for the A-L range: commands that had no test naming them (#ACTION to #EXPAND).</summary>
public sealed class CommandCoverageATests : ScriptTestBase, IDisposable
{
    private static readonly string DataDir = Directory.CreateTempSubdirectory("azmud-cov-").FullName;

    public CommandCoverageATests() : base(new ZScriptOptions { DataDirectory = DataDir, Random = new Random(42), YieldInterval = TimeSpan.FromDays(1) }) { }

    public void Dispose()
    {
        foreach (var f in Directory.GetFiles(DataDir)) File.Delete(f);
    }

    // ---- #ACTION: another name for #TRIGGER

    [Fact]
    public void Action_CreatesATriggerThatFires()
    {
        Run("#ACTION {You get (%d) coins} {#ADD gold %1}");
        var t = Assert.Single(Profile.All<Trigger>());
        Assert.Equal("You get (%d) coins", t.Pattern);
        Host.ReceiveLine("You get 7 coins");
        Assert.Equal("7", Var("gold"));
    }

    [Fact]
    public void Action_NamedTriggerIsReplacedByTheSameId()
    {
        Run("#ACTION hungry {You are hungry} {eat bread}");
        Run("#ACTION hungry {You are hungry} {eat cheese}");
        var t = Assert.Single(Profile.All<Trigger>());
        Assert.Equal("hungry", t.Name);
        Host.ReceiveLine("You are hungry");
        Assert.Equal(["eat cheese"], Host.Sent);
    }

    [Fact]
    public void Action_WithClassAndNoArgumentsLists()
    {
        Run("#ACTION {^Hello} {wave} \"greetings\"");
        Assert.Equal("greetings", Assert.Single(Profile.All<Trigger>()).Parent!.Name);
        Run("#ACTION");
        Assert.Contains(Host.Echoes, e => e.Contains("^Hello"));
    }

    // ---- #CHARACTER

    [Fact]
    public void Character_SendsTheCharacterName()
    {
        Run("#CHARACTER");
        Assert.Equal(["Zugg"], Host.Sent);
    }

    [Fact]
    public void Character_FromATriggerAnswersTheLoginPrompt()
    {
        Run("#TRIGGER {^Username:} {#CHARACTER}");
        Host.ReceiveLine("Username:");
        Assert.Equal(["Zugg"], Host.Sent);
    }

    [Fact]
    public void Character_SendsAnEmptyLineWithoutAName()
    {
        Profile.Character = null;
        Run("#CHARACTER");
        Assert.Equal([""], Host.Sent);
    }

    // ---- #CONFIGURE

    [Fact]
    public void Configure_LoadsAMapperConfiguration()
    {
        var map = new FakeMap();
        map.Configurations.Add("brief");
        Host.FakeMap = map;
        Run("#CONFIGURE brief");
        Assert.Equal(["brief"], map.LoadedConfigurations);
        AssertNoErrors();
    }

    [Fact]
    public void Configure_MissingFileWarnsAndChangesNothing()
    {
        var map = new FakeMap();
        Host.FakeMap = map;
        Run("#CONFIGURE nothere");
        Assert.Empty(map.LoadedConfigurations);
        Assert.Contains(Host.Errors, e => e.Contains("nothere"));
    }

    // ---- #DDE (Windows only: accepted, does nothing, says so once)

    [Fact]
    public void Dde_IsANoOpThatWarnsOnce()
    {
        Run("#DDE FIREFOX WWW_OpenURL http://example.org");
        Run("#DDE FIREFOX WWW_OpenURL http://example.org");
        Assert.Empty(Host.Sent);
        Assert.Single(Host.Errors, e => e.Contains("#DDE is not supported on this platform"));
    }

    // ---- #DIRECTION

    [Fact]
    public void Direction_DefinesLetterReverseCommandsAndMapDirection()
    {
        Run("#DIRECTION xy \"xx|xxx\" n");
        var d = Profile.All<DirectionSetting>().Single(s => s.Character == "x");
        Assert.Equal("y", d.ReverseCharacter);
        Assert.Equal(["xx", "xxx"], d.Commands);
        Assert.Equal(AzMud.Core.Mapping.Direction.North, d.MapDirection);
    }

    [Fact]
    public void Direction_RedefiningALetterChangesIt()
    {
        Run("#DIRECTION pq \"enter portal\" other");
        Run("#DIRECTION pq \"leave portal\" none");
        var d = Profile.All<DirectionSetting>().Single(s => s.Character == "p");
        Assert.Equal(["leave portal"], d.Commands);
        Assert.Null(d.MapDirection);
    }

    [Fact]
    public void Direction_MapDirectionComesFromTheFirstCommand()
    {
        Run("#DIRECTION k \"north\"");
        Assert.Equal(AzMud.Core.Mapping.Direction.North, Profile.All<DirectionSetting>().Single(s => s.Character == "k").MapDirection);
    }

    [Fact]
    public void Direction_IsUsedBySpeedwalks()
    {
        Run("#DIRECTION pq \"enter portal\" other");
        Input(".2p");
        Assert.Equal(["enter portal", "enter portal"], Host.Sent);
    }

    [Fact]
    public void Direction_WithNoArgumentsLists()
    {
        Run("#DIRECTION pq \"enter portal\" other");
        Host.EchoLines.Clear();
        Run("#DIRECTION");
        Assert.Contains(Host.Echoes, e => e.StartsWith("pq: enter portal"));
    }

    // ---- #DUMP

    [Fact]
    public void Dump_ShowsNumberedExpandedArguments()
    {
        SetVar("name", "Bob");
        // The reference page's example quotes @name, but double-quoted text is literal in azMUD (as for #ECHO); unquoted expands.
        Run("#DUMP hello {a b} @name \"@name\"");
        Assert.Equal(["1: hello", "2: a b", "3: Bob", "4: @name"], Host.Echoes);
        Assert.Empty(Host.Sent);
    }

    // ---- #ERASE

    [Fact]
    public void Erase_DeletesTheFileOfASlot()
    {
        var path = Path.Combine(DataDir, "old.log");
        File.WriteAllText(path, "x");
        Run("#FILE 1 old.log");
        Run("#ERASE 1");
        Assert.False(File.Exists(path));
    }

    // ---- #EVALUATE

    [Fact]
    public void Evaluate_CalculatesAndShows()
    {
        Run("#EVALUATE 100/4");
        Assert.Equal(["25"], Host.Echoes);
    }

    [Fact]
    public void Evaluate_UsesVariables()
    {
        Run("#VAR a 100;#EVALUATE @a+1");
        Assert.Equal(["101"], Host.Echoes);
    }

    [Fact]
    public void Evaluate_SeveralArgumentsAreJoinedBySpaces()
    {
        Run("#EVALUATE 1+1 2*3");
        Assert.Equal(["2 6"], Host.Echoes);
    }

    // ---- #EXECUTE

    [Fact]
    public void Execute_RunsExpandedText()
    {
        SetVar("cmd", "kill orc;kick orc");
        Run("#EXECUTE @cmd");
        Assert.Equal(["kill orc", "kick orc"], Host.Sent);
    }

    [Fact]
    public void Execute_ExpandsFunctionsFirst()
    {
        Run("#EXECUTE {#SHOW %eval(2+3)}");
        Assert.Equal(["5"], Host.Shown);
    }

    [Fact]
    public void Execute_EmptyTextDoesNothing()
    {
        SetVar("empty", "");
        Run("#EXECUTE @empty");
        Assert.Empty(Host.Sent);
        AssertNoErrors();
    }

    [Fact]
    public void Execute_AbortEndsOnlyTheExecutedText()
    {
        Run("#EXECUTE {a;#ABORT;b};c");
        Assert.Equal(["a", "c"], Host.Sent);
    }

    [Fact]
    public void Execute_RunsEachListItemInAForall()
    {
        SetVar("SomeList", "north|south");
        Run("#FORALL @SomeList {#EXECUTE %i}");
        Assert.Equal(["north", "south"], Host.Sent);
    }

    // ---- #EXPAND

    [Fact]
    public void Expand_ShowsTextWithVariablesExpanded()
    {
        Run("#VAR hp 120");
        Run("#EXPAND my hp is @hp");
        Assert.Equal(["my hp is 120"], Host.Echoes);
    }

    [Fact]
    public void Expand_DoesNotRunWhatItShows()
    {
        Run("#EXPAND {#SEND hello}");
        Assert.Empty(Host.Sent);
        Assert.Single(Host.Echoes);
    }
}
