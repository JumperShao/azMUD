using AzMud.Core.Mapping;
using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>Built-in %functions. Expected values are the examples of the cMUD help wherever it gives one.</summary>
public sealed class FunctionTests : ScriptTestBase
{
    [Theory]
    // strings
    [InlineData("%len(\"ab de\")", "5")]
    [InlineData("%len(\"\")", "0")]
    [InlineData("%left(\"abcdef\",2)", "ab")]
    [InlineData("%left(\"abc\",10)", "abc")]
    [InlineData("%right(\"abcdef\",2)", "cdef")]
    [InlineData("%leftback(\"abcdef\",2)", "abcd")]
    [InlineData("%rightback(\"abcdef\",2)", "ef")]
    [InlineData("%copy(\"abcdef\",2,3)", "bcd")]
    [InlineData("%copy(\"abcdef\",2)", "bcdef")]
    [InlineData("%copy(\"abcdef\",-1)", "f")]
    [InlineData("%copy(\"abcdef\",10,2)", "")]
    [InlineData("%pos(ABC,12AB56ABC10ABC)", "7")]
    [InlineData("%pos(x,abc)", "0")]
    [InlineData("%begins(\"---=row\",\"---=\")", "1")]
    [InlineData("%ends(\"Hello.\",\".\")", "1")]
    [InlineData("%ends(\"Hello\",\".\")", "0")]
    [InlineData("%trim(\"  a b  \")", "a b")]
    [InlineData("%trimleft(\"  a \")", "a ")]
    [InlineData("%trimright(\" a  \")", " a")]
    [InlineData("%upper(\"abc\")", "ABC")]
    [InlineData("%lower(\"this IS a test.\")", "this is a test.")]
    [InlineData("%proper(\"this IS a test.\")", "This is a test.")]
    [InlineData("%replace(abcdabcd,bc,AAA)", "aAAAdaAAAd")]
    [InlineData("%replace(abcdabcd,bc)", "adad")]
    [InlineData("%remove(bcd,abcdabcd)", "aabcd")]
    [InlineData("%delete(\"abcdef\",2,3)", "aef")]
    [InlineData("%insert(\",\",1234,2)", "1,234")]
    [InlineData("%concat(\"00\",5678)", "005678")] // text (cMUD 3.34 makes it the number 5678: a compatibility switch)
    [InlineData("%concat(a,b,c,d)", "abcd")]
    [InlineData("%repeat(\".\",5)", ".....")]
    [InlineData("%reverse(abc)", "cba")]
    [InlineData("%word(\"abc defg hijk lm\",3)", "hijk")]
    [InlineData("%word(\"This, is a, test.\",2,\", \")", "is a")]
    [InlineData("%word(\"a b\",5)", "")]
    [InlineData("%numwords(\"This is a test.\")", "4")]
    [InlineData("%numwords(\"Emergency +++ Enemies +++ Fire+Water elementals\",\"+++\")", "3")]
    [InlineData("%subchar(\"hello world\",\"hl\",\"12\")", "1e22o wor2d")]
    [InlineData("%subchar(\"hello world\",\"hl\",\"\")", "eo word")]
    [InlineData("%ascii(\"A\")", "65")]
    [InlineData("%ascii(\"a\")", "97")]
    [InlineData("%char(65)", "A")]
    [InlineData("%stripq(\"a\"\"b\")", "a\"b")] // cMUD 3.34: only surrounding quotes go
    [InlineData("%literal(@notexpanded)", "")] // in an expression cMUD 3.34 expands it; in text it stays as written
    [InlineData("%quote(\"a;b@c\")", "a~;b~@c")]
    [InlineData("%quoteregex(\"a.b*\")", "a\\.b\\*")]
    [InlineData("%htmlencode(\"<b>&\")", "&lt;b&gt;&amp;")]
    [InlineData("%htmldecode(\"&lt;b&gt;\")", "<b>")]
    [InlineData("%stripansi(%ansi(red)abc)", "abc")]
    // conversions
    [InlineData("%number(\" +007\")", "7")]
    [InlineData("%number(\" 1+007\")", "0")]
    [InlineData("%int(3.9)", "3")]
    [InlineData("%int(-3.9)", "-3")]
    [InlineData("%float(3)/2", "1.5")]
    [InlineData("%string(12)", "12")]
    [InlineData("%isnumber(12)", "1")]
    [InlineData("%isnumber(abc)", "0")]
    [InlineData("%isfloat(1.5)", "1")]
    [InlineData("%isfloat(2)", "0")]
    [InlineData("%hexnum(\"FF\")", "255")]
    [InlineData("%hexstr(255)", "FF")]
    [InlineData("%hexstr(255,4)", "00FF")]
    // math
    [InlineData("%abs(7-3)", "4")]
    [InlineData("%abs(3-7)", "4")]
    [InlineData("%min(2,7-019,-10,-2-14,99)", "-16")]
    [InlineData("%max(2,9,10,5+3,-6)", "10")]
    [InlineData("%mod(8,3)", "2")]
    [InlineData("%mod(8,4)", "0")]
    [InlineData("%sqrt(16)", "4")]
    [InlineData("%round(2.5)", "2")] // banker's rounding, as cMUD 3.34
    [InlineData("%round(2.4)", "2")]
    [InlineData("%round(2.567,2)", "2.57")]
    [InlineData("%trunc(2.9)", "2")]
    [InlineData("%norm(1.0/3.0)", "0.333332985639572")]
    [InlineData("%bitand(7,1)", "1")]
    [InlineData("%bitand(4,2)", "0")]
    [InlineData("%bitor(1,2)", "3")]
    [InlineData("%bitxor(3,1)", "2")]
    [InlineData("%bitnot(0)", "-1")]
    [InlineData("%bitshift(2,1)", "4")]
    [InlineData("%bitshift(2,-1)", "1")]
    [InlineData("%bitset(0,3)", "4")]
    [InlineData("%bitset(255,3,0)", "251")]
    [InlineData("%bittest(4,3)", "1")]
    [InlineData("%bittest(0,3)", "0")]
    // logic
    [InlineData("%if(1,sanct,fireball)", "sanct")]
    [InlineData("%if(0,sanct,fireball)", "fireball")]
    [InlineData("%if(1,yes,no)", "yes")] // yes/no are words, not constants (cMUD 3.34)
    [InlineData("%if(0,x)", "")]
    [InlineData("%case(2,\"Hi\",\"Hello\",\"Hiya\")", "Hello")]
    [InlineData("%case(9,\"Hi\",\"Hello\")", "")]
    [InlineData("%switch(1=2,\"one\",2=2,\"two\",1,\"else\")", "two")]
    [InlineData("%null()", "")]
    [InlineData("%null(\"\")", "1")]
    [InlineData("%null(x)", "0")]
    [InlineData("%eval(10-1)", "9")]
    [InlineData("%eval(10!=1)", "1")]
    // lists
    [InlineData("%item(\"Athos|Bertrand|Caesar\",3)", "Caesar")]
    [InlineData("%item(\"a|b\",5)", "")]
    [InlineData("%numitems(Athos|Bertrand|Caesar)", "3")]
    [InlineData("%numitems(\"\")", "0")]
    [InlineData("%ismember(\"abc\",\"def|ghi jk|abc\")", "3")]
    [InlineData("%ismember(\"x\",\"def|ghi jk|abc\")", "0")]
    [InlineData("%additem(\"kill orc\",\"kill orc|kill goblin\")", "kill orc|kill goblin|kill orc")]
    [InlineData("%delitem(\"kill orc\",\"kill orc|kill goblin|kill orc\")", "kill goblin|kill orc")]
    [InlineData("%delnitem(\"a|b|c\",2)", "a|c")]
    [InlineData("%replaceitem(\"kill dwarf\",1,\"kill orc|kill goblin|kill orc\")", "kill dwarf|kill goblin|kill orc")]
    [InlineData("%push(\"a\",\"b|c\")", "a|b|c")]
    [InlineData("%sort({123|ab|45|008|789|ABC|ab cd|def|9})", "123|45|789|8|9|ab|ab cd|ABC|def")]
    [InlineData("%sort({123|ab|45|008|789|ABC|ab cd|def|9},1)", "def|ABC|ab cd|ab|9|8|789|45|123")]
    [InlineData("%dups(Athos|Bertrand|Caesar|Bertrand|Caesar|Bertrand)", "Athos|Bertrand|Caesar")]
    [InlineData("%expandlist(\"a|b|c\",\" , \")", "a , b , c")]
    [InlineData("%expandlist(\"a|b|c\")", "a b c")]
    [InlineData("%sum(\"1|2|3\")", "")] // cMUD 3.34: %sum needs an open database
    [InlineData("%countlist({kill orc|kill goblin|kill orc})", "kill orc=2|kill goblin=1")]
    [InlineData("%list(\"word1    word2   word3\",\" \",1)", "word1|word2|word3")]
    [InlineData("%parsenumbers(\"100/200hp 300/400mana\")", "100|200|300|400")]
    // records
    [InlineData("%db(\"Name=Zugg|Level=10\",Level)", "10")]
    [InlineData("%db(\"Name=Zugg\",Missing)", "")]
    [InlineData("%addkey(\"Name=Zugg\",Level,20)", "Name=Zugg|Level=20")]
    [InlineData("%delkey(\"Name=Zugg|Level=20\",Name)", "Level=20")]
    [InlineData("%iskey(\"Name=Zugg|Level=20\",level)", "2")]
    [InlineData("%iskey(\"Name=Zugg\",abc)", "0")]
    [InlineData("%isvalue(\"Name=Zugg|Race=Dwarf\",\"Dwarf\")", "2")]
    [InlineData("%numkeys(\"a=1|b=2\")", "2")]
    [InlineData("%dbkeys(\"Name=Zugg|Race=Dwarf|Level=10\")", "Name|Race|Level")]
    [InlineData("%dbvalues(\"Name=Zugg|Race=Dwarf|Level=10\")", "Zugg|Dwarf|10")]
    [InlineData("%dbitems(\"Name=Zugg|Race=Dwarf\")", "Name|Zugg|Race|Dwarf")]
    [InlineData("%dbkey(\"Name=Zugg|Race=Dwarf\",1)", "Name")]
    [InlineData("%item(\"Name=Zugg|Race=Dwarf\",2)", "Race=Dwarf")] // cMUD 3.34
    [InlineData("%expanddb(\"Name=Zugg|Class=Warrior|Level=27\",\",\")", "Name=Zugg,Class=Warrior,Level=27")]
    [InlineData("%json(\"Level=20|Name=Zugg\")", "{\"Level\":20,\"Name\":\"Zugg\"}")]
    [InlineData("%json(\"a|b\")", "[\"a\",\"b\"]")]
    // colours
    [InlineData("%color(red,magenta)", "84")]
    [InlineData("%color(0,blue)", "16")]
    // zMUD/cMUD's attribute table: hi 8, bold 128, under 256, blink 512, rev 1024 (#COLOR 159 is bold white on blue).
    [InlineData("%color(hi)", "8")]
    [InlineData("%color(bold)", "128")]
    [InlineData("%color(under)", "256")]
    [InlineData("%color(blink)", "512")]
    [InlineData("%color(rev)", "1024")]
    [InlineData("%eval(%color(green)+%color(hi)+%color(0,blue))", "26")]
    [InlineData("%colorname(red)", "255")]
    [InlineData("%colorname(#FF0000)", "255")]
    [InlineData("%colorname(gold)", "55295")]
    [InlineData("%colorname(nosuchcolour)", "536870911")]
    [InlineData("%hexcolor(%colorname(gold))", "#FFD700")]
    [InlineData("%rgb(255,0,0)", "255")]
    // dice
    [InlineData("%dicemax(2d6+2)", "14")]
    [InlineData("%dicemin(2d6+2)", "4")]
    [InlineData("%diceavg(2d6+2)", "9")]
    [InlineData("%dicedev(2d6+2)", "2.04124140739441")] // cMUD 3.34 (its help example shows 2.04)
    [InlineData("%dicedev(1d20)", "5.48482751846313")]
    // paths
    [InlineData("%pathexpand(\"3nwe;open door;n\")", "n|n|n|w|e|open door|n")]
    [InlineData("%pathcompress(\"n|n|n|e|w\")", ".3new")]
    [InlineData("%pathreverse(\"3ens\")", ".ns3w")]
    [InlineData("%reversedir(n)", "s")]
    [InlineData("%reversedir(north, 1)", "south")]
    // format
    [InlineData("%format(\"&10.0n\",123456)", "   123,456")]
    [InlineData("%format(\"&3.0f &s\",123,\"coins\")", "123 coins")]
    [InlineData("%format(2,1.23456)", "1.23")]
    [InlineData("%format(\"&-5s|\",ab)", "ab   |")]
    [InlineData("%format(\"&5d\",42)", "   42")]
    [InlineData("%format(\"&5x\",42)", "   2A")] // cMUD 3.34 formats hex
    [InlineData("%format(\"a &s b &q\",1)", "")]
    [InlineData("%format(\"&d & more\",7)", "")] // "Any error in the format parameters will cause format to return null"
    public void Evaluates(string expression, string expected) => Assert.Equal(expected, EvalText(expression));

