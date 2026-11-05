using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.ZScript.Tests;

/// <summary>Variable, parameter and function expansion in text (docs/reference/zscript-language.md §4).</summary>
public sealed class ExpansionTests : ScriptTestBase
{
    [Fact]
    public void Variables()
    {
        SetVar("hp", "100");
        Assert.Equal("hp:100", EchoOf("#say hp:@hp"));
        Assert.Equal("100 left", EchoOf("#say @hp left"));
        Assert.Equal("", EchoOf("#say @undefined"));
    }

    [Fact]
    public void UndefinedLocalsInTextAreKeptAsTyped()
    {
        Run("clan costs $text and $5.00");
        Assert.Equal("clan costs $text and $5.00", Host.Sent.Last());
        Run("#local $text;$text = hi;clan $text");
        Assert.Equal("clan hi", Host.Sent.Last());
    }

    [Fact]
    public void IndirectVariables()
    {
        Run("a = 123;b = a;#show @{@b}");
        Assert.Equal("123", Host.Shown.Last());
        Run("a1 = \"first element\";a2 = \"second element\";i = 2;#show @{a@i}");
        Assert.Equal("second element", Host.Shown.Last());
    }

    [Fact]
    public void RecordAndListMembers()
    {
        Run("db = {name=Zugg|level=20};list = {a|b|c}");
        Assert.Equal("Zugg 20 b", EchoOf("#say @db.name @db.level @list.2"));
        Assert.Equal("", EchoOf("#say @db.missing"));
        Run("$k = \"level\"");
        Assert.Equal("20", EchoOf("$k = level;#say @db.$k"));
    }

    [Fact]
    public void KeyOfAPlainValueIsEmpty()
    {
        // cMUD 3.34: a key on a value that has none gives "" (@zv.x is "" for zv = hi); a dot with nothing after it is text,
        // and an undefined variable keeps the key as text.
        SetVar("name", "Bob");
        Assert.Equal(" are you", EchoOf("#say @name.How are you"));
        Assert.Equal("Hello Bob.", EchoOf("#say Hello @name."));
        Assert.Equal(".x", EchoOf("#say @nosuch.x"));
    }

    [Fact]
    public void ClassPaths()
    {
        var data = Profile.Root.ResolveClass("Mapper/Data", create: true)!;
        data.Add(new Variable { Name = "mapData", Value = "exits=ESW|roomName=Fairdeal Alley", Type = VariableType.Record });
        Assert.Equal("ESW / Fairdeal Alley", EchoOf("#say @//Mapper/Data/mapData.exits / @Mapper/Data/mapData.roomName"));
        Run("#var //Mapper/Data/mapData.exits {NS}");
        Assert.Equal("NS", Engine.GetVariable("//Mapper/Data/mapData.exits").AsString());
        Assert.Equal("Fairdeal Alley", Engine.GetVariable("mapData.roomName").AsString());
    }

    [Fact]
    public void RootAndCurrentClassPaths()
    {
        Run("#class Combat;#var ./x 1;#class 0;#var /y 2");
        Assert.NotNull(Profile.Root.FindClass("Combat")!.Children.OfType<Variable>().SingleOrDefault(v => v.Name == "x"));
        Assert.NotNull(Profile.Root.Children.OfType<Variable>().SingleOrDefault(v => v.Name == "y"));
    }

    [Fact]
    public void Parameters()
    {
        Run("#say %1-%2-%0-%-2-%9", Args("a", "b", "c"));
        Assert.Equal("a-b-a b c-b c-", Host.Echoes.Last());
    }

    [Fact]
    public void TwoDigitParameters()
    {
        var args = Enumerable.Range(1, 15).Select(i => i.ToString()).ToArray();
        Run("#say %15% %1", Args(args));
        Assert.Equal("15% 1", Host.Echoes.Last());
    }

