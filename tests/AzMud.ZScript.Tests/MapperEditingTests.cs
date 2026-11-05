using AzMud.Core.Mapping;
using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>
/// The mapper commands and functions (cMUD 3.34 help examples) against <see cref="FakeMap"/>: editing (#DOOR, #MAKEROOM,
/// #MERGE, #PORTAL, #ZONE...), location markers (#LOCATION, #WITHLOC, #TRACK), the direction queue, walks and the
/// %room*/%zone*/%portal* functions.
/// </summary>
public sealed class MapperEditingTests : ScriptTestBase
{
    private FakeMap CreateMap()
    {
        var map = new FakeMap();
        map.AddRoom(1, "Temple", (Direction.North, "n", 2), (Direction.East, "e", 3));
        map.AddRoom(2, "Market", (Direction.South, "s", 1), (Direction.North, "n", 4));
        map.AddRoom(3, "Bank", (Direction.West, "w", 1));
        map.AddRoom(4, "Gate", (Direction.South, "s", 2));
        map.CurrentRoomId = 1;
        Host.FakeMap = map;
        return map;
    }

    private LocationSetting AddLocation(string name, int room)
    {
        var loc = Profile.Root.Add(new LocationSetting { Name = name, RoomId = room });
        Engine.SettingsChanged(loc);
        return loc;
    }

    // ------------------------------------------------------------------ editing commands

    [Fact]
    public void Door_NamesTheDoor_AndDoorNameReadsIt()
    {
        var map = CreateMap();
        Run("#DOOR n gate"); // help: creates a door to the north named "gate"
        Assert.Equal("gate", map.Doors[(1, "n")]);
        Assert.Equal("gate", EvalText("%doorname(1, n)"));
        Assert.Equal("gate", EvalText("%doorname(n)"));
        Assert.Equal("", EvalText("%doorname(1, e)"));
        AssertNoErrors();
    }

    [Fact]
    public void Door_WithLastDir_FromAClosedDoorTrigger()
    {
        // help (#NODIR): #TRIGGER {(%w) is closed} {#DOOR %lastdir() %1;#NODIR}
        var map = CreateMap();
        Run("#TRIGGER {(%w) is closed} {#DOOR %lastdir() %1;#NODIR}");
        Input("e");
        Assert.Equal(["e"], map.Queue);
        Assert.Equal("e", EvalText("%lastdir()"));
        Host.ReceiveLine("The portcullis is closed.");
        Assert.Equal("portcullis", map.Doors[(1, "e")]);
        Assert.Empty(map.Queue);
        Assert.Equal("", EvalText("%lastdir"));
    }

    [Fact]
    public void MakeRoom_HelpExamples()
    {
        var map = CreateMap();
        Run("#MAKE n {Temple} {You are in the temple}");
        Assert.Equal(("n", "Temple", "You are in the temple", -1), map.MadeRooms.Single());
        Run("#MAKE \"enter|e|exit\" {Closet} {You are in a dark closet}");
        Assert.Equal("enter|e|exit", map.MadeRooms[1].Direction);
        Assert.Equal("Closet", map.GetRoom(map.CurrentRoomId)!.Name);
        // No arguments: the direction at the top of the queue.
        Input("w");
        Run("#MAKE");
        Assert.Equal("w", map.MadeRooms[2].Direction);
        Assert.Null(map.MadeRooms[2].Name);
        AssertNoErrors();
    }

    [Fact]
    public void Merge_Portal_Unportal()
    {
        var map = CreateMap();
        Run("#MER");
        Assert.Equal([1], map.Merged);
        Run("#TE 3;#PORTAL \"cast recall\""); // help: the current room is the "cast recall" portal's destination
        Assert.Equal(3, map.GetPortal("cast recall"));
        Assert.Equal("3", EvalText("%portal(\"cast recall\")"));
        Run("#POR home 2");
        Assert.Equal("2", EvalText("%portal(home)"));
        Assert.Equal("4", EvalText("%portal(home, 4)"));
        Assert.Equal("1", EvalText("%portalenabled(home, 0)")); // the previous status
        Assert.Equal("0", EvalText("%portalenabled(home)"));
        Assert.Equal("0", EvalText("%portalenable(home, 1)"));
        Assert.Equal("1", EvalText("%portalenabled(home)"));
        Run("#UNP \"cast recall\""); // help: removes the "cast recall" portal command
        Assert.Equal("-1", EvalText("%portal(\"cast recall\")"));
        Assert.Equal("", EvalText("%portalenabled(nothing)"));
        AssertNoErrors();
    }