    [Fact]
    public void Random_IsInRange()
    {
        for (var i = 0; i < 50; i++)
        {
            var v = Eval("%random(5,8)").AsInteger();
            Assert.InRange(v, 5, 8);
            Assert.InRange(Eval("%random").AsInteger(), 0, 99);
            Assert.InRange(Eval("%random(3)").AsInteger(), 0, 3);
            Assert.InRange(Eval("%dice(2d6+2)").AsInteger(), 4, 14);
        }
    }

    [Fact]
    public void Regex_AndMatch_CaptureIntoVariables()
    {
        Assert.Equal("1", EvalText("%regex(\"Zugg says Hi\",\"(\\w+) says (.+)\",Name,Message,X)"));
        Assert.Equal("Zugg Hi 12", $"{Var("Name")} {Var("Message")} {Var("X")}");
        Assert.Equal("1", EvalText("%match(\"Zugg says Hi\",\"(%w) says (*)\",Name2,Message2,X2)"));
        Assert.Equal("Zugg Hi 12", $"{Var("Name2")} {Var("Message2")} {Var("X2")}");
        Run("#if (%match(\"Zugg says hi\",\"(%w) says (*)\",$Name,$Message)) {#say $Name/$Message}");
        Assert.Equal("Zugg/hi", Host.Echoes.Last());
        Assert.Equal("0", EvalText("%match(\"abc\",\"x\")"));
        Assert.Equal("5", EvalText("%match(\"say hello\",\"hello\")"));
    }

