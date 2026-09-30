using System.Diagnostics;
using AMud.Mapper.Model;
using AMud.Mapper.Pathing;
using AMud.Mapper.Services;
using Xunit.Abstractions;

namespace AMud.Mapper.Tests;

/// <summary>
/// Integration tests against the real cMUD maps in <c>references/</c> (local only, never committed). They return early
/// (reported as passed with a note) when the files are not present.
/// </summary>
[Collection(ReferenceMapCollection.Name)]
public sealed class ReferenceMapTests(ITestOutputHelper output)
{
    [Fact]
    public void AardMap_west_then_east_from_the_forest_entrance_comes_back_with_gmcp_room_numbers()
    {
        // The user's report: from "The Entrance to a Large Forest" (40919), w then e in Follow mode left the map somewhere
        // unexpected. This map's RefNums are zMUD-era numbers (40919 has none; zone 285 numbers its rooms 18301, 18302…),
        // so the room number Aardwolf's GMCP sends for the entrance is another room's: 27994 (its vnum in the user's 2021
        // map) is room 33501, "Uncharted Oceans", here. The link walked must win.
        var path = TestMaps.Reference("AardMap.dbm");
        if (path is null)
        {
            output.WriteLine("references/AardMap.dbm not present; skipped.");
            return;
        }
        var map = new MapService(MapDatabase.Load(path), AMud.Mapper.Directions.DirectionTable.English);
        var tracker = map.Tracker;
        Assert.True(map.SetCurrentRoom(40919));
        tracker.NotifyMove("w");
        tracker.OnRoomInfo(new AMud.Mapper.Tracking.RoomObservation { Name = "Within the Dragon's Eye Forest", Vnum = 28972 });
        Assert.Equal(28972, tracker.CurrentRoomId);
        tracker.NotifyMove("e");
        tracker.OnRoomInfo(new AMud.Mapper.Tracking.RoomObservation { Name = "The Entrance to a Large Forest", Vnum = 27994 });
        Assert.Equal(40919, tracker.CurrentRoomId);

        // The user's cMUD setting: Fast mode, where the room output (GMCP included) is not used at all.
        map.WalkMode = 0;
        tracker.NotifyMove("w");
        Assert.Equal(28972, tracker.CurrentRoomId);
        tracker.OnRoomInfo(new AMud.Mapper.Tracking.RoomObservation { Name = "Within the Dragon's Eye Forest", Vnum = 28972 });
        tracker.NotifyMove("e");
        tracker.OnRoomInfo(new AMud.Mapper.Tracking.RoomObservation { Name = "The Entrance to a Large Forest", Vnum = 27994 });
        Assert.Equal(40919, tracker.CurrentRoomId);
    }

    [Fact]
    public void AardMap_2009_loads_fast_with_expected_counts_and_invariants()
    {
        var path = TestMaps.Reference("AardMap.dbm");
        if (path is null)
        {
            output.WriteLine("references/AardMap.dbm not present; skipped.");
            return;
        }
        MapDatabase.Load(path); // warm-up (JIT, SQLite init)
        // The best of three loads: other test assemblies running at the same time (the collection only keeps this
        // assembly's classes apart) slow a single load down; the fastest one is what the code itself costs.
        MapDatabase db = null!;
        var best = long.MaxValue;
        for (var i = 0; i < 3; i++)
        {
            var sw = Stopwatch.StartNew();
            db = MapDatabase.Load(path);
            sw.Stop();
            best = Math.Min(best, sw.ElapsedMilliseconds);
        }
        output.WriteLine($"AardMap.dbm: {db.Rooms.Count} rooms, {db.Exits.Count} exits, {db.Zones.Count} zones loaded in {best} ms (best of 3)");
        Assert.True(best < 2000, $"the fastest of three loads took {best} ms");

        Assert.Equal(28882, db.Rooms.Count);
        Assert.Equal(87011, db.Exits.Count);
        Assert.Equal(258, db.Zones.Count);
        Assert.Equal(301, db.Labels.Count);
        Assert.Equal(226, db.Notes.Count);
        Assert.Equal(["jolly farmer", "silly rat"], db.FavoriteTree().Select(t => t.Favorite.Name));
        Assert.Equal("jolly farmer", db.FavoriteFor(40231)!.Name);
        // The one zone script in the record form (docs §4.2) and the bare "All" room scripts.
        Assert.Equal("#T+ \"Insanitaria\"", MapScripts.EntryScript(db.Zones.Get(285)!.Script));
        Assert.Equal("", MapScripts.EntryScript(db.GetRoom(16252)!.Script));
        Assert.Equal(45629, db.Version.GetCounter("ObjID"));
        Assert.Equal(146823, db.Version.GetCounter("ExitID"));

        // Doc examples (docs/formats/cmud-map-dbm.md §4, §5.1).
        var r3156 = db.GetRoom(3156)!;
        Assert.Equal("Traveller's Crescent", r3156.Name);
        Assert.Equal(142, r3156.Vnum);
        Assert.Equal((19080, 30600), (r3156.X, r3156.Y));
        var e7033 = db.Exits.Get(7033)!;
        Assert.Equal((3156, 3157, MapDir.South, MapDir.North, 7034), (e7033.FromId, e7033.ToId, e7033.Direction, e7033.ArrivalDirection, e7033.ReverseId));
        Assert.Equal([(19079, 30664)], db.Metas.Get(e7033.MetaId)!.Points);
        Assert.Equal(2, db.Exits.Get(18464)!.KindId);
        Assert.Equal(9, db.Rooms.Count(r => r.DoNotEnter));

        // Non-ASCII names are cp1252 in cMUD maps.
        Assert.Contains(db.Rooms, r => r.Name == "Aurélie's Bedroom");

        // Geometry invariant: most same-zone north exits go 240 units up.
        var north = db.Exits.Where(e => e.Direction == MapDir.North && db.GetRoom(e.FromId) is { } f && db.GetRoom(e.ToId) is { } t && f.ZoneId == t.ZoneId)
            .Select(e => (db.GetRoom(e.FromId)!, db.GetRoom(e.ToId)!)).ToList();
        Assert.True(north.Count(p => p.Item2.Y - p.Item1.Y == -240 && p.Item2.X == p.Item1.X) > north.Count * 0.9);

        // Pairing invariant.
        var consistent = db.Exits.Count(e => e.Reverse is not null);
        Assert.True(consistent >= 84270, $"{consistent} consistent pairs");
    }

