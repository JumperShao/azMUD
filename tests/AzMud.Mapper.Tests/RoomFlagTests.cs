using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Tests;

/// <summary>Room Properties › Other: the Reload flags and Force Entry (<c>ObjectTbl.Flags</c>, docs §4.1).</summary>
public sealed class RoomFlagTests
{
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);

    private RoomTracker Tracker => _map.Tracker;

    private MapRoom Room(int id) => _map.Database.GetRoom(id)!;

    private static RoomObservation Seen(string name, string? desc = null, params string[] exits) =>
        new() { Name = name, Description = desc, Exits = exits.Length == 0 ? null : exits.Select(e => new ObservedExit(e)).ToList() };

    [Fact]
    public void Flag_accessors_use_the_stored_bits_and_keep_unknown_ones()
    {
        var room = Room(2);
        room.Flags = (RoomFlags)2 | RoomFlags.RealVnum; // bit 2: seen in Dune.dbm, meaning unknown
        room.ReloadName = true;
        room.ReloadDescription = true;
        room.ReloadExits = true;
        room.ForceEntry = true;
        Assert.Equal(2 | 4 | 8 | 16 | 32 | 1024, (int)room.Flags); // Force Entry is cMUD's bit 4
        Assert.Equal(1 | 2 | 4 | 8, room.LoadBits);
        room.LoadBits = 2; // %roomload(,2): reload the description only
        Assert.Equal(2 | 4 | 8, (int)room.Flags);
        Assert.True(room.ReloadDescription);
        Assert.False(room.ReloadName || room.ReloadExits);
        room.ForceEntry = false;
        Assert.Equal(2 | 8, (int)room.Flags);
    }

    [Fact]
    public void Roomload_and_force_entry_properties_are_undoable()
    {
        _map.SetRoomProperty(2, "load", "5");
        Assert.Equal("5", _map.GetRoomProperty(2, "load"));
        Assert.True(Room(2).ReloadName && Room(2).ReloadExits && !Room(2).ReloadDescription);
        Assert.Equal((int)(RoomFlags.ReloadName | RoomFlags.ReloadExits), (int)Room(2).Flags);
        Assert.Equal("0", _map.GetRoomProperty(2, "forceentry"));
        _map.SetRoomProperty(2, "forceentry", "1");
        Assert.Equal("1", _map.GetRoomProperty(2, "forceentry"));
        Assert.True(Room(2).ForceEntry);
        _map.Editor.Undo();
        Assert.False(Room(2).ForceEntry);
        _map.Editor.Undo();
        Assert.Equal(RoomFlags.None, Room(2).Flags);
    }

    [Fact]
    public void Map_mode_reloads_flagged_parts_once_on_entry()
    {
        var market = Room(2);
        market.ReloadName = market.ReloadDescription = market.ReloadExits = true;
        var up = _map.Editor.AddStub(2, MapDir.Up); // the MUD no longer lists "up"
        Tracker.Mode = MapperMode.Map;
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("e");
        var r = Tracker.OnRoomInfo(Seen("Market", "Stalls everywhere.", "w", "e", "s", "n"));
        Assert.Equal(2, r.Room!.Id);
        Assert.Equal("Market", market.Name);
        Assert.Equal("Stalls everywhere.", market.Description);
        Assert.Equal(RoomFlags.None, market.Flags);
        Assert.Null(_map.Database.Exits.Get(up.Id));
        Assert.True(_map.Database.ExitsFrom(2).Single(e => e.Direction == MapDir.North).IsStub); // new stub
        Assert.Equal(3, _map.Database.ExitsFrom(2).Single(e => e.Direction == MapDir.East).ToId); // real links stay

        // Reloaded once: the next visit keeps the room's name and description.
        Tracker.NotifyMove("w");
        Tracker.OnRoomInfo(Seen("Room 1"));
        Tracker.NotifyMove("e");
        Tracker.OnRoomInfo(Seen("Another name", "Another description."));
        Assert.Equal(("Market", "Stalls everywhere."), (market.Name, market.Description));
    }

    [Fact]
    public void A_reload_flag_stays_until_that_part_arrives_and_follow_mode_ignores_them()
    {
        var room = Room(2);
        room.ReloadName = room.ReloadDescription = true;
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("e");
        Tracker.OnRoomInfo(Seen("Market", "Stalls."));
        Assert.Equal("Room 2", room.Name); // Follow mode: the map is not changed
        Assert.True(room.ReloadName && room.ReloadDescription);

        Tracker.Mode = MapperMode.Map;
        Tracker.NotifyMove("w");
        Tracker.OnRoomInfo(Seen("Room 1"));
        Tracker.NotifyMove("e");
        Tracker.OnRoomInfo(Seen("Market")); // no description (brief mode, for example)
        Assert.Equal("Market", room.Name);
        Assert.False(room.ReloadName);
        Assert.True(room.ReloadDescription);
    }

    [Fact]
    public void Force_entry_moves_at_once_and_takes_the_room_text_that_follows()
    {
        Room(2).ForceEntry = true;
        Room(3).ForceEntry = true;
        var changes = new List<(int Id, RoomChangeReason Reason)>();
        Tracker.CurrentRoomChanged += (_, e) => changes.Add((e.CurrentRoomId, e.Reason));
        Tracker.SetCurrentRoom(1);
        Assert.True(Tracker.NotifyMove("e"));
        Assert.Equal(2, Tracker.CurrentRoomId);
        Assert.Empty(Tracker.Queue);
        // The hard-to-recognise room's text does not make the mapper lose its place.
        var r = Tracker.OnRoomInfo(Seen("A swirling fog", "You can't see a thing."));
        Assert.Equal((TrackOutcome.Stayed, 2), (r.Outcome, r.Room!.Id));
        Assert.True(Tracker.NotifyMove("e"));
        Assert.Equal(3, Tracker.CurrentRoomId);
        Assert.Equal([(1, RoomChangeReason.Teleported), (2, RoomChangeReason.Moved), (3, RoomChangeReason.Moved)], changes);

        // An unexplored stub has no known destination: the move waits for the MUD.
        Assert.True(Tracker.NotifyMove("n"));
        Assert.Single(Tracker.Queue);
        Assert.Equal(3, Tracker.CurrentRoomId);
    }

    [Fact]
    public void Force_entry_waits_for_the_moves_before_it()
    {
        Room(5).ForceEntry = true;
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("e"); // to room 2, which must be confirmed first
        Tracker.NotifyMove("s"); // to room 5 (Force Entry)
        Assert.Equal(2, Tracker.Queue.Count);
        Assert.Equal(1, Tracker.CurrentRoomId);
        Tracker.OnRoomInfo(Seen("Room 2"));
        Assert.Equal(5, Tracker.CurrentRoomId);
        Assert.Empty(Tracker.Queue);
    }
}