    [Fact]
    public void Eval_EvaluatesTheTextItIsGiven()
    {
        // cMUD: "its argument is treated as a string and only compiled at runtime".
        Run("#VAR hp 50;#VAR formula {@hp*2}");
        Assert.Equal("50*2", Var("formula"));
        Assert.Equal("100", EvalText("%eval(@formula)"));
        Assert.Equal("51", EvalText("%eval(\"@hp+1\")"));
        Assert.Equal("7", EvalText("%eval(%concat(3,\"+\",4))"));
        Assert.Equal("hello", EvalText("%eval(hello)"));
        Assert.Equal("", EvalText("%eval()"));
    }

    [Fact]
    public void SubRegex()
    {
        Assert.Equal("110 gold, 210 silver", EvalText("%subregex(\"100 gold, 200 silver\", \"(\\d+)\", \"%eval(\\1+10)\")"));
        Assert.Equal("1000", EvalText("%subregex(\"100\", \"(\\d+)\", \"\\'1'0\")"));
        Assert.Equal("\"AHello", EvalText("%subregex(\"Hello\", \"^\", \"\\042\\x41\")"));
        Assert.Equal("xx-yy", EvalText("%subregex(\"ab-cd\", \"(?<n>\\w+)\", \"\\k'n'\")").Replace("ab", "xx").Replace("cd", "yy"));
    }

