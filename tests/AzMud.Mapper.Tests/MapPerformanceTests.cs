using System.Diagnostics;
using AzMud.Mapper.Model;
using AzMud.Mapper.UI;
using Avalonia;
using Avalonia.Media.Imaging;
using Xunit.Abstractions;

namespace AzMud.Mapper.Tests;

/// <summary>
/// Frame times while panning and zooming the largest zone of <c>testData/AardMap.dbm</c> (skipped without it), rendered
/// headlessly with Skia into a 1200×900 bitmap: drawing and rasterising, the whole cost of a frame. Results go to the
/// test output and to <c>$AZMUD_MAP_RENDER_DIR/map-performance.txt</c> (default <c>&lt;temp&gt;/azmud-map-renders</c>).
/// </summary>
[Collection(ReferenceMapCollection.Name)]
public sealed class MapPerformanceTests(ITestOutputHelper output)
{
    private static Task Ui(Action action) => HeadlessRenderApp.Session.Dispatch(action, CancellationToken.None);

    private static readonly Size Viewport = new(1200, 900);

    [Fact]
    public Task Panning_and_zooming_the_largest_zone_stays_smooth() => Ui(() =>
    {
        var aard = TestMaps.Reference(TestMaps.AardMap2009);
        if (aard is null)
        {
            output.WriteLine("testData/AardMap.dbm not present; skipped.");
            return;
        }
        var db = MapDatabase.Load(aard);
        var largest = db.Zones.OrderByDescending(z => db.RoomsInZone(z.Id).Count).First();
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false, Settings = MapRenderSettings.FromPreferences(new MapPreferences(), MapTheme.Dark) };
        var sw = Stopwatch.StartNew();
        vm.ShowZone(largest.Id);
        _ = vm.Geometry;
        var geometryMs = sw.Elapsed.TotalMilliseconds;
        var bounds = vm.Geometry!.GetLevel(vm.Level)!.Bounds;
        var renderer = new MapRenderer();
        using var bmp = new RenderTargetBitmap(new PixelSize((int)Viewport.Width, (int)Viewport.Height));

        double Frame()
        {
            var t = Stopwatch.GetTimestamp();
            using (var ctx = bmp.CreateDrawingContext()) renderer.Render(ctx, vm.State(Viewport)!, Viewport);
            return Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        }

        var lines = new List<string>
        {
            $"AardMap.dbm largest zone {largest.Id} '{largest.Name}': {db.RoomsInZone(largest.Id).Count} rooms, " +
            $"{vm.Geometry.GetLevel(vm.Level)!.Links.Count} links, {vm.Geometry.GetLevel(vm.Level)!.Labels.Count} labels on level {vm.Level}; " +
            $"geometry built in {geometryMs:F1} ms; viewport {Viewport.Width}x{Viewport.Height}",
        };
        var worst = 0.0;

        void Scenario(string name, int frames, Action<int> step)
        {
            Frame(); // warm-up (text layouts, brushes)
            var times = new List<double>();
            for (var i = 0; i < frames; i++)
            {
                step(i);
                times.Add(Frame());
            }
            times.Sort();
            var mean = times.Average();
            var p95 = times[(int)Math.Ceiling(times.Count * 0.95) - 1];
            worst = Math.Max(worst, mean);
            lines.Add($"{name}: mean {mean:F1} ms, p95 {p95:F1} ms, max {times[^1]:F1} ms over {frames} frames ({1000 / mean:F0} fps)");
        }

        // Whole zone visible (zone overview), panning across it.
        vm.ZoomToZone(Viewport);
        var overview = vm.Scale;
        Scenario($"pan, zone overview (scale {overview:F3})", 60, i => vm.PanBy(new Vector(i % 2 == 0 ? 25 : -25, 12)));

        // cMUD's 100% zoom (12-pixel rooms), panning from one side of the zone to the other.
        vm.Scale = 0.1;
        vm.Center = new Point(bounds.Left + 600 / 0.1, bounds.Center.Y);
        Scenario("pan, 100% zoom", 120, _ => vm.PanBy(new Vector(-40, 3)));

        // Close up (rooms 36 px with labels at 3x size).
        vm.Scale = 0.3;
        vm.Center = bounds.Center;
        Scenario("pan, 300% zoom", 120, _ => vm.PanBy(new Vector(-30, -8)));

        // A pinch/wheel zoom from the overview to 300% and back: every frame has a new scale (new label sizes).
        vm.Center = bounds.Center;
        vm.Scale = overview;
        var factor = Math.Pow(0.3 / overview, 1.0 / 60);
        Scenario("zoom in and out (continuous)", 120, i => vm.ZoomAt(i < 60 ? factor : 1 / factor, new Point(600, 450), Viewport));

        // Edit mode (grid always drawn) at 100%, with a drag preview of 20 selected rooms.
        vm.EditMode = true;
        vm.Scale = 0.1;
        vm.Center = bounds.Center;
        var selected = vm.Geometry!.GetLevel(vm.Level)!.Rooms.Take(20).Select(r => r.Room.Id).ToList();
        vm.SelectRooms(selected);
        Scenario("edit mode, dragging 20 rooms", 60, i =>
            vm.Interaction = new MapInteraction { DraggedRoomIds = selected, DragOffset = new Vector(120 * (i % 5), 120) });
        vm.Interaction = null;

        foreach (var l in lines) output.WriteLine(l);
        var dir = Environment.GetEnvironmentVariable("AZMUD_MAP_RENDER_DIR") is { Length: > 0 } d ? d : Path.Combine(Path.GetTempPath(), "azmud-map-renders");
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, "map-performance.txt"), lines);
        Assert.True(worst < 50, $"mean frame {worst:F1} ms");
    });
}

/// <summary>
/// The tests that load the large reference maps and measure load and frame times run alone, so the timings are not
/// disturbed by the other test classes running in parallel.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ReferenceMapCollection
{
    public const string Name = "Reference maps (timed)";
}
