using System.Security.Cryptography;
using AzMud.Core.Mapping;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Tests;

/// <summary>
/// The map lock as the master switch (<see cref="MapService.EnforceLock"/>, the App's Edit map): while locked nothing writes
/// the map. The regression of the user's session (October 2026): Follow mode, Edit map off, the marker on the wrong room;
/// Refresh (#LOOK) renamed that room after the one the player stood in and gave it that room's up and down exits.
/// </summary>
public sealed class MapLockTests
{
    private static MapService Locked(string path)
    {
        var map = new MapService(MapDatabase.Load(path), DirectionTable.English) { EnforceLock = true };
        Assert.True(map.Locked); // Follow mode
        return map;
    }

    private static string Hash(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    [Fact]
    public void Look_in_Follow_mode_with_the_map_locked_only_finds_the_room_and_writes_nothing()
    {
        var path = TestMaps.Grid();
        var hash = Hash(path);
        var map = Locked(path);
        var db = map.Database;
        var changes = 0;
        db.Changed += (_, _) => changes++;
        map.SetCurrentRoom(1); // the marker is on "Room 1"; the player stands in "Room 5"
        map.ExpectLook(MapLookMode.Reload);
        map.Tracker.OnRoomInfo(new RoomObservation
        {
            Name = "Room 5", Description = "Description of room 5.\r\nSecond line.",
            Exits = [new ObservedExit("up", null, false), new ObservedExit("down", null, false), new ObservedExit("east", null, true)],
        });
        Assert.Equal(5, map.CurrentRoomId); // found, as #FIND finds it
        Assert.Equal("Room 1", db.GetRoom(1)!.Name);
        Assert.DoesNotContain(db.ExitsFrom(1), e => e.Direction is MapDir.Up or MapDir.Down);
        Assert.Equal(0, changes);
        Assert.False(db.HasChanges);
        map.Save();
        Assert.Equal(hash, Hash(path));

        // A room the map does not have: lost, still nothing written.
        map.ExpectLook(MapLookMode.Reload);
        map.Tracker.OnRoomInfo(new RoomObservation { Name = "Somewhere Else Entirely", Exits = [new ObservedExit("up", null, false)] });
        Assert.Equal(0, changes);
    }

    [Fact]
    public void A_locked_map_refuses_every_edit_undo_and_Map_mode_rooms()
    {
        var map = Locked(TestMaps.Grid());
        var db = map.Database;
        Assert.Throws<MapLockedException>(() => map.Editor.AddZone("X"));
        Assert.Throws<MapLockedException>(() => map.SetRoomProperty(1, "name", "X"));
        Assert.False(map.Editor.Undo());

        // Map mode unlocks (cMUD), but the lock still wins when it is set again.
        map.Tracker.Mode = MapperMode.Map;
        Assert.False(map.Locked);
        map.Locked = true;
        var rooms = db.Rooms.Count;
        map.SetCurrentRoom(3);
        map.Tracker.NotifyMove("n");
        map.Tracker.OnRoomInfo(new RoomObservation { Name = "Hill Top", Exits = [new ObservedExit("south", null, false)] });
        Assert.Equal(rooms, db.Rooms.Count);
        Assert.Equal(0, map.Tracker.AutoConnect(db.GetRoom(3)!));

        map.Locked = false;
        map.Tracker.NotifyMove("n");
        map.Tracker.OnRoomInfo(new RoomObservation { Name = "Hill Top", Exits = [new ObservedExit("south", null, false)] });
        Assert.Equal(rooms + 1, db.Rooms.Count);

        // Without EnforceLock (a standalone service, as scripts see %maplocked) the lock is only the map view's.
        var free = new MapService(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);
        Assert.True(free.Locked);
        free.SetRoomProperty(1, "name", "Renamed");
        Assert.Equal("Renamed", free.Database.GetRoom(1)!.Name);
    }

    [Fact]
    public void Scripts_switch_portals_on_a_locked_map_but_nothing_else()
    {
        // The user's noport/allport/addport aliases: %portalenable over their portals, #PORTAL, in Follow mode.
        var map = Locked(TestMaps.Grid());
        map.SetCurrentRoom(1);
        var host = new ZScriptMapperTests.ScriptHost(map);
        var engine = new AzMud.ZScript.ZScriptEngine();
        engine.Initialize(host);
        void Run(string script) => engine.Execute(script, new AzMud.Core.Scripting.ScriptContext());

        Run("#PORTAL {port test}");
        var portal = Assert.Single(map.Database.Portals, p => p.Command == "port test");
        Run("#CALL %portalenable(\"port test\", 0)");
        Assert.False(portal.Enabled);
        Run("#CALL %portalenable(\"port test\", 1)");
        Assert.True(portal.Enabled);
        Run("#UNPORTAL {port test}");
        Assert.DoesNotContain(map.Database.Portals, p => p.Command == "port test");

        // Anything else still needs Edit map, a script's included.
        Run("#DOOR n gate;#CALL %roomname(1,Renamed)");
        Assert.Equal("Room 1", map.Database.GetRoom(1)!.Name);
        Assert.All(map.Database.ExitsFrom(1), e => Assert.Equal("", e.DoorName));
        Assert.Throws<MapLockedException>(() => map.Editor.AddZone("X")); // and the scope ended with the call
    }

    [Fact]
    public void Captured_exits_the_map_cannot_resolve_become_stubs_never_links_back_to_the_room()
    {
        var map = new MapService(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English) { EnforceLock = true };
        map.Tracker.Mode = MapperMode.Map; // unlocked
        var db = map.Database;
        map.SetCurrentRoom(1);
        map.ExpectLook(MapLookMode.Reload);
        map.Tracker.OnRoomInfo(new RoomObservation
        {
            Name = "Room 1", Exits = [new ObservedExit("up", null, false), new ObservedExit("down", null, false), new ObservedExit("climb rope", null, false)],
        });
        var added = db.ExitsFrom(1).Where(e => e.Direction is MapDir.Up or MapDir.Down or MapDir.Other).ToList();
        Assert.Equal(3, added.Count);
        // cMUD stores an unexplored exit as a row whose ToID is its FromID (docs/formats/cmud-map-dbm.md): a stub, untested,
        // without a reverse half or an arrival side; never a tested link back to the room itself.
        Assert.All(added, e =>
        {
            Assert.True(e.IsStub);
            Assert.False(e.IsLoop);
            Assert.False(e.Tested);
            Assert.Equal(-1, e.ReverseId);
            Assert.Equal(MapDir.None, e.ArrivalDirection);
        });
        Assert.DoesNotContain(db.Exits, e => e.IsLoop);
    }
}
