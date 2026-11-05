using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Tests;

/// <summary>The cMUD database module: #DBLOAD... #NEW, views, queries, %rec, record numbers and &amp;Field.</summary>
public sealed class DatabaseModuleTests : ScriptTestBase, IDisposable
{
    private readonly string _dir;

    public DatabaseModuleTests() : this(Directory.CreateTempSubdirectory("azmud-db-").FullName) { }

    private DatabaseModuleTests(string dir) : base(new ZScriptOptions { DataDirectory = dir }) => _dir = dir;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>An equipment database (equip.db, code "eq") with a Weapons and a Potions view.</summary>
    private void CreateEquipment()
    {
        Run("""
            #DBLOAD equip
            #VIEW Weapons {Name} {Name|Hit|Dam|Damage} 0 {&Kind="Weapon"}
            #VIEW Potions {Name} {Name|Spell} 0 {&Kind="Potion"}
            #NEW Weapons Name "short sword" Damage "1d6" Hit 0 Dam 2
            #NEW Weapons {Name="long sword"|Damage="1d8"|Hit=3|Dam=3}
            #NEW Potions Name=blue Spell=Heal
            #NEW Potions {Name=light blue|Spell=Cure}
            #NEW Weapons Name axe Damage 2d4 Hit 1 Dam 4
            #VIEW All
            """);
        AssertNoErrors();
    }

    private List<string> Shown(string script)
    {
        Host.Shown.Clear();
        Run(script);
        return Host.Shown.ToList();
    }

    [Fact]
    public void NewRecordsAndNumbers()
    {
        CreateEquipment();
        Assert.Equal("5", EvalText("%numrec()"));
        Assert.Equal("5eq", EvalText("%rec.Num"));
        Assert.Equal("axe", EvalText("&Name"));
        Assert.Equal("axe", EvalText("%db(,Name)"));
        Assert.Equal("axe", EvalText("%db(%rec,Name)"));
        // The view's filter presets the Kind field.
        Assert.Equal("Weapon", EvalText("%dbget(1eq).Kind"));
        Assert.Equal("Potion", EvalText("%db(3eq,Kind)"));
        Assert.Equal("short sword", EvalText("@1.Name"));
        Assert.Equal("long sword", EvalText("@2eq.Name"));
        Assert.Equal("1d8", EvalText("%dbget(2).Damage"));
    }

    [Fact]
    public void IsKeyAndNumKeys_TakeARecordNumber()
    {
        CreateEquipment();
        // %iskey("1sa","Level") and %numkeys("1sa") in the help: a database record number.
        Assert.NotEqual("0", EvalText("%iskey(\"2eq\",\"damage\")"));
        Assert.Equal("0", EvalText("%iskey(\"2eq\",\"Spell\")"));
        Assert.Equal(EvalText("%numkeys(%dbget(2eq))"), EvalText("%numkeys(\"2eq\")"));
        Assert.NotEqual("0", EvalText("%numkeys(\"2eq\")"));
    }

    [Fact]
    public void HelpExample_RecordNumbersAsVariables()
    {
        CreateEquipment();
        // #ADD 20.Hit 2 / #MATH 20.Hit @19.Hit*2 / 20.Hit = 2 (records 1 and 2 here).
        Run("#ADD 2.Hit 2");
        Assert.Equal("5", EvalText("@2.Hit"));
        Run("#MATH 1.Hit @2.Hit*2");
        Assert.Equal("10", EvalText("@1.Hit"));
        Run("1.Hit = 2");
        Assert.Equal("2", EvalText("@1eq.Hit"));
        Run("#ADDKEY 1 Name Zugg");
        Assert.Equal("Zugg", EvalText("@1.Name"));
        Run("#DBPUT 1 Name Zugg2 Class Warrior");
        Assert.Equal("Zugg2 Warrior", EvalText("%concat(@1.Name,\" \",@1.Class)"));
        Run("#DBPUT 1 {Name=Zugg3|Class=Mage}");
        Assert.Equal("Zugg3 Mage", EvalText("%concat(@1.Name,\" \",@1.Class)"));
        // #DBPUT 20eq %dbget(21eq): copies the fields of one record over another.
        Run("#DBPUT 1eq %dbget(2eq)");
        Assert.Equal("long sword", EvalText("@1.Name"));
        Assert.Equal("1eq", EvalText("@1.Num"));
        Assert.Equal("Mage", EvalText("@1.Class"));
        Run("#SHOWDB 2eq");
        Assert.Contains("Name: long sword", Host.Echoes);
        Assert.Contains("Num: 2eq", Host.Echoes);
        AssertNoErrors();
    }

