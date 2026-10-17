using AMud.Mapper.Directions;
using AMud.Mapper.Model;
using AMud.Mapper.Pathing;

namespace AMud.Mapper.Tests;

public sealed class PathFinderTests
{
    private readonly MapDatabase _db = MapDatabase.Load(TestMaps.Grid());

    private PathFinder Finder => new(_db, DirectionTable.English);

    [Fact]
    public void Finds_shortest_path_and_speedwalk()
    {
        var p = Finder.FindPath(1, 3)!;
        Assert.Equal([1, 2, 3], p.Rooms);
        Assert.Equal(["e", "e"], p.Commands);
        Assert.Equal(".2e", p.ToSpeedwalk(DirectionTable.English));
    }

    [Fact]
    public void Same_room_is_an_empty_path_and_missing_rooms_have_none()
    {
        Assert.Empty(Finder.FindPath(5, 5)!.Steps);
        Assert.Null(Finder.FindPath(1, 999));
    }

    [Fact]
    public void Door_links_emit_the_exit_kind_script_with_the_door_name()
    {
        // 4 -> 6: either 4,5,6 (door "gate" on 5->6) or around. 4-5-6 is shortest.
        var p = Finder.FindPath(4, 6)!;
        Assert.Equal([4, 5, 6], p.Rooms);
        Assert.Equal(["e", "open gate", "e"], p.Commands);
        // cMUD SaveDoorPath=0: no door commands in the speedwalk string.
        Assert.Equal(".2e", p.ToSpeedwalk(DirectionTable.English));
        var withDoors = Finder.FindPath(4, 6, new PathOptions { DoorCommandsInSpeedwalk = true })!;
        Assert.Equal(".e;.(open gate)e", withDoors.ToSpeedwalk(DirectionTable.English));
        var noAutoDoor = Finder.FindPath(4, 6, new PathOptions { SendDoorCommands = false })!;
        Assert.Equal(["e", "e"], noAutoDoor.Commands);
    }

    [Fact]
    public void Door_scripts_take_the_direction_as_percent_1_and_the_door_name_as_percent_2()
    {
        // cMUD: "Use %1 for the direction of the door, and %2 for the door name"; the stock "open %1" ignores the name.
        var kind = _db.ExitKinds.Get(1)!;
        kind.Script = "open %1";
        Assert.Equal(["e", "open east", "e"], Finder.FindPath(4, 6)!.Commands);
        // The user's 2021 map: "opendoor %1 %2" runs an alias with $Direction and $DoorFlags.
        kind.Script = "opendoor %1 %2";
        Assert.Equal(["e", "opendoor east gate", "e"], Finder.FindPath(4, 6)!.Commands);
        // A door without a name: %2 is the map's default door name (DefDoor, "door").
        _db.ExitsFrom(5).Single(x => x.Direction == MapDir.East).DoorName = "";
        Assert.Equal(["e", "opendoor east door", "e"], Finder.FindPath(4, 6)!.Commands);
        Assert.Equal(["e", "opendoor east hatch", "e"], Finder.FindPath(4, 6, new PathOptions { DefaultDoorName = "hatch" })!.Commands);
        Assert.Equal("hatch", MapPreferences.Parse("[Options]\r\nDefDoor=hatch\r\n").ToPathOptions().DefaultDoorName);
    }

    [Fact]
    public void Unnamed_door_uses_the_direction_name_and_locked_door_script()
    {
        var e = _db.ExitsFrom(5).Single(x => x.Direction == MapDir.East);
        e.DoorName = "";
        e.KindId = 2;
        var p = Finder.FindPath(5, 6)!;
        Assert.Equal(["unlock east", "open east", "e"], p.Commands);
        var around = Finder.FindPath(5, 6, new PathOptions { AvoidLockedDoors = true })!;
        Assert.Equal([5, 2, 3, 6], around.Rooms);
    }

    [Fact]
    public void Room_costs_change_the_route()
    {
        // 1 -> 5: via 2 or via 4 (both 2 steps). Make 2 expensive: must go via 4.
        _db.GetRoom(2)!.Cost = 10;
        var p = Finder.FindPath(1, 5)!;
        Assert.Equal([1, 4, 5], p.Rooms);
        _db.GetRoom(2)!.Cost = 0;
        _db.GetRoom(4)!.Cost = 10;
        Assert.Equal([1, 2, 5], Finder.FindPath(1, 5)!.Rooms);
    }

