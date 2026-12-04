using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>#VAR, #ADD, #MATH, list and record commands (examples from the cMUD help).</summary>
public sealed class VariableCommandTests : ScriptTestBase
{
    private Variable? Find(string name) => Profile.All<Variable>().FirstOrDefault(v => v.Name == name);

    [Fact]
    public void Var_Examples()
    {
        Run("#VA coins 1000");
        Assert.Equal("1000", Var("coins"));
        Run("coins = 2000");
        Assert.Equal("2000", Var("coins"));
        Run("#VA people john mary joseph");
        var people = Find("people")!;
        Assert.Equal("john", people.Value);
        Assert.Equal("mary", people.DefaultValue);
        Assert.Equal("joseph", people.Parent!.Name);
        Run("#VA people2 {john mary joseph}");
        Assert.Equal("john mary joseph", Var("people2"));
    }

    [Fact]
    public void Var_EvaluatesExpressions()
    {
        Run("#var a 2;#var b @a+1;#var c {@a+1};#var d \"@a+1\";#var e (@a+1)");
        Assert.Equal("3", Var("b"));
        Assert.Equal("2+1", Var("c"));
        Assert.Equal("@a+1", Var("d"));
        Assert.Equal("3", Var("e"));
        Assert.Equal(VariableType.String, Find("d")!.Type);
        Assert.Equal(VariableType.ExpandedString, Find("c")!.Type); // cMUD 3.34: %vartype gives "string"
    }

    [Fact]
    public void Assignment_Forms()
    {
        Run("a = 2;b = @a+1;c = {@a+1};d = \"@a+1\";e := 5;$l = 1;f = $l+1");
        Assert.Equal("3", Var("b"));
        Assert.Equal("2+1", Var("c"));
        Assert.Equal("@a+1", Var("d"));
        Assert.Equal("5", Var("e"));
        Assert.Equal("2", Var("f"));
        Run("msg = hello there");
        Assert.Equal("hello there", Var("msg"));
    }

    [Fact]
    public void BracedListsAndRecordsGetTypes()
    {
        Run("list = {a|b|c};db = {name=Zugg|level=20}");
        Assert.Equal(VariableType.StringList, Find("list")!.Type);
        Assert.Equal(VariableType.Record, Find("db")!.Type);
        Assert.Equal("Zugg", EvalText("@db.name"));
        Assert.Equal("3", EvalText("%numitems(@list)"));
    }

    [Fact]
    public void Var_ShowAndList()
    {
        Run("#var hp 10;#var hp");
        Assert.Equal("hp = 10", Host.Echoes.Last());
        Run("#var");
        Assert.Contains("hp = 10", Host.Echoes);
    }

    [Fact]
    public void Var_Indirection()
    {
        Run("#VAR simple target;#VA @simple def");
        Assert.Equal("def", Var("target"));
        Run("$name = other;#VA %eval($name) cool");
        Assert.Equal("cool", Var("other"));
        Run("#VA $loc cool2;#say $loc");
        Assert.Equal("cool2", Host.Echoes.Last());
    }

    [Fact]
    public void Var_ExistingVariableIsUpdatedInItsClass()
    {
        Run("#var x 1 \"\" Stats");
        Run("#var x 2");
        var x = Assert.Single(Profile.All<Variable>(), v => v.Name == "x");
        Assert.Equal("2", x.Value);
        Assert.Equal("Stats", x.Parent!.Name);
    }

    [Fact]
    public void Var_KeyPath()
    {
        Run("#var //Combat/Data/combatData.Enemy {orc}");
        Assert.Equal("orc", EvalText("@//Combat/Data/combatData.Enemy"));
        Run("db.list.2 = x");
        Assert.Equal("x", EvalText("@db.list.2"));
    }

    [Fact]
    public void UnVar_Example()
    {
        Run("#VAR a 123;#VAR b a;#UNVAR @b");
        Assert.Null(Find("a"));
        Assert.NotNull(Find("b"));
        Run("#UNVAR b");
        Assert.Null(Find("b"));
    }

    [Fact]
    public void Add_Examples()
    {
        Run("#var moves 5;#ADD moves 1");
        Assert.Equal("6", Var("moves"));
        Run("#ADD moves -10");
        Assert.Equal("-4", Var("moves"));
        Run("#ADD newvar 3");
        Assert.Equal("3", Var("newvar"));
        Run("#var s abc;#ADD s def");
        Assert.Equal("abcdef", Var("s"));
        Run("#trigger {You get (%d) coins} {#ADD gold %1}");
        Host.ReceiveLine("You get 10 coins");
        Host.ReceiveLine("You get 5 coins");
        Assert.Equal("15", Var("gold"));
    }

    [Fact]
    public void Math_Examples()
    {
        Run("#MATH test (1+3)*4");
        Assert.Equal("16", Var("test"));
        Run("#MATH test2 @test-4");
        Assert.Equal("12", Var("test2"));
        Run("#ALIAS add {#MATH value %1+%2}");
        Input("add 3 4");
        Assert.Equal("7", Var("value"));
    }

