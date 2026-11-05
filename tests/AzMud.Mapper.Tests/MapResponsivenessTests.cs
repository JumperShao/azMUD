using System.Diagnostics;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.Pathing;
using AzMud.Mapper.Services;
using AzMud.Mapper.UI;
using Avalonia;
using Avalonia.Media.Imaging;
using Xunit.Abstractions;

namespace AzMud.Mapper.Tests;

/// <summary>
/// The mapper with a map the size of a real MUD's (<see cref="TestMaps.LargeWorld"/>, 24,300 rooms): what the user does
/// all the time stays quick (walking, which moves the current room, follows and redraws; double-click walks across the
/// map; Room Properties writing each change as it is made), the work done for it is not repeated needlessly (a zone's
/// drawing is rebuilt only for a change drawn in it, and shared by the views of one map), and the loaded map keeps one
/// copy of each repeated text. The time limits are generous (shared CI machines); the timings go to the test output.
/// </summary>
[Collection(ReferenceMapCollection.Name)]
public sealed class MapResponsivenessTests(ITestOutputHelper output)
{
    private static readonly Lazy<string> World = new(() => TestMaps.LargeWorld());

    private const int Side = 45;

    private static int Key(int zone, int row, int col) => (zone - 1) * Side * Side + row * Side + col + 1;

    private static Task Ui(Action action) => HeadlessRenderApp.Session.Dispatch(action, CancellationToken.None);

    private static MapDatabase Load() => MapDatabase.Load(World.Value);

    private static readonly Size Viewport = new(1200, 900);

    [Fact]
    public void Loading_keeps_one_copy_of_each_repeated_text()
    {
        var db = Load();
        Assert.Equal(12 * Side * Side, db.Rooms.Count);
        var a = db.GetRoom(Key(1, 0, 0))!;
        var b = db.Rooms.First(r => r.Id != a.Id && r.Name == a.Name);
        Assert.Same(a.Name, b.Name);
        Assert.Same(a.Description, b.Description);
        var c = db.Rooms.First(r => r.Id != a.Id && r.Modified == a.Modified);
        Assert.Same(a.Modified, c.Modified);
        var e = db.Exits.Skip(1).First(x => x.Modified == db.Exits.First().Modified);
        Assert.Same(db.Exits.First().Modified, e.Modified);
    }

    [Fact]
    public Task Walking_keeps_the_zone_drawing_and_each_step_redraws_quickly() => Ui(() =>
    {
        var db = Load();
        var vm = new MapViewModel { Database = db, ViewportSize = Viewport };
        vm.CurrentRoomId = Key(3, 0, 0);
        var geometry = vm.Geometry;
        var renderer = new MapRenderer();
        using var bmp = new RenderTargetBitmap(new PixelSize((int)Viewport.Width, (int)Viewport.Height));
        var times = new List<double>();
        // Along the rows of the zone, as a walk does: the view follows (re-centring when the room leaves it).
        for (var row = 0; row < 6; row++)
            for (var col = 0; col < Side; col++)
            {
                var t = Stopwatch.GetTimestamp();
                vm.CurrentRoomId = Key(3, row, row % 2 == 0 ? col : Side - 1 - col);
                vm.Select(vm.CurrentRoomId);
                using (var ctx = bmp.CreateDrawingContext()) renderer.Render(ctx, vm.State(Viewport)!, Viewport);
                times.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
                Assert.Same(geometry, vm.Geometry);
            }
        times.Sort();
        output.WriteLine($"{times.Count} steps: median {times[times.Count / 2]:F2} ms, p95 {times[(int)(times.Count * 0.95)]:F2} ms, max {times[^1]:F2} ms");
        Assert.True(times[times.Count / 2] < 50, $"median step {times[times.Count / 2]:F1} ms");
    });

    [Fact]
    public void A_change_that_draws_nothing_keeps_the_zone_drawing_and_one_that_does_rebuilds_it()
    {
        var copy = TestMaps.CopyOfReference(World.Value);
        var db = MapDatabase.Load(copy);
        var editor = new MapEditor(db);
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false };
        vm.ShowZone(2);
        var room = db.GetRoom(Key(2, 5, 5))!;
        var g = vm.Geometry!;
        var graph = db.GraphRevision;

