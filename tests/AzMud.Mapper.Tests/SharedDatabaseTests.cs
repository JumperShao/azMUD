using System.Security.Cryptography;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;
using Xunit.Abstractions;

namespace AzMud.Mapper.Tests;

/// <summary>
/// Several sessions on one map: each has its own <see cref="MapService"/> (tracker, walker, undo history) on one shared
/// <see cref="MapDatabase"/> (the App's <c>SharedMapRegistry</c> hands it out). An edit through one service is in the
/// other's at once, and a service in Follow mode never changes the map, whatever the other does.
/// </summary>
public sealed class SharedDatabaseTests(ITestOutputHelper output)
{
    private static (MapService A, MapService B, MapDatabase Db) Two(string path)
    {
        var db = MapDatabase.Load(path);
        return (new MapService(db, DirectionTable.English), new MapService(db, DirectionTable.English), db);
    }

    [Fact]
    public void Two_services_on_one_database_see_each_others_edits_and_keep_their_own_rooms()
    {
        var (a, b, db) = Two(TestMaps.Grid());
        Assert.True(a.SetCurrentRoom(1));
        Assert.True(b.SetCurrentRoom(9));
        Assert.Equal(1, a.CurrentRoomId);
        Assert.Equal(9, b.CurrentRoomId);

        var seenByB = 0;
        b.Database.Changed += (_, _) => seenByB++;
        a.Editor.SetProperty(db.GetRoom(5)!, nameof(MapRoom.Name), "Fountain");
        Assert.Equal("Fountain", b.GetRoom(5)!.Name);
        Assert.True(seenByB > 0);

        // B maps a new room (Map mode); A has it at once, and A's undo history is its own.
        b.Tracker.Mode = MapperMode.Map;
        b.Tracker.NotifyMove("s");
        b.Tracker.OnRoomInfo(new RoomObservation { Name = "Cellar", Description = "Damp stone." });
        var cellar = b.CurrentRoomId;
        Assert.Equal("Cellar", a.GetRoom(cellar)!.Name);
        Assert.True(a.Editor.CanUndo);
        a.Editor.Undo();
        Assert.Equal("Room 5", b.GetRoom(5)!.Name);
        Assert.NotNull(a.GetRoom(cellar)); // B's room is not A's to undo
    }

    [Fact]
    public void Follow_mode_services_on_one_database_never_change_it()
    {
        var path = TestMaps.Grid();
        var hash = Hash(path);
        var (a, b, db) = Two(path);
        Assert.Equal(MapperMode.Follow, a.Tracker.Mode);
        Assert.Equal(MapperMode.Follow, b.Tracker.Mode);
        var changes = 0;
        db.Changed += (_, _) => changes++;
        a.SetCurrentRoom(1);
        b.SetCurrentRoom(1);

        // Known rooms, a room the map does not have, and a move the map has no link for.
        Walk(a, ("e", "Room 2"), ("s", "Room 5"), ("n", "A Place Not On The Map"), ("w", "Room 4"));
        Walk(b, ("s", "Room 4"), ("s", "Room 7"), ("e", "Room 8"), ("u", "Somewhere Up"));
        Assert.Equal(0, changes);
        Assert.False(db.HasChanges);
        Assert.False(a.Editor.CanUndo);
        Assert.Equal(hash, Hash(path));
    }

    [Fact]
    public void A_follow_mode_service_adds_nothing_while_another_maps_the_same_database()
    {
        var (a, b, db) = Two(TestMaps.Grid());
        b.Tracker.Mode = MapperMode.Map;
        a.SetCurrentRoom(3);
        b.SetCurrentRoom(3);
        b.Tracker.NotifyMove("n");
        b.Tracker.OnRoomInfo(new RoomObservation { Name = "Hill Top", Exits = [new ObservedExit("south", null, false)] });
        var hill = b.CurrentRoomId;
        Assert.True(db.HasChanges);

        // A follows into the room B made: it moves, and changes nothing more.
        var changes = 0;
        db.Changed += (_, _) => changes++;
        Walk(a, ("n", "Hill Top"), ("n", "Further Than B Went"));
        Assert.Equal(hill, a.CurrentRoomId);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void Follow_mode_on_a_copy_of_a_reference_map_never_writes_it()
    {
        var source = TestMaps.Reference("Aardwolf.dbm");
        if (source is null)
        {
            output.WriteLine("testData/Aardwolf.dbm not present; skipped.");
            return;
        }
        // Never the reference file itself: a copy in a temp folder.
        var copy = TestMaps.TempPath("aardwolf-follow");
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.WriteAllBytes(copy, File.ReadAllBytes(source));
        try
        {
            var hash = Hash(copy);
            var written = File.GetLastWriteTimeUtc(copy);
            var (a, b, db) = Two(copy);
            var changes = 0;
            db.Changed += (_, _) => changes++;
            foreach (var service in new[] { a, b })
            {
                var start = db.Rooms.First(r => !r.IsDeleted && db.ExitsFrom(r.Id).Count(e => !e.IsStub) >= 2);
                service.SetCurrentRoom(start.Id);
                for (var step = 0; step < 25; step++)
                {
                    var here = db.GetRoom(service.CurrentRoomId)!;
                    var exit = db.ExitsFrom(here.Id).FirstOrDefault(e => !e.IsStub && e.Direction != MapDir.None && db.GetRoom(e.ToId) is { IsDeleted: false });
                    if (exit is null) break;
                    var to = db.GetRoom(exit.ToId)!;
                    service.Tracker.NotifyMove(exit.Direction.ShortName());
                    service.Tracker.OnRoomInfo(new RoomObservation { Name = to.Name, Description = to.Description });
                }
            }
            Assert.Equal(0, changes);
            Assert.False(db.HasChanges);
            Assert.Equal(hash, Hash(copy));
            Assert.Equal(written, File.GetLastWriteTimeUtc(copy));
        }
        finally
        {
            File.Delete(copy);
        }
    }

    private static void Walk(MapService map, params (string Move, string Room)[] steps)
    {
        foreach (var (move, room) in steps)
        {
            map.Tracker.NotifyMove(move);
            map.Tracker.OnRoomInfo(new RoomObservation { Name = room });
        }
    }

    private static string Hash(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s));
    }
}
