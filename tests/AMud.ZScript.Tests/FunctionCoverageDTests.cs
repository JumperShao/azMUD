using AMud.ZScript.Runtime;

namespace AMud.ZScript.Tests;

/// <summary>Function coverage, D to F: the database functions (against a small equipment database), dice, DDE, and strings.</summary>
public sealed class FunctionCoverageDTests : ScriptTestBase, IDisposable
{
    private readonly string _dir;

    public FunctionCoverageDTests() : this(Directory.CreateTempSubdirectory("amud-fcd-").FullName) { }

    private FunctionCoverageDTests(string dir) : base(new ZScriptOptions { DataDirectory = dir, Random = new Random(42) }) => _dir = dir;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private void CreateEquipment()
    {
        Run("""
            #DBLOAD equip
            #VIEW Weapons {Name} {Name|Hit|Dam|Damage} 0 {&Kind="Weapon"}
            #NEW Weapons Name "short sword" Damage "1d6" Hit 0 Dam 2
            #NEW Weapons {Name="long sword"|Damage="1d8"|Hit=3|Dam=3}
            #NEW Weapons Name axe Damage 2d4 Hit 1 Dam 10
            #NEW Weapons Name club Damage 1d4 Dam 2
            """);
        AssertNoErrors();
    }

    [Theory]
    [InlineData("%dbitems(\"Name=Zugg|Race=Dwarf|Level=10\")", "Name|Zugg|Race|Dwarf|Level|10")]
    [InlineData("%dbitems(\"\")", "")]
    [InlineData("%dbkey(\"Name=Zugg|Race=Dwarf\",1)", "Name")]
    [InlineData("%dbkey(\"Name=Zugg|Race=Dwarf\",2)", "Race")]
    [InlineData("%dbkey(\"Name=Zugg|Race=Dwarf\",0)", "")]
    [InlineData("%dbkey(\"Name=Zugg|Race=Dwarf\",3)", "")]
    [InlineData("%dbkeys(\"Name=Zugg|Race=Dwarf\")", "Name|Race")]
    [InlineData("%dbvalues(\"Name=Zugg|Race=Dwarf|Level=10\")", "Zugg|Dwarf|10")]
    [InlineData("%dbvalues(\"\")", "")]
    [InlineData("%db(\"Name=Zugg|Race=Dwarf\",Race)", "Dwarf")]
    [InlineData("%isvalue(\"Name=Bob|Race=Dwarf\",Dwarf)", "2")]
    [InlineData("%isvalue(\"Name=Bob|Race=Dwarf\",Elf)", "0")]
    [InlineData("%defined(nosuchvar)", "0")]
    [InlineData("%delete(\"abcdef\",2,3)", "aef")]
    [InlineData("%delete(\"abcdef\",4,99)", "abc")]
    [InlineData("%delete(\"abcdef\",9,2)", "abcdef")]
    [InlineData("%delitem(\"kill orc\",{kill orc|kill goblin|kill orc})", "kill goblin|kill orc")]
    [InlineData("%delitem(zzz,{a|b})", "a|b")]
    [InlineData("%delkey({Name=Zugg|Class=Warrior|Level=27},Level)", "Name=Zugg|Class=Warrior")]
    [InlineData("%delkey({Name=Zugg},Nope)", "Name=Zugg")]
    [InlineData("%delnitem(\"a|b|c\",2)", "a|c")]
    [InlineData("%delnitem(\"a|b|c\",1)", "b|c")]
    [InlineData("%delnitem(\"a|b|c\",0)", "a|b|c")]
    [InlineData("%delnitem(\"a|b|c\",4)", "a|b|c")]
    [InlineData("%dups(Athos|Bertrand|Caesar|Bertrand|Caesar|Bertrand)", "Athos|Bertrand|Caesar")]
    [InlineData("%dups(Bob|bob|BOB)", "Bob")]
    [InlineData("%dups(\"\")", "")]
    [InlineData("%ends(\"Hello.\",\".\")", "1")]
    [InlineData("%ends(\"HELLO\",\"lo\")", "1")]
    [InlineData("%ends(\"Hello\",\"\")", "1")]
    [InlineData("%ends(\"Hello\",\"x\")", "0")]
    [InlineData("%diceavg(2d6+2)", "9")]
    [InlineData("%diceavg(d20)", "10.5")]
    [InlineData("%diceavg(3d8)", "13.5")]
    [InlineData("%diceavg(2d6-1)", "6")]
    [InlineData("%diceavg(junk)", "0")]
    [InlineData("%dicemax(2d6+2)", "14")]
    [InlineData("%dicemax(d20)", "20")]
    [InlineData("%dicemax(2d6-2)", "10")]
    [InlineData("%dicemax(junk)", "0")]
    [InlineData("%dicemin(2d6+2)", "4")]
    [InlineData("%dicemin(3d8)", "3")]
    [InlineData("%dicemin(junk)", "0")]
    [InlineData("%dicedev(2d6+2)", "2.04")]
    [InlineData("%dicedev(2d6)", "2.04")]
    [InlineData("%dicedev(junk)", "0")]
    [InlineData("%dice(junk)", "0")]
    [InlineData("%dice(1d1)", "1")]
    [InlineData("%dice(3d1+2)", "5")]
    [InlineData("%dice(2d1-5)", "-3")]
    public void Values(string expression, string expected)
    {
        Assert.Equal(expected, EvalText(expression));
    }

