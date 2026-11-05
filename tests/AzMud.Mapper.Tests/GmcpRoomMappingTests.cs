using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Tests;

/// <summary>Room.Info is read through a data-driven field mapping: the standard names by default, no per-MUD code.</summary>
public sealed class GmcpRoomMappingTests
{
    // The shapes as documented (mudstandards.org /gmcp/room).
    private const string Ire = """
        {"num": 12345, "name": "On a hill", "area": "Barren hills", "environment": "Hills", "coords": "45,5,4,3",
         "map": "www.imperian.com/itex/maps/clientmap.php?map=45&level=3 5 4", "exits": {"n": 12344, "se": 12336},
         "details": ["shop", "bank"]}
        """;

    private const string Aardwolf = """
        {"num": 5922, "name": "At the entrance of the park", "zone": "zoo", "terrain": "city", "details": "",
         "exits": {"e": 5920, "s": 5916, "w": 12611}, "coord": {"id": 0, "x": 37, "y": 19, "cont": 0}}
        """;

    [Fact]
    public void Aardwolfs_coloured_room_names_are_read_without_their_ansi_codes()
    {
        // As Aardwolf sent it (2026-10-11): the name in colours, the room number and the area.
        const string json = "{ \"num\": 22903, \"name\": \"\\u001b[1;31mThe Warzone\\u001b[0;37m\", \"zone\": \"manor3\", \"exits\": { \"n\": 35386 } }";
        var room = GmcpRoomMapping.Default.Parse(json)!;
        Assert.Equal(("The Warzone", 22903, "manor3"), (room.Name, room.Vnum, room.Zone));
    }

    [Fact]
    public void The_default_mapping_reads_the_ire_shape()
    {
        var obs = GmcpRoomMapping.Default.Parse(Ire)!;
        Assert.Equal(12345, obs.Vnum);
        Assert.Equal("On a hill", obs.Name);
        Assert.Equal("Barren hills", obs.Zone);
        Assert.Equal("Hills", obs.Terrain);
        Assert.Equal((5, 4), obs.Coordinates); // "area,x,y,z"
        Assert.Equal([("n", (int?)12344), ("se", 12336)], obs.Exits!.Select(e => (e.Direction, e.ToVnum)));
        Assert.Null(obs.Flags); // details are not used by default (cMUD 3.27 "removed use of gmcp.room.info.details")
        Assert.Equal("GMCP", obs.Source);
    }

    [Fact]
    public void The_default_mapping_reads_the_aardwolf_shape()
    {
        var obs = RoomObservation.FromGmcpRoomInfo(Aardwolf)!; // the old entry point uses the default mapping
        Assert.Equal(5922, obs.Vnum);
        Assert.Equal("zoo", obs.Zone);
        Assert.Equal("city", obs.Terrain);
        Assert.Equal((37, 19), obs.Coordinates);
        Assert.Equal(["e", "s", "w"], obs.Exits!.Select(e => e.Direction));
    }

    [Fact]
    public void Field_names_match_case_insensitively_and_exits_may_be_a_list()
    {
        var obs = GmcpRoomMapping.Default.Parse("""{"NUM":"7","Name":"Hall","Desc":"A hall.\nIt is big.","exits":["north","up"]}""")!;
        Assert.Equal(7, obs.Vnum);
        Assert.Equal("Hall", obs.Name);
        Assert.Equal("A hall.\r\nIt is big.", obs.Description);
        Assert.Equal(["north", "up"], obs.Exits!.Select(e => e.Direction));
        Assert.All(obs.Exits!, e => Assert.Null(e.ToVnum));
        Assert.Null(GmcpRoomMapping.Default.Parse("[1,2]"));
        Assert.Null(GmcpRoomMapping.Default.Parse("{bad"));
    }