    [Fact]
    public void Link_distance_adds_cost()
    {
        foreach (var e in _db.ExitsFrom(1).Where(x => x.ToId == 2)) e.Distance = 50;
        Assert.Equal([1, 4, 5], Finder.FindPath(1, 5)!.Rooms);
    }

    [Fact]
    public void Do_not_enter_rooms_are_avoided_unless_they_are_the_destination()
    {
        // 7 -> 9: direct via 8 (Do Not Enter) or around 7-4-5-6-9 (4 steps).
        var p = Finder.FindPath(7, 9)!;
        Assert.DoesNotContain(8, p.Rooms);
        Assert.Equal([7, 8], Finder.FindPath(7, 8)!.Rooms);
        // If the only way is through it, cMUD still walks through (cost 2 billion).
        foreach (var e in _db.ExitsFrom(6).Where(x => x.ToId == 9).ToList()) _db.Remove(_db.Exits, e.Id);
        foreach (var e in _db.ExitsFrom(9).Where(x => x.ToId == 6).ToList()) _db.Remove(_db.Exits, e.Id);
        Assert.Equal([7, 8, 9], Finder.FindPath(7, 9)!.Rooms);
        Assert.Null(Finder.FindPath(7, 9, new PathOptions { DoNotEnterImpassable = true }));
    }

    [Fact]
    public void Disabled_rooms_are_not_entered()
    {
        _db.GetRoom(2)!.Enabled = false;
        _db.GetRoom(5)!.Enabled = false;
        var p = Finder.FindPath(1, 3)!;
        Assert.DoesNotContain(2, p.Rooms);
        Assert.Equal(3, p.Rooms[^1]);
    }

    [Fact]
    public void One_way_links_are_only_used_forwards()
    {
        Assert.Equal(["enter portal"], Finder.FindPath(6, 10)!.Commands);
        Assert.Null(Finder.FindPath(10, 6)); // the portal exit is one-way and the tower has no other exit
    }

    [Fact]
    public void Non_standard_exits_appear_in_parentheses()
    {
        var p = Finder.FindPath(3, 10)!;
        Assert.Equal(".s;.(enter portal)", p.ToSpeedwalk(DirectionTable.English));
    }

    [Fact]
    public void Portals_are_usable_from_anywhere_with_their_cost()
    {
        _db.CreatePortal("recall", 1, cost: 1);
        // From the tower (no exits) the only way is the portal.
        var p = Finder.FindPath(10, 3)!;
        Assert.Equal(["recall", "e", "e"], p.Commands);
        Assert.Equal(".(recall)2e", p.ToSpeedwalk(DirectionTable.English));
        // An expensive portal is not used when walking is cheaper.
        _db.Portals.Single().Cost = 100;
        Assert.DoesNotContain("recall", Finder.FindPath(9, 1)!.Commands);
        // Disabled portal.
        _db.Portals.Single().Enabled = false;
        Assert.Null(Finder.FindPath(10, 3));
    }

    [Fact]
    public void Zone_restricted_walk()
    {
        var p = Finder.FindPath(3, 10, new PathOptions { RestrictToZone = 1 });
        Assert.Null(p);
    }

    [Fact]
    public void Stubs_are_never_followed()
    {
        var stub = _db.ExitsFrom(3).Single(e => e.IsStub);
        Assert.All(Finder.FindPath(1, 9)!.Steps, s => Assert.NotEqual(stub, s.Exit));
    }

    [Fact]
    public void Graph_is_rebuilt_after_changes()
    {
        var f = Finder;
        Assert.Equal(2, f.FindPath(1, 3)!.Steps.Count);
        _db.CreateExit(1, 3, MapDir.East, MapDir.West, "jump");
        Assert.Equal(["jump"], f.FindPath(1, 3)!.Commands);
    }

    [Fact]
    public void Nearest_of_several_targets()
    {
        var p = Finder.FindPathToAny(1, [9, 3, 7])!;
        Assert.Equal(2, p.Steps.Count);
    }
}