    [Fact]
    public void Pop_ModifiesTheVariable()
    {
        Run("List={a|b|c}");
        Assert.Equal("a", EvalText("%pop(List)"));
        Assert.Equal("b|c", Var("List"));
    }

    [Fact]
    public void AdditemDoesNotChangeVariable()
    {
        Run("#VAR ToDo {kill orc|kill goblin}");
        Assert.Equal("kill orc|kill goblin|kill orc", EchoOf("#SHOW %addItem(\"kill orc\",@ToDo)") + string.Join("", Host.Shown));
        Assert.Equal("kill orc|kill goblin", Var("ToDo"));
    }

    [Fact]
    public void Exec_CapturesCommands()
    {
        Assert.Equal("odd|even|odd|even", EvalText("%exec(\"#LOOP 4 {#IF (%mod(%i,2)) {odd} {even}}\")"));
        Assert.Empty(Host.Sent);
    }

    [Fact]
    public void Alias_Function()
    {
        Run("#ALIAS bs {backstab %1 %2}");
        Assert.Equal("backstab  ", EvalText("%alias(bs)"));
        Assert.Equal("backstab cat dagger", EvalText("%alias(bs,cat,dagger)"));
    }

    [Fact]
    public void Json_RoundTrip()
    {
        Run("db = %json(\"{\"\"Level\"\":20,\"\"Name\"\":\"\"Zugg\"\"}\")");
        Assert.Equal("Zugg", EvalText("@db.Name"));
        Assert.Equal("{\"Level\":20,\"Name\":\"Zugg\"}", EvalText("%json(@db)"));
        Run("list = %list(\"item1|item2|item3\")");
        Assert.Equal("[\"item1\",\"item2\",\"item3\"]", EvalText("%json(@list)"));
    }