    [Fact]
    public void Dice_StaysWithinTheRange()
    {
        for (var i = 0; i < 50; i++)
        {
            var n = int.Parse(EvalText("%dice(2d6+2)"));
            Assert.InRange(n, 4, 14);
            Assert.InRange(int.Parse(EvalText("%dice(d20)")), 1, 20);
        }
    }

    [Fact]
    public void Db_Keys_Records_RoundTripWithAddKey()
    {
        Run("#VAR rec %addkey(\"\",Name,Zugg)");
        Run("#VAR rec %addkey(@rec,Race,Dwarf)");
        Assert.Equal("Name|Zugg|Race|Dwarf", EvalText("%dbitems(@rec)"));
        Assert.Equal("Race", EvalText("%dbkey(@rec,%isvalue(@rec,Dwarf))"));
        Assert.Equal("2", EvalText("%numkeys(@rec)"));
    }

    [Fact]
    public void DbMax_DbMin_Count_Average_OverAView()
    {
        CreateEquipment();
        // The Weapons view is sorted by Name: axe, club, long sword, short sword.
        // Numbers compare as numbers (10 is larger than 3); the current record is the one holding the value.
        Assert.Equal("10", EvalText("%dbmax(Dam,Weapons)"));
        Assert.Equal("axe", EvalText("&Name"));
        // ties: the first record wins (club comes before short sword).
        Assert.Equal("2", EvalText("%dbmin(Dam,Weapons)"));
        Assert.Equal("club", EvalText("&Name"));
        // empty values are skipped: club has no Hit.
        Assert.Equal("0", EvalText("%dbmin(Hit,Weapons)"));
        Assert.Equal("short sword", EvalText("&Name"));
        Assert.Equal("3", EvalText("%dbmax(Hit,Weapons)"));
        Assert.Equal("long sword", EvalText("&Name"));
        Assert.Equal("3", EvalText("%count(Hit,Weapons)"));
        Assert.Equal("133", EvalText("%average(Hit,Weapons)"));
        Assert.Equal("4", EvalText("%count(Dam,Weapons)"));
        Assert.Equal("425", EvalText("%average(Dam,Weapons)"));
        Assert.Equal("0", EvalText("%count(Nope,Weapons)"));
        Assert.Equal("0", EvalText("%average(Nope,Weapons)"));
    }

    [Fact]
    public void DbList_ListsTheColumn()
    {
        CreateEquipment();
        Assert.Equal("axe|club|long sword|short sword", EvalText("%dblist(Name,Weapons)"));
        Assert.Equal("10|2|3|2", EvalText("%dblist(Dam,Weapons)"));
    }

    [Fact(Skip = "BUG: pages/reference/functions/dblist.md says empty values are left out and a column with no values gives an empty list; aMUD returns '1||3|0' for Hit (club has none) and '|||' for an unknown column")]
    public void DbList_LeavesOutEmptyValues()
    {
        CreateEquipment();
        Assert.Equal("1|3|0", EvalText("%dblist(Hit,Weapons)"));
        Assert.Equal("", EvalText("%dblist(Nope,Weapons)"));
    }

    [Fact]
    public void DbMax_OfAnUnknownColumn_IsEmpty()
    {
        CreateEquipment();
        Assert.Equal("", EvalText("%dbmax(Nope,Weapons)"));
        Assert.Equal("", EvalText("%dbmin(Nope,Weapons)"));
    }

    [Fact]
    public void Date_FormatsTheClock()
    {
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", EvalText("%date(\"yyyy-mm-dd\")"));
        Assert.Equal("", EvalText("%date(\"\")"));
        Assert.Equal(DateTime.Now.ToString("yyyy"), EvalText("%date(\"yyyy\")"));
    }

    [Fact]
    public void Dde_Functions_WarnOnceAndReturnEmpty()
    {
        // Windows-only DDE: "Calling it shows a warning once ... and returns an empty value."
        Assert.Equal("", EvalText("%dde(server,topic,item)"));
        Assert.Single(Host.Errors, e => e.Contains("%dde is not supported on this platform"));
        Assert.Equal("", EvalText("%dde(server,topic,item)"));
        Assert.Single(Host.Errors, e => e.Contains("%dde is not supported on this platform"));
        Assert.Equal("", EvalText("%dde()"));
        Assert.Equal("", EvalText("%ddeopen(server,topic)"));
        Assert.Contains(Host.Errors, e => e.Contains("%ddeopen is not supported on this platform"));
        Assert.Equal("", EvalText("%ddeclose()"));
        Assert.Contains(Host.Errors, e => e.Contains("%ddeclose is not supported on this platform"));
        Assert.Equal("", EvalText("%ddemacro(server,topic,macro)"));
        Assert.Contains(Host.Errors, e => e.Contains("%ddemacro is not supported on this platform"));
        Assert.Equal("", EvalText("%ddepoke(server,topic,item,value)"));
        Assert.Contains(Host.Errors, e => e.Contains("%ddepoke is not supported on this platform"));
        Assert.All(Host.Errors.Where(e => e.Contains("%dde")), e => Assert.Contains("DDE", e));
    }
}
