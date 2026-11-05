using AzMud.Core.Mapping;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Pathing;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Tests;

/// <summary>
/// Map Preferences' Interface and Strings and Doors options in the mapper: Auto Connect (all directions, not diagonals,
/// only with the keypad, only stub exits), the default door name and "only send door command", and the room hint template.
/// </summary>
public sealed class MapInterfaceOptionsTests
{
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);

    private RoomTracker Tracker => _map.Tracker;

    private static RoomObservation Room(string name, params string[] exits) =>
        new() { Name = name, Exits = exits.Select(e => new ObservedExit(e)).ToList() };

    /// <summary>
    /// Maps two rooms north of the grid's room 3 (the stub north of it), then west: the second new room is at (240,-240),
    /// right north of room 2 and north-east of room 1.
    /// </summary>
    private MapRoom MapNorthThenWest(params string[] exitsOfSecond)
    {
        Tracker.Mode = MapperMode.Map;
        Tracker.SetCurrentRoom(3);
        Tracker.NotifyMove("n");
        Assert.Equal(TrackOutcome.Created, Tracker.OnRoomInfo(Room("North Tower", "s", "w")).Outcome);
        Tracker.NotifyMove("w");
        var r = Tracker.OnRoomInfo(Room("North Gate", exitsOfSecond));
        Assert.Equal(TrackOutcome.Created, r.Outcome);
        Assert.Equal((240, -240), (r.Room!.X, r.Room.Y));
        return r.Room;
    }

    private MapExit? Link(int from, MapDir dir) => _map.Database.ExitsFrom(from).FirstOrDefault(e => e.Direction == dir && !e.IsStub);

    [Fact]
    public void The_ini_keys_give_cMUDs_three_Auto_Connect_choices()
    {
        Assert.Equal(AutoConnectMode.None, MapPreferences.Parse("[Options]\r\nAutoConnect=0\r\nAutoDiag=1\r\n").AutoConnectMode);
        Assert.Equal(AutoConnectMode.NotDiagonals, MapPreferences.Parse("[Options]\r\nAutoConnect=1\r\nAutoDiag=0\r\n").AutoConnectMode);
        Assert.Equal(AutoConnectMode.AllDirections, MapPreferences.Parse("[Options]\r\nAutoConnect=1\r\nAutoDiag=1\r\n").AutoConnectMode);
        var p = new MapPreferences { AutoConnectMode = AutoConnectMode.AllDirections };
        Assert.Equal(("1", "1"), (p.IniValues()["Options.AutoConnect"], p.IniValues()["Options.AutoDiag"]));
        Assert.True(p.AutoConnectKeypad); // cMUD's window shows "Only autoconnect using keypad" ticked
        Assert.False(MapPreferences.Parse("[Options]\r\nAutoConnectKeypad=0\r\n").AutoConnectKeypad);

        _map.ApplyPreferences(MapPreferences.Parse("[Options]\r\nAutoConnect=1\r\nAutoDiag=0\r\nAutoConnectKeypad=0\r\n"));
        Assert.Equal(AutoConnectMode.NotDiagonals, Tracker.Options.AutoConnect);
        Assert.False(Tracker.Options.AutoConnectKeypadOnly);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("0", false)]
    public void Auto_Door_creation_maps_a_closed_exit_as_a_door(string autoDoor, bool door)
    {
        // cMUD's Strings and Doors › Auto Door creation is the map's AutoDoor key (unticking it writes AutoDoor=0).
        _map.ApplyPreferences(MapPreferences.Parse($"[Options]\r\nAutoDoor={autoDoor}\r\n"));
        Assert.True(_map.PathOptions.SendDoorCommands); // doors are opened either way, as in cMUD
        Tracker.Mode = MapperMode.Map;
        Tracker.SetCurrentRoom(3);
        Tracker.NotifyMove("n");
        var created = Tracker.OnRoomInfo(new RoomObservation
        {
            Name = "North Tower", Exits = [new ObservedExit("south"), new ObservedExit("east", null, IsDoor: true)],
        }).Room!;
        var east = _map.Database.ExitsFrom(created.Id).Single(e => e.Direction == MapDir.East);
        Assert.Equal(door, east.Kind is { IsDoor: true });
    }

    [Fact]
    public void Auto_Connect_links_a_mapped_room_to_the_neighbour_with_a_stub_back()
    {
        Tracker.Options.AutoConnect = AutoConnectMode.NotDiagonals;
        Tracker.Options.AutoConnectKeypadOnly = false;
        _map.Editor.AddStub(2, MapDir.North); // room 2 lists an exit north, not walked yet
        var gate = MapNorthThenWest("e", "s");
        var south = Link(gate.Id, MapDir.South);
        Assert.NotNull(south);
        Assert.Equal(2, south.ToId);
        Assert.False(south.Tested); // linked, not walked
        Assert.Equal(gate.Id, Link(2, MapDir.North)!.ToId); // the stub is used for the way back
        Assert.DoesNotContain(_map.Database.ExitsFrom(2), e => e.IsStub && e.Direction == MapDir.North);
    }

    [Fact]
    public void Only_stub_exits_and_the_exits_the_MUD_lists_are_connected()
    {
        Tracker.Options.AutoConnect = AutoConnectMode.NotDiagonals;
        Tracker.Options.AutoConnectKeypadOnly = false;
        // Room 2 has no exit north: with Only autoconnect stub exits (ConnectStub, on) it is not linked.
        var gate = MapNorthThenWest("e", "s");
        Assert.Null(Link(gate.Id, MapDir.South));
    }

    [Fact]
    public void A_direction_the_MUD_does_not_list_is_not_connected_even_without_the_stub_rule()
    {
        Tracker.Options.AutoConnect = AutoConnectMode.AllDirections;
        Tracker.Options.AutoConnectKeypadOnly = false;
        Tracker.Options.ConnectStub = false;
        var gate = MapNorthThenWest("e", "sw"); // no exit south listed: room 2 stays apart; south-west is room 1
        Assert.Null(Link(gate.Id, MapDir.South));
        Assert.Equal(1, Link(gate.Id, MapDir.SouthWest)!.ToId);
        Assert.Equal(gate.Id, Link(1, MapDir.NorthEast)!.ToId);
    }

    [Fact]
    public void Not_diagonals_and_None_leave_the_diagonal_neighbours_alone()
    {
        Tracker.Options.AutoConnect = AutoConnectMode.NotDiagonals;
        Tracker.Options.AutoConnectKeypadOnly = false;
        Tracker.Options.ConnectStub = false;
        var gate = MapNorthThenWest("e", "sw");
        Assert.Null(Link(gate.Id, MapDir.SouthWest));
    }

    [Fact]
    public void By_default_Auto_Connect_is_only_for_keyboard_creation()
    {
        Tracker.Options.AutoConnect = AutoConnectMode.AllDirections;
        Tracker.Options.ConnectStub = false;
        Assert.True(Tracker.Options.AutoConnectKeypadOnly);
        var gate = MapNorthThenWest("e", "s", "sw");
        Assert.Null(Link(gate.Id, MapDir.South));
        // Keyboard creation calls it for the room it makes (Map mode): now it links south, south-west and south-east.
        Assert.Equal(3, Tracker.AutoConnect(gate, cameFromId: -1));
        Assert.Equal(2, Link(gate.Id, MapDir.South)!.ToId);
        Assert.Equal(1, Link(gate.Id, MapDir.SouthWest)!.ToId);
        Assert.Equal(3, Link(gate.Id, MapDir.SouthEast)!.ToId);
    }

    [Fact]
    public void Auto_Connect_never_changes_the_map_in_Follow_mode()
    {
        Tracker.Options.AutoConnect = AutoConnectMode.AllDirections;
        Tracker.Options.ConnectStub = false;
        Tracker.Mode = MapperMode.Follow;
        var room = _map.Database.GetRoom(5)!;
        foreach (var e in _map.Database.ExitsFrom(5).ToList()) _map.Editor.Unlink(e.Id);
        var exits = _map.Database.Exits.Count();
        Assert.Equal(0, Tracker.AutoConnect(room));
        Assert.Equal(exits, _map.Database.Exits.Count());
    }

    [Fact]
    public void The_maps_default_door_name_and_only_door_command_reach_the_walks()
    {
        _map.Database.ExitKinds.Get(1)!.Script = "open %2;%1";
        _map.Database.ExitsFrom(5).Single(x => x.Direction == MapDir.East).DoorName = "";
        _map.ApplyPreferences(MapPreferences.Parse("[Options]\r\nDefDoor=hatch\r\n"));
        Assert.Equal(["e", "open hatch", "e", "e"], _map.PathFinder.FindPath(4, 6, _map.PathOptions)!.Commands);

        // Only send door command, do not send direction (SendDoorDir): the door script moves you itself.
        _map.ApplyPreferences(MapPreferences.Parse("[Options]\r\nDefDoor=hatch\r\nSendDoorDir=1\r\n"));
        var path = _map.PathFinder.FindPath(4, 6, _map.PathOptions)!;
        Assert.Equal(["e", "open hatch", "e"], path.Commands);
        Assert.Equal(["open hatch", "e"], path.CommandsFor(path.Steps[1]));
        Assert.Equal(".e;.(open hatch;e)", PathSpeedwalk(path, doorsInSpeedwalk: true));
        Assert.Equal(".2e", PathSpeedwalk(path, doorsInSpeedwalk: false)); // no door commands in the string: the move stays
    }

    private string PathSpeedwalk(MapPath path, bool doorsInSpeedwalk) =>
        MapPath.ToSpeedwalk(path.Steps, path.Options with { DoorCommandsInSpeedwalk = doorsInSpeedwalk }, DirectionTable.English);

    [Fact]
    public void The_room_hint_template_fills_in_the_room()
    {
        var room = _map.Database.GetRoom(5)!;
        Assert.Equal("Room 5\n#5", RoomHintTemplate.Format(@"<name>\n#<id>", room));
        Assert.Equal("105 at 240,240", RoomHintTemplate.Format("<VNUM> at <x>,<y>", room));
        // @vars and %functions are the session's: expanded in the template, never in the room's text.
        Assert.Equal("Room 5 (hp 100)", RoomHintTemplate.Format("<name> (hp @hp)", room, t => t.Replace("@hp", "100")));
        room.Name = "Room @hp";
        Assert.Equal("Room @hp", RoomHintTemplate.Format("<name>", room, t => t.Replace("@hp", "100")));
    }
}
