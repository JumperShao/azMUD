using AzMud.Core.Mapping;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;

namespace AzMud.Mapper.Tests;

public sealed class MapServiceTests
{
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);

    [Fact]
    public void Implements_core_map_service()
    {
        IMapService svc = _map;
        Assert.Equal(-1, svc.CurrentRoomId);
        Assert.True(svc.SetCurrentRoom(5));
        var room = svc.GetRoom(5)!;
        Assert.Equal("Room 5", room.Name);
        Assert.Equal("Town", room.ZoneName);
        Assert.Equal("A shopkeeper\r\nA cat", room.Notes);
        Assert.Contains(room.Exits, e => e.Direction == Direction.East && e.IsDoor && e.ToRoomId == 6);
        Assert.Equal("105", room.Properties["vnum"]);
        Assert.Equal(["e", "e"], svc.FindPath(1, 3));
        Assert.Equal(".2e", svc.GetSpeedwalk(1, 3));
        Assert.Null(svc.GetSpeedwalk(10, 1));
    }

    [Fact]
    public void Room_info_lists_unexplored_exits_too()
    {
        // cMUD 3.34's %roomexit lists every exit of a room, unlinked ones included (ToID -1/-2).
        var exits = _map.GetRoom(3)!.Exits;
        Assert.Contains(exits, e => e.Direction == Direction.North && e.ToRoomId < 0);
        Assert.Contains(exits, e => e.ToRoomId >= 0);
    }

    [Fact]
    public void Find_rooms_by_key_vnum_short_name_name_and_partial()
    {
        _map.SetRoomProperty(9, "shortname", "bank");
        Assert.Equal(3, _map.FindRooms("3")[0].Id);           // key
        Assert.Equal(7, _map.FindRooms("107")[0].Id);         // vnum
        Assert.Equal(9, _map.FindRooms("bank")[0].Id);        // short name
        Assert.Equal(10, _map.FindRooms("tower top")[0].Id);  // name, case-insensitive
        Assert.Equal(9, _map.FindRooms("Room").Count);        // partial: the nine grid rooms
    }

    [Fact]
    public void Room_properties_by_cmud_name()
    {
        Assert.Equal("Room 1", _map.GetRoomProperty(1, "name"));
        Assert.Equal("101", _map.GetRoomProperty(1, "vnum"));
        Assert.Equal("Town", _map.GetRoomProperty(1, "zonename"));
        Assert.Equal("240", _map.GetRoomProperty(2, "x"));
        Assert.Equal("e|s", _map.GetRoomProperty(1, "exits"));
        _map.SetRoomProperty(1, "color", "red");
        Assert.Equal("255", _map.GetRoomProperty(1, "color"));
        _map.SetRoomProperty(1, "cost", "5");
        Assert.Equal(5, _map.Database.GetRoom(1)!.Cost);
        _map.SetRoomProperty(1, "kind", "128"); // zMUD: +128 = Do Not Enter
        Assert.True(_map.Database.GetRoom(1)!.DoNotEnter);
        _map.SetRoomProperty(1, "kind", "0");
        Assert.False(_map.Database.GetRoom(1)!.DoNotEnter);
        _map.SetRoomProperty(1, "note", "hello");
        Assert.Equal("hello", _map.GetRoomProperty(1, "notes"));
        _map.SetRoomProperty(1, "load", "3");
        Assert.Equal("3", _map.GetRoomProperty(1, "load"));
        _map.SetRoomProperty(1, "roomflags", "shop,bank");
        Assert.Equal("shop,bank", _map.GetRoomProperty(1, "userstr"));
        Assert.Null(_map.GetRoomProperty(1, "nonsense"));
        _map.Editor.Undo();
        Assert.Equal("", _map.GetRoomProperty(1, "roomflags"));
    }

    [Fact]
    public void Resolve_rooms_like_zscript()
    {
        _map.SetCurrentRoom(1);
        _map.SetRoomProperty(9, "shortname", "bank");
        Assert.Equal(1, _map.ResolveRoom(""));
        Assert.Equal(9, _map.ResolveRoom("bank"));
        Assert.Equal(5, _map.ResolveRoom("5"));      // key mode (default)
        _map.UseRoomKeys = false;
        Assert.Equal(5, _map.ResolveRoom("105"));    // vnum mode
        Assert.Equal("105", _map.FormatRoom(5));
        Assert.Equal(10, _map.ResolveRoom("500", "Tower"));
        Assert.Equal(-1, _map.ResolveRoom("500", "-1")); // current zone only
        _map.SetLocation("party", 6);
        Assert.Equal(6, _map.ResolveRoom(":party"));
        Assert.Equal(9, _map.RoomKey(109));
    }

    [Fact]
    public void Walk_pathfrom_and_path_helpers()
    {
        _map.SetCurrentRoom(1);
        Assert.Equal(".2e", _map.Walk("3"));
        var toTower = _map.Walk("10")!;
        Assert.EndsWith("(enter portal)", toTower);
        Assert.Equal(4, Speedwalk.Parse(toTower, DirectionTable.English).Count);
        Assert.Null(_map.Walk("10", "-1"));
        Assert.Equal(".s", _map.PathFrom(2, 5));
        Assert.Equal("3new", _map.PathCompress("n|n|n|e|w"));
        Assert.Equal("ns3w", _map.PathReverse("3ens"));
        Assert.Equal(["n", "n", "open door"], _map.PathExpand("2n;open door"));
        Assert.Equal("south", _map.ReverseDir("n", full: true));
        Assert.Equal([1, 2, 3, 6], _map.RoomsAlongPath(".2es"));
        _map.SetCurrentRoom(4);
        Assert.Equal(["e", "open gate", "e"], _map.WalkPath("6")!.Commands);
    }

    [Fact]
    public void Room_links_stubs_and_portals()
    {
        Assert.Equal(2, _map.RoomLink(1, "e"));
        Assert.Equal(-1, _map.RoomLink(1, "n"));
        Assert.Equal(-2, _map.RoomLink(3, "n")); // stub
        _map.SetRoomLink(1, "se", 5);
        Assert.Equal(5, _map.RoomLink(1, "se"));
        Assert.Equal(1, _map.RoomLink(5, "nw"));
        _map.SetRoomLink(1, "se", -1);
        Assert.Equal(-1, _map.RoomLink(1, "se"));
        _map.SetRoomLink(1, "n", -2);
        Assert.Equal(-2, _map.RoomLink(1, "n"));
        _map.SetRoomLink(1, "w", -3);
        Assert.Equal(1, _map.RoomLink(1, "w"));

        _map.SetRoomPortal(10, "jump down", 1);
        Assert.Equal("jump down|1", _map.RoomPortal(10, "jump down"));
        Assert.Equal(["jump down"], _map.FindPath(10, 1));

        _map.SetCurrentRoom(3);
        Assert.NotNull(_map.SetPortal("recall"));
        Assert.Equal(3, _map.Portal("recall"));
        Assert.Equal(true, _map.PortalEnabled("recall", false));
        Assert.Equal(false, _map.PortalEnabled("recall"));
        Assert.Equal(-1, _map.Portal("nothing"));
    }

    [Fact]
    public void Doors_zones_teleport_and_makeroom()
    {
        _map.SetCurrentRoom(5);
        Assert.Equal("gate", _map.DoorName("e"));
        Assert.True(_map.SetDoor("w", "hatch"));
        Assert.Equal("hatch", _map.DoorName("w"));
        Assert.Equal(2, _map.NumZones);
        Assert.Equal(10, _map.NumRooms);
        Assert.Equal("Town", _map.ZoneName());
        Assert.Equal(2, _map.ZoneNum("tower"));
        Assert.Equal(2, _map.ZoneVnum(2));
        Assert.True(_map.Teleport("500", "Tower"));
        Assert.Equal(10, _map.CurrentRoomId);

        _map.SetCurrentRoom(9);
        var made = _map.MakeRoom("enter|e|exit", "Closet", "A dark closet.")!;
        Assert.Equal(made.Id, _map.CurrentRoomId);
        Assert.Equal((720, 480), (made.X, made.Y));
        Assert.Equal(made.Id, _map.Database.FindExitByCommand(9, "enter")!.ToId);
        Assert.Equal(9, _map.Database.FindExitByCommand(made.Id, "exit")!.ToId);
        Assert.True(_map.Move("exit"));
        Assert.Equal(9, _map.CurrentRoomId);
    }

    [Fact]
    public void Map_query_runs_sql_where_clauses()
    {
        _map.SetRoomProperty(4, "name", "The West Road");
        var keys = _map.MapQuery("[Name] LIKE '%road%'")!;
        Assert.Equal([4], keys);
        Assert.Equal(9, _map.MapQuery("ZoneID = 1")!.Count);
    }

    [Fact]
    public void Map_query_is_null_without_a_file_so_the_caller_falls_back()
    {
        var map = new MapService(MapDatabase.CreateNew(), DirectionTable.English);
        Assert.Null(map.Database.FilePath);
        Assert.Null(map.MapQuery("ZoneID = 1"));
        Assert.Null(map.QueryRooms("ZoneID = 1"));
    }

    [Fact]
    public void Preferences_parse_cmud_ini()
    {
        var p = MapPreferences.Parse("[Options]\r\nAutoDoor=0\r\nSaveDoorPath=1\r\nShowGrid=1\r\nDefDoor=door\r\n[Colors]\r\nColor=15847864\r\nLineCol=6962197\r\n");
        Assert.False(p.AutoDoor);
        Assert.True(p.SaveDoorPath);
        Assert.True(p.ShowGrid);
        Assert.Equal(15847864, p.Background.Value);
        // AutoDoor is cMUD's Auto Door creation: doors are still opened (cMUD always opens them; azMUD's OpenDoors).
        Assert.True(p.ToPathOptions().SendDoorCommands);
        Assert.False(MapPreferences.Parse("[Options]\r\nOpenDoors=0\r\n").ToPathOptions().SendDoorCommands);
        Assert.True(p.ToPathOptions().DoorCommandsInSpeedwalk);
        var d = new MapPreferences();
        Assert.True(d.AutoDoor);
        Assert.True(d.OpenDoors);
        Assert.Equal(12632256, d.RoomColor.Value);
    }
}