    [Fact]
    public void CurrentRecordAndSearch()
    {
        CreateEquipment();
        Run("#DBGET 3eq");
        Assert.Equal("blue", EvalText("&Name"));
        Assert.Equal("blue", EvalText("%rec.Name"));
        Run("#SHOWDB %rec");
        Assert.Contains("Spell: Heal", Host.Echoes);
        // #DBPUT without a record number changes the current record.
        Run("#DBPUT Spell Poison");
        Assert.Equal("Poison", EvalText("@3.Spell"));
        Run("#DBDELETE 3");
        Assert.Equal("4", EvalText("%numrec()"));
        Assert.Equal("", EvalText("%rec.Name"));
        Assert.Equal("1", EvalText("%null(%rec)"));
        AssertNoErrors();
    }

    [Fact]
    public void HelpExample_LoopThroughAView()
    {
        CreateEquipment();
        Assert.Equal(["short sword", "long sword", "blue", "light blue", "axe"],
            Shown("#DBFIRST;#WHILE (!%null(%rec)) {#SHOW &Name;#DBNEXT}"));
        Run("#VIEW Weapons");
        Assert.Equal(["axe", "long sword", "short sword"], Shown("#LOOPVIEW {#SHOW &Name}"));
        Assert.Equal(["blue,Heal", "light blue,Cure"], Shown("#LOOPVIEW Potions {#SHOW &Name,&Spell}"));
        Assert.Equal(["long sword"], Shown("#DBFIRST;#DBNEXT;#SHOW &Name;#DBNEXT;#DBNEXT;#DBPREV;#DBPREV;#DBPREV;#DBPREV;#SHOW %null(%rec)").Take(1).ToList());
        AssertNoErrors();
    }

    [Fact]
    public void ViewsSortAndColumns()
    {
        CreateEquipment();
        // #VIEW Weapons {-Hit|Name}: reverse order of Hit, then Name.
        Run("#VIEW Weapons {-Hit|Name}");
        Assert.Equal(["long sword", "axe", "short sword"], Shown("#LOOPVIEW {#SHOW &Name}"));
        // #VIEW Weapons %literal(&Hit+&Dam): score formula, best first.
        Run("#VIEW Weapons %literal(&Hit+&Dam)");
        Assert.Equal(["long sword", "axe", "short sword"], Shown("#LOOPVIEW {#SHOW &Name}"));
        Run("#VIEW Weapons {-}");
        Assert.Equal(["short sword", "long sword", "axe"], Shown("#LOOPVIEW {#SHOW &Name}"));
        // #VIEW NewView {Name} {Name|Hit|Dam|Damage}: a new view with its columns.
        Run("#VIEW NewView {Name} {Name|Hit}");
        Assert.Equal("axe", EvalText("%viewrec(0).Name"));
        Assert.Equal("short sword", EvalText("%viewrec(4).Name"));
        Assert.Equal("", EvalText("%viewrec(5)"));
        Host.EchoLines.Clear();
        Run("#VIEW");
        Assert.Equal("Num  Name         Hit", Host.Echoes[0]);
        Assert.Equal("5eq  axe          1", Host.Echoes[1]);
        Host.EchoLines.Clear();
        Run("#VIEW 1");
        Assert.Empty(Host.Echoes);
        Assert.Equal("2", EvalText("%numrec(Potions)"));
        Assert.Equal("light blue", EvalText("%viewrec(1,Potions).Name"));
        AssertNoErrors();
    }

    [Fact]
    public void PivotTables()
    {
        Run("""
            #DBLOAD monsters
            #NEW "" Kind orc Name grunt Level 3
            #NEW "" Kind orc Name chief Level 9
            #NEW "" Kind troll Name rock Level 5
            #VIEW Best {-Level} {Kind|Name} 1
            """);
        Assert.Equal(["chief", "rock"], Shown("#LOOPVIEW {#SHOW &Name}"));
        AssertNoErrors();
    }