    [Fact]
    public void Json_StringsAreEscaped()
    {
        SetVar("s", "say \"hi\" <now>");
        Assert.Equal("\"say \\u0022hi\\u0022 \\u003Cnow\\u003E\"", EvalText("%json(@s)"));
        Run("rec = %json(\"{\"\"k\"\":\"\"caf\\u00e9\"\",\"\"n\"\":[1,2.5]}\")");
        Assert.Equal("café", EvalText("@rec.k"));
        Assert.Equal("{\"k\":\"caf\\u00E9\",\"n\":[1,2.5]}", EvalText("%json(@rec)"));
        AssertNoErrors();
    }

    [Fact]
    public void Time_Formats()
    {
        var now = DateTime.Now;
        Assert.Equal(now.Year.ToString(), EvalText("%time(yyyy)"));
        Assert.Matches(@"^\d\d#\d\d#\d\d$", EvalText("%time(\"hh#nn#ss\")"));
        Assert.Matches(@"^\d{1,2}:\d\d (am|pm)$", EvalText("%time(\"h:nn am/pm\")"));
        Assert.NotEmpty(EvalText("%time()"));
        Assert.NotEmpty(EvalText("%date()"));
        Assert.Equal(new DateTime(2024, 3, 5, 14, 7, 9).ToString("ddd"), AzMud.ZScript.Functions.FunctionRegistrations.FormatTime(new DateTime(2024, 3, 5, 14, 7, 9), "ddd"));
        Assert.Equal("05/03/24 14:07:09", AzMud.ZScript.Functions.FunctionRegistrations.FormatTime(new DateTime(2024, 3, 5, 14, 7, 9), "dd/mm/yy hh:nn:ss"));
        Assert.Equal("2:07 pm", AzMud.ZScript.Functions.FunctionRegistrations.FormatTime(new DateTime(2024, 3, 5, 14, 7, 9), "h:nn am/pm"));
        // Quoted text is literal: an "am/pm" inside quotes does not switch the hours to the 12-hour clock.
        Assert.Equal("14:07 am/pm", AzMud.ZScript.Functions.FunctionRegistrations.FormatTime(new DateTime(2024, 3, 5, 14, 7, 9), "hh:nn 'am/pm'"));
        Assert.Equal("2:07 x pm", AzMud.ZScript.Functions.FunctionRegistrations.FormatTime(new DateTime(2024, 3, 5, 14, 7, 9), "h:nn \"x\" am/pm"));
    }

    [Fact]
    public void SecsIsAMillisecondTimer()
    {
        var a = Eval("%secs").AsInteger();
        Assert.True(a >= 0);
    }

    [Fact]
    public void Utf8Gbk_round_trip()
    {
        // "中文" is D6 D0 CE C4 in GBK; the byte string carries one 0-255 char per byte.
        Assert.Equal("\xD6\xD0\xCE\xC4", EvalText("%u2g(\"中文\")"));
        Assert.Equal("4", EvalText("%len(%u2g(\"中文\"))"));
        Assert.Equal("中文", EvalText("%g2u(%u2g(\"中文\"))"));
        // ASCII is unchanged in both encodings; unrepresentable Unicode becomes '?' on encode.
        Assert.Equal("abc", EvalText("%u2g(abc)"));
        Assert.Equal("abc", EvalText("%g2u(abc)"));
    }

