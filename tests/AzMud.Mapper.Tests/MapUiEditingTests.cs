using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Xunit.Abstractions;

namespace AzMud.Mapper.Tests;

/// <summary>Theme colour selection, map editing through the view model and the MapView gestures, and headless renders.</summary>
public sealed class MapUiEditingTests(ITestOutputHelper output)
{
    private static Task Ui(Action action) => HeadlessRenderApp.Session.Dispatch(action, CancellationToken.None);

    private static string OutputDir => Environment.GetEnvironmentVariable("AZMUD_MAP_RENDER_DIR") is { Length: > 0 } d
        ? d
        : Path.Combine(Path.GetTempPath(), "azmud-map-renders");

    private static (MapDatabase Db, MapEditor Editor, MapViewModel Vm) Grid()
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var editor = new MapEditor(db);
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false, Editor = editor, EditMode = true };
        vm.ShowZone(1);
        return (db, editor, vm);
    }

    // ------------------------------------------------------------------ theme

    [Fact]
    public void Map_colours_follow_the_theme_unless_the_map_or_the_user_chooses_cMUD_colours()
    {
        var defaults = new MapPreferences();
        var dark = MapRenderSettings.FromPreferences(defaults, MapTheme.Dark);
        Assert.True(dark.UsesTheme);
        Assert.Equal(MapTheme.Dark.Background, dark.Background);
        Assert.Equal(MapTheme.Dark.Grid, dark.GridColor);
        Assert.Equal(MapTheme.Dark.Text, dark.TextColor);
        Assert.Equal(MapTheme.Dark.Line, dark.LineColor);
        var light = MapRenderSettings.FromPreferences(defaults, MapTheme.Light);
        Assert.Equal(MapTheme.Light.Background, light.Background);
        Assert.Equal(MapTheme.Light.Text, light.TextColor);

        // No theme, or the "use cMUD colours" preference: cMUD's white map with black ink.
        foreach (var cmud in new[] { MapRenderSettings.FromPreferences(defaults), MapRenderSettings.FromPreferences(defaults, MapTheme.Dark, useCmudColors: true) })
        {
            Assert.False(cmud.UsesTheme);
            Assert.Equal(Colors.White, cmud.Background);
            Assert.Equal(Colors.Black, cmud.TextColor);
            Assert.Equal(Color.FromRgb(192, 192, 192), cmud.GridColor);
        }

        // A map .ini with its own background: the user's cMUD scheme is used as a whole (AardMap.ini colours).
        var scheme = MapPreferences.Parse("[Colors]\r\nColor=15847864\r\nLineCol=6962197\r\nGridCol=16047562\r\n");
        var custom = MapRenderSettings.FromPreferences(scheme, MapTheme.Dark);
        Assert.False(custom.UsesTheme);
        Assert.Equal(MapRenderSettings.ToColor(new CmudColor(15847864)), custom.Background);
        Assert.Equal(MapRenderSettings.ToColor(new CmudColor(6962197)), custom.LineColor);

        // Only a link colour changed (no background): the theme applies, the explicit colour is kept.
        var lineOnly = MapPreferences.Parse("[Colors]\r\nColor=536870911\r\nLineCol=6962197\r\nGridCol=12632256\r\n");
        var mixed = MapRenderSettings.FromPreferences(lineOnly, MapTheme.Dark);
        Assert.True(mixed.UsesTheme);
        Assert.Equal(MapTheme.Dark.Background, mixed.Background);
        Assert.Equal(MapTheme.Dark.Grid, mixed.GridColor); // GridCol is cMUD's default
        Assert.Equal(MapRenderSettings.ToColor(new CmudColor(6962197)), mixed.LineColor);

        // A zone with its own background colour is drawn in cMUD's colours (legible on that background).
        var coloured = new MapZone { Color = CmudColor.FromRgb(200, 220, 255) };
        Assert.NotSame(dark, dark.ForZone(coloured));
        Assert.Equal(Colors.Black, dark.ForZone(coloured).TextColor);
        Assert.Same(dark, dark.ForZone(new MapZone()));
        Assert.Same(dark, dark.ForZone(null));
    }

    [Fact]
    public Task Dark_light_and_edit_mode_render_with_the_theme_colours() => Ui(() =>
    {
        Directory.CreateDirectory(OutputDir);
        foreach (var (name, theme, edit) in new[] { ("light", MapTheme.Light, false), ("dark", MapTheme.Dark, false), ("edit-dark", MapTheme.Dark, true), ("edit-light", MapTheme.Light, true) })
        {
            var (db, _, vm) = Grid();
            vm.Settings = MapRenderSettings.FromPreferences(new MapPreferences(), theme);
            vm.ShowZone(1);
            vm.EditMode = edit;
            vm.Scale = 0.2;
            vm.Center = new Point(240, 240);
            vm.CurrentRoomId = 5;
            if (edit)
            {
                vm.SelectRooms([2, 3]);
                vm.Interaction = new MapInteraction { DraggedRoomIds = [2, 3], DragOffset = new Vector(0, -240) };
            }
            using var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400));
            var path = Path.Combine(OutputDir, $"grid-{name}.png");
            bmp.Save(path, PngBitmapEncoderOptions.Default);
            output.WriteLine(path);
            Assert.Equal(theme.Background, Pixel(bmp, 200 + 24, 200 + 24 + 6)); // empty space between rooms 5 and 9
            Assert.Equal(theme.RoomFill, Pixel(bmp, 200 - 48 + 4, 200 - 4));    // room 4 (default fill)
            _ = db;
        }
    });

    // ------------------------------------------------------------------ editing through the view model

    [Fact]
    public void Dragging_the_selection_snaps_to_the_grid_and_is_one_undo_step()
    {
        var (db, editor, vm) = Grid();
        vm.SelectRooms([1, 2]);
        vm.SelectLabel(1, toggle: true);
        var offset = vm.DragRoom(1, new Point(10, 700)); // snaps to (0, 720)
        Assert.Equal(new Vector(0, 720), offset);
        Assert.Equal((0, 720), (db.GetRoom(1)!.X, db.GetRoom(1)!.Y));
        Assert.Equal((240, 720), (db.GetRoom(2)!.X, db.GetRoom(2)!.Y));
        Assert.Equal((480, 0), (db.GetRoom(3)!.X, db.GetRoom(3)!.Y)); // not selected
        Assert.Equal(-240 + 720, db.Labels.Get(1)!.Y);                 // the selected label moved too
        Assert.True(vm.Undo());
        Assert.Equal((0, 0), (db.GetRoom(1)!.X, db.GetRoom(1)!.Y));
        Assert.Equal((240, 0), (db.GetRoom(2)!.X, db.GetRoom(2)!.Y));
        Assert.Equal(-240, db.Labels.Get(1)!.Y);
        Assert.True(vm.Redo());
        Assert.Equal(720, db.GetRoom(2)!.Y);
        // Dragging an unselected room moves only that room.
        vm.DragRoom(9, new Point(700, 490));
        Assert.Equal((720, 480), (db.GetRoom(9)!.X, db.GetRoom(9)!.Y));
        Assert.Equal(720, db.GetRoom(1)!.Y);
        Assert.Equal(2, UndoDepth(editor)); // two drags, one step each
    }

    [Fact]
    public void Rooms_links_one_way_doors_labels_and_undo()
    {
        var (db, editor, vm) = Grid();

        // Click on empty grid: a room at the nearest grid point, selected.
        var room = vm.CreateRoomAt(new Point(725, 250))!;
        Assert.Equal((720, 240, 0, 1), (room.X, room.Y, room.Z, room.ZoneId));
        Assert.Equal(room.Id, vm.SelectedRoomId);

        // Drag from room 6's east edge to the new room's west edge: a two-way link east/west.
        var link = vm.LinkRoomsAt(6, new Point(480 + 60, 240), room.Id, new Point(720 - 58, 238))!;
        Assert.Equal((6, room.Id, MapDir.East), (link.FromId, link.ToId, link.Direction));
        var back = db.Exits.Get(link.ReverseId)!;
        Assert.Equal((room.Id, 6, MapDir.West), (back.FromId, back.ToId, back.Direction));
        Assert.Contains(link.Id, vm.SelectedExitIds);

        // One way, then two way again.
        vm.SetOneWay(link.Id);
        Assert.Equal(-1, link.ReverseId);
        Assert.Null(db.Exits.Get(back.Id));
        Assert.True(vm.Geometry!.GetLevel(0)!.Links.Single(l => l.Exit.Id == link.Id).OneWay);
        vm.SetTwoWay(link.Id);
        var back2 = db.Exits.Get(link.ReverseId)!;
        Assert.Equal((room.Id, 6, MapDir.West), (back2.FromId, back2.ToId, back2.Direction));

        // A locked door with a name, on both halves.
        vm.SetDoor(link.Id, DoorKind.Locked);
        vm.SetDoorName(back2.Id, "hatch");
        Assert.Equal((2, 2), (link.KindId, back2.KindId));
        Assert.Equal(("hatch", "hatch"), (link.DoorName, back2.DoorName));
        Assert.True(vm.Geometry!.GetLevel(0)!.Links.Single(l => l.Exit.Id == link.Id).Doors.Single().Locked);

        // Undo walks back one step at a time: name, door, two-way.
        Assert.Equal("Door name", editor.UndoDescription);
        vm.Undo();
        Assert.Equal("", link.DoorName);
        vm.Undo();
        Assert.Equal(0, link.KindId);
        vm.Undo();
        Assert.Equal(-1, link.ReverseId);
        vm.Redo();
        Assert.NotEqual(-1, link.ReverseId);

        // Delete the selected link, then undo.
        vm.SelectExit(link.Id);
        Assert.True(vm.DeleteSelection());
        Assert.Null(db.Exits.Get(link.Id));
        vm.Undo();
        Assert.NotNull(db.Exits.Get(link.Id));

        // Labels: add, move, edit, delete.
        var label = vm.AddLabel(new Point(100.4, 400.6), "Market")!;
        Assert.Equal((100, 401, "Market", 1), (label.X, label.Y, label.Text, label.ZoneId));
        vm.MoveLabelTo(label.Id, new Point(200, 420));
        Assert.Equal((200, 420), (label.X, label.Y));
        vm.SetLabelText(label.Id, "Bazaar");
        Assert.Equal("Bazaar", label.Text);
        vm.Undo();
        Assert.Equal("Market", label.Text);
        vm.SetLabelText(label.Id, "");
        Assert.Null(db.Labels.Get(label.Id));
        vm.Undo();
        Assert.NotNull(db.Labels.Get(label.Id));

        // Room colour and kind pickers apply to several rooms as one step.
        vm.SetRoomColor([1, 2], CmudColor.FromRgb(255, 0, 0));
        Assert.Equal(255, db.GetRoom(2)!.Color.R);
        vm.Undo();
        Assert.True(db.GetRoom(1)!.Color.IsNone && db.GetRoom(2)!.Color.IsNone);
        vm.SetRoomKind([1], 0);

        // Move a room to another zone: its links become zone links.
        vm.MoveRoomsToZone([3], 2);
        Assert.Equal(2, db.GetRoom(3)!.ZoneId);
        Assert.True((db.FindExit(2, MapDir.East)!.Flags & ExitFlags.ZoneStub) != 0);

        // Delete a selected room: its links from other rooms become stubs; undo restores it.
        vm.Select(9);
        vm.DeleteSelection();
        Assert.Null(db.GetRoom(9));
        vm.Undo();
        Assert.NotNull(db.GetRoom(9));
    }

    [Fact]
    public void Hit_testing_edges_links_and_labels()
    {
        var (_, _, vm) = Grid();
        vm.Scale = 0.1;
        vm.Center = new Point(240, 240);
        var viewport = new Size(200, 200);
        // Room 5 is at the centre (12 px box); its east edge and its interior.
        Assert.Equal((5, MapDir.East), vm.HitTestRoomEdge(new Point(106, 100), viewport) is { } e ? (e.Room.Id, e.Direction) : default);
        Assert.Equal((5, MapDir.SouthWest), vm.HitTestRoomEdge(new Point(94, 106), viewport) is { } sw ? (sw.Room.Id, sw.Direction) : default);
        Assert.Null(vm.HitTestRoomEdge(new Point(100, 100), viewport));
        // The link 5-6 between the rooms.
        Assert.Equal(5, vm.HitTestLink(new Point(112, 100), viewport)!.Exit.FromId);
        // The "Town Square" label at (-120, -240).
        Assert.Equal(1, vm.HitTestLabel(new Point(100 - 36 + 3, 100 - 48 + 4), viewport)!.Id);
        Assert.Equal(MapDir.NorthEast, MapViewModel.DirectionFromVector(1, -1));
        Assert.Equal(MapDir.West, MapViewModel.DirectionFromVector(-5, 0.4));
        vm.SelectInRect(new Rect(-60, -60, 360, 120));
        Assert.Equal([1, 2], vm.SelectedRoomIds.Order());
    }

    // ------------------------------------------------------------------ MapView gestures

    [Fact]
    public Task Map_view_edit_mode_drag_link_rubber_band_and_keyboard_undo() => Ui(() =>
    {
        var (db, _, vm) = Grid();
        vm.Scale = 0.1;
        vm.Center = new Point(240, 240);
        var view = new MapView { ViewModel = vm };
        var window = new Window { Width = 200, Height = 200, Content = view };
        window.Show();

        // Drag room 5 two cells to the right: it snaps to (720, 240).
        window.MouseDown(new Point(100, 100), MouseButton.Left);
        window.MouseMove(new Point(124, 101));
        Assert.NotNull(vm.Interaction); // the drag preview
        window.MouseMove(new Point(148, 101));
        window.MouseUp(new Point(148, 101), MouseButton.Left);
        Assert.Null(vm.Interaction);
        Assert.Equal((720, 240), (db.GetRoom(5)!.X, db.GetRoom(5)!.Y));

        // Cmd+Z undoes it, Shift+Cmd+Z redoes it, Ctrl+Z undoes again.
        window.KeyPress(Key.Z, RawInputModifiers.Meta, PhysicalKey.Z, "z");
        Assert.Equal(240, db.GetRoom(5)!.X);
        window.KeyPress(Key.Z, RawInputModifiers.Meta | RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        Assert.Equal(720, db.GetRoom(5)!.X);
        window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
        Assert.Equal(240, db.GetRoom(5)!.X);

        // Alt-drag from room 4's south-east corner to room 8's north-west corner: a diagonal link (without Alt, a move).
        window.MouseDown(new Point(82, 106), MouseButton.Left, RawInputModifiers.Alt);
        window.MouseMove(new Point(88, 112), RawInputModifiers.Alt);
        Assert.NotNull(vm.Interaction?.LinkPreview);
        window.MouseMove(new Point(94, 118), RawInputModifiers.Alt);
        window.MouseUp(new Point(94, 118), MouseButton.Left, RawInputModifiers.Alt);
        var diagonal = db.FindExit(4, MapDir.SouthEast)!;
        Assert.Equal(8, diagonal.ToId);
        Assert.Equal(MapDir.NorthWest, db.Exits.Get(diagonal.ReverseId)!.Direction);

        // Rubber band over the top row selects rooms 1-3; Delete deletes them; Cmd+Z brings them back.
        window.MouseDown(new Point(60, 60), MouseButton.Left);
        window.MouseMove(new Point(100, 70));
        window.MouseMove(new Point(140, 82));
        window.MouseUp(new Point(140, 82), MouseButton.Left);
        Assert.Equal([1, 2, 3], vm.SelectedRoomIds.Order());
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        Assert.Null(db.GetRoom(2));
        window.KeyPress(Key.Z, RawInputModifiers.Meta, PhysicalKey.Z, "z");
        Assert.NotNull(db.GetRoom(2));

        // The Add Room tool: a click on empty grid creates a room there.
        vm.Tool = MapEditTool.AddRoom;
        window.MouseDown(new Point(112, 112), MouseButton.Left);
        window.MouseUp(new Point(112, 112), MouseButton.Left);
        Assert.Single(db.RoomsAt(1, 360, 360, 0));

        // Outside edit mode a drag pans instead.
        vm.EditMode = false;
        var before = db.GetRoom(5)!.X;
        window.MouseDown(new Point(100, 100), MouseButton.Left);
        window.MouseMove(new Point(140, 100));
        window.MouseUp(new Point(140, 100), MouseButton.Left);
        Assert.Equal(before, db.GetRoom(5)!.X);
        Assert.Equal(240 - 400, vm.Center.X, 3);
        window.Close();
    });

    // ------------------------------------------------------------------ bends, link ends, levels

    [Fact]
    public Task Bends_link_ends_and_levels_through_the_view_model() => Ui(() =>
    {
        var (db, editor, vm) = Grid();
        vm.Scale = 0.1;
        vm.Center = new Point(240, 240);
        var viewport = new Size(200, 200);
        var link = db.Exits.Get(7)!; // room 5 east ↔ room 6 west (exit 8 back)

        // Add a bend near the link: snapped to the half grid (60 units), selected, drawn between the room edges.
        Assert.Equal(0, vm.AddBendAt(8, new Point(365, 290))); // either half: the bend goes to the drawn link (exit 7)
        Assert.Equal([(360, 300)], link.Bends);
        Assert.Equal((7, 0), vm.SelectedBend);
        Assert.Equal([new Point(300, 240), new Point(360, 300), new Point(420, 240)], vm.LinkVisualOf(7)!.Points);
        Assert.Same(vm.LinkVisualOf(7), vm.LinkVisualOf(8));

        // Handles: the bend at (112, 106) on screen, the ends on the room edges.
        Assert.Equal((7, 0), vm.HitTestBend(new Point(112, 106), viewport) is { } b ? (b.Link.Exit.Id, b.Index) : default);
        Assert.True(vm.HitTestLinkEnd(new Point(118, 100), viewport)?.AtTarget);
        Assert.False(vm.HitTestLinkEnd(new Point(106, 100), viewport)?.AtTarget);
        Assert.Null(vm.HitTestLinkEnd(new Point(112, 90), viewport));

        // The selected bend is drawn filled with the selection colour.
        vm.Scale = 0.2;
        using (var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400)))
        {
            Directory.CreateDirectory(OutputDir);
            bmp.Save(Path.Combine(OutputDir, "grid-bend-handles.png"), PngBitmapEncoderOptions.Default);
            Assert.Equal(vm.Settings.SelectColor, Pixel(bmp, 200 + 24, 200 + 12));
        }
        vm.Scale = 0.1;

        // Move it (snapped), remove it with Delete (the link stays), undo.
        Assert.True(vm.MoveBend(7, 0, new Point(350, 410)));
        Assert.Equal([(360, 420)], link.Bends);
        Assert.True(vm.DeleteSelection());
        Assert.NotNull(db.Exits.Get(7));
        Assert.Empty(link.Bends);
        vm.Undo();
        Assert.Equal([(360, 420)], link.Bends);
        Assert.True(vm.StraightenLink(7));
        Assert.Equal(-1, link.MetaId);
        vm.Undo();

        // Drop the end at room 6 on room 9's north edge: the link now arrives there, both halves.
        Assert.True(vm.MoveLinkEndTo(7, atTarget: true, 9, new Point(480, 425)));
        Assert.Equal((9, MapDir.North), (link.ToId, link.ArrivalDirection));
        Assert.Equal((9, MapDir.North), (db.Exits.Get(8)!.FromId, db.Exits.Get(8)!.Direction));
        Assert.Equal([(360, 420)], link.Bends); // the bends stay
        // Dropped inside a room, the end keeps its side; on the room at the other end nothing happens.
        Assert.True(vm.MoveLinkEndTo(7, atTarget: true, 6, new Point(480, 240)));
        Assert.Equal((6, MapDir.North), (link.ToId, link.ArrivalDirection));
        Assert.False(vm.MoveLinkEndTo(7, atTarget: true, 5, new Point(240, 240)));
        vm.Undo();
        vm.Undo();
        Assert.Equal((6, MapDir.West), (link.ToId, link.ArrivalDirection));
        Assert.Equal((6, MapDir.West), (db.Exits.Get(8)!.FromId, db.Exits.Get(8)!.Direction));

        // Move rooms 1 and 2 up a level: the view follows, the link from room 3 becomes a cross-level stub.
        vm.SelectRooms([1, 2]);
        vm.MoveToLevel(vm.SelectedRoomIds, [], 1);
        Assert.Equal(1, vm.Level);
        Assert.Equal((1, 1), (db.GetRoom(1)!.Z, db.GetRoom(2)!.Z));
        Assert.Equal([1, 2], vm.SelectedRoomIds.Order());
        Assert.Contains(vm.Geometry!.GetLevel(0)!.Links, l => l.Exit.Id == 4 && l.IsStub);
        Assert.Equal("Move to level", editor.UndoDescription);
        vm.Undo();
        Assert.Equal((0, 0), (db.GetRoom(1)!.Z, db.GetRoom(2)!.Z));
    });

    [Fact]
    public Task Map_view_edit_mode_bend_handles_and_dragging_a_links_end() => Ui(() =>
    {
        var (db, _, vm) = Grid();
        vm.Scale = 0.1;
        vm.Center = new Point(240, 240);
        var view = new MapView { ViewModel = vm };
        var window = new Window { Width = 200, Height = 200, Content = view };
        window.Show();
        MapContextEventArgs? context = null;
        view.MapContextRequested += (_, e) => context = e;
        var link = db.Exits.Get(7)!; // room 5 (100, 100 on screen) east ↔ room 6 (124, 100)

        void ResetClicks()
        {
            window.MouseDown(new Point(2, 198), MouseButton.Middle);
            window.MouseUp(new Point(2, 198), MouseButton.Middle);
        }

        // Hovering a link in edit mode marks it (its bend handles are drawn).
        window.MouseMove(new Point(112, 100));
        Assert.Equal(7, vm.HoverExitId);

        // Double-click the link: a bend where the click was (snapped), selected.
        window.MouseDown(new Point(112, 104), MouseButton.Left);
        window.MouseUp(new Point(112, 104), MouseButton.Left);
        window.MouseDown(new Point(112, 104), MouseButton.Left);
        window.MouseUp(new Point(112, 104), MouseButton.Left);
        Assert.Equal([(360, 300)], link.Bends);
        Assert.Equal((7, 0), vm.SelectedBend);

        // Drag the bend's handle two cells down: snapped, one undo step, Cmd+Z / Shift+Cmd+Z.
        ResetClicks();
        window.MouseDown(new Point(112, 106), MouseButton.Left);
        window.MouseMove(new Point(112, 109));
        window.MouseMove(new Point(113, 112));
        Assert.NotNull(vm.Interaction?.LinkPath);
        window.MouseUp(new Point(113, 112), MouseButton.Left);
        Assert.Null(vm.Interaction);
        Assert.Equal([(360, 360)], link.Bends);
        window.KeyPress(Key.Z, RawInputModifiers.Meta, PhysicalKey.Z, "z");
        Assert.Equal([(360, 300)], link.Bends);
        window.KeyPress(Key.Z, RawInputModifiers.Meta | RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        Assert.Equal([(360, 360)], link.Bends);

        // Right-click on the bend handle: the context event names the link and the bend.
        ResetClicks();
        window.MouseDown(new Point(112, 112), MouseButton.Right);
        window.MouseUp(new Point(112, 112), MouseButton.Right);
        Assert.Equal((7, 0), (context!.Exit!.Id, context.BendIndex));

        // Drag the link's end from room 6's west edge onto room 9's north edge: both halves follow.
        ResetClicks();
        window.MouseDown(new Point(118, 100), MouseButton.Left);
        window.MouseMove(new Point(121, 110));
        Assert.NotNull(vm.Interaction?.LinkPath);
        window.MouseMove(new Point(124, 119));
        window.MouseUp(new Point(124, 119), MouseButton.Left);
        Assert.Equal((5, 9, MapDir.North), (link.FromId, link.ToId, link.ArrivalDirection));
        var back = db.Exits.Get(8)!;
        Assert.Equal((9, 5, MapDir.North), (back.FromId, back.ToId, back.Direction));

        // Dropping an end on empty space changes nothing.
        ResetClicks();
        window.MouseDown(new Point(124, 118), MouseButton.Left);
        window.MouseMove(new Point(140, 140));
        window.MouseMove(new Point(160, 160));
        window.MouseUp(new Point(160, 160), MouseButton.Left);
        Assert.Equal((9, MapDir.North), (link.ToId, link.ArrivalDirection));
        Assert.Null(vm.Interaction);

        // Click the bend handle to select it; Delete removes the bend, not the link.
        ResetClicks();
        window.MouseDown(new Point(112, 112), MouseButton.Left);
        window.MouseUp(new Point(112, 112), MouseButton.Left);
        Assert.Equal((7, 0), vm.SelectedBend);
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        Assert.Empty(link.Bends);
        Assert.NotNull(db.Exits.Get(7));
        window.KeyPress(Key.Z, RawInputModifiers.Meta, PhysicalKey.Z, "z");
        Assert.Equal([(360, 360)], link.Bends);
        window.KeyPress(Key.Z, RawInputModifiers.Meta, PhysicalKey.Z, "z");
        Assert.Equal((6, MapDir.West), (link.ToId, link.ArrivalDirection));
        window.Close();
    });

    private static int UndoDepth(MapEditor editor)
    {
        var n = 0;
        while (editor.Undo()) n++;
        for (var i = 0; i < n; i++) editor.Redo();
        return n;
    }

    private static Color Pixel(RenderTargetBitmap bmp, int x, int y)
    {
        var buffer = new byte[4];
        unsafe
        {
            fixed (byte* p = buffer)
                bmp.CopyPixels(new PixelRect(x, y, 1, 1), (nint)p, 4, 4);
        }
        return bmp.Format == Avalonia.Platform.PixelFormat.Rgba8888
            ? Color.FromRgb(buffer[0], buffer[1], buffer[2])
            : Color.FromRgb(buffer[2], buffer[1], buffer[0]);
    }
}