    [Fact]
    public void HelpExample_FindAndQuery()
    {
        CreateEquipment();
        // %find("blue",Potions) returns the record numbers of the matching records.
        Assert.Equal("3eq|4eq", EvalText("%find(\"blue\",Potions)"));
        Assert.Equal("1eq", EvalText("%find(2,Weapons,Dam)"));
        Assert.Equal("2eq|1eq", EvalText("%find(sword,Weapons,1)"));
        Assert.Equal("5eq|2eq", EvalText("%query(((&Hit>0)&&(&Dam>2)),Weapons)"));
        // "#FORALL %find(Blue,Potions) {#SHOW &Name} will display the Name field of each blue potion."
        Assert.Equal(["blue", "light blue"], Shown("#FORALL %find(Blue,Potions) {#SHOW &Name}"));
        // #FIND blue Potions: displays the matching records and filters the view until #DBRESET.
        Host.EchoLines.Clear();
        Run("#FIND blue Potions");
        Assert.Equal(["Num  Name        Spell", "3eq  blue        Heal", "4eq  light blue  Cure"], Host.Echoes);
        Run("#FIND light Potions Name 1");
        Assert.Equal("1", EvalText("%numrec(Potions)"));
        Run("#DBRESET Potions");
        Assert.Equal("2", EvalText("%numrec(Potions)"));
        // #QUERY (&Level=@Level): variables are expanded for each record.
        Run("#VAR Level 3;#VIEW Weapons;#QUERY (&Hit=@Level) \"\" 1");
        Assert.Equal("1", EvalText("%numrec()"));
        Run("#QUERY \"((&Hit>0) && (&Dam > 2))\" Weapons 1");
        Assert.Equal("2", EvalText("%numrec(Weapons)"));
        Run("#DBRESET");
        Assert.Equal("3", EvalText("%numrec()"));
        Assert.Equal("axe", EvalText("&Name"));
        Assert.Equal("2eq|1eq", EvalText("%query(%pos(sword,&Name))"));
        AssertNoErrors();
    }

    [Fact]
    public void ColumnFunctions()
    {
        CreateEquipment();
        Assert.Equal("4", EvalText("%sum(Hit)"));
        Assert.Equal("4", EvalText("%sum(Hit,Weapons)"));
        Assert.Equal("133", EvalText("%average(Hit,Weapons)"));
        Assert.Equal("153", EvalText("%stdev(Hit,Weapons)"));
        Assert.Equal("3", EvalText("%count(Hit)"));
        Assert.Equal("2", EvalText("%count(Spell)"));
        Assert.Equal("axe|long sword|short sword", EvalText("%dblist(Name,Weapons)"));
        Assert.Equal("4", EvalText("%dbmax(Dam,Weapons)"));
        Assert.Equal("axe", EvalText("&Name"));
        Assert.Equal("0", EvalText("%dbmin(Hit,Weapons)"));
        Assert.Equal("short sword", EvalText("&Name"));
        // %sum of a string list still works.
        Assert.Equal("6", EvalText("%sum(\"1|2|3\")"));
        Run("#VAR nums {4|5}");
        Assert.Equal("9", EvalText("%sum(@nums)"));
        AssertNoErrors();
    }

    [Fact]
    public void SaveCloseAndReload()
    {
        CreateEquipment();
        Run("#DBCLOSE eq");
        Assert.True(File.Exists(Path.Combine(_dir, "equip.db")));
        Assert.Equal("@1.Name", EvalText("{@1.Name}"));
        // #DBLOAD eq finds equip.db by its first two characters.
        Run("#DBLOAD eq");
        Assert.Equal("5", EvalText("%numrec()"));
        Assert.Equal("2", EvalText("%numrec(Potions)"));
        Assert.Equal("light blue", EvalText("%viewrec(1,Potions).Name"));
        // Changes are discarded by #DBCLOSE eq 1.
        Run("1.Name = changed;#DBCLOSE eq 1;#DBLOAD equip");
        Assert.Equal("short sword", EvalText("@1.Name"));
        // #DBSAVE neweq: the new file name is the new name of the database.
        Run("#DBSAVE neweq");
        Assert.True(File.Exists(Path.Combine(_dir, "neweq.db")));
        Assert.Equal("short sword", EvalText("@1ne.Name"));
        Assert.Equal("1ne", EvalText("@1.Num"));
        Run("#DBSAVE");
        AssertNoErrors();
    }