        // Not drawn: texts of the room, notes, a room of a zone not linked to this one, the current room, the stamps a save writes.
        room.Description = "Changed.";
        room.Hint = "A hint";
        room.Name = "Renamed (no label)";
        db.CreateNote(room.Id, "A note");
        db.GetRoom(Key(9, 1, 1))!.Color = new CmudColor(0x0000FF);
        vm.CurrentRoomId = room.Id;
        db.Save();
        Assert.Same(g, vm.Geometry);
        Assert.Equal(graph, db.GraphRevision); // nor do they change the paths
        Assert.Equal(g.Revision, db.ZoneRevision(2));

        // Drawn: the fill, a label, a move, a link, the neighbouring zone's name (on the zone-link stubs).
        void Rebuilt(Action change)
        {
            var before = vm.Geometry!;
            change();
            Assert.NotSame(before, vm.Geometry);
        }
        Rebuilt(() => room.Color = new CmudColor(0x00FF00));
        Assert.Equal(Avalonia.Media.Color.FromRgb(0, 255, 0), vm.Geometry!.GetRoom(room.Id)!.Fill);
        var labelled = db.GetRoom(Key(2, 0, 0) + (7 - Key(2, 0, 0) % 7) % 7)!;
        Rebuilt(() => labelled.ShortName = "New label");
        Assert.Equal("New label", vm.Geometry!.GetRoom(labelled.Id)!.Label);
        Rebuilt(() => editor.MoveRoomTo(room.Id, room.X + 60, room.Y));
        Rebuilt(() => editor.LinkRooms(room.Id, MapDir.NorthEast, Key(2, 4, 6)));
        Rebuilt(() => db.Zones.Get(3)!.Name = "Renamed zone");
        Assert.Contains(vm.Geometry!.GetLevel(0)!.Links, l => l.Label == "Renamed zone");
        // A room added in another zone, linked to this one: the link's stub here shows it.
        Rebuilt(() =>
        {
            var added = db.CreateRoom(5, 0, 0, 0, "New");
            db.CreateExit(added.Id, Key(2, 10, 10), MapDir.North);
            db.CreateExit(Key(2, 10, 10), added.Id, MapDir.South);
        });
    }

    [Fact]
    public Task Views_of_one_map_share_the_zone_drawing() => Ui(() =>
    {
        var db = Load();
        var a = new MapViewModel { Database = db, FollowCurrentRoom = false };
        var b = new MapViewModel { Database = db, FollowCurrentRoom = false };
        a.ShowZone(4);
        b.ShowZone(4);
        Assert.Same(a.Geometry, b.Geometry);
        // Settings that change the drawing get a drawing of their own.
        var c = new MapViewModel { Database = db, FollowCurrentRoom = false, Settings = new MapRenderSettings { UseRoomName = true } };
        c.ShowZone(4);
        Assert.NotSame(a.Geometry, c.Geometry);
        // A change drawn in the zone gives both views the same new drawing.
        db.GetRoom(Key(4, 1, 1))!.Color = new CmudColor(0x00FFFF);
        Assert.Same(a.Geometry, b.Geometry);
        Assert.Equal(a.Geometry!.Revision, db.ZoneRevision(4));
    });

    [Fact]
    public void Building_a_large_zone_and_finding_long_paths_are_quick()
    {
        var db = Load();
        var settings = new MapRenderSettings();
        ZoneGeometry.Build(db, 1, settings); // warm-up
        var times = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            var t = Stopwatch.GetTimestamp();
            var g = ZoneGeometry.Build(db, 1 + i, settings);
            times.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
            Assert.Equal(Side * Side, g.GetLevel(0)!.Rooms.Count);
        }
        times.Sort();
        output.WriteLine($"zone geometry ({Side * Side} rooms): median {times[2]:F1} ms");
        Assert.True(times[2] < 250, $"geometry {times[2]:F1} ms");

        var finder = new PathFinder(db);
        var t0 = Stopwatch.GetTimestamp();
        var across = finder.FindPath(Key(1, 0, 0), Key(12, Side - 1, Side - 1));
        output.WriteLine($"first path (with the graph): {Stopwatch.GetElapsedTime(t0).TotalMilliseconds:F1} ms, {across?.Steps.Count} steps");
        Assert.NotNull(across);
        Assert.True(across.Steps.Count > 12 * Side);
        var random = new Random(7);
        var pathTimes = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            var t = Stopwatch.GetTimestamp();
            Assert.NotNull(finder.FindPath(random.Next(1, db.Rooms.Count + 1), random.Next(1, db.Rooms.Count + 1)));
            pathTimes.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        }
        pathTimes.Sort();
        output.WriteLine($"paths between random rooms: median {pathTimes[10]:F1} ms, max {pathTimes[^1]:F1} ms");
        Assert.True(pathTimes[10] < 100, $"path {pathTimes[10]:F1} ms");
        // Another session's finder on the same map uses the same graph: the answer is the same.
        Assert.Equal(across.Rooms, new PathFinder(db).FindPath(Key(1, 0, 0), Key(12, Side - 1, Side - 1))!.Rooms);
    }

    [Fact]
    public void Paths_are_quick_from_the_first_one_after_opening_and_after_edits()
    {
        var db = Load();
        var before = GC.GetTotalMemory(true);
        var prepare = PathFinder.Prepare(db); // what opening a map does
        var prepared = GC.GetTotalMemory(true) - before;
        var finder = new PathFinder(db);
        var t0 = Stopwatch.GetTimestamp();
        var across = finder.FindPath(Key(1, 0, 0), Key(12, Side - 1, Side - 1));
        var first = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        Assert.NotNull(across);
        output.WriteLine($"prepare (graph, landmarks, compiled search): {prepare.TotalMilliseconds:F0} ms, {prepared / 1024.0 / 1024.0:F1} MB; " +
                         $"first path across the map: {first:F2} ms, {across.Steps.Count} steps");

        var random = new Random(17);
        var times = new List<double>();
        for (var i = 0; i < 2000; i++)
        {
            var a = random.Next(1, db.Rooms.Count + 1);
            var b = random.Next(1, db.Rooms.Count + 1);
            var t = Stopwatch.GetTimestamp();
            Assert.NotNull(finder.FindPath(a, b));
            times.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        }
        times.Sort();
        double Median(List<double> l) => l[l.Count / 2];
        double P90(List<double> l) => l[l.Count * 9 / 10];
        output.WriteLine($"2000 paths between random rooms: median {Median(times):F3} ms, p90 {P90(times):F3} ms, max {times[^1]:F2} ms");

        // While walking: from each room of a long path to its end.
        var walk = new List<double>();
        foreach (var room in across.Rooms)
        {
            var t = Stopwatch.GetTimestamp();
            finder.FindPath(room, across.Rooms[^1]);
            walk.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        }
        walk.Sort();
        output.WriteLine($"from each room of the walk to its end: median {Median(walk):F3} ms, max {walk[^1]:F2} ms");

        // The first path after an edit (a new room linked both ways, as the automapper makes): the graph is updated.
        var edits = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            var anchor = db.GetRoom(random.Next(1, Side * Side * 12 + 1))!;
            var room = db.CreateRoom(anchor.ZoneId, anchor.X + 120, anchor.Y + 120, 0, "new");
            db.CreateExit(anchor.Id, room.Id, MapDir.SouthEast, MapDir.NorthWest);
            db.CreateExit(room.Id, anchor.Id, MapDir.NorthWest, MapDir.SouthEast);
            var t = Stopwatch.GetTimestamp();
            var path = finder.FindPath(Key(1, 0, 0), room.Id);
            edits.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
            Assert.Equal(room.Id, path!.Rooms[^1]);
        }
        edits.Sort();
        output.WriteLine($"first path after an edit: median {Median(edits):F2} ms, max {edits[^1]:F2} ms");

        Assert.True(prepare.TotalSeconds < 10, $"prepare {prepare.TotalMilliseconds:F0} ms");
        Assert.True(first < 50, $"first path {first:F1} ms");
        Assert.True(Median(times) < 5, $"median {Median(times):F2} ms");
        Assert.True(P90(times) < 20, $"p90 {P90(times):F2} ms");
        Assert.True(Median(edits) < 60, $"after an edit {Median(edits):F1} ms");
    }

    [Fact]
    public void Searching_a_large_map_is_quick_and_orders_exact_matches_first()
    {
        var db = Load();
        var map = new MapService(db);
        db.GetRoom(Key(6, 3, 3))!.ShortName = "Forest path";
        var t = Stopwatch.GetTimestamp();
        var found = map.FindRoomRecords("forest path", 50);
        output.WriteLine($"search: {Stopwatch.GetElapsedTime(t).TotalMilliseconds:F1} ms");
        Assert.Equal(50, found.Count);
        Assert.Equal(Key(6, 3, 3), found[0].Id); // the exact short name first
        Assert.All(found.Skip(1), r => Assert.Equal("Forest path", r.Name));
        Assert.True(found.Skip(1).Select(r => r.Id).SequenceEqual(found.Skip(1).Select(r => r.Id).Order()));
    }
}
