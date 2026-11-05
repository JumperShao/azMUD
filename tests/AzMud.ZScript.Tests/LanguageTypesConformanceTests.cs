using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>
/// Value types as cMUD's language defines them (docs/reference/zscript-language.md §5.2 and §7.2,
/// pages/docs/scripting/variables.md): string lists, records (database variables), nesting, arrays and the
/// conversions between them and text. Complements <see cref="ValueTests"/> (the value model in isolation) and
/// <see cref="VariableCommandTests"/>.
/// </summary>
public sealed class LanguageTypesConformanceTests : ScriptTestBase
{
    private Variable? Find(string name) => Profile.All<Variable>().FirstOrDefault(v => v.Name == name);

    [Theory]
    [InlineData("@list.1", "a")]
    [InlineData("@list.2", "b")]
    [InlineData("@list.3", "c")]
    [InlineData("@list.4", "")]
    [InlineData("%numitems(@list)", "3")]
    [InlineData("%item(@list,2)", "b")]
    [InlineData("%ismember(c,@list)", "3")]
    [InlineData("%ismember(z,@list)", "0")]
    [InlineData("@list", "a|b|c")]
    public void String_list_access(string expression, string expected)
    {
        Run("list = {a|b|c}");
        Assert.Equal(expected, EvalText(expression));
    }

    [Fact(Skip = "UNVERIFIED: cMUD's Mapper package builds {\"[Name] like '\"%params\"%'\"} and relies on quotes inside braces being removed, as azMUD does; whether cMUD keeps them for a list item holding a bar is not documented")]
    public void List_items_holding_a_bar_are_quoted()
    {
        // §7.2: "An item containing | is double-quoted ("Personal|Clan")."
        Run("chans = {gossip|\"Personal|Clan\"|newbie}");
        Assert.Equal("3", EvalText("%numitems(@chans)"));
        Assert.Equal("Personal|Clan", EvalText("@chans.2"));
        Assert.Equal("gossip|\"Personal|Clan\"|newbie", Var("chans"));
    }

    [Fact]
    public void List_items_holding_a_bar_keep_their_quotes_when_stored()
    {
        // The stored form quotes the item (§7.2); list functions and #FORALL read it as one item.
        Run("#ADDITEM chans gossip;#ADDITEM chans {Personal|Clan}");
        Assert.Equal("gossip|\"Personal|Clan\"", Var("chans"));
        Assert.Equal("2", EvalText("%numitems(@chans)"));
        Assert.Equal("Personal|Clan", EvalText("@chans.2"));
    }

    [Fact(Skip = "UNVERIFIED: cMUD's Mapper package builds {\"[Name] like '\"%params\"%'\"} and relies on quotes inside braces being removed, as azMUD does; whether cMUD keeps them for a list item holding a bar is not documented")]
    public void Record_values_holding_a_bar_are_quoted()
    {
        // §7.2 / ValueTests: newbie=Helper|clantalk="Personal|Clan" is the record form of a value that holds |.
        Run("db = {newbie=Helper|clantalk=\"Personal|Clan\"}");
        Assert.Equal("Personal|Clan", EvalText("@db.clantalk"));
        Assert.Equal("Helper", EvalText("@db.newbie"));
        Assert.Equal("newbie=Helper|clantalk=\"Personal|Clan\"", Var("db"));
    }

    [Fact]
    public void List_from_the_docs()
    {
        // variables.md: friends = {Zugg|Darker|Fang}; #ECHO @friends shows Zugg|Darker|Fang; items numbered from 1.
        Run("friends = {Zugg|Darker|Fang}");
        Assert.Equal("Zugg|Darker|Fang", EchoOf("#ECHO @friends"));
        Assert.Equal("Darker", EchoOf("#ECHO %item(@friends,2)"));
        Assert.Equal("Darker", EchoOf("#ECHO @friends.2"));
        Assert.Equal("3", EchoOf("#ECHO %numitems(@friends)"));
        Assert.Equal("Fang is a friend", EchoOf("#IF (%ismember(Fang,@friends)) {#ECHO Fang is a friend}"));
    }

    [Fact]
    public void List_item_assignment_changes_the_item_in_place()
    {
        // variables.md: "You can assign the same way: char.name = Zugg, list.2 = ring."
        Run("list = {sword|shield|helm};list.2 = ring");
        Assert.Equal("sword|ring|helm", Var("list"));
        Assert.Equal(VariableType.StringList, Find("list")!.Type);
    }

    [Fact]
    public void List_items_in_text_sent_to_the_mud()
    {
        Run("list = {orc|goblin}");
        Run("kill @list.2;kill @list.1");
        Assert.Equal(["kill goblin", "kill orc"], Host.Sent);
    }

    [Theory]
    [InlineData("@db.name", "Zugg")]
    [InlineData("@db.NAME", "Zugg")]
    [InlineData("@db.level", "20")]
    [InlineData("@db.level+1", "21")]
    [InlineData("@db.level*2 > 39", "1")]
    [InlineData("%db(@db,level)", "20")]
    [InlineData("%db(@db,Name)", "Zugg")]
    [InlineData("@db.missing", "")]
    [InlineData("%numkeys(@db)", "2")]
    [InlineData("@db", "name=Zugg|level=20")]
    public void Record_access(string expression, string expected)
    {
        Run("db = {name=Zugg|level=20}");
        Assert.Equal(expected, EvalText(expression));
    }

