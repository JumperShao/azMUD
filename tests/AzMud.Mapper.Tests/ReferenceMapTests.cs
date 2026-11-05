using System.Diagnostics;
using AzMud.Mapper.Model;
using AzMud.Mapper.Pathing;
using AzMud.Mapper.Services;
using Xunit.Abstractions;

namespace AzMud.Mapper.Tests;

/// <summary>
/// Integration tests against the real cMUD maps in <c>testData/</c> (local only, never committed). They return early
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
        var path = TestMaps.Reference(TestMaps.AardMap2009);
        if (path is null)
        {
            output.WriteLine("testData/AardMap.dbm not present; skipped.");
            return;
        }
        var map = new MapService(MapDatabase.Load(path), AzMud.Mapper.Directions.DirectionTable.English);
        var tracker = map.Tracker;
        Assert.True(map.SetCurrentRoom(40919));
        tracker.NotifyMove("w");
        tracker.OnRoomInfo(new AzMud.Mapper.Tracking.RoomObservation { Name = "Within the Dragon's Eye Forest", Vnum = 28972 });
        Assert.Equal(28972, tracker.CurrentRoomId);
        tracker.NotifyMove("e");
        tracker.OnRoomInfo(new AzMud.Mapper.Tracking.RoomObservation { Name = "The Entrance to a Large Forest", Vnum = 27994 });
        Assert.Equal(40919, tracker.CurrentRoomId);

        // The user's cMUD setting: Fast mode, where the room output (GMCP included) is not used at all.
        map.WalkMode = 0;
        tracker.NotifyMove("w");
        Assert.Equal(28972, tracker.CurrentRoomId);
        tracker.OnRoomInfo(new AzMud.Mapper.Tracking.RoomObservation { Name = "Within the Dragon's Eye Forest", Vnum = 28972 });
        tracker.NotifyMove("e");
        tracker.OnRoomInfo(new AzMud.Mapper.Tracking.RoomObservation { Name = "The Entrance to a Large Forest", Vnum = 27994 });
        Assert.Equal(40919, tracker.CurrentRoomId);
    }

    [Fact]
    public void AardMap_2009_loads_fast_with_expected_counts_and_invariants()
    {
        var path = TestMaps.Reference(TestMaps.AardMap2009);
        if (path is null)
        {
            output.WriteLine("testData/AardMap.dbm not present; skipped.");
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
        var path = TestMaps.Reference(TestMaps.AardMap2009);
        if (path is null)
        {
            output.WriteLine("testData/AardMap.dbm not present; skipped.");
            return;
        }
        var db = MapDatabase.Load(path);
        var prepare = PathFinder.Prepare(db); // what opening the map does
        var finder = new PathFinder(db);
        var sw = Stopwatch.StartNew();
        var first = finder.FindPath(3156, 3157);
        var build = sw.Elapsed.TotalMilliseconds;
        Assert.NotNull(first);
        Assert.Equal(["s"], first!.Commands);

        // Random long queries across the map.
        var rng = new Random(1234);
        var ids = db.Rooms.Where(r => !r.IsDeleted).Select(r => r.Id).ToArray();
        var times = new List<double>();
        var found = 0;
        long longest = 0;
        for (var i = 0; i < 2000; i++)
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
        output.WriteLine($"prepare {prepare.TotalMilliseconds:F0} ms; first query {build:F2} ms; 2000 random queries: median {median:F3} ms, " +
                         $"p90 {times[times.Count * 9 / 10]:F3} ms, max {times[^1]:F2} ms, {found} found, longest {longest} steps");
        Assert.True(median < 5, $"median {median} ms");
    }

    [Fact]
    public void Aardwolf_2011_loads_with_expected_counts()
    {
        var path = TestMaps.Reference("Aardwolf.dbm");
        if (path is null)
        {
            output.WriteLine("testData/Aardwolf.dbm not present; skipped.");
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

    /// <summary>The user's 2021 cMUD 3.34 map (testData/new-cmud/CMUD/Aardwolf/Aardwolf.dbm; docs/formats/cmud-map-dbm.md §15).</summary>
    private const string Map2021 = "new-cmud/CMUD/Aardwolf/Aardwolf.dbm";

    [Fact]
    public void Aardwolf_2021_loads_fast_with_expected_counts_and_invariants()
    {
        var path = TestMaps.Reference(Map2021);
        if (path is null)
        {
            output.WriteLine($"testData/{Map2021} not present; skipped.");
            return;
        }
        MapDatabase.Load(path); // warm-up
        MapDatabase db = null!;
        var best = long.MaxValue;
        for (var i = 0; i < 3; i++)
        {
            var sw = Stopwatch.StartNew();
            db = MapDatabase.Load(path);
            best = Math.Min(best, sw.ElapsedMilliseconds);
        }
        output.WriteLine($"2021 Aardwolf.dbm: {db.Rooms.Count} rooms, {db.Exits.Count} exits, {db.Zones.Count} zones loaded in {best} ms (best of 3)");
        Assert.True(best < 1500, $"the fastest of three loads took {best} ms");

        // The counts of the testData snapshot (12 October 2026). cMUD left it with 11,554 rooms, 42,825 exits and 11
        // portals (29 April 2021); azMUD sessions on the user's live copy have deleted a room and added a portal since.
        Assert.Equal(11553, db.Rooms.Count(r => r.Id < 11937));
        Assert.Equal(42820, db.Exits.Count(e => e.Id < 44748));
        Assert.Equal(211, db.Zones.Count);
        Assert.Equal(67, db.RoomKinds.Count);
        Assert.Equal(3, db.ExitKinds.Count);
        Assert.Equal(12, db.Portals.Count);
        Assert.Empty(db.Labels);
        Assert.Empty(db.Notes);
        Assert.Empty(db.Favorites);
        Assert.True(db.Version.GetCounter("ObjID") >= 11937);
        Assert.True(db.Version.GetCounter("ExitID") >= 44748);
        Assert.True(db.Version.GetCounter("PortalID") >= 13);

        // Flag 1024 is "real vNum" (Map Preferences › Appearance › "Color rooms without Real vNum"): the 11,540 rooms that
        // have it carry the MUD's room number, unique across the map; the 13 without it have RefNum = ObjId (auto-numbered)
        // or none, apart from one leftover "Delete Me" room.
        // (Rooms a later session changed are left out: on 1 October 2026 one gave room 5993 room 803's vnum.)
        var real = db.Rooms.Where(r => r.Id < 11937 && r.Flags.HasFlag(RoomFlags.RealVnum)).ToList();
        Assert.Equal(11540, real.Count);
        var asCmudLeftThem = real.Where(r => string.CompareOrdinal(r.Modified, "2021-05") < 0).ToList();
        Assert.Equal(11539, asCmudLeftThem.Count);
        Assert.Equal(asCmudLeftThem.Count, asCmudLeftThem.Select(r => r.Vnum).Distinct().Count());
        var unflagged = db.Rooms.Where(r => r.Id < 11937 && !r.Flags.HasFlag(RoomFlags.RealVnum)).ToList();
        Assert.Equal(13, unflagged.Count);
        Assert.Equal(11, unflagged.Count(r => r.Vnum == r.Id));
        Assert.Equal(2, real.Count(r => r.Vnum == r.Id)); // coincidences: vnum 4178/4179 in rooms 4178/4179

        // Doc examples: the forest entrance of the old test, the recall room and a portal.
        var entrance = db.RoomsByVnum(27994).Single();
        Assert.Equal((10, "The Entrance to a Large Forest", 2), (entrance.Id, entrance.Name, entrance.ZoneId));
        Assert.Equal("forest", db.RoomKinds.Get(entrance.KindId)!.Name);
        Assert.Equal("The Grand City of Aylor", db.GetRoom(538)!.Name);
        var aylor = db.Portals.Single(p => p.Command == "port aylor");
        Assert.Equal((801, 1, -1), (aylor.ToId, aylor.Cost, aylor.ZoneId));
        Assert.Equal("opendoor %1 %2", db.ExitKinds.Get(1)!.Script);

        // Geometry: rooms sit 240 apart; 92% of same-zone north exits go exactly 240 up.
        var north = db.Exits.Where(e => e.Direction == MapDir.North && db.GetRoom(e.FromId) is { } f && db.GetRoom(e.ToId) is { } t && f.ZoneId == t.ZoneId)
            .Select(e => (db.GetRoom(e.FromId)!, db.GetRoom(e.ToId)!)).ToList();
        Assert.True(north.Count(p => p.Item2.Y - p.Item1.Y == -240 && p.Item2.X == p.Item1.X) > north.Count * 0.9);
        // Pairing, stubs, and the 23 exits of room 0 (a room that does not exist) the loader must tolerate.
        Assert.True(db.Exits.Count(e => e.Reverse is not null) >= 40398);
        Assert.True(db.Exits.Count(e => e.IsStub && e.ToId == e.FromId) >= 2000);
        Assert.Equal(23, db.Exits.Count(e => e.FromId == 0));
    }

    [Fact]
    public void Aardwolf_2021_follows_west_and_east_from_the_forest_entrance_by_gmcp_room_number()
    {
        var path = TestMaps.Reference(Map2021);
        if (path is null)
        {
            output.WriteLine($"testData/{Map2021} not present; skipped.");
            return;
        }
        var map = new MapService(MapDatabase.Load(path), AzMud.Mapper.Directions.DirectionTable.English);
        var tracker = map.Tracker;
        Assert.True(map.SetCurrentRoom(10));
        tracker.NotifyMove("w");
        tracker.OnRoomInfo(new AzMud.Mapper.Tracking.RoomObservation { Name = "Within the Dragon's Eye Forest", Vnum = 12069 });
        Assert.Equal(66, tracker.CurrentRoomId);
        tracker.NotifyMove("e");
        tracker.OnRoomInfo(new AzMud.Mapper.Tracking.RoomObservation { Name = "The Entrance to a Large Forest", Vnum = 27994 });
        Assert.Equal(10, tracker.CurrentRoomId);
        // A GMCP room number alone finds the room anywhere on this map (real vnums are unique).
        Assert.Equal(538, map.Database.RoomsByVnum(32418).Single().Id);
    }

    [Fact]
    public void Aardwolf_2021_survives_edit_save_reload_on_a_copy()
    {
        var path = TestMaps.Reference(Map2021);
        if (path is null)
        {
            output.WriteLine($"testData/{Map2021} not present; skipped.");
            return;
        }
        var copy = TestMaps.TempPath("aardwolf-2021-copy");
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.WriteAllBytes(copy, File.ReadAllBytes(path));
        try
        {
            var service = MapService.Open(copy);
            var counts = (service.Database.Rooms.Count, service.Database.Exits.Count, service.Database.Portals.Count);
            service.SetRoomProperty(10, "name", "Edited by azMUD");
            service.Editor.AddNote(10, "note from azMUD");
            service.Save();
            var re = MapDatabase.Load(copy);
            Assert.Equal("Edited by azMUD", re.GetRoom(10)!.Name);
            Assert.Contains("note from azMUD", re.GetRoom(10)!.NoteText);
            Assert.Equal(counts, (re.Rooms.Count, re.Exits.Count, re.Portals.Count));
            Assert.Equal(11540, re.Rooms.Count(r => r.Id < 11937 && r.Flags.HasFlag(RoomFlags.RealVnum)));
            // This file's booleans: KindTbl/ExitKindTbl.DrawDef are integers, ObjectTbl.Deleted is 'N'; both kept.
            Assert.Equal("integer", TestMaps.Scalar(copy, "SELECT typeof(DrawDef) FROM KindTbl LIMIT 1"));
            Assert.Equal("N", TestMaps.Scalar(copy, "SELECT Deleted FROM ObjectTbl WHERE ObjId = 10"));
            // The note takes VersTbl's next NoteID (1: the table was empty) and bumps it.
            Assert.Equal(1L, TestMaps.Scalar(copy, "SELECT NoteId FROM NoteTbl WHERE ObjID = 10"));
            Assert.Equal(2L, TestMaps.Scalar(copy, "SELECT NoteID FROM VersTbl"));
        }
        finally
        {
            File.Delete(copy);
        }
    }

    [Fact]
    public void Real_map_survives_edit_save_reload_on_a_copy()
    {
        var path = TestMaps.Reference("Aardwolf.dbm");
        if (path is null)
        {
            output.WriteLine("testData/Aardwolf.dbm not present; skipped.");
            return;
        }
        var copy = TestMaps.TempPath("aardwolf-copy");
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.WriteAllBytes(copy, File.ReadAllBytes(path));
        var service = MapService.Open(copy);
        var room = service.Database.GetRoom(1)!;
        service.SetRoomProperty(room.Id, "name", "Edited by azMUD");
        service.Editor.AddNote(room.Id, "note from azMUD");
        service.Save();
        var re = MapDatabase.Load(copy);
        Assert.Equal("Edited by azMUD", re.GetRoom(1)!.Name);
        Assert.Contains("note from azMUD", re.GetRoom(1)!.NoteText);
        Assert.Equal(7875, re.Rooms.Count);
        // Booleans in KindTbl were integers in this file and must stay integers.
        Assert.Equal("integer", TestMaps.Scalar(copy, "SELECT typeof(DrawDef) FROM KindTbl LIMIT 1"));
        File.Delete(copy);
    }
}