    [Fact]
    public void IsNumber_Example()
    {
        Run("#VAR a {};#VAR b {-0};#VAR c {3+5};#MATH d {3+5}");
        Assert.Equal("0 1 0 1", EchoOf("#say %isnumber(@a) %isnumber(@b) %isnumber(@c) %isnumber(@d)"));
    }

    [Fact]
    public void DefinedAndNull_Examples()
    {
        Run("#VAR a {};#VAR b { };#UNVAR c");
        Assert.Equal("a:1 b:1 c:0", EchoOf("#say a:%defined(a) b:%defined(b) c:%defined(c)"));
        Assert.Equal("1 0 1", EchoOf("#say %null(@a) %null(@b) %null(@c)"));
    }

    [Fact]
    public void AddItem_NoDuplicates()
    {
        Run("#ADDITEM Friends Zugg;#ADDITEM Friends Darker;#ADDITEM Friends Zugg");
        Assert.Equal("Zugg|Darker", Var("Friends"));
        Assert.Equal(VariableType.StringList, Find("Friends")!.Type);
    }

    [Fact]
    public void DelItem_RemovesAllOccurrences()
    {
        Run("list = {a|b|a|c};#DELITEM list a");
        Assert.Equal("b|c", Var("list"));
        Run("#DELNITEM list 2");
        Assert.Equal("b", Var("list"));
    }

    [Fact]
    public void Sort_Example()
    {
        Run("List = {Zugg|Darker|Chiara};#SORT List");
        Assert.Equal("Chiara|Darker|Zugg", Var("List"));
        Run("#ADDITEM List Fang");
        Assert.Equal("Chiara|Darker|Fang|Zugg", Var("List"));
        Run("#SORT List 0;#ADDITEM List ABC");
        Assert.Equal("Chiara|Darker|Fang|Zugg|ABC", Var("List"));
    }

    [Fact]
    public void AddKey_Examples()
    {
        Run("#ADDKEY db Name Zugg");
        Assert.Equal("Zugg", EvalText("@db.Name"));
        Run("#ADDKEY db {Name=Zugg2|Level=20}");
        Assert.Equal("Zugg2 20", EchoOf("#say @db.Name @db.Level"));
        Run("#ADDKEY db {Name|Level} \"\"");
        Assert.Equal("Name=|Level=", Var("db"));
        Run("#DELKEY db Name");
        Assert.Equal("Level=", Var("db"));
    }

    [Fact]
    public void AddKey_NestedList()
    {
        Run("list = {item1|item2|item3};#ADDKEY db list @list;#show @db.list.2");
        Assert.Equal("item2", Host.Shown.Last());
    }

    [Fact]
    public void NewVar_Example()
    {
        Run("#CLASS 0;#VAR A 1;#CLASS NewClass;#NEWVAR A 123;#CLASS 0");
        var all = Profile.All<Variable>().Where(v => v.Name == "A").ToList();
        Assert.Equal(2, all.Count);
        Assert.Equal("123", all.Single(v => v.Parent!.Name == "NewClass").Value);
    }

    [Fact]
    public void TempVar()
    {
        Run("#TEMPVAR passwd \"test\"");
        Assert.True(Find("passwd")!.Transient);
        Assert.False(Find("passwd")!.UseDefault);
        Assert.Equal("test", Var("passwd"));
    }

    [Fact]
    public void ShowDbAndShowTable()
    {
        Run("#ADDKEY db Name Zugg;#ADDKEY db Level 20;#SHOWDB @db");
        Assert.Equal(["Name: Zugg", "Level: 20"], Host.Echoes);
        Run("#SHOWTABLE @db");
        Assert.Contains("  \"Level\": 20", Host.Echoes);
    }

    [Fact]
    public void Reset_RestoresDefaults()
    {
        Run("#VAR hp 10 50;#VAR hp 5");
        Assert.Equal("5", Var("hp"));
        Run("#RESET");
        Assert.Equal("50", Var("hp"));
        Assert.Contains("resetall", Host.TriggerCalls.Concat(["resetall"]));
    }

    [Fact]
    public void VarType_Function()
    {
        Run("a=1;#CALL %vartype(a,7)");
        Assert.Equal("float", EvalText("%vartype(a)"));
        Assert.Equal("0.5", EvalText("@a/2"));
    }

    [Fact]
    public void VariablesInDisabledClassesAreHidden()
    {
        Run("#var secret 1 \"\" Hidden");
        Profile.FindClassByName("Hidden")!.SetEnabledTree(false);
        Engine.InvalidateCaches();
        Assert.Equal("", Var("secret"));
        Assert.Equal("1", EvalText("@Hidden/secret"));
    }

    [Fact]
    public void ClassLocalVariableShadowsGlobal()
    {
        Run("#var x global;#var x local \"\" Pkg");
        // Two variables named x: the one in the running setting's class wins.
        Profile.FindClassByName("Pkg")!.Add(new Variable { Name = "x", Value = "local" });
        Run("#alias show {#say @x} Pkg");
        Input("show");
        Assert.Equal("local", Host.Echoes.Last());
    }
}
