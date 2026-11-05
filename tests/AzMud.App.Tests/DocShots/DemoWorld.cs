using AzMud.App.Session;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;

namespace AzMud.App.Tests.DocShots;

/// <summary>
/// The documentation's demo world: Riverbend, a small river town with a temple, shops, an inn, a forest maze and a
/// mine, served by the loopback MUD, with a matching map whose rooms are coloured by type. Invented for the docs: no
/// real MUD's data.
/// </summary>
internal static class DemoWorld
{
    public const string Zone = "Riverbend";

    // vnum, name, x, y, type, description
    private static readonly (int Vnum, string Name, int X, int Y, string Type, string Desc)[] Rooms =
    [
        (2001, "Riverbend Square", 4, 4, "city", "A stone fountain splashes in the middle of the busy square. Merchants call out their wares."),
        (2002, "Temple Road", 4, 3, "road", "The road climbs gently north towards the white walls of the temple."),
        (2003, "Temple of the Dawn", 4, 2, "temple", "Marble columns rise towards a painted ceiling. A priestess tends the altar."),
        (2004, "Market Street", 5, 4, "road", "Colourful stalls line both sides of the street."),
        (2005, "Spice Merchant", 5, 5, "shop", "Sacks of cinnamon, pepper and saffron fill the air with scent."),
        (2006, "Armourer", 5, 3, "shop", "Mail shirts and shields hang from every wall. The forge glows red."),
        (2007, "East Gate", 6, 4, "road", "A heavy portcullis guards the eastern road."),
        (2008, "River Bank", 7, 4, "field", "Reeds sway beside the slow, brown river."),
        (2009, "Old Ferry", 8, 4, "water", "A creaking ferry is tied to the jetty."),
        (2010, "Tavern Lane", 3, 4, "road", "The smell of ale drifts from the west."),
        (2011, "The Rusty Anchor", 2, 4, "inside", "A warm fire crackles in the hearth. Adventurers swap stories over ale."),
        (2012, "Guild Hall", 3, 3, "inside", "Banners of the adventurers' guild hang from the rafters."),
        (2013, "South Road", 4, 5, "road", "Carts rattle past on their way to the forest."),
        (2014, "Forest Edge", 4, 6, "forest", "Tall pines close in around a narrow trail."),
        (2015, "Whispering Woods", 3, 7, "forest", "Every tree looks the same. The trail splits again."),
        (2016, "Whispering Woods", 4, 7, "forest", "Every tree looks the same. The trail splits again."),
        (2017, "Whispering Woods", 5, 7, "forest", "Every tree looks the same. The trail splits again."),
        (2018, "Woodcutter's Clearing", 4, 8, "field", "Sunlight falls on a ring of tree stumps."),
        (2019, "Mine Entrance", 3, 5, "mine", "A dark shaft leads down into the hill. A sign warns: DANGER."),
        (2020, "Mine Shaft", 3, 5, "mine", "Water drips from the low ceiling. Your footsteps echo."),
        (2021, "Lighthouse Path", 7, 3, "field", "Gulls cry above the cliff path."),
        (2022, "Lighthouse", 7, 2, "inside", "A great lamp turns slowly above the river mouth."),
    ];

    private static readonly (int From, string Dir, int To)[] Links =
    [
        (2001, "n", 2002), (2002, "n", 2003), (2001, "e", 2004), (2004, "s", 2005), (2004, "n", 2006), (2004, "e", 2007),
        (2007, "e", 2008), (2008, "e", 2009), (2001, "w", 2010), (2010, "w", 2011), (2010, "n", 2012), (2001, "s", 2013),
        (2013, "s", 2014), (2014, "sw", 2015), (2014, "s", 2016), (2014, "se", 2017), (2015, "e", 2016), (2016, "e", 2017),
        (2016, "s", 2018), (2013, "w", 2019), (2019, "d", 2020), (2008, "n", 2021), (2021, "n", 2022),
    ];

    /// <summary>The colours (BGR, as cMUD stores them) of the room types.</summary>
    private static readonly (int Id, string Name, int Color)[] Types =
    [
        (1, "city", 0x8C7A6B), (2, "road", 0x6E8FA8), (3, "temple", 0x37C8F0), (4, "shop", 0x2A8BE0), (5, "inside", 0x3C5F8B),
        (6, "field", 0x50B478), (7, "forest", 0x3C8C3C), (8, "water", 0xC88C3C), (9, "mine", 0x5A5A5A),
    ];

    public static LoopbackMud CreateMud() => new(World(), startVnum: 2001)
    {
        Zone = Zone,
        Welcome = "\e[1;36mWelcome to Riverbend\e[0m, a quiet river town at the edge of the Whispering Woods.",
        Terrain = vnum => Rooms.Single(r => r.Vnum == vnum).Type,
        Prompt = () => "\e[32m<\e[1;32m412\e[0;32m/520hp \e[1;36m236\e[0;36m/300m \e[1;33m180\e[0;33m/180mv\e[32m>\e[0m ",
        Vitals = () => """{"hp":412,"mana":236,"moves":180}""",
    };

    private static List<LoopbackMud.Room> World()
    {
        var exits = Rooms.ToDictionary(r => r.Vnum, _ => new Dictionary<string, int>());
        foreach (var (from, dir, to) in Links)
        {
            exits[from][dir] = to;
            exits[to][Reverse(dir)] = from;
        }
        return Rooms.Select(r => new LoopbackMud.Room(r.Vnum, r.Name, r.Desc, r.X, r.Y, exits[r.Vnum])).ToList();
    }

    private static string Reverse(string dir) => dir switch
    {
        "n" => "s", "s" => "n", "e" => "w", "w" => "e", "ne" => "sw", "sw" => "ne", "nw" => "se", "se" => "nw", "u" => "d", "d" => "u", _ => dir,
    };

    /// <summary>Writes the map: the rooms (the mine shaft one level down), their types and colours, the maze, a Pause room and a recall portal.</summary>
    public static void CreateMap(string path)
    {
        var db = LoopbackMud.CreateMap(path, World(), Zone);
        var editor = new MapEditor(db) { RecordUndo = false };
        foreach (var (id, name, color) in Types) editor.AddRoomKind(name, id, new CmudColor(color));
        foreach (var r in Rooms)
        {
            var room = db.RoomsByVnum(r.Vnum).Single();
            editor.SetRoomKind(room.Id, Types.Single(t => t.Name == r.Type).Id);
            if (r.Name == "Whispering Woods") room.UserString = RoomTravelFlags.SetMaze(room.UserString, true);
            if (r.Vnum == 2019) room.PauseWalk = true;
            if (r.Vnum == 2020) room.Z = -1;
            if (r.Vnum == 2003) room.ShortName = "temple";
            if (r.Vnum == 2011) room.ShortName = "inn";
        }
        editor.SetPortal("recall", db.RoomsByVnum(2003).Single().Id);
        db.Save();
    }
}