    [Fact]
    public void AardMap_pathfinding_is_fast()
    {
        var path = TestMaps.Reference("AardMap.dbm");
        if (path is null)
        {
            output.WriteLine("references/AardMap.dbm not present; skipped.");
            return;
        }
        var db = MapDatabase.Load(path);
        var finder = new PathFinder(db);
        var sw = Stopwatch.StartNew();
        var first = finder.FindPath(3156, 3157);
        var build = sw.ElapsedMilliseconds;
        Assert.NotNull(first);
        Assert.Equal(["s"], first!.Commands);

        // Random long queries across the map.
        var rng = new Random(1234);
        var ids = db.Rooms.Where(r => !r.IsDeleted).Select(r => r.Id).ToArray();
        var times = new List<double>();
        var found = 0;
        long longest = 0;
        for (var i = 0; i < 50; i++)
        {
            var a = ids[rng.Next(ids.Length)];
            var b = ids[rng.Next(ids.Length)];
            sw.Restart();
            var p = finder.FindPath(a, b);
            times.Add(sw.Elapsed.TotalMilliseconds);
            if (p is null) continue;
            found++;
            longest = Math.Max(longest, p.Steps.Count);
            // Every step follows a real link from the previous room.
            for (var s = 0; s < p.Steps.Count; s++) Assert.Equal(p.Rooms[s], p.Steps[s].FromRoomId);
        }
        times.Sort();
        var median = times[times.Count / 2];
        output.WriteLine($"graph build + first query {build} ms; 50 random queries: median {median:F2} ms, max {times[^1]:F2} ms, {found} found, longest {longest} steps");
        Assert.True(median < 50, $"median {median} ms");
    }

    [Fact]
    public void Aardwolf_2011_loads_with_expected_counts()
    {
        var path = TestMaps.Reference("Aardwolf.dbm");
        if (path is null)
        {
            output.WriteLine("references/Aardwolf.dbm not present; skipped.");
            return;
        }
        var sw = Stopwatch.StartNew();
        var db = MapDatabase.Load(path);
        output.WriteLine($"Aardwolf.dbm: {db.Rooms.Count} rooms, {db.Exits.Count} exits, {db.Zones.Count} zones loaded in {sw.ElapsedMilliseconds} ms");
        Assert.Equal(7875, db.Rooms.Count);
        Assert.Equal(29346, db.Exits.Count);
        Assert.Equal(170, db.Zones.Count);
        Assert.Equal(61, db.RoomKinds.Count);
        Assert.Equal(7871, db.Rooms.Count(r => r.Flags.HasFlag(RoomFlags.RealVnum)));
        // 1,809 untested self-loop stubs (GMCP-era automapper).
        Assert.True(db.Exits.Count(e => e.IsStub && e.ToId == e.FromId) >= 1800);
        Assert.Equal(22903, db.GetRoom(1)!.Vnum);
    }

    [Fact]
    public void Real_map_survives_edit_save_reload_on_a_copy()
    {
        var path = TestMaps.Reference("Aardwolf.dbm");
        if (path is null)
        {
            output.WriteLine("references/Aardwolf.dbm not present; skipped.");
            return;
        }
        var copy = TestMaps.TempPath("aardwolf-copy");
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.Copy(path, copy);
        var service = MapService.Open(copy);
        var room = service.Database.GetRoom(1)!;
        service.SetRoomProperty(room.Id, "name", "Edited by aMUD");
        service.Editor.AddNote(room.Id, "note from aMUD");
        service.Save();
        var re = MapDatabase.Load(copy);
        Assert.Equal("Edited by aMUD", re.GetRoom(1)!.Name);
        Assert.Contains("note from aMUD", re.GetRoom(1)!.NoteText);
        Assert.Equal(7875, re.Rooms.Count);
        // Booleans in KindTbl were integers in this file and must stay integers.
        Assert.Equal("integer", TestMaps.Scalar(copy, "SELECT typeof(DrawDef) FROM KindTbl LIMIT 1"));
        File.Delete(copy);
    }
}