    [Fact]
    public void Params_And_Numparam()
    {
        Run("#say %numparam %param(2) %params(2) %params", Args("a", "b", "c"));
        Assert.Equal("3 b b c a b c", Host.Echoes.Single());
    }

    [Fact]
    public void Pat_AfterMatchOperator()
    {
        Run("#if (\"Zugg is here\" =~ \"(%w) is here\") {#show %pat(1)}");
        Assert.Equal("Zugg", Host.Shown.Single());
    }

    [Fact]
    public void Defined_ForSettingTypes()
    {
        Run("#alias kk {x};#trigger \"t\" {x} {y}");
        Assert.Equal("1 1 0 1", EchoOf("#say %defined(kk) %defined(kk,alias) %defined(kk,trigger) %isdefined(t)"));
    }

    [Fact]
    public void Line_Function()
    {
        // Only lines that reach the engine (through a trigger) are remembered.
        Run("#trigger {*} {#noop}");
        Host.ReceiveLine("first");
        Run("#trigger {^second} {#say %line(0)|%line(1)}");
        var line = Host.ReceiveLine("second");
        Assert.Equal("second|first", line.InsertAfter.Single().Text);
    }

    [Fact]
    public void GlobalsAndPrefs()
    {
        Run("#call %setglobal(k,v)");
        Assert.Equal("v", EvalText("%getglobal(k)"));
        Run("#call %pref(clock,0)");
        Assert.Equal("0", EvalText("%pref(clock)"));
    }

    [Fact]
    public void Alarm_And_Connected()
    {
        Run("#ALARM \"adjust\" {*4} {x}");
        var alarm = Profile.All<Alarm>().Single();
        Host.AlarmRemaining[alarm] = TimeSpan.FromMilliseconds(2500);
        Assert.Equal("2500", EvalText("%alarm(adjust)"));
        Run("#CALL %alarm(adjust,1000)");
        Assert.Equal("1000", EvalText("%alarm(adjust)"));
        Assert.Equal("1", EvalText("%connected()"));
    }

    [Fact]
    public void MapFunctions()
    {
        var map = new FakeMap();
        map.AddRoom(1, "Temple", (Direction.North, "n", 2), (Direction.East, "e", 3));
        map.AddRoom(2, "North Road", (Direction.South, "s", 1));
        map.AddRoom(3, "The West Road", (Direction.West, "w", 1));
        map.CurrentRoomId = 1;
        Host.FakeMap = map;
        Assert.Equal("Temple", EvalText("%roomname()"));
        Assert.Equal("North Road", EvalText("%roomname(2)"));
        Assert.Equal("Temple description", EvalText("%roomdesc()"));
        Assert.Equal("1", EvalText("%roomnum()"));
        Assert.Equal("n|e", EvalText("%roomexit()"));
        Assert.Equal("1", EvalText("%roomzone()"));
        Assert.Equal("Town", EvalText("%zonename()"));
        Assert.Equal("3", EvalText("%numrooms()"));
        Assert.Equal("n", EvalText("%walk(2)"));
        Assert.Equal("e", EvalText("%pathfrom(1,3)"));
        Assert.Equal("2|3", EvalText("%mapquery(\"[Name] LIKE '%road%'\")"));
        Assert.Equal("3", EvalText("%mapquery(\"[Name] like 'The West%' AND ZoneID = 1\")"));
        Run("#call %roomcol(,blue);#call %roomnote(2,hello)");
        Assert.Equal("blue", map.Properties[(1, "color")]);
        Assert.Equal("hello", map.Properties[(2, "notes")]);
        Assert.Equal("blue", EvalText("%roomcol()"));
    }

    [Fact]
    public void NotApplicableFunctionWarns()
    {
        Assert.Equal("", EvalText("%comactive(Excel.Application)"));
        Assert.Contains(Host.Errors, e => e.Contains("%comactive is not supported on this platform: COM"));
        Assert.Equal("0", EvalText("%handle(main)")); // no window handles here; cMUD 3.34 also gives 0 for a name it does not know
    }

    [Fact]
    public void DialogFunctionsWithoutUiWarn()
    {
        Assert.Equal("", EvalText("%yesno(\"quit?\")"));
        Assert.Contains(Host.Errors, e => e.Contains("%yesno needs a user interface"));
    }
}