    [Fact]
    public void Zones_ZoneCommandAndFunctions()
    {
        var map = CreateMap();
        Assert.Equal("1", EvalText("%numzones()"));
        Assert.Equal("Town", EvalText("%zonename()"));
        Assert.Equal("1", EvalText("%zonenum(Town)"));
        Run("#ZONE Midgaard");
        Assert.Equal(2, map.GetRoom(1)!.ZoneId);
        Assert.Equal("2", EvalText("%numzones"));
        Assert.Equal("2", EvalText("%zonenum()"));
        Assert.Equal("Midgaard", EvalText("%zonename(2)"));
        // help (%zonevnum): #LOOP %numzones {#ECHO %zonename(%zonevnum(%i))}
        Assert.Equal("Town\nMidgaard", EchoOf("#LOOP %numzones {#ECHO %zonename(%zonevnum(%i))}"));
        Run("#CALL %zonename(1, City)");
        Assert.Equal("City", EvalText("%zonename(1)"));
        Assert.Equal("-1", EvalText("%zonenum(Nowhere)"));
        Assert.Equal("-1", EvalText("%zonevnum(5)"));
    }

    [Fact]
    public void Queue_TeleportNoclearThenQueue()
    {
        // help: #TELEPORT 100 noclear / #QUEUE in a room script recomputes the queue from the new room.
        var map = CreateMap();
        Input("n");
        Run("#TELEPORT 3 noclear;#QUEUE");
        Assert.Equal(3, map.CurrentRoomId);
        Assert.False(map.LastClearQueue);
        Assert.Equal(["n"], map.Queue);
        Assert.Empty(map.Requeued.Single());
        Run("#QUEUE .2w");
        Assert.Equal(["w", "w"], map.Requeued[1]);
        Assert.Equal(["w", "w", "n"], map.Queue);
        Run("#TE 1");
        Assert.True(map.LastClearQueue);
        Assert.Empty(map.Queue);
    }

    [Fact]
    public void Recall_TeleportsToTheStartLocation()
    {
        var map = CreateMap();
        Run("#RECALL");
        Assert.Contains(Host.Errors, e => e.Contains("recall"));
        map.RecallRoomId = 4;
        Run("#TE 3;#RECALL");
        Assert.Equal(4, map.CurrentRoomId);
    }

    [Fact]
    public void PathHigh_HighlightsFromCurrentOrGivenRoom()
    {
        var map = CreateMap();
        Run("#PATHHIGH 2n"); // help: the path from the current room north twice
        Assert.Equal([1, 2, 4], map.Highlighted.Single());
        Run("#PATHHIGH n 2");
        Assert.Equal([2, 4], map.Highlighted[1]);
        Run("#PATH shop {.ne}");
        Run("#PATHHIGH shop"); // a stored path: stops at the first missing link
        Assert.Equal([1, 2], map.Highlighted[2]);
    }

    [Fact]
    public void Find_WithoutArguments_LocatesTheRoomFromTheLookOutput()
    {
        // #FIND help: "In the second command format (without parameters), it finds the current location on the map.
        // Issues the MUD Look command and compares the current MUD room description with the map database."
        var map = CreateMap();
        map.LookCommand = "l";
        Run("#FIND");
        Assert.Equal([MapLookMode.Find], map.Looks);
        Assert.Equal("l", Host.Sent[^1]);
    }

