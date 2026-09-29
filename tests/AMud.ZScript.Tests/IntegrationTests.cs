using AMud.Core.Mapping;
using AMud.Core.Model;
using AMud.Core.Text;
using ModelEventHandler = AMud.Core.Model.EventHandler;

namespace AMud.ZScript.Tests;

/// <summary>
/// End-to-end scenarios in the style of real cMUD packages: a tag trigger raises an event, event handlers in other
/// packages update package-qualified record variables, aliases page through map query results.
/// </summary>
public sealed class IntegrationTests : ScriptTestBase
{
    private T AddTo<T>(string classPath, T item) where T : SettingItem => Profile.Root.ResolveClass(classPath, create: true)!.Add(item);

    [Fact]
    public void TagTriggerRaisesEventHandledByAnotherPackage()
    {
        // Package "Tags": an ANSI regex trigger gags the tag line, shows a coloured copy and raises an event.
        AddTo("Tags/Triggers", new Trigger
        {
            Name = "RaiseChannel",
            Pattern = "^%e.{3,6}\\{chan ch=(\\w+)\\}(.*)$",
            PatternType = TriggerPatternType.Regex,
            Script = "#gag\r\n#say %ansi(15)[%1] %2\r\n#raiseevent onChannel {%1} {%2}",
        });
        // Package "Chat": a record variable maps channels to windows, an event handler routes the text.
        AddTo("Chat/Data", new Variable { Name = "channelData", Value = "gtell=\"Personal|Group\"|newbie=Helper", Type = VariableType.Record });
        var handler = AddTo("Chat", new ModelEventHandler { EventName = "onChannel", Script = "#forall {@//Chat/Data/channelData.$channel} {\r\n  #Win %i {$text}\r\n}" });
        handler.Parameters.AddRange(["channel", "text"]);
        Engine.InvalidateCaches();

        var line = Host.ReceiveLine("\u001b[0;37m{chan ch=gtell}Bob: hi there");
        Assert.True(line.Gagged);
        Assert.Equal("[gtell] Bob: hi there", line.InsertAfter.Single().Text);
        var windows = Host.Events.Where(e => e.Name == ZScriptEvents.WindowText).Select(e => (e.Args[0], e.Args[1])).ToList();
        Assert.Equal([("Personal", "Bob: hi there"), ("Group", "Bob: hi there")], windows);
        AssertNoErrors();
    }

    [Fact]
    public void PromptEventUpdatesPackageRecord()
    {
        AddTo("Mapper/Data", new Variable { Name = "mapData", Value = "exits=|roomName=", Type = VariableType.Record });
        var handler = AddTo("Mapper/Events", new ModelEventHandler
        {
            EventName = "onPrompt",
            Script = "#var //Mapper/Data/mapData.exits {$exits}\r\n#var //Mapper/Data/mapData.roomName {$roomName}",
        });
        handler.Parameters.AddRange(["hp", "exits", "roomName"]);
        AddTo("Prompt", new Trigger { Pattern = "^HP: (%d) E: (%w) RM: (*)$", Script = "#gag;#raiseevent onPrompt {%1} {%2} {%3}" });
        Engine.InvalidateCaches();

        Host.ReceiveLine("HP: 100 E: NSW RM: Fairdeal Alley");
        Assert.Equal("NSW", Engine.GetVariable("//Mapper/Data/mapData.exits").AsString());
        Assert.Equal("Fairdeal Alley", Engine.GetVariable("//Mapper/Data/mapData.roomName").AsString());
        Assert.Equal(VariableType.Record, Profile.All<Variable>().Single().Type);
        AssertNoErrors();
    }