    [Fact]
    public void LocalVariablesAndNamedParameters()
    {
        Assert.Equal("5 x", EchoOf("$a = 5;$b = x;#say $a $b"));
        var ctx = new ScriptContext { Named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["target"] = "orc" } };
        Run("#say kill $target", ctx);
        Assert.Equal("kill orc", Host.Echoes.Last());
    }

    [Fact]
    public void LocalVariablesAreBlockScoped()
    {
        Run("$top = main;#if (1) {$inside = in;#say $top $inside};#say [$inside]");
        Assert.Equal(["main in", "[]"], Host.Echoes.TakeLast(2));
        Assert.Contains(Host.Errors, e => e.Contains("$inside"));
    }

    [Fact]
    public void QuotedTextIsLiteral()
    {
        SetVar("a", "1");
        Assert.Equal("@a is 1", EchoOf("#say \"@a\" is @a"));
        Run("#var b \"@a+1\"");
        Assert.Equal("@a+1", Var("b"));
    }

    [Fact]
    public void QuotesAroundParamsAreNotExpanded()
    {
        Run("#var message \"%1\"", Args("hello"));
        Assert.Equal("%1", Var("message"));
        Run("#var message %1", Args("hello world"));
        Assert.Equal("hello world", Var("message"));
    }

    [Fact]
    public void BracesExpandWithoutEvaluating()
    {
        Run("#var a 2;#var b {@a+1}");
        Assert.Equal("2+1", Var("b"));
        Run("#var c (@a+1)");
        Assert.Equal("3", Var("c"));
    }

    [Fact]
    public void Escapes()
    {
        SetVar("a", "1");
        Assert.Equal("@a %1 ; {x} ~", EchoOf("#say ~@a ~%1 ~; ~{x~} ~~"));
    }

    [Fact]
    public void FunctionResultsAreSplicedInPlace()
    {
        Assert.Equal("Hello World", EchoOf("#say %upper(h)ello %proper(world)"));
        Assert.Equal("|abc|", EchoOf("#show |%trim(\"  abc  \")|") + string.Join("", Host.Shown));
    }

    [Fact]
    public void DelimitedPredefinedVariable()
    {
        Run("#loop 1,2 {get coins %{i}.corpse}");
        Assert.Equal(["get coins 1.corpse", "get coins 2.corpse"], Host.Sent);
    }

    [Fact]
    public void PercentWithoutNameIsLiteral()
    {
        Assert.Equal("50% off %%% 100%", EchoOf("#say 50% off %%% 100%")); // %% is kept as written (cMUD 3.34)
    }

    [Fact]
    public void PredefinedVariables()
    {
        Assert.Equal("Zugg mud.example.org 4000", EchoOf("#say %char %host %port"));
        Assert.Equal("334", EchoOf("#say %version"));
        Run("#say a%crb");
        Assert.Equal(["a", "b"], Host.Echoes.TakeLast(2));
    }

    [Fact]
    public void TriggerLineVariables()
    {
        var line = new LineContext(new AzMud.Core.Text.StyledLine("You see Bob here"));
        Engine.Execute("#say [%line] [%trigger]", new ScriptContext { Line = line });
        Assert.Equal("[You see Bob here] [You see Bob here]", line.InsertAfter.Single().Text);
    }

    [Fact]
    public void GmcpData()
    {
        Host.GmcpValues["Room.Info"] = "{\"name\":\"The Temple\",\"num\":1234,\"exits\":{\"n\":1235}}";
        Host.GmcpValues["Char.Vitals"] = "{\"hp\":100}";
        Assert.Equal("The Temple 1234 1235 100", EchoOf("#say %gmcp.Room.Info.name %gmcp.Room.Info.num %gmcp.Room.Info.exits.n %gmcp.Char.Vitals.hp"));
    }

    [Fact]
    public void ExpansionIsNotReparsed()
    {
        // cMUD compiles scripts: a value containing ; or {} cannot change the script's structure.
        Run("#say %1", Args("a;#say injected"));
        Assert.Equal("a;#say injected", Assert.Single(Host.Echoes));
    }
}