    [Fact]
    public void Configure_Look_Tag_NoMap()
    {
        var map = CreateMap();
        map.Configurations.Add("brief");
        Run("#CONFIG brief"); // help: loads the brief.zfg configuration file into the mapper
        Assert.Equal(["brief"], map.LoadedConfigurations);
        Run("#CONFIG nothing");
        Assert.Contains(Host.Errors, e => e.Contains("nothing"));

        Run("#LOOK");
        Assert.Equal([MapLookMode.Reload], map.Looks);
        Assert.Equal(["look"], Host.Sent);
        Assert.Equal("glance", EvalText("%look(glance)"));
        Assert.Equal("glance", EvalText("%look()"));
        Run("#LOOK");
        Assert.Equal("glance", Host.Sent.Last());

        // help (#TAG): #TRIGGER {(*) ~[(*)~] ~#(%d)} {#TAG name,exit,vnum {%1} {%2} {%3}}
        Run("#TRIGGER {(*) ~[(*)~] ~#(%d)} {#TAG name,exit,vnum {%1} {%2} {%3}}");
        Host.ReceiveLine("Market [n,s] #42");
        Assert.Equal([("name", "Market"), ("exit", "n,s"), ("vnum", "42")], map.Tags);
        Run("#TRIGGER {^~>} {#TAG prompt}");
        Host.ReceiveLine("> ");
        Assert.Equal(("prompt", "> "), map.Tags.Last());

        // help (#NOMAP): #NOMAP {gossips} prevents any line containing "gossips" from being parsed by the mapper.
        Run("#NOMAP {gossips}");
        Host.ReceiveLine("Zugg gossips 'hi'");
        Assert.Equal(["Zugg gossips 'hi'"], map.IgnoredLines);
    }

    // ------------------------------------------------------------------ locations

    [Fact]
    public void WithLoc_HelpExample()
    {
        // help: #WITHLOC Dog {#TELEPORT 123;#SHOW %roomname()}
        var map = CreateMap();
        var dog = AddLocation("Dog", 2);
        Run("#WITHLOC Dog {#TELEPORT 3;#SHOW %roomname()}");
        Assert.Equal(["Bank"], Host.Shown);
        Assert.Equal(3, dog.RoomId);
        Assert.Equal(1, map.CurrentRoomId); // the character did not move
        Assert.Equal("Temple", EvalText("%roomname()"));
        Assert.Equal(3, map.Locations["Dog"]);
        Run("#WITHLOC Cat {#SHOW x}");
        Assert.Contains(Host.Errors, e => e.Contains("Cat"));
    }

    [Fact]
    public void Location_SetsTheScriptingLocation()
    {
        // help: #LOC Dog / #SHOW %roomname() shows the room of the Dog location; #LOC 123 moves the current marker.
        var map = CreateMap();
        AddLocation("Dog", 3);
        Run("#LOC Dog;#SHOW %roomname()");
        Assert.Equal(["Bank"], Host.Shown);
        Run("#LOC 4");
        Assert.Equal(4, Profile.All<LocationSetting>().Single().RoomId);
        Assert.Equal("Gate", EvalText("%roomname()"));
        Assert.Equal(1, map.CurrentRoomId);
        Run("#MOVE s"); // mapper commands act on the scripting location
        Assert.Equal(2, Profile.All<LocationSetting>().Single().RoomId);
        Assert.Equal(1, map.CurrentRoomId);
        Run("#UNLOC Dog");
        Assert.Equal("Temple", EvalText("%roomname()"));
        Assert.Empty(map.Locations);
    }

    [Fact]
    public void Track_FollowsTheCharacter()
    {
        // help: #TRACK Dog starts tracking the "Dog" location (the map window follows it).
        var map = CreateMap();
        var dog = AddLocation("Dog", 3);
        var cat = AddLocation("Cat", 4);
        Run("#TRACK Dog");
        Assert.Equal(3, map.CurrentRoomId);
        map.SetCurrentRoom(1); // the character moves
        Assert.Equal("Temple", EvalText("%roomname(:Dog)"));
        Assert.Equal("Temple", EvalText("%roomname()"));
        Run("#TRACK Cat");
        Assert.Equal(4, map.CurrentRoomId);
        Assert.Equal(1, dog.RoomId); // Dog stays where the character left it
        Assert.Equal(4, cat.RoomId);
        Run("#TRACK Horse"); // a new marker starts on the current room
        Assert.Equal(4, Profile.All<LocationSetting>().Single(l => l.Name == "Horse").RoomId);
    }

