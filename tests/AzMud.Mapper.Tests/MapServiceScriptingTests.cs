using AzMud.Core.Mapping;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Tests;

/// <summary>The optional <see cref="IMapService"/> members behind the zScript mapper commands, on the real map.</summary>
public sealed class MapServiceScriptingTests
{
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);

    private IMapService Svc => _map;

    [Fact]
    public void Roomkind_is_cMUDs_type_plus_flag_bits_and_roomtype_the_type_alone()
    {
        // The user's Aardwolf map has 66 room types: 64 shop, 65 clanexit, 66 inside.
        foreach (var (id, name) in new[] { (63, "temple"), (64, "shop"), (65, "clanexit"), (66, "inside") })
            _map.Editor.AddRoomKind(name, id);
        var room = _map.Database.GetRoom(1)!;
        string Kind() => Svc.GetRoomProperty(1, "kind")!;

        // %roomkind, exactly as cMUD: under 64 the type, else +64 Force Entry and +128 Do Not Enter.
        Svc.SetRoomProperty(1, "kind", "63");
        Assert.Equal("63", Kind());
        Svc.SetRoomProperty(1, "kind", "66"); // Force Entry + type 2, though the map has a type 66
        Assert.Equal(2, room.KindId);
        Assert.True(room.ForceEntry);
        Assert.Equal("66", Kind());
        Svc.SetRoomProperty(1, "kind", "130"); // Do Not Enter + type 2
        Assert.True(room.DoNotEnter);
        Assert.Equal("194", Kind()); // 2 + 64 (still Force Entry) + 128
        Svc.SetRoomProperty(1, "kind", "0"); // resets both
        Assert.False(room.ForceEntry || room.DoNotEnter);
        Svc.SetRoomProperty(1, "kind", "clanexit"); // by name
        Assert.Equal(65, room.KindId);
        Assert.Equal("65", Kind()); // a type of 64 or more reads as itself

        // The type alone: any of the map's types, by number or name, never a flag.
        Svc.SetRoomProperty(1, "type", "66");
        Assert.Equal(66, room.KindId);
        Assert.False(room.ForceEntry || room.DoNotEnter);
        Svc.SetRoomProperty(1, "type", "Shop");
        Assert.Equal(64, room.KindId);
        Svc.SetRoomProperty(1, "type", "nowhere"); // no such type: unchanged
        Assert.Equal(64, room.KindId);
        Assert.Equal("64", Svc.GetRoomProperty(1, "type"));
        Svc.SetRoomProperty(1, "pause", "1");
        Assert.True(room.PauseWalk);
        Assert.Equal("1", Svc.GetRoomProperty(1, "pause"));
    }

    [Fact]
    public void Roomtype_and_the_flag_functions_in_zScript()
    {
        _map.Editor.AddRoomKind("inside", 66);
        var host = new ZScriptMapperTests.ScriptHost(_map);
        var engine = new AzMud.ZScript.ZScriptEngine();
        engine.Initialize(host);
        string Eval(string e) => engine.EvaluateExpression(e).AsString();
        void Run(string s) => engine.Execute(s, new AzMud.Core.Scripting.ScriptContext());
        _map.SetCurrentRoom(1);

        Assert.Equal("66", Eval("%roomtype(, inside)"));
        Assert.Equal("66", Eval("%roomtype()"));
        Assert.Equal("inside", Eval("%roomkindname(%roomtype())"));
        Assert.Equal("0", Eval("%roomforceentry()"));
        Assert.Equal("-1", Eval("%roomtype(, nowhere)"));
        Assert.Contains(host.Errors.Concat(host.Echoes), m => m.Contains("no room type \"nowhere\"", StringComparison.Ordinal));
        Assert.Equal("66", Eval("%roomtype()"));

        Run("#CALL %roomforceentry(, 1);#CALL %roompause(, 1);#CALL %roomdonotenter(2, 1)");
        Assert.True(_map.Database.GetRoom(1)!.ForceEntry);
        Assert.True(_map.Database.GetRoom(1)!.PauseWalk);
        Assert.True(_map.Database.GetRoom(2)!.DoNotEnter);
        Assert.Equal("1", Eval("%roomdonotenter(2)"));
        Run("#CALL %roomforceentry(, 0)");
        Assert.False(_map.Database.GetRoom(1)!.ForceEntry);

        // %roomkind with 64 or more: cMUD's flags, and a warning that says so.
        Run("#CALL %roomkind(3, 66)");
        Assert.Equal(2, _map.Database.GetRoom(3)!.KindId);
        Assert.Contains(host.Errors.Concat(host.Echoes), m => m.Contains("%roomkind: 66 is read as cMUD's flags", StringComparison.Ordinal));
    }

    [Fact]
    public void Force_entry_and_pause_rooms_use_cMUDs_bits()
    {
        // A map the user saved from cMUD with one room of each (October 2026).
        var path = TestMaps.Reference("custom/Aardwolf.dbm");
        if (path is null) return;
        var db = MapDatabase.Load(path);
        var force = db.Rooms.Single(r => r.Name == "Force Entry Sample");
        var pause = db.Rooms.Single(r => r.Name == "Speedwalk Pause Test");
        var dne = db.Rooms.Single(r => r.Name == "Do Not Enter Test");
        Assert.True(force.ForceEntry);
        Assert.False(force.PauseWalk || force.DoNotEnter);
        Assert.True(pause.PauseWalk);
        Assert.False(pause.ForceEntry || pause.DoNotEnter);
        Assert.True(dne.DoNotEnter);
        Assert.False(dne.ForceEntry || dne.PauseWalk);
        Assert.Equal((RoomFlags)4, force.Flags);
        Assert.Equal((RoomFlags)512, pause.Flags);
    }

    [Fact]
    public void Door_on_an_existing_link_and_on_a_new_stub()
    {
        Assert.True(Svc.SetDoor(1, "e", "gate"));
        var exit = _map.Database.FindExit(1, MapDir.East)!;
        Assert.Equal(1, exit.KindId);
        Assert.Equal("gate", Svc.DoorName(1, "e"));
        // "The door is closed": no room behind yet, so the door goes on a new unexplored stub.
        Assert.True(Svc.SetDoor(1, "north"));
        var stub = _map.Database.FindExit(1, MapDir.North)!;
        Assert.True(stub.IsStub);
        Assert.Equal(1, stub.KindId);
        Assert.Equal("", Svc.DoorName(1, "n"));
        Assert.Equal("gate", Svc.DoorName(5, "e"));
        Assert.Null(Svc.DoorName(999, "e"));
        _map.Editor.Undo();
        Assert.Null(_map.Database.FindExit(1, MapDir.North));
    }

    [Fact]
    public void Make_room_forms()
    {
        _map.SetCurrentRoom(3);
        var id = Svc.MakeRoom("n", "Temple", "You are in the temple");
        var room = _map.Database.GetRoom(id)!;
        Assert.Equal(("Temple", "You are in the temple"), (room.Name, room.Description));
        Assert.Equal(id, _map.CurrentRoomId);
        Assert.Equal(id, _map.Database.FindExit(3, MapDir.North)!.ToId); // the stub north of room 3 was reused
        Assert.Equal(3, _map.Database.FindExit(id, MapDir.South)!.ToId);

        // From another room: the current room does not move.
        var closet = Svc.MakeRoom("enter|e|exit", "Closet", fromRoomId: 9);
        Assert.Equal(id, _map.CurrentRoomId);
        Assert.Equal(closet, _map.Database.FindExitByCommand(9, "enter")!.ToId);

        // No arguments: the queued direction, filled with the room text tagged so far.
        _map.SetCurrentRoom(7);
        Assert.True(_map.NotifyMove("w"));
        _map.TagRoom("desc", "Dusty.");
        _map.TagRoom("exit", "e, n");
        var made = Svc.MakeRoom("");
        Assert.Empty(_map.Tracker.Queue);
        var west = _map.Database.GetRoom(made)!;
        Assert.Equal("Dusty.", west.Description);
        Assert.Equal(7, _map.Database.FindExit(made, MapDir.East)!.ToId);
        Assert.True(_map.Database.FindExit(made, MapDir.North)!.IsStub);
        Assert.Equal(-1, Svc.MakeRoom("")); // nothing queued
        Assert.Equal(-1, Svc.MakeRoom("sideways"));
    }

    [Fact]
    public void Merge_combines_stacked_rooms()
    {
        // A duplicate of room 5 stacked on it, reached from room 8 (north) and with a note.
        var db = _map.Database;
        var dup = _map.Editor.AddRoom(1, 240, 240, 0, "Room 5 again");
        _map.Editor.LinkRooms(8, MapDir.North, dup.Id, MapDir.South);
        _map.Editor.AddStub(dup.Id, MapDir.East); // duplicated by room 5's real east link
        _map.Editor.AddNote(dup.Id, "found here");
        _map.Editor.ClearHistory();

        Assert.Equal(1, Svc.MergeRooms(5));
        Assert.Null(db.GetRoom(dup.Id));
        Assert.Equal("Room 5", db.GetRoom(5)!.Name);
        Assert.Equal(5, db.FindExit(8, MapDir.North)!.ToId);
        Assert.Equal(8, db.FindExit(5, MapDir.South)!.ToId);
        Assert.Single(db.ExitsFrom(5), e => e.Direction == MapDir.East);
        Assert.Contains("found here", db.GetRoom(5)!.NoteText);
        Assert.Equal(".n", _map.PathFrom(8, 5));
        Assert.Equal(0, Svc.MergeRooms(5));

        _map.Editor.Undo();
        Assert.NotNull(db.GetRoom(dup.Id));
        Assert.Equal(dup.Id, db.FindExit(8, MapDir.North)!.ToId);
    }

    [Fact]
    public void Portals_through_the_interface()
    {
        Assert.True(Svc.SetPortal("cast recall", 3));
        Assert.Equal(3, Svc.GetPortal("cast recall"));
        Assert.False(Svc.SetPortal("nowhere", 999));
        Assert.Equal(true, Svc.PortalEnabled("cast recall", false));
        Assert.Equal(false, Svc.PortalEnabled("cast recall"));
        Assert.True(Svc.RemovePortal("cast recall"));
        Assert.False(Svc.RemovePortal("cast recall"));
        Assert.Equal(-1, Svc.GetPortal("cast recall"));
    }

    [Fact]
    public void Zones_rename_and_switch()
    {
        Assert.Equal([(1, "Town"), (2, "Tower")], Svc.Zones.Select(z => (z.Id, z.Name)));
        Assert.True(Svc.RenameZone(2, "Spire"));
        Assert.Equal("Spire", _map.ZoneName(2));
        Assert.False(Svc.RenameZone(9, "x"));

        _map.SetCurrentRoom(1);
        var id = Svc.SwitchZone("Sewers"); // Follow mode: the zone is created, the room stays
        Assert.Equal(3, Svc.Zones.Count);
        Assert.Equal(1, _map.Database.GetRoom(1)!.ZoneId);
        _map.Tracker.Mode = MapperMode.Map;
        Assert.Equal(id, Svc.SwitchZone("sewers"));
        Assert.Equal(id, _map.Database.GetRoom(1)!.ZoneId); // while mapping the current room moves into it
        Assert.Equal(-1, Svc.SwitchZone(" "));
    }

    [Fact]
    public void Room_links_and_room_portals_through_the_interface()
    {
        Assert.Equal(2, Svc.GetRoomLink(1, "e"));
        Assert.Equal(-2, Svc.GetRoomLink(3, "n"));
        Assert.Equal(-1, Svc.GetRoomLink(1, "n"));
        Assert.True(Svc.SetRoomLink(1, "n", 10, "d"));
        Assert.Equal(10, Svc.GetRoomLink(1, "n"));
        Assert.Equal(1, Svc.GetRoomLink(10, "d"));
        Assert.False(Svc.SetRoomLink(1, "n", 999));
        Assert.False(Svc.SetRoomLink(1, "sideways", 2));
        Assert.True(Svc.SetRoomPortal(1, "climb tree", 9));
        Assert.Equal(9, Svc.GetRoomPortal(1, "climb tree"));
        Assert.Equal(-1, Svc.GetRoomPortal(1, "dig"));
    }

    [Fact]
    public void Room_references_modes_and_vnums()
    {
        _map.SetCurrentRoom(1);
        Assert.True(Svc.UseRoomKeys);
        Assert.Equal(5, Svc.ResolveRoom("5"));
        Svc.UseRoomKeys = false;
        Assert.Equal(5, Svc.ResolveRoom("105"));
        Assert.Equal("105", Svc.FormatRoom(5));
        Assert.Equal(5, Svc.RoomKeyOfVnum(105));
        Assert.Equal(10, Svc.RoomKeyOfVnum(500, "Tower"));
        Assert.Equal(-1, Svc.RoomKeyOfVnum(500, "0")); // current zone only
    }

    [Fact]
    public void Map_filter_counts_and_indexes_rooms()
    {
        Assert.Equal(10, Svc.FilteredRoomCount);
        Svc.MapFilter = "ZoneID = 2";
        Assert.Equal(1, Svc.FilteredRoomCount);
        Assert.Equal(10, Svc.FilteredRoom(1));
        Assert.Equal(-1, Svc.FilteredRoom(2));
        Svc.MapFilter = "ZoneID = 1 AND Cost > 1";
        Assert.Equal([8], Enumerable.Range(1, Svc.FilteredRoomCount).Select(Svc.FilteredRoom));
        Svc.MapFilter = "";
        Assert.Equal(3, Svc.FilteredRoom(3));
        Assert.Equal([4], Svc.QueryRooms("RefNum = 104"));
    }

    [Fact]
    public void Queue_requeue_and_move()
    {
        _map.SetCurrentRoom(1);
        _map.NotifyMove("e");
        Assert.Equal(["e"], Svc.PendingMoves);
        Assert.Equal(2, Svc.NextRoomId);
        // #TELEPORT 4 noclear;#QUEUE: the queued east now starts from room 4.
        Assert.True(Svc.SetCurrentRoom(4, clearQueue: false));
        Svc.RequeueMoves([]);
        Assert.Equal(5, Svc.NextRoomId);
        Svc.RequeueMoves(["s"]);
        Assert.Equal(["s", "e"], Svc.PendingMoves);
        Assert.Equal(7, Svc.NextRoomId);
        Assert.Equal(8, _map.Tracker.Queue[1].ExpectedRoomId);

        Assert.True(Svc.MoveCurrentRoom("n"));
        Assert.Equal(1, _map.CurrentRoomId);
        Assert.Equal(2, Svc.PendingMoves.Count);
        Assert.True(Svc.MoveCurrentRoom("east", clearQueue: true));
        Assert.Empty(Svc.PendingMoves);
        Assert.False(Svc.MoveCurrentRoom("n")); // no link
    }

    [Fact]
    public void Recall_room_highlight_and_walk_mode()
    {
        Assert.Equal(-1, Svc.RecallRoomId);
        _map.ApplyPreferences(MapPreferences.Parse("[Startup]\r\nStartRoom=4\r\n[Options]\r\nMapSpeed=2\r\n"));
        Assert.Equal(4, Svc.RecallRoomId);
        Assert.Equal(2, Svc.WalkMode);
        Svc.WalkMode = 0;
        Assert.Equal(0, _map.Preferences.MapSpeed);

        var raised = 0;
        _map.PathHighlighted += (_, _) => raised++;
        Svc.HighlightPath([1, 2, 999]);
        Assert.Equal([1, 2], _map.HighlightedRooms);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void Tagged_rooms_reach_the_tracker()
    {
        _map.SetCurrentRoom(1);
        _map.NotifyMove("e");
        Svc.TagRoom("name", "Room 2");
        Svc.TagRoom("exit", "w, e, s");
        Assert.Equal(1, _map.CurrentRoomId);
        Svc.TagRoom("prompt", "> ");
        Assert.Equal(2, _map.CurrentRoomId);

        // Without a prompt tag the next command completes the room.
        _map.NotifyMove("e");
        Svc.TagRoom("name", "Room 3");
        _map.NotifyMove("s");
        Assert.Equal(3, _map.CurrentRoomId);
        Assert.Equal(["s"], Svc.PendingMoves);

        // Flags are stored as the room's user flags while mapping.
        _map.Tracker.Mode = MapperMode.Map;
        Svc.TagRoom("name", "Room 6");
        Svc.TagRoom("flags", "dark");
        _map.CompleteTaggedRoom();
        Assert.Equal(6, _map.CurrentRoomId);
        Assert.Equal("dark", _map.GetRoomProperty(6, "roomflags"));
    }

    [Fact]
    public void Nomap_lines_are_ignored_by_the_text_capture()
    {
        var capture = new ParagraphRoomCapture();
        using var attached = _map.Tracker.Attach(capture);
        var rooms = new List<RoomObservation>();
        capture.RoomDetected += (_, o) => rooms.Add(o);
        _map.SetCurrentRoom(1);
        _map.NotifyMove("e");
        capture.ProcessLine("(It is raining)");
        Svc.IgnoreLine("(It is raining)"); // a #NOMAP trigger runs after the line reached the capture
        Svc.IgnoreLine("Zugg gossips 'hi'"); // ... or before
        capture.ProcessLine("Zugg gossips 'hi'");
        capture.ProcessLine("Room 2");
        capture.ProcessLine("[Exits: w e s]");
        Assert.Equal("Room 2", rooms.Single().Name);
        Assert.Equal(2, _map.CurrentRoomId);
    }

    [Fact]
    public void Look_reloads_the_current_room()
    {
        Assert.Equal("look", Svc.LookCommand);
        Svc.LookCommand = "l";
        Assert.Equal("l", _map.Preferences.LookCommand);
        _map.SetCurrentRoom(1);
        Svc.ExpectLook(MapLookMode.Reload);
        _map.OnRoomInfo(new RoomObservation { Name = "Temple Square", Description = "A wide square.", Exits = [new("e"), new("s"), new("n")] });
        var room = _map.Database.GetRoom(1)!;
        Assert.Equal(("Temple Square", "A wide square."), (room.Name, room.Description));
        Assert.True(_map.Database.FindExit(1, MapDir.North)!.IsStub);
        Assert.Null(_map.Tracker.PendingLook);
    }

    [Fact]
    public void Look_does_not_give_the_current_room_another_rooms_real_vnum()
    {
        // Room 10 (another zone) has vnum 500 from the MUD; a reload in room 1 that reports 500 must not copy it.
        var tower = _map.Database.GetRoom(10)!;
        tower.Flags |= RoomFlags.RealVnum;
        _map.SetCurrentRoom(1);
        Svc.ExpectLook(MapLookMode.Reload);
        _map.OnRoomInfo(new RoomObservation { Name = "Room 1", Vnum = 500 });
        Assert.Equal(101, _map.Database.GetRoom(1)!.Vnum);
        Assert.Equal([10], _map.Database.RoomsByVnum(500).Select(r => r.Id));
        // The marker was wrong: the look finds the room that has the MUD's number instead (as #FIND does).
        Assert.Equal(10, _map.CurrentRoomId);
        // A number no room has is taken.
        _map.SetCurrentRoom(1);
        Svc.ExpectLook(MapLookMode.Reload);
        _map.OnRoomInfo(new RoomObservation { Name = "Room 1", Vnum = 777 });
        Assert.Equal(777, _map.Database.GetRoom(1)!.Vnum);
    }

    [Fact]
    public void Find_locates_the_room_from_the_look_output()
    {
        // #FIND (no arguments): the lead calls ExpectLook(Find) and sends LookCommand.
        _map.SetCurrentRoom(1);
        Svc.ExpectLook(MapLookMode.Find);
        _map.OnRoomInfo(new RoomObservation { Name = "Room 6", Description = "Description of room 6.\r\nSecond line." });
        Assert.Equal(6, _map.CurrentRoomId);
        Svc.ExpectLook(MapLookMode.Find);
        _map.OnRoomInfo(new RoomObservation { Name = "Tower Top" }); // unique name, no description
        Assert.Equal(10, _map.CurrentRoomId);
        Svc.ExpectLook(MapLookMode.Find);
        var lost = _map.OnRoomInfo(new RoomObservation { Name = "Nowhere" });
        Assert.Equal(TrackOutcome.Lost, lost.Outcome);
        Assert.Equal(10, _map.CurrentRoomId);
    }

    [Fact]
    public void Parse_mode_brief_ignores_descriptions()
    {
        _map.Tracker.Mode = MapperMode.Map;
        _map.SetCurrentRoom(3);
        Svc.ParseMode = 1;
        Assert.Equal(1, _map.Tracker.Options.ParseMode);
        _map.NotifyMove("n"); // the unexplored stub north of room 3
        _map.OnRoomInfo(new RoomObservation { Name = "North Room", Description = "Should be ignored." });
        var created = _map.Database.GetRoom(_map.CurrentRoomId)!;
        Assert.Equal("North Room", created.Name);
        Assert.Equal("", created.Description);
        Svc.ParseMode = 2; // look: descriptions only from look output
        _map.OnRoomInfo(new RoomObservation { Name = "North Room", Description = "From look." });
        Assert.Equal("From look.", created.Description);
    }

    [Fact]
    public void Map_lock_follows_the_mode()
    {
        Assert.Equal(true, Svc.MapLocked);
        _map.Tracker.Mode = MapperMode.Map;
        Assert.Equal(false, Svc.MapLocked);
        Svc.MapLocked = true;
        Assert.True(_map.Locked);
        _map.Tracker.Mode = MapperMode.Follow;
        _map.Tracker.Mode = MapperMode.Map;
        Assert.False(_map.Locked);
    }

    [Fact]
    public void Configuration_files_next_to_the_map()
    {
        var dir = Path.GetDirectoryName(_map.Database.FilePath!)!;
        File.WriteAllText(Path.Combine(dir, "brief.zfg"), "ParseMode=1\r\nLookCommand=glance\r\n");
        Assert.True(Svc.LoadConfiguration("brief"));
        Assert.Equal(1, Svc.ParseMode);
        Assert.Equal("glance", Svc.LookCommand);
        Assert.True(_map.Preferences.AutoDoor); // keys the file does not set keep their values
        Assert.False(Svc.LoadConfiguration("missing"));
        Assert.True(Svc.LoadConfiguration("../../etc/brief")); // only the file name is used: always the map's folder
        Assert.True(Svc.LoadConfiguration("brief.zfg"));
    }

    [Fact]
    public void Location_markers_and_room_counts()
    {
        Svc.SetLocation("Dog", 6);
        Assert.Equal(6, _map.ResolveRoom(":Dog"));
        Svc.RemoveLocation("Dog");
        Assert.Equal(-1, _map.ResolveRoom(":Dog"));
        _map.SetRoomProperty(2, "mobs", "3");
        Assert.Equal("3", _map.GetRoomProperty(2, "roommob"));
        Assert.Equal("0", _map.GetRoomProperty(2, "objects"));
        _map.SetRoomProperty(2, "kind", "128");
        Assert.Equal("128", _map.GetRoomProperty(2, "kind"));
    }
}