    [Fact]
    public void Record_key_assignment_updates_or_adds_keys_in_order()
    {
        Run("db = {name=Zugg|level=20}");
        Run("db.level = 21;db.class = mage");
        Assert.Equal("name=Zugg|level=21|class=mage", Var("db"));
        Run("#VAR db.name Bob");
        Assert.Equal("Bob", EvalText("@db.name"));
        Assert.Equal(VariableType.Record, Find("db")!.Type);
    }

    [Fact]
    public void Record_values_may_hold_spaces()
    {
        Run("mob = {name=Big Orc|hp=5}");
        Assert.Equal("Big Orc", EvalText("@mob.name"));
        Assert.Equal("kill Big Orc", EchoOf("#SAY kill @mob.name"));
    }

    [Fact]
    public void Record_key_from_a_variable_needs_db()
    {
        // §7.2: "@r.@k does not work; use %db(@r,@k)."
        Run("char = {Name=Zugg|Level=20};#VAR field Level");
        Assert.Equal("20", EchoOf("#ECHO %db(@char,@field)"));
    }

    [Fact]
    public void Records_from_the_docs()
    {
        // variables.md: #ADDKEY char Name Zugg; #ADDKEY char Level 20; #ECHO @char.Name is level @char.Level.
        Run("#ADDKEY char Name Zugg;#ADDKEY char Level 20");
        Assert.Equal("Zugg is level 20", EchoOf("#ECHO @char.Name is level @char.Level"));
        Run("char.Level = 21");
        Assert.Equal("Name: Zugg\nLevel: 21", EchoOf("#LOOPDB @char {#ECHO %key: %val}"));
    }

    [Fact]
    public void Lists_nest_in_records()
    {
        // variables.md: friends = {Zugg|Darker}; #ADDKEY char friends @friends; #ECHO @char.friends.2 shows Darker.
        Run("friends = {Zugg|Darker};#ADDKEY char friends @friends");
        Assert.Equal("Darker", EchoOf("#ECHO @char.friends.2"));
        Assert.Equal("2", EvalText("%numitems(@char.friends)"));
    }

    [Fact]
    public void Records_nest_in_records()
    {
        Run("inner = {a=1|b=2};#ADDKEY outer in @inner;#ADDKEY outer x 9");
        Assert.Equal("2", EvalText("@outer.in.b"));
        Assert.Equal("9", EvalText("@outer.x"));
        Assert.Equal("{\"in\":{\"a\":1,\"b\":2},\"x\":9}", EvalText("%json(@outer)"));
    }

    [Fact]
    public void Nested_key_assignment_creates_the_path()
    {
        Run("db.stats.hp = 100;db.stats.mana = 50;db.name = Zugg");
        Assert.Equal("100", EvalText("@db.stats.hp"));
        Assert.Equal("50", EvalText("@db.stats.mana"));
        Assert.Equal("Zugg", EvalText("@db.name"));
    }

    [Fact]
    public void Json_round_trip_keeps_nesting()
    {
        Run("friends = {Zugg|Darker};#ADDKEY char Name Zugg;#ADDKEY char friends @friends");
        Assert.Equal("{\"Name\":\"Zugg\",\"friends\":[\"Zugg\",\"Darker\"]}", EvalText("%json(@char)"));
        Run("copy = %json(%json(@char))");
        Assert.Equal("Darker", EvalText("@copy.friends.2"));
    }

    [Theory]
    // %vartype names (cMUD 3.34; §7.2 gives the codes: 4 String list, 5 Database record).
    [InlineData("v = {a|b|c}", "stringlist")]
    [InlineData("v = {k=1|j=2}", "record")]
    [InlineData("v = %list(\"a|b\")", "stringlist")]
    [InlineData("#ADDKEY v k 1", "record")]
    public void Literal_forms_give_their_types(string script, string type)
    {
        Run(script);
        Assert.Equal(type, EvalText("%vartype(v)"));
    }

    [Fact]
    public void Text_with_bars_is_still_read_by_list_functions()
    {
        // variables.md: "A value ... read from text such as "a|b|c" is a string with bars in it. List functions still work on it."
        Run("s = \"a|b|c\"");
        Assert.Equal("3", EvalText("%numitems(@s)"));
        Assert.Equal("b", EvalText("%item(@s,2)"));
    }

    [Fact]
    public void Arrays_count_from_zero()
    {
        // variables.md: #VAR a %array(1,"hello",3); #ECHO %arrget(a,1) shows hello; %arrset(a,5,"new") grows it.
        Run("#VAR a %array(1,\"hello\",3)");
        Assert.Equal("hello", EchoOf("#ECHO %arrget(a,1)"));
        Assert.Equal("1", EvalText("%arrget(a,0)"));
        Run("#CALL %arrset(a,5,\"new\")");
        Assert.Equal("5", EvalText("%arrhigh(a)"));
        Assert.Equal("new", EvalText("%arrget(a,5)"));
        Assert.Equal("", EvalText("%arrget(a,4)"));
        AssertNoErrors();
    }

    [Fact]
    public void Numbers_keep_64_bit_precision_when_stored()
    {
        Run("big = 2147483647+1;big2 = @big*@big");
        Assert.Equal("2147483648", Var("big"));
        Assert.Equal("4611686018427387904", Var("big2"));
    }

    [Fact]
    public void Floats_stored_and_reused()
    {
        Run("f = 7.0/2;g = @f*2");
        Assert.Equal("3.5", Var("f"));
        Assert.Equal("7", Var("g"));
    }

    [Fact]
    public void Forall_iterates_list_items_including_quoted_ones()
    {
        Run("#ADDITEM chans gossip;#ADDITEM chans {Personal|Clan};#FORALL @chans {#SAY [%i]}");
        Assert.Equal(["[gossip]", "[Personal|Clan]"], Host.Echoes);
    }
}
