using System.Diagnostics;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Xunit.Abstractions;

namespace AzMud.Mapper.Tests;

/// <summary>Avalonia headless app with the real Skia renderer (so RenderTargetBitmap produces pixels).</summary>
public sealed class HeadlessRenderApp : Application
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<HeadlessRenderApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    private static readonly Lazy<HeadlessUnitTestSession> LazySession = new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessRenderApp)));

    public static HeadlessUnitTestSession Session => LazySession.Value;
}

[Collection(ReferenceMapCollection.Name)]
public sealed class RenderTests(ITestOutputHelper output)
{
    /// <summary>Where rendered PNGs go: $AZMUD_MAP_RENDER_DIR, or a temp folder.</summary>
    private static string OutputDir => Environment.GetEnvironmentVariable("AZMUD_MAP_RENDER_DIR") is { Length: > 0 } d
        ? d
        : Path.Combine(Path.GetTempPath(), "azmud-map-renders");

    private static void Save(RenderTargetBitmap bmp, string name)
    {
        Directory.CreateDirectory(OutputDir);
        bmp.Save(Path.Combine(OutputDir, name), PngBitmapEncoderOptions.Default);
    }

    private static Task Ui(Action action) => HeadlessRenderApp.Session.Dispatch(action, CancellationToken.None);