    [Fact]
    public void A_profile_mapping_handles_another_shape_without_code()
    {
        // A MUD that sends Char.Room with its own names: configured, not special-cased.
        var mapping = new GmcpRoomMapping
        {
            Package = "Char.Room", Num = ["vnum"], Name = ["title"], Zone = ["region.name"], Exits = ["ways"],
            Flags = ["details"], X = ["pos#0"], Y = ["pos#1"],
        };
        Assert.True(mapping.Matches("char.room"));
        Assert.False(mapping.Matches("Room.Info"));
        var obs = mapping.Parse("""{"vnum":9,"title":"Dock","region":{"name":"Port"},"ways":{"w":8},"details":["shop","bank"],"pos":"3,4"}""")!;
        Assert.Equal((9, "Dock", "Port"), (obs.Vnum, obs.Name, obs.Zone));
        Assert.Equal(8, obs.Exits!.Single().ToVnum);
        Assert.Equal("shop,bank", obs.Flags);
        Assert.Equal((3, 4), obs.Coordinates);
    }

    [Fact]
    public void Numbers_that_are_not_rooms_are_dropped()
    {
        // Aardwolf's clan room: num -1 and no exits; not matched against other -1 rooms.
        var clan = GmcpRoomMapping.Default.Parse("""{"num":-1,"name":"Emerald Clan Room","zone":"emerald","exits":{},"coord":{"id":-1,"x":-1,"y":-1}}""")!;
        Assert.Null(clan.Vnum);
        Assert.Equal("Emerald Clan Room", clan.Name);
        Assert.Empty(clan.Exits!);
        // IRE: numbers above 0x70000000 are not mappable, when the profile says so.
        var maze = new GmcpRoomMapping { MaxNum = 0x70000000 }.Parse("""{"num":1879048200,"name":"Maze","exits":{"n":1879048201,"s":5}}""")!;
        Assert.Null(maze.Vnum);
        Assert.Equal([null, 5], maze.Exits!.Select(e => e.ToVnum));
        var options = new Dictionary<string, string> { ["azmud.gmcp.room.maxnum"] = "0x70000000" };
        Assert.Equal(0x70000000, GmcpRoomMapping.Load(options).MaxNum);
    }

    [Fact]
    public void Mappings_round_trip_through_profile_options()
    {
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        GmcpRoomMapping.Default.Save(options);
        Assert.Empty(options);

        var m = new GmcpRoomMapping { Package = "Char.Room", Name = ["title", "brief"], Flags = ["details"] };
        m.Save(options);
        Assert.Equal("title|brief", options["azmud.gmcp.room.name"]);
        var back = GmcpRoomMapping.Load(options);
        Assert.Equal("Char.Room", back.Package);
        Assert.Equal(["title", "brief"], back.Name);
        Assert.Equal(["details"], back.Flags);
        Assert.Equal(GmcpRoomMapping.Default.Num, back.Num);
    }

    [Fact]
    public void Map_service_tracks_both_shapes_and_room_wrongdir_cancels_the_move()
    {
        var map = new MapService(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);
        map.Tracker.Mode = MapperMode.Map;
        map.Tracker.SetCurrentRoom(1);
        map.Tracker.NotifyMove("n");
        var created = map.OnGmcp("room.info", Aardwolf)!.Room!;
        Assert.Equal(5922, created.Vnum);

        map.Tracker.NotifyMove("e");
        Assert.Single(map.Tracker.Queue);
        Assert.Null(map.OnGmcp("Room.WrongDir", "\"e\""));
        Assert.Empty(map.Tracker.Queue);

        map.Tracker.NotifyMove("w");
        Assert.Equal(12345, map.OnGmcp("Room.Info", Ire)!.Room!.Vnum);
        Assert.Null(map.OnGmcp("Char.Vitals", "{}"));

        var custom = new GmcpRoomMapping { Package = "Char.Room", Name = ["title"] };
        Assert.Null(map.OnGmcp("Room.Info", Ire, custom));
        map.Tracker.NotifyMove("s");
        Assert.Equal("Dock", map.OnGmcp("Char.Room", """{"num":77,"title":"Dock"}""", custom)!.Room!.Name);
    }
}