    [Fact]
    public void ViewsArePersisted()
    {
        CreateEquipment();
        Run("#VIEW Best {-Hit|Name|Hit+Dam} {Name|Hit|Dam} 1 {&Kind=\"Weapon\"}");
        AssertNoErrors();
        Run("#DBCLOSE eq");

        // The sort keys and columns are stored as JSON string arrays (the file format).
        using (var con = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(_dir, "equip.db")};Pooling=False"))
        {
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "SELECT sort, columns, pivot FROM views WHERE name = 'Best'";
            using var r = cmd.ExecuteReader();
            Assert.True(r.Read());
            Assert.Equal("[\"-Hit\",\"Name\",\"Hit\\u002BDam\"]", r.GetString(0));
            Assert.Equal("[\"Name\",\"Hit\",\"Dam\"]", r.GetString(1));
            Assert.Equal(1, r.GetInt64(2));
        }

        Run("#DBLOAD equip");
        var view = ScriptServices.For(Engine).Database.FindOpen("equip")!.FindView("Best")!;
        Assert.Equal([new ViewSortKey("Hit", null, true), new ViewSortKey("Name", null, false), new ViewSortKey(null, "Hit+Dam", true)], view.Sort);
        Assert.Equal(["Name", "Hit", "Dam"], view.Columns);
        Assert.True(view.Pivot);
        Assert.Equal("&Kind=\"Weapon\"", view.Filter);
        Assert.Equal("long sword", EvalText("%viewrec(0,Best).Name")); // highest Hit first
        AssertNoErrors();
    }

    [Fact]
    public void SeveralDatabases()
    {
        CreateEquipment();
        Run("#DBLOAD monsters;#NEW \"\" Name orc Hit 7");
        Assert.Equal("orc", EvalText("@1.Name"));
        Assert.Equal("short sword", EvalText("@1eq.Name"));
        Assert.Equal("orc", EvalText("@1mo.Name"));
        Assert.Equal("7", EvalText("%sum(Hit)"));
        Assert.Equal("4", EvalText("%sum(Hit,\"Weapons|eq\")"));
        Assert.Equal("3eq|4eq", EvalText("%find(blue,\"Potions|eq\")"));
        Run("#DBLOAD eq");
        Assert.Equal("short sword", EvalText("@1.Name"));
        AssertNoErrors();
    }

    [Fact]
    public void OnlineAndOffline()
    {
        CreateEquipment();
        Run("#DBOFFLINE;#NEW Potions Name red;#DBONLINE");
        Assert.Equal("3", EvalText("%numrec(Potions)"));
        AssertNoErrors();
    }

    [Fact]
    public void Errors()
    {
        Run("#DBGET 1");
        Assert.Contains(Host.Errors, e => e.Contains("no database is open"));
        Host.Errors.Clear();
        Run("#DBLOAD ../outside");
        Assert.Contains(Host.Errors, e => e.Contains("outside the data directory"));
        Host.Errors.Clear();
        CreateEquipment();
        Run("99.Hit = 1");
        Assert.Contains(Host.Errors, e => e.Contains("99eq does not exist"));
        Host.Errors.Clear();
        Run("#NEW Armor Name helm");
        Assert.Contains(Host.Errors, e => e.Contains("view \"Armor\" not found"));
        Assert.Equal("helm", EvalText("&Name"));
    }

    [Fact]
    public void FindWithoutArgumentsIsTheMapperForm()
    {
        // The mapper's Find (see MapperEditingTests); without a map there is nothing to search.
        Run("#FIND");
        Assert.Contains(Host.Errors, e => e.Contains("no map is loaded"));
    }

    [Fact]
    public void AmpersandTextWithADatabase()
    {
        CreateEquipment();
        // A name that is not a field of the current database stays text.
        Run("#SHOW R&D &Name");
        Assert.Equal(["R&D axe"], Host.Shown.TakeLast(1).ToList());
    }
}