    // ------------------------------------------------------------------ walking

    [Fact]
    public void Walk_SlowMode_StepsOnOkAndPrompt()
    {
        var map = CreateMap();
        Assert.Equal("2", EvalText("%walkmode(slow)"));
        Run("#WALK Gate");
        Assert.Equal(["n"], Host.Sent);
        Assert.Equal("4", EvalText("%destroom()"));
        Assert.Equal("1", EvalText("%inwalk"));
        Assert.Equal("n", EvalText("%nextdir"));
        Assert.Equal("0", EvalText("%walkconfirm()"));
        // #OK confirms the step; with the mapper the next step waits for the MUD prompt.
        Run("#OK");
        Assert.Equal(2, map.CurrentRoomId);
        Assert.Equal("1", EvalText("%walkconfirm()"));
        Assert.Equal(["n"], Host.Sent);
        Assert.Contains(Host.Events, e => e.Name == "onRoomWalk" && e.Args[0] == "2");
        Assert.Equal("2", EvalText("%walkroom"));
        Host.ReceiveLine("<100hp>", prompt: true);
        Assert.Equal(["n", "n"], Host.Sent);
        Run("#OK");
        Assert.Equal(4, map.CurrentRoomId);
        Assert.Contains(Host.Events, e => e.Name == "onWalkEnd" && e.Args[0] == "4");
        Assert.Single(Host.Events, e => e.Name == "onWalkEnd");
        Assert.Equal("-1", EvalText("%destroom()"));
        Assert.Equal("0", EvalText("%inwalk"));
        Host.ReceiveLine("<100hp>", prompt: true);
        Assert.Equal(["n", "n"], Host.Sent);
    }

    [Fact]
    public void Walk_SlowMode_OkOneStepsAtOnce()
    {
        var map = CreateMap();
        Run("#CALL %walkmode(2);#WALK 4");
        Run("#OK 1"); // an argument of 1 takes the next step immediately
        Assert.Equal(["n", "n"], Host.Sent);
        Run("#PAUSE");
        Assert.Equal("0", EvalText("%walkactive()"));
        Assert.Equal("1", EvalText("%walkactive(1)"));
        Assert.Equal(2, map.CurrentRoomId);
    }

    [Fact]
    public void Walk_SafeMode_FollowsTheMapper()
    {
        var map = CreateMap();
        Run("#CALL %walkmode(safe);#WALK Gate");
        Assert.Equal(["n", "n"], Host.Sent);
        Assert.Equal(["n", "n"], map.Queue);
        Assert.Equal("1", EvalText("%inwalk"));
        Assert.Equal("n", EvalText("%lastdir"));
        Assert.Equal("2", EvalText("%nextroom"));
        Assert.DoesNotContain(Host.Events, e => e.Name == "onWalkEnd");
        map.ConfirmMove();
        Assert.Contains(Host.Events, e => e.Name == "onRoomWalk" && e.Args[0] == "2");
        map.ConfirmMove();
        Assert.Contains(Host.Events, e => e.Name == "onWalkEnd" && e.Args[0] == "4");
        Assert.Equal("-1", EvalText("%nextroom"));
    }

