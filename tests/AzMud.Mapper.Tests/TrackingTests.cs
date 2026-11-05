using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Tests;

public sealed class TrackingTests
{
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);

    private RoomTracker Tracker => _map.Tracker;

    private static RoomObservation Room(string name, int? vnum = null, params string[] exits) =>
        new() { Name = name, Vnum = vnum, Exits = exits.Length == 0 ? null : exits.Select(e => new ObservedExit(e)).ToList() };

    [Fact]
    public void Move_is_queued_and_confirmed_by_room_arrival()
    {
        var changes = new List<int>();
        _map.CurrentRoomChanged += (_, id) => changes.Add(id);
        Assert.True(_map.SetCurrentRoom(1));
        Assert.False(Tracker.NotifyMove("say hello"));
        Assert.True(Tracker.NotifyMove("e"));
        Assert.Single(Tracker.Queue);
        Assert.Equal(2, Tracker.Queue[0].ExpectedRoomId);
        Assert.Equal(1, _map.CurrentRoomId); // not yet confirmed
        var r = Tracker.OnRoomInfo(Room("Room 2"));
        Assert.Equal(TrackOutcome.Moved, r.Outcome);
        Assert.Equal(2, _map.CurrentRoomId);
        Assert.Empty(Tracker.Queue);
        Assert.Equal([1, 2], changes);
    }

    [Fact]
    public void Several_queued_moves_predict_along_the_map()
    {
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("east");
        Tracker.NotifyMove("s");
        Tracker.NotifyMove("s");
        Assert.Equal([2, 5, -1], Tracker.Queue.Select(q => q.ExpectedRoomId)); // 5 has no south exit
        Tracker.OnRoomInfo(Room("Room 2"));
        Tracker.ConfirmMove(); // #OK
        Assert.Equal(5, Tracker.CurrentRoomId);
    }

    [Fact]
    public void Nodir_cancels_the_last_move_and_nodir_1_clears_the_queue()
    {
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("e");
        Tracker.NotifyMove("n"); // no exit north from 2: "You can't go that way"
        _map.CancelMove();
        Assert.Single(Tracker.Queue);
        Assert.Equal("e", Tracker.Queue[0].Command);
        Tracker.NotifyMove("w");
        Tracker.CancelMove(all: true);
        Assert.Empty(Tracker.Queue);
        Tracker.OnRoomInfo(Room("Room 1")); // a 'look' does not move us
        Assert.Equal(1, Tracker.CurrentRoomId);
    }

    [Fact]
    public void Vnum_identifies_the_room_even_after_a_desync()
    {
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("e");
        var r = Tracker.OnRoomInfo(new RoomObservation { Vnum = 109, Name = "Room 9" }); // got summoned
        Assert.Equal(9, Tracker.CurrentRoomId);
        Assert.Equal(TrackOutcome.Relocated, r.Outcome);
    }

    [Fact]
    public void A_zmud_era_room_number_does_not_override_the_link_walked()
    {
        // Old maps number rooms per zone (cMUD's RefNum is only unique within a zone): the MUD's real room number can be
        // another room's. Room 2 has no number of its own; room 5 happens to carry the one the MUD sends for room 2.
        _map.Database.GetRoom(2)!.Vnum = 0;
        _map.Database.GetRoom(5)!.Vnum = 777;
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("e");
        var r = Tracker.OnRoomInfo(Room("Room 2", vnum: 777));
        Assert.Equal(TrackOutcome.Moved, r.Outcome);
        Assert.Equal(2, Tracker.CurrentRoomId);

        // Nor when both rooms carry such numbers and share the name (a forest of same-named rooms, numbered by key).
        _map.Database.GetRoom(5)!.Name = "Room 3";
        Tracker.NotifyMove("e");
        r = Tracker.OnRoomInfo(Room("Room 3", vnum: 777)); // room 3 has 103; room 5, also "Room 3", has 777
        Assert.Equal(3, Tracker.CurrentRoomId);
        Tracker.SetCurrentRoom(2);
        _map.Database.GetRoom(5)!.Name = "Room 5";

        // A room with such a number is not taken when its name disagrees with the MUD's either.
        Tracker.NotifyMove("s");
        r = Tracker.OnRoomInfo(Room("Room 5", vnum: 101)); // room 1's number, room 5's name
        Assert.Equal(5, Tracker.CurrentRoomId);
        Assert.Equal(TrackOutcome.Moved, r.Outcome);
    }

    [Fact]
    public void Fast_mode_moves_the_marker_as_each_direction_is_sent_and_ignores_the_mud()
    {
        _map.WalkMode = 0; // cMUD's Fast (MapSpeed 0)
        Assert.True(Tracker.Options.FastMoves);
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("e");
        Assert.Equal(2, Tracker.CurrentRoomId); // at once, along the map's link
        Assert.Empty(Tracker.Queue);
        Tracker.NotifyMove("s");
        Assert.Equal(5, Tracker.CurrentRoomId);

        // The MUD's room output neither confirms nor moves it (a desync stays a desync, as in cMUD).
        Assert.Equal(TrackOutcome.Stayed, Tracker.OnRoomInfo(Room("Room 9", vnum: 109)).Outcome);
        Assert.Equal(5, Tracker.CurrentRoomId);

        // No link that way: the marker stays where it is.
        Tracker.NotifyMove("se");
        Assert.Equal(5, Tracker.CurrentRoomId);

        // #FIND still reads the room.
        Tracker.PendingLook = AzMud.Core.Mapping.MapLookMode.Find;
        Tracker.OnRoomInfo(Room("Room 9", vnum: 109));
        Assert.Equal(9, Tracker.CurrentRoomId);

        // Map mode needs the room output: it is followed again.
        Tracker.Mode = MapperMode.Map;
        Tracker.NotifyMove("w");
        Assert.Equal(9, Tracker.CurrentRoomId);
        Tracker.OnRoomInfo(Room("Room 8"));
        Assert.Equal(8, Tracker.CurrentRoomId);

        _map.WalkMode = 1;
        Assert.False(Tracker.Options.FastMoves);
    }

    [Fact]
    public void Walking_in_Follow_mode_records_the_muds_vnum_as_cMUD_does()
    {
        // cMUD v3: rooms of old maps get the MUD's vnum as you walk them (Safe and Slow; Fast one step at a time).
        // azMUD does it only when asked (MapRecordVnums): by default Follow mode does not write to the map.
        Tracker.Options.UpdateVnumsWhileFollowing = true;
        var room2 = _map.Database.GetRoom(2)!;
        room2.Vnum = 7; // a zMUD-era per-zone number
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("e");
        Tracker.OnRoomInfo(Room("Room 2", vnum: 32001));
        Assert.Equal(2, Tracker.CurrentRoomId);
        Assert.Equal(32001, room2.Vnum);
        Assert.True(room2.Flags.HasFlag(RoomFlags.RealVnum));

        // Not when the name disagrees (the map may be wrong about the link), nor over a real vnum.
        Tracker.NotifyMove("s");
        Tracker.OnRoomInfo(Room("Somewhere else", vnum: 32002));
        Assert.Equal(105, _map.Database.GetRoom(5)!.Vnum);
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("e");
        Tracker.OnRoomInfo(Room("Room 2", vnum: 32009));
        Assert.Equal(32001, room2.Vnum);

        // Fast: one step at a time updates; the room output of several steps sent together does not.
        _map.WalkMode = 0;
        var room3 = _map.Database.GetRoom(3)!;
        Tracker.NotifyMove("e"); // 2 -> 3
        Tracker.OnRoomInfo(Room("Room 3", vnum: 32003));
        Assert.Equal(32003, room3.Vnum);
        Tracker.NotifyMove("s"); // 3 -> 6
        Tracker.NotifyMove("s"); // 6 -> 9
        Tracker.NotifyMove("w"); // 9 -> 8
        Tracker.OnRoomInfo(Room("Room 6", vnum: 32006));
        Tracker.OnRoomInfo(Room("Room 9", vnum: 32009));
        Tracker.OnRoomInfo(Room("Room 8", vnum: 32008));
        Assert.Equal(106, _map.Database.GetRoom(6)!.Vnum);
        Assert.Equal(109, _map.Database.GetRoom(9)!.Vnum);
        Assert.Equal(108, _map.Database.GetRoom(8)!.Vnum);
        // One step on its own again: it updates the room that step reached.
        Tracker.NotifyMove("w"); // 8 -> 7
        Tracker.OnRoomInfo(Room("Room 7", vnum: 32007));
        Assert.Equal(32007, _map.Database.GetRoom(7)!.Vnum);
    }

    [Fact]
    public void Following_writes_nothing_to_the_map_by_default()
    {
        var room2 = _map.Database.GetRoom(2)!;
        room2.Vnum = 7;
        var revision = _map.Database.Revision;
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("e");
        Tracker.OnRoomInfo(Room("Room 2", vnum: 32001, "north", "east", "south", "west", "up"));
        Assert.Equal(2, Tracker.CurrentRoomId);
        Assert.Equal(7, room2.Vnum);
        Assert.Equal(revision, _map.Database.Revision);
    }

    [Fact]
    public void A_look_is_forgotten_after_a_move_and_never_rewrites_a_room_with_another_name()
    {
        Tracker.SetCurrentRoom(1);
        // #LOOK, then the player moves before the MUD's answer is read as a room: the look does not apply later.
        Tracker.PendingLook = AzMud.Core.Mapping.MapLookMode.Reload;
        Tracker.NotifyMove("e");
        Assert.Null(Tracker.PendingLook);
        Tracker.OnRoomInfo(Room("Room 2"));

        // A look answered with another room's real vnum (the marker was on a room of the same name): that room is found,
        // nothing is rewritten.
        var room2 = _map.Database.GetRoom(2)!;
        var name2 = room2.Name;
        _map.Database.GetRoom(9)!.Flags |= RoomFlags.RealVnum;
        Tracker.PendingLook = AzMud.Core.Mapping.MapLookMode.Reload;
        Tracker.OnRoomInfo(new RoomObservation { Name = "Room 2", Vnum = 109 });
        Assert.Equal(name2, room2.Name);
        Assert.Equal(102, room2.Vnum);
        Assert.Equal(9, Tracker.CurrentRoomId);
    }

    [Fact]
    public void Without_vnum_matching_the_room_is_followed_by_its_links_and_name()
    {
        Tracker.Options.UseVnumMatching = false;
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("e");
        Tracker.OnRoomInfo(Room("Room 2", vnum: 109)); // room 9's number: not used
        Assert.Equal(2, Tracker.CurrentRoomId);
    }

    [Fact]
    public void A_vnum_loaded_from_the_mud_still_wins_over_the_link()
    {
        // RealVnum: the number came from the MUD (GMCP), so it identifies the room even when the map's link disagrees.
        var room5 = _map.Database.GetRoom(5)!;
        room5.Vnum = 777;
        room5.Flags |= RoomFlags.RealVnum;
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("e");
        var r = Tracker.OnRoomInfo(Room("Room 2", vnum: 777));
        Assert.Equal(5, Tracker.CurrentRoomId);
        Assert.Equal(TrackOutcome.Relocated, r.Outcome);
    }

    [Fact]
    public void Unsolicited_room_is_relocated_by_unique_name_and_description()
    {
        Tracker.SetCurrentRoom(1);
        var r = Tracker.OnRoomInfo(new RoomObservation { Name = "Room 7", Description = "Description of room 7.\r\nSecond line." });
        Assert.Equal(TrackOutcome.Relocated, r.Outcome);
        Assert.Equal(7, Tracker.CurrentRoomId);
    }

    [Fact]
    public void Non_standard_exit_and_portal_commands_are_movements()
    {
        Tracker.SetCurrentRoom(6);
        Assert.True(Tracker.NotifyMove("enter portal"));
        Tracker.OnRoomInfo(Room("Tower Top"));
        Assert.Equal(10, Tracker.CurrentRoomId);

        _map.Editor.SetPortal("recall", 1);
        Assert.True(Tracker.NotifyMove("recall"));
        Tracker.OnRoomInfo(Room("Room 1"));
        Assert.Equal(1, Tracker.CurrentRoomId);
    }

    [Fact]
    public void Follow_mode_does_not_create_rooms()
    {
        Tracker.SetCurrentRoom(3);
        Tracker.NotifyMove("n"); // stub
        var r = Tracker.OnRoomInfo(Room("Unknown Place"));
        Assert.Equal(TrackOutcome.Lost, r.Outcome);
        Assert.Equal(3, Tracker.CurrentRoomId);
        Assert.Equal(10, _map.Database.Rooms.Count);
    }

    [Fact]
    public void Automapping_places_new_rooms_at_neighbour_coordinates_and_links_both_ways()
    {
        Tracker.Mode = MapperMode.Map;
        Tracker.SetCurrentRoom(3); // at (480, 0), stub north
        Tracker.NotifyMove("n");
        var r = Tracker.OnRoomInfo(Room("North Tower", null, "s", "e"));
        Assert.Equal(TrackOutcome.Created, r.Outcome);
        var room = r.Room!;
        Assert.Equal((480, -240, 0), (room.X, room.Y, room.Z));
        Assert.Equal(1, room.ZoneId);
        Assert.Equal(room.Id, Tracker.CurrentRoomId);

        // The stub north of room 3 was reused and paired.
        var north = _map.Database.ExitsFrom(3).Single(e => e.Direction == MapDir.North);
        Assert.Equal(room.Id, north.ToId);
        Assert.False(north.IsStub);
        var back = north.Reverse!;
        Assert.Equal(MapDir.South, back.Direction);
        Assert.Equal(3, back.ToId);
        // Observed exit east became an unexplored stub.
        Assert.True(_map.Database.ExitsFrom(room.Id).Single(e => e.Direction == MapDir.East).IsStub);

        // Up goes one level up at the same X/Y.
        Tracker.NotifyMove("u");
        var up = Tracker.OnRoomInfo(Room("Attic")).Room!;
        Assert.Equal((480, -240, 1), (up.X, up.Y, up.Z));

        // Walking back down follows the existing link instead of creating a room.
        Tracker.NotifyMove("d");
        Assert.Equal(TrackOutcome.Moved, Tracker.OnRoomInfo(Room("North Tower")).Outcome);
        Assert.Equal(room.Id, Tracker.CurrentRoomId);
    }

    [Fact]
    public void Automapping_connects_to_an_existing_room_at_the_target_position()
    {
        Tracker.Mode = MapperMode.Map;
        // Remove the 2<->3 link: walking east from 2 should reconnect to room 3 (same name, no exit back).
        foreach (var e in _map.Database.ExitsFrom(2).Where(x => x.ToId == 3).ToList()) _map.Editor.Unlink(e.Id);
        Tracker.SetCurrentRoom(2);
        Tracker.NotifyMove("e");
        var r = Tracker.OnRoomInfo(Room("Room 3"));
        Assert.Equal(3, r.Room!.Id);
        Assert.Equal(10, _map.Database.Rooms.Count);
        Assert.Equal(3, _map.Database.FindExit(2, MapDir.East)!.ToId);
    }

    [Fact]
    public void Coming_back_down_a_one_way_up_link_reconnects_and_pairs_it()
    {
        Tracker.Mode = MapperMode.Map;
        Tracker.SetCurrentRoom(4);
        Tracker.NotifyMove("u");
        var roof = Tracker.OnRoomInfo(Room("Roof", null, "n", "s")).Room!; // no "d" listed: one-way up
        var up = _map.Database.FindExit(4, MapDir.Up)!;
        Assert.True(up.IsOneWay);
        Tracker.NotifyMove("d");
        var r = Tracker.OnRoomInfo(Room("Room 4"));
        Assert.Equal(4, r.Room!.Id);
        Assert.Equal(11, _map.Database.Rooms.Count);
        var down = _map.Database.FindExit(roof.Id, MapDir.Down)!;
        Assert.Equal(4, down.ToId);
        Assert.Equal(up.Id, down.ReverseId);
        Assert.Equal(down.Id, up.ReverseId);
    }

    [Fact]
    public void Map_dir_syntax_creates_an_other_exit_placed_in_the_given_direction()
    {
        Tracker.Mode = MapperMode.Map;
        Tracker.SetCurrentRoom(9); // (480, 480)
        Assert.True(Tracker.NotifyMove(">enter hole>e"));
        var room = Tracker.OnRoomInfo(Room("Hole")).Room!;
        Assert.Equal((720, 480), (room.X, room.Y));
        var exit = _map.Database.FindExitByCommand(9, "enter hole")!;
        Assert.Equal(room.Id, exit.ToId);
        Assert.True(exit.IsOneWay);
        // Next time the plain command follows the link.
        Tracker.SetCurrentRoom(9);
        Assert.True(Tracker.NotifyMove("enter hole"));
        Assert.Equal(room.Id, Tracker.Queue[0].ExpectedRoomId);
    }

    [Fact]
    public void Gmcp_room_info_is_parsed_and_automaps_with_vnums_and_exits()
    {
        var obs = RoomObservation.FromGmcpRoomInfo("""
            {"num": 32418, "name": "The Grand City of Aylor", "zone": "aylor", "terrain": "city",
             "details": "", "exits": {"n": 32419, "s": 101, "e": 102}, "coord": {"id": 0, "x": 30, "y": 19, "cont": 0}}
            """)!;
        Assert.Equal(32418, obs.Vnum);
        Assert.Equal("aylor", obs.Zone);
        Assert.Equal(3, obs.Exits!.Count);
        Assert.Equal((30, 19), obs.Coordinates);

        // Room 2's number was loaded from the MUD (cMUD flags such rooms): GMCP's exit numbers may link to it.
        _map.Database.GetRoom(2)!.Flags |= RoomFlags.RealVnum;
        Tracker.Mode = MapperMode.Map;
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("n");
        var created = Tracker.OnRoomInfo(obs).Room!;
        Assert.Equal(32418, created.Vnum);
        Assert.True(created.Flags.HasFlag(RoomFlags.RealVnum));
        Assert.Equal((0, -240), (created.X, created.Y));
        // South is the way back; GMCP said east leads to vnum 102 (room 2 of the grid): linked directly.
        Assert.Equal(1, _map.Database.FindExit(created.Id, MapDir.South)!.ToId);
        Assert.Equal(2, _map.Database.FindExit(created.Id, MapDir.East)!.ToId);
        Assert.True(_map.Database.FindExit(created.Id, MapDir.North)!.IsStub);

        // Revisiting by vnum.
        Tracker.SetCurrentRoom(5);
        Assert.Equal(TrackOutcome.Relocated, Tracker.OnRoomInfo(obs).Outcome);
        Assert.Equal(created.Id, Tracker.CurrentRoomId);
    }

    [Fact]
    public void Gmcp_exit_numbers_do_not_link_to_rooms_whose_number_is_not_the_muds()
    {
        // An old map's per-zone number (no RealVnum flag) says nothing about which room GMCP's exit leads to.
        var obs = RoomObservation.FromGmcpRoomInfo("""
            {"num": 32418, "name": "The Grand City of Aylor", "zone": "aylor", "exits": {"s": 101, "e": 102}}
            """)!;
        Tracker.Mode = MapperMode.Map;
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("n");
        var created = Tracker.OnRoomInfo(obs).Room!;
        Assert.NotEqual(2, _map.Database.FindExit(created.Id, MapDir.East)?.ToId);
    }

    [Fact]
    public void Tag_accumulator_builds_observations_from_mxp_tags()
    {
        var acc = new RoomTagAccumulator();
        acc.Name("Room 2");
        acc.Description("Description of room 2.");
        acc.Exits("east, south and west");
        acc.Vnum("102");
        var obs = acc.Complete()!;
        Assert.Equal("Room 2", obs.Name);
        Assert.Equal(102, obs.Vnum);
        Assert.Equal(["east", "south", "west"], obs.Exits!.Select(e => e.Direction));
        Assert.Null(acc.Complete());
    }

    [Theory]
    [InlineData("[Exits: north east (south)]", "north,east,south")]
    [InlineData("Obvious exits: n, e and d.", "n,e,d")]
    [InlineData("[ Exits: none ]", "")]
    public void Exit_lines_are_parsed(string line, string expected)
    {
        var exits = ExitParser.Parse(line);
        Assert.Equal(expected.Length == 0 ? [] : expected.Split(','), exits.Select(e => e.Direction));
        if (line.Contains("(south)")) Assert.True(exits.Single(e => e.Direction == "south").IsDoor);
    }

    [Fact]
    public void Text_capture_detects_rooms_between_prompts()
    {
        var capture = new ParagraphRoomCapture();
        using var link = Tracker.Attach(capture);
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("s");
        capture.ProcessLine("<100hp 50m 200mv>", isPrompt: true);
        capture.ProcessLine("Room 4");
        capture.ProcessLine("Description of room 4.");
        capture.ProcessLine("Second line.");
        capture.ProcessLine("[Exits: north east south]");
        Assert.Equal(4, Tracker.CurrentRoomId);
        Assert.Equal("Description of room 4.\r\nSecond line.", Tracker.LastObservation!.Description);
        // Chatter while no move is queued is ignored.
        capture.ProcessLine("Bob says: exits: all over the place");
        Assert.Equal(4, Tracker.CurrentRoomId);
    }

    [Fact]
    public void Prompt_heuristic()
    {
        Assert.True(ParagraphRoomCapture.LooksLikePrompt("<1000/1000hp 500/500m 300mv>"));
        Assert.True(ParagraphRoomCapture.LooksLikePrompt("[100 hp 100 mana]"));
        Assert.False(ParagraphRoomCapture.LooksLikePrompt("The Temple of Midgaard"));
    }

    [Fact]
    public void Automapping_can_be_undone_as_one_step()
    {
        Tracker.Mode = MapperMode.Map;
        Tracker.SetCurrentRoom(9);
        Tracker.NotifyMove("s");
        var room = Tracker.OnRoomInfo(Room("Cellar", null, "n")).Room!;
        Assert.NotNull(_map.Database.GetRoom(room.Id));
        _map.Editor.Undo();
        Assert.Null(_map.Database.GetRoom(room.Id));
        Assert.Null(_map.Database.FindExit(9, MapDir.South));
    }
}