    [Fact]
    public Task Synthetic_zone_renders_rooms_links_and_background() => Ui(() =>
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false };
        vm.ShowZone(1);
        vm.Scale = 0.2; // 24px rooms on a 48px grid
        vm.Center = new Point(240, 240);
        using var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400));
        var path = Path.Combine(OutputDir, "synthetic-grid.png");
        Directory.CreateDirectory(OutputDir);
        bmp.Save(path, PngBitmapEncoderOptions.Default);
        output.WriteLine(path);

        // Room 5 at the centre is silver; empty space is white; the link from 5 to 4 (west) is dark.
        Assert.Equal(Color.FromRgb(192, 192, 192), Pixel(bmp, 200, 200));
        Assert.Equal(Colors.White, Pixel(bmp, 200 + 24, 200 + 24));
        var link = Pixel(bmp, 200 - 24, 200);
        Assert.True(link.R < 100 && link.G < 100 && link.B < 100, $"link pixel {link}");
    });

    [Fact]
    public Task Current_room_is_marked_in_blue() => Ui(() =>
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false };
        vm.ShowZone(1);
        vm.Scale = 0.2;
        vm.Center = new Point(240, 240);
        vm.CurrentRoomId = 5;
        using var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400));
        var c = Pixel(bmp, 200, 200);
        Assert.True(c.B > 200 && c.R < 60, $"marker pixel {c}");
    });

    [Fact]
    public Task Every_location_marker_is_drawn_in_its_colour() => Ui(() =>
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false };
        vm.ShowZone(1);
        vm.Scale = 0.2; // room 5 is the 24px box at 188..212
        vm.Center = new Point(240, 240);
        var red = Color.FromRgb(255, 0, 0);
        var green = Color.FromRgb(0, 200, 0);
        var orange = Color.FromRgb(255, 140, 0);
        var purple = Color.FromRgb(160, 0, 160);
        vm.Locations =
        [
            new MapLocationMarker("Dog", 5, red),
            new MapLocationMarker("Party", 4, green), new MapLocationMarker("Pet", 4, purple), // two on room 4 (140..164)
            new MapLocationMarker("Tower", 10, orange), // another zone: not drawn
            MapLocationMarker.FromRgb("Me", 6, AzMud.Core.Text.RgbColor.Default),
        ];
        Assert.Equal(["Party", "Pet"], vm.LocationsAt(4).Select(l => l.Name));
        using (var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400)))
        {
            var px = Pixels(bmp);
            Assert.True(Near(px[(200, 200)], red), $"centre of room 5 {px[(200, 200)]}");
            Assert.True(Near(px[(248, 200)], MapLocationMarker.DefaultColor), $"centre of room 6 {px[(248, 200)]}");
            Assert.True(InBox(px, 140, 164, 188, 212, green) && InBox(px, 140, 164, 188, 212, purple), "both markers on room 4");
            Assert.DoesNotContain(px.Values, c => Near(c, orange));
        }

        // On the current room the tracked location's marker stays on top, and the other marker is still visible.
        vm.CurrentRoomId = 5;
        using (var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400)))
        {
            Directory.CreateDirectory(OutputDir);
            var file = Path.Combine(OutputDir, "location-markers.png");
            bmp.Save(file, PngBitmapEncoderOptions.Default);
            output.WriteLine(file);
            var px = Pixels(bmp);
            var c = px[(200, 200)];
            Assert.True(c.B > 200 && c.R < 60, $"current marker {c}");
            Assert.True(InBox(px, 188, 212, 188, 212, red), "the location on the current room");
        }
    });

    [Fact]
    public Task Exporting_what_the_view_shows_writes_a_png() => Ui(() =>
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var vm = new MapViewModel
        {
            Database = db, FollowCurrentRoom = false, Settings = MapRenderSettings.FromPreferences(new MapPreferences(), MapTheme.Dark),
        };
        vm.ShowZone(1);
        vm.Scale = 0.2;
        vm.CurrentRoomId = 5;
        vm.Locations = [new MapLocationMarker("Dog", 1, Color.FromRgb(255, 0, 0))];
        var path = Path.Combine(OutputDir, $"export-{Guid.NewGuid():N}.png");
        Directory.CreateDirectory(OutputDir);
        try
        {
            MapImageExporter.RenderZoneToPng(vm, path);
            var bytes = File.ReadAllBytes(path);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, bytes[..8]);
            Assert.True(bytes.Length > 2000, $"{bytes.Length} bytes");
            using var png = new Bitmap(path);
            var level = vm.Geometry!.GetLevel(0)!.Bounds;
            Assert.Equal((int)Math.Ceiling(level.Width * 0.2 + 280), png.PixelSize.Width);
            Assert.Equal((int)Math.Ceiling(level.Height * 0.2 + 280), png.PixelSize.Height);

            // A zoom that would exceed maxSize is reduced to fit.
            vm.Scale = 2;
            MapImageExporter.RenderZoneToPng(vm, path, maxSize: 800);
            using var small = new Bitmap(path);
            Assert.True(small.PixelSize.Width <= 800 && small.PixelSize.Height <= 800, $"{small.PixelSize}");
            Assert.Equal(2, vm.Scale); // the view itself is not changed
        }
        finally
        {
            File.Delete(path);
        }
    });

    private static Dictionary<(int X, int Y), Color> Pixels(RenderTargetBitmap bmp)
    {
        var (w, h) = (bmp.PixelSize.Width, bmp.PixelSize.Height);
        var buffer = new byte[w * h * 4];
        unsafe
        {
            fixed (byte* p = buffer)
                bmp.CopyPixels(new PixelRect(0, 0, w, h), (nint)p, buffer.Length, w * 4);
        }
        var rgba = bmp.Format == PixelFormat.Rgba8888;
        var result = new Dictionary<(int, int), Color>(w * h);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                result[(x, y)] = rgba ? Color.FromRgb(buffer[i], buffer[i + 1], buffer[i + 2]) : Color.FromRgb(buffer[i + 2], buffer[i + 1], buffer[i]);
            }
        return result;
    }

    private static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) < 24 && Math.Abs(a.G - b.G) < 24 && Math.Abs(a.B - b.B) < 24;

    private static bool InBox(Dictionary<(int X, int Y), Color> px, int x0, int x1, int y0, int y1, Color c)
    {
        for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
                if (Near(px[(x, y)], c)) return true;
        return false;
    }

    [Fact]
    public void View_model_hit_testing_levels_and_zoom()
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = true };
        vm.CurrentRoomId = 10; // switches to the Tower zone
        Assert.Equal(2, vm.ZoneId);
        vm.CurrentRoomId = 5;
        Assert.Equal(1, vm.ZoneId);
        Assert.Equal(new Point(240, 240), vm.Center);
        vm.Scale = 0.1;
        var viewport = new Size(200, 200);
        Assert.Equal(5, vm.HitTestRoom(new Point(100, 100), viewport)!.Id);
        Assert.Equal(4, vm.HitTestRoom(new Point(100 - 24, 100), viewport)!.Id);
        Assert.Null(vm.HitTestRoom(new Point(100 + 12, 100 + 12), viewport));
        vm.ZoomAt(2, new Point(100, 100), viewport);
        Assert.Equal(0.2, vm.Scale, 3);
        Assert.Equal(new Point(240, 240), vm.Center);
        vm.Select(5);
        Assert.Equal(5, vm.SelectedRoomId);

        var g = vm.Geometry!;
        var level = g.GetLevel(0)!;
        Assert.Equal(9, level.Rooms.Count);
        // 11 two-way links drawn once each + the stub north of room 3.
        Assert.Equal(12, level.Links.Count);
        Assert.Single(level.Links, l => l.IsStub);
        Assert.Single(level.Links, l => l.Doors.Count > 0);
        Assert.True(g.GetRoom(6)!.Markers.HasFlag(RoomMarkers.Other)); // "enter portal"
        Assert.True(g.GetRoom(8)!.Markers.HasFlag(RoomMarkers.DoNotEnter));
        Assert.Single(level.Labels);
    }

    [Fact]
    public Task Map_view_control_handles_click_double_click_right_click_drag_and_wheel() => Ui(() =>
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false };
        vm.ShowZone(1);
        vm.Scale = 0.1;
        vm.Center = new Point(240, 240);
        var view = new MapView { ViewModel = vm };
        var window = new Window { Width = 200, Height = 200, Content = view };
        window.Show();
        var clicked = new List<int>();
        var walks = new List<int>();
        var contexts = new List<int?>();
        view.RoomClicked += (_, e) => clicked.Add(e.Room.Id);
        view.WalkToRequested += (_, e) => walks.Add(e.Room.Id);
        view.MapContextRequested += (_, e) => contexts.Add(e.Room?.Id);

        var centre = new Point(100, 100);
        window.MouseDown(centre, MouseButton.Left);
        window.MouseUp(centre, MouseButton.Left);
        Assert.Equal([5], clicked);
        Assert.Equal(5, vm.SelectedRoomId);

        window.MouseDown(centre, MouseButton.Left);
        window.MouseUp(centre, MouseButton.Left);
        Assert.Equal([5], walks); // second click within the double-click time

        window.MouseDown(new Point(100 - 24, 100), MouseButton.Right);
        window.MouseUp(new Point(100 - 24, 100), MouseButton.Right);
        Assert.Equal([4], contexts);

        // Hover sets the tooltip room.
        window.MouseMove(new Point(100 + 24, 100));
        Assert.Equal(6, vm.HoverRoomId);

        // Drag on empty space pans.
        var before = vm.Center;
        window.MouseDown(new Point(112, 112), MouseButton.Middle);
        window.MouseMove(new Point(152, 112));
        window.MouseUp(new Point(152, 112), MouseButton.Middle);
        Assert.Equal(before.X - 400, vm.Center.X, 3);

        // Wheel zooms around the pointer.
        window.MouseWheel(centre, new Vector(0, 1));
        Assert.True(vm.Scale > 0.1);
        window.Close();
    });

    [Fact]
    public Task Double_click_on_a_room_walks_in_edit_mode_too() => Ui(() =>
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false, Editor = new MapEditor(db) };
        vm.ShowZone(1);
        vm.Scale = 0.1;
        vm.Center = new Point(240, 240);
        vm.EditMode = true;
        var view = new MapView { ViewModel = vm };
        var window = new Window { Width = 200, Height = 200, Content = view };
        window.Show();
        var walks = new List<int>();
        var edits = new List<int>();
        view.WalkToRequested += (_, e) => walks.Add(e.Room.Id);
        view.RoomEditRequested += (_, e) => edits.Add(e.Room.Id);
        void DoubleClick(Point p)
        {
            for (var i = 0; i < 2; i++)
            {
                window.MouseDown(p, MouseButton.Left);
                window.MouseUp(p, MouseButton.Left);
            }
        }

        DoubleClick(new Point(100, 100));
        Assert.Equal([5], walks); // cMUD: Allow speedwalking in Map mode
        Assert.Empty(edits);
        vm.CurrentRoomId = 5;
        DoubleClick(new Point(100, 100));
        Assert.Equal(5, Assert.Single(edits.Distinct())); // the room you are in: its properties (clicks may chain)
        vm.WalkOnDoubleClick = false;
        DoubleClick(new Point(100 + 24, 100));
        Assert.Contains(6, edits); // Speedwalk when double-click off
        Assert.Equal([5], walks);
        window.Close();
    });

    [Fact]
    public Task An_exit_with_a_side_and_a_command_of_its_own_is_a_circle_on_that_side() => Ui(() =>
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var editor = new MapEditor(db);
        // cMUD's room 37981: north is "enter underbrush", drawn as a circle on the north side, not a line.
        var north = db.ExitsFrom(5).Single(x => x.Direction == MapDir.North);
        if (db.Exits.Get(north.ReverseId) is { } back) editor.SetProperty(back, nameof(MapExit.Direction), MapDir.Other); // "enter cave"
        editor.SetProperty(north, nameof(MapExit.Command), "enter underbrush");
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false };
        vm.ShowZone(1);
        vm.Scale = 0.2; // 24px rooms on a 48px grid: room 5's north edge at y 188
        vm.Center = new Point(240, 240);
        var settings = vm.Settings;
        using (var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400)))
        {
            Save(bmp, "other-side-circle.png");
            Assert.Equal(settings.LineColor, Pixel(bmp, 200, 183)); // the circle just above the north edge
            Assert.Equal(Colors.White, Pixel(bmp, 200, 172));       // no line up to room 2
        }
        vm.Select(5); // cMUD: the selected room's links in the selection colour
        using (var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400)))
        {
            Save(bmp, "other-side-circle-selected.png");
            Assert.Equal(settings.SelectColor, Pixel(bmp, 200, 183));
        }
        vm.CurrentRoomId = 5; // the room you are in: a dot, no box around it
        using (var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400)))
        {
            Save(bmp, "current-room-selected.png");
            Assert.Equal(settings.CurrentRoomColor, Pixel(bmp, 200, 200));
            Assert.NotEqual(settings.CurrentRoomColor, Pixel(bmp, 186, 200)); // inside the room's edge: no blue box
            var edge = Pixel(bmp, 188, 200);                                 // the thin red outline (anti-aliased)
            Assert.True(edge.R > 180 && edge.G < 80 && edge.B < 80, edge.ToString());
        }
    });

    [Fact]
    public Task A_stub_is_a_solid_line_with_nothing_past_its_end() => Ui(() =>
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        new MapEditor(db).AddStub(7, MapDir.South);
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false };
        vm.ShowZone(1);
        vm.Scale = 0.2; // room 7's south edge at y 260; the stub (48 units) reaches y 269.6
        vm.Center = new Point(240, 240);
        vm.Settings.ShowTested = true; // untested links dashed: not the stubs (their last dash was a speck past the end)
        vm.Invalidate();
        using var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400));
        Save(bmp, "stub-solid.png");
        Assert.All(Enumerable.Range(262, 7), y => Assert.NotEqual(Colors.White, Pixel(bmp, 152, y))); // solid all along
        Assert.All(Enumerable.Range(272, 12), y => Assert.Equal(Colors.White, Pixel(bmp, 152, y)));   // nothing past it
    });

    [Fact]
    public Task Facing_stubs_of_adjacent_rooms_do_not_meet() => Ui(() =>
    {
        // Rooms 5 (240,240) and 8 (240,480) are neighbours but not linked: their facing stubs must leave a gap.
        var db = MapDatabase.Load(TestMaps.Grid());
        var editor = new MapEditor(db);
        editor.AddStub(5, MapDir.South);
        editor.AddStub(8, MapDir.North);
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false };
        vm.ShowZone(1);
        vm.Scale = 0.5;
        vm.Center = new Point(240, 360);
        vm.Invalidate();
        using var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400));
        Save(bmp, "stubs-facing.png");
        // The gap between the rooms runs y 300..420 (pixels 170..230); each stub covers 48 of its 120 units.
        Assert.NotEqual(Colors.White, Pixel(bmp, 200, 180));                                         // 5's stub
        Assert.NotEqual(Colors.White, Pixel(bmp, 200, 220));                                         // 8's stub
        Assert.All(Enumerable.Range(196, 9), y => Assert.Equal(Colors.White, Pixel(bmp, 200, y)));  // a clear gap
    });

    [Fact]
    public Task The_grid_follows_ShowGrid_in_edit_mode_too() => Ui(() =>
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false, Editor = new MapEditor(db), EditMode = true };
        vm.ShowZone(1);
        vm.Scale = 0.2;
        vm.Center = new Point(240, 240);
        int GridPixels()
        {
            using var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400));
            return Enumerable.Range(0, 60).Count(x => Pixel(bmp, 20 + x, 20) != Colors.White); // empty space, top left
        }
        vm.Settings.ShowGrid = false;
        vm.Invalidate();
        Assert.Equal(0, GridPixels()); // off: no grid, though the map is being edited
        vm.Settings.ShowGrid = true;
        vm.Invalidate();
        Assert.True(GridPixels() > 0);
    });

    [Fact]
    public Task Reference_maps_render_to_png() => Ui(() =>
    {
        var aard = TestMaps.Reference(TestMaps.AardMap2009);
        if (aard is null)
        {
            output.WriteLine("testData/AardMap.dbm not present; skipped.");
            return;
        }
        Directory.CreateDirectory(OutputDir);
        var db = MapDatabase.Load(aard);
        var prefs = MapPreferences.ForMap(aard); // the copy has the 2009 map's own AardMap.ini beside it
        var zones = new List<(int Zone, string Name)>();
        var home = db.GetRoom(3156)!.ZoneId;
        zones.Add((home, "traveller-crescent"));
        var largest = db.Zones.OrderByDescending(z => db.RoomsInZone(z.Id).Count).First().Id;
        zones.Add((largest, "largest"));
        var mostLabels = db.Labels.GroupBy(l => l.ZoneId).OrderByDescending(g => g.Count()).First().Key;
        zones.Add((mostLabels, "labels"));
        var doors = db.Exits.Where(e => e.KindId == 2).Select(e => db.GetRoom(e.FromId)?.ZoneId ?? -1).First(z => z >= 0);
        zones.Add((doors, "locked-door"));

        foreach (var (zone, name) in zones.Distinct())
        {
            var file = Path.Combine(OutputDir, $"aardmap-{name}-zone{zone}.png");
            var sw = Stopwatch.StartNew();
            MapImageExporter.RenderZoneToPng(db, zone, null, file, scale: 0.1, maxSize: 3000,
                settings: MapRenderSettings.FromPreferences(new MapPreferences()), currentRoomId: zone == home ? 3156 : -1);
            output.WriteLine($"{file} ({db.Zones.Get(zone)?.Name}, {db.RoomsInZone(zone).Count} rooms) in {sw.ElapsedMilliseconds} ms");
            Assert.True(File.Exists(file));
        }
        // The same zone in the app's dark theme (no .ini colours).
        var dark = Path.Combine(OutputDir, "aardmap-traveller-crescent-dark.png");
        MapImageExporter.RenderZoneToPng(db, home, null, dark, scale: 0.1, maxSize: 3000,
            settings: MapRenderSettings.FromPreferences(new MapPreferences(), MapTheme.Dark), currentRoomId: 3156);
        output.WriteLine(dark);
        // The same zone with the user's own cMUD colours (AardMap.ini).
        var custom = Path.Combine(OutputDir, $"aardmap-traveller-crescent-ini-colours.png");
        MapImageExporter.RenderZoneToPng(db, home, null, custom, scale: 0.1, maxSize: 3000,
            settings: MapRenderSettings.FromPreferences(prefs), currentRoomId: 3156);
        output.WriteLine(custom);

        var aardwolf = TestMaps.Reference("Aardwolf.dbm");
        if (aardwolf is not null)
        {
            var db2 = MapDatabase.Load(aardwolf);
            var aylor = db2.GetRoom(3)!.ZoneId;
            var file = Path.Combine(OutputDir, $"aardwolf-aylor-zone{aylor}.png");
            MapImageExporter.RenderZoneToPng(db2, aylor, null, file, scale: 0.1, maxSize: 3000);
            output.WriteLine(file);
        }
    });

    [Fact]
    public Task Rendering_a_large_zone_is_fast() => Ui(() =>
    {
        var aard = TestMaps.Reference(TestMaps.AardMap2009);
        if (aard is null) return;
        var db = MapDatabase.Load(aard);
        var largest = db.Zones.OrderByDescending(z => db.RoomsInZone(z.Id).Count).First().Id;
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false };
        var sw = Stopwatch.StartNew();
        vm.ShowZone(largest);
        var geometryMs = sw.ElapsedMilliseconds;
        vm.Scale = 0.1;
        using var bmp = new RenderTargetBitmap(new PixelSize(1200, 900));
        var renderer = new MapRenderer();
        var state = vm.State(new Size(1200, 900))!;
        using (var ctx = bmp.CreateDrawingContext()) renderer.Render(ctx, state, new Size(1200, 900)); // warm-up
        sw.Restart();
        for (var i = 0; i < 10; i++)
            using (var ctx = bmp.CreateDrawingContext()) renderer.Render(ctx, state, new Size(1200, 900));
        var frame = sw.Elapsed.TotalMilliseconds / 10;
        output.WriteLine($"zone {largest} ({db.RoomsInZone(largest).Count} rooms): geometry {geometryMs} ms, frame {frame:F1} ms");
        Assert.True(frame < 100, $"frame {frame} ms");
    });

    private static Color Pixel(RenderTargetBitmap bmp, int x, int y)
    {
        var buffer = new byte[4];
        unsafe
        {
            fixed (byte* p = buffer)
                bmp.CopyPixels(new PixelRect(x, y, 1, 1), (nint)p, 4, 4);
        }
        // Skia default is BGRA premultiplied.
        return bmp.Format == PixelFormat.Rgba8888
            ? Color.FromRgb(buffer[0], buffer[1], buffer[2])
            : Color.FromRgb(buffer[2], buffer[1], buffer[0]);
    }
}