    [Fact]
    public void Walk_ZoneArgument()
    {
        // help (#WALK): -1 for the zone only checks the current zone.
        var map = CreateMap();
        map.Rooms[5] = new RoomInfo(5, "Gate", "", 2, "Midgaard", 0, 0, 0, null, null, [new ExitInfo(Direction.South, "s", 3, false, false, false)],
            new Dictionary<string, string>());
        map.Rooms[3] = map.Rooms[3] with { Exits = [.. map.Rooms[3].Exits, new ExitInfo(Direction.North, "n", 5, false, false, false)] };
        Run("#WALK Gate Midgaard");
        Assert.Equal(["e", "n"], Host.Sent);
        Assert.Equal(5, map.CurrentRoomId);
        Assert.Equal("sw", EvalText("%walk(Temple, Town)"));
        Assert.Equal("", EvalText("%walk(Temple, Nowhere)"));
    }

    // ------------------------------------------------------------------ room functions

    [Fact]
    public void RoomFunctions_ReadAndSet()
    {
        var map = CreateMap();
        Run("#CALL %roomcol(,blue)"); // help: sets the color of the current room to blue
        Assert.Equal("blue", map.Properties[(1, "color")]);
        Run("#CALL %roomload(,2)");
        Assert.Equal("2", map.Properties[(1, "load")]);
        Run("#CALL %roomflags(3, shop)");
        Assert.Equal("shop", EvalText("%roomflags(3)"));
        Run("#CALL %roomcost(2, 5);#CALL %roomint(,7);#CALL %roomkind(,128);#CALL %roommob(,3);#CALL %roomobj(,2)");
        Assert.Equal(5L, Eval("%roomcost(2)").AsInteger());
        Assert.Equal("7", EvalText("%roomint()"));
        Assert.Equal("128", EvalText("%roomkind()"));
        Assert.Equal("3", EvalText("%roommob()"));
        Assert.Equal("2", EvalText("%roomobj()"));
        Run("#CALL %roomcom(,list);#CALL %roomcontents(,1eq|3mo)");
        Assert.Equal("list", EvalText("%roomcom()"));
        Assert.Equal("1eq|3mo", EvalText("%roomcontents()")); // the Database-module references, verbatim
        Run("#CALL %roomcontents(2, {20eq|4mo|note})");
        Assert.Equal("20eq|4mo|note", EvalText("%roomcontents(2)"));
        Assert.Equal("Temple", EvalText("%roomname()"));
        Assert.Equal("Temple description", EvalText("%roomdesc()"));
        Run("#CALL %roomname(2, Bazaar);#CALL %roomid(3, bank);#CALL %roomnote(,Holy)");
        Assert.Equal("Bazaar", EvalText("%roomname(2)"));
        Assert.Equal("bank", EvalText("%roomid(3)"));
        Assert.Equal("Holy", EvalText("%roomnote()"));
        Assert.Equal("1", EvalText("%roomnum()"));
        Assert.Equal("3", EvalText("%roomkey(3)"));
        Assert.Equal("1", EvalText("%roomkey()"));
        Assert.Equal("", EvalText("%roomname(:nowhere)"));
        Run("#CALL %roomzone(,2)");
        Assert.Equal("2", map.Properties[(1, "zone")]);
        AssertNoErrors();
    }

    [Fact]
    public void RoomLink_And_RoomPortal()
    {
        var map = CreateMap();
        Assert.Equal("2", EvalText("%roomlink(1, n)"));
        Assert.Equal("-1", EvalText("%roomlink(1, w)"));
        Assert.Equal("4", EvalText("%roomlink(3, n, 4)"));
        Assert.Equal(3, map.GetRoomLink(4, "s"));
        Assert.Equal("-2", EvalText("%roomlink(3, d, -2)"));
        Assert.Equal("-1", EvalText("%roomlink(3, d, -1)"));
        Assert.Equal("3", EvalText("%roomlink(3, u, -3)"));
        // The fourth argument: "the direction of the other end of the link. Defaults to opposite."
        Assert.Equal("4", EvalText("%roomlink(1, e, 4, n)"));
        Assert.Equal(1, map.GetRoomLink(4, "n"));

        // help: #CALL %roomportal(,"home","recall") / #SHOW %roomportal(,"home") displays home|<room of "recall">
        map.Rooms[4] = map.Rooms[4] with { ShortName = "recall" };
        Run("#CALL %roomportal(,\"home\",\"recall\")");
        Assert.Equal("home|4", EvalText("%roomportal(,\"home\")"));
        Run("#CALL %roomportal(1,\"example\",2)");
        Assert.Equal(2, map.GetRoomPortal(1, "example"));
        Run("#CALL %roomportal(1,\"example\",3,Town)");
        Assert.Equal(3, map.GetRoomPortal(1, "example"));
        Run("#CALL %roomportal(1,\"example\",4,Nowhere)"); // no such room in that zone: unchanged
        Assert.Equal(3, map.GetRoomPortal(1, "example"));
        Assert.Equal("", EvalText("%roomportal(,\"nothing\")"));
        AssertNoErrors();
    }