    [Fact]
    public void MapSearchAndPaging()
    {
        var map = new FakeMap();
        for (var i = 1; i <= 15; i++) map.AddRoom(i, $"Road {i}", (Direction.North, "n", i + 1));
        map.AddRoom(16, "Temple");
        map.CurrentRoomId = 16;
        Host.FakeMap = map;

        AddTo("Search/Data", new Variable { Name = "data", Value = "lastSearch=|pageNo=0|roomList=", Type = VariableType.Record });
        // lr <text>: search rooms by name and show the first page.
        AddTo("Search", new Alias
        {
            Name = "lr",
            Script = "#if (%numparam > 0) {\r\n  #var //Search/Data/data.lastSearch {\"[Name] like '\"%params\"%'\"}\r\n" +
                     "  #var //Search/Data/data.roomList {%mapquery(@//Search/Data/data.lastSearch)}\r\n  pg 1\r\n}",
        });
        // pg [page]: show a page of 5 results with clickable links, and arm <enter> for the next page.
        AddTo("Search", new Alias
        {
            Name = "pg($page)",
            Script = "#local $no, $first, $last\r\n" +
                     "// which page?\r\n" +
                     "$no = %eval(%if(%isnumber($page), $page, %db(@//Search/Data/data, pageNo) + 1))\r\n" +
                     "$first = ($no - 1) * 5 + 1\r\n" +
                     "$last = %min($no * 5, %numitems(@//Search/Data/data.roomList))\r\n" +
                     "#if ($last < $first) {\r\n  #say No Results\r\n  #t- nextPage\r\n  #return\r\n}\r\n" +
                     "#var //Search/Data/data.pageNo {$no}\r\n" +
                     "#loop $first,$last {\r\n  #mxp %eval(%i - $first + 1) - <send 'go %item(%db(@//Search/Data/data, roomList), %i)'>%roomname(%item(%db(@//Search/Data/data, roomList), %i))</send>\r\n}\r\n" +
                     "#t+ {nextPage}\r\n" +
                     "#alarm stopPaging {+60} {#t- nextPage} {Search|Triggers}",
        });
        AddTo("Search/Triggers", new Trigger { Name = "nextPage", Pattern = "$", Flags = TriggerFlags.OnInput, TriggerType = TriggerConditionType.CommandInput, Script = "pg", Enabled = false });
        Engine.InvalidateCaches();

        Input("lr Road");
        Assert.Equal("Road", Engine.GetVariable("//Search/Data/data.lastSearch").AsString().Split('\'')[1].TrimEnd('%'));
        Assert.Equal(15, Engine.GetVariable("//Search/Data/data.roomList").AsList().Count);
        Assert.Equal(5, Host.Mxp.Count);
        Assert.Equal("1 - <send 'go 1'>Road 1</send>", Host.Mxp[0]);
        Assert.True(Profile.All<Trigger>().Single(t => t.Name == "nextPage").Enabled);
        Assert.Equal("Search/Triggers", Profile.All<Alarm>().Single().Parent!.FullPath);

        // An empty command (Enter) fires the command-input trigger, which shows the next page.
        Host.Send("");
        Assert.Equal(10, Host.Mxp.Count);
        Assert.Equal("1 - <send 'go 6'>Road 6</send>", Host.Mxp[5]);
        Input("pg 4");
        Assert.Equal("No Results", Host.Echoes.Last());
        Assert.False(Profile.All<Trigger>().Single(t => t.Name == "nextPage").Enabled);
        AssertNoErrors();
    }

    [Fact]
    public void SpeedwalkAliasPostProcessesWalkOutput()
    {
        var map = new FakeMap();
        map.AddRoom(1, "A", (Direction.North, "n", 2));
        map.AddRoom(2, "B", (Direction.Other, "enter portal", 3));
        map.AddRoom(3, "C");
        map.CurrentRoomId = 1;
        Host.FakeMap = map;
        // Like an Aardwolf "run" alias: turn the speedwalk into run commands and execute them.
        Run("#alias go($roomKey) {#exec %replace(%walk($roomKey), \"enter portal\", \";enter portal;\");#te $roomKey}");
        Input("go 3");
        Assert.Equal(["n", "enter portal"], Host.Sent);
        Assert.Equal(3, map.CurrentRoomId);
    }

    [Fact]
    public void AutoLoginTriggersOnPrompts()
    {
        AddTo("autolog", new Trigger { Pattern = "What be thy name, adventurer? ", Flags = TriggerFlags.OnPrompt, Script = "#CH" });
        AddTo("autolog", new Trigger { Pattern = "Password: ", Flags = TriggerFlags.OnPrompt, Script = "#PW;#T- autolog" });
        Engine.InvalidateCaches();
        Host.ReceiveLine("What be thy name, adventurer? ", prompt: true);
        Host.ReceiveLine("Password: ", prompt: true);
        Assert.Equal(["Zugg"], Host.Sent);
        Assert.Equal(["secret\r\n"], Host.SentRaw);
        Assert.False(Profile.FindClassByName("autolog")!.Enabled);
    }

    [Fact]
    public void StatusLineWithFunctions()
    {
        var map = new FakeMap();
        map.AddRoom(1, "Temple", (Direction.North, "n", 2), (Direction.South, "s", 2));
        map.CurrentRoomId = 1;
        Host.FakeMap = map;
        Run("#ST {Room:%roomname() <color teal>Exits:</color>%expandlist(%roomexit(),\", \")}");
        Assert.Equal("Room:Temple <color teal>Exits:</color>n, s", Host.Statuses.Single());
    }

    [Fact]
    public void ColouredLineFromTrigger()
    {
        Run("#TRIGGER {Zugg} {#CW high,red}");
        var line = Host.ReceiveLine(new StyledLine("Hello Zugg!"));
        Assert.Equal(new RgbColor(255, 0, 0), line.Line.StyleAt(6).Foreground);
        Assert.True(line.Line.StyleAt(6).Has(TextAttributes.Bold));
        Assert.Equal(RgbColor.Default, line.Line.StyleAt(0).Foreground);
    }
}