    [Fact]
    public void RoomModeAndVnums()
    {
        var map = CreateMap();
        map.Rooms[3] = map.Rooms[3] with { Vnum = 1003 };
        Assert.Equal("0", EvalText("%roommode()"));
        Assert.Equal("Bank", EvalText("%roomname(1003)")); // mode 0: numbers are vnums
        Assert.Equal("3", EvalText("%roomkey(1003)")); // %roomkey takes a vnum whatever the mode
        Assert.Equal("1003", EvalText("%roomnum(Bank)")); // the vnum whatever the mode
        Assert.Equal("0", EvalText("%roommode(1)"));
        Assert.Equal("Bank", EvalText("%roomname(3)")); // mode 1: numbers are keys
        Assert.True(map.UseRoomKeys);
    }

    [Fact]
    public void MapFilter_NumRooms_MapVnum()
    {
        var map = CreateMap();
        map.Rooms[3] = map.Rooms[3] with { ZoneId = 2, ZoneName = "Bank Zone" };
        Assert.Equal("4", EvalText("%numrooms()"));
        // help: #CALL %mapfilter(%concat("ZoneID = ",%zonenum())) / #LOOP %numrooms {#SHOW %roomname(%mapvnum(%i))} / #CALL %mapfilter("")
        Run("#CALL %mapfilter(%concat(\"ZoneID = \",%zonenum()))");
        Assert.Equal("ZoneID = 1", EchoOf("#ECHO %mapfilter"));
        Assert.Equal("3", EvalText("%numrooms"));
        Run("#LOOP %numrooms {#SHOW %roomname(%mapvnum(%i))}");
        Assert.Equal(["Temple", "Market", "Gate"], Host.Shown);
        Run("#CALL %mapfilter(\"\")");
        Assert.Equal("4", EvalText("%numrooms"));
        Assert.Equal("3", EvalText("%roomvnum(3)"));
        Assert.Equal("-1", EvalText("%mapvnum(9)"));
    }

    [Fact]
    public void MapperSettings()
    {
        var map = CreateMap();
        Assert.Equal("1", EvalText("%maplocked"));
        Assert.Equal("0", EvalText("%maplocked(0)")); // help: #CALL %maplocked(0) turns off the lock
        Assert.False(map.MapLocked);
        Assert.Equal("1", EvalText("%parsemode(1)"));
        Assert.Equal(1, map.ParseMode);
        Assert.Equal("0", EvalText("%walkconfirm(0)"));
        Assert.Equal("1", EvalText("%walkconfirm(1)"));
        Host.FakeMap = null;
        Assert.True(Eval("%maplocked").IsEmpty); // null if the mapper is closed
    }

    [Fact]
    public void MapQuery_ListsAndRaisesTheResults()
    {
        var map = CreateMap();
        Run("#MAPQUERY {[Name] LIKE '%a%'}");
        Assert.Equal(["2: Market", "3: Bank", "4: Gate"], Host.Echoes);
        var e = Host.Events.Single(x => x.Name == ZScriptEvents.MapCommand);
        Assert.Equal(["MAPQUERY", "[Name] LIKE '%a%'", "2|3|4"], e.Args);
        Assert.Equal("2|3|4", EvalText("%mapquery(\"[Name] LIKE '%a%'\")"));
        _ = map;
    }
}
