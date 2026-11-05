using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Logging;
using MenuItem = Avalonia.Controls.MenuItem;
using Profile = AzMud.Core.Model.Profile;

namespace AzMud.App.Tests;

/// <summary>Map editing in the mapper window: edit mode, mouse gestures, context menus, dialogs, zones and undo.</summary>
public class MapperEditingTests
{
    private sealed class Fixture : IDisposable
    {
        public Fixture()
        {
            Windows = new FakeWindowService();
            Vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)), Windows);
            var map = Dir.File("edit.dbm");
            LoopbackMud.CreateMap(map);
            Profile = new Profile { Name = "Editor", Host = "edit.invalid", MapFile = map };
            Vm.ConnectTo(Profile);
        }

        public TempDir Dir { get; } = new();
        public FakeWindowService Windows { get; }
        public MainWindowViewModel Vm { get; }
        public Profile Profile { get; }
        public MapperViewModel Mapper => Vm.Mapper;
        public MapDatabase Db => Mapper.Map!.Database;
        public MapRoom Room(int vnum) => Db.RoomsByVnum(vnum).Single();

        public async Task<(MapHostWindow Window, MapPanel Panel)> OpenAsync(int centreVnum)
        {
            await Ui.WaitUntil(() => Mapper.HasMap, what: "map opened");
            Vm.SessionMapper!.Teleport(Room(1001).Id);
            var window = new MapHostWindow { DataContext = Mapper, Width = 700, Height = 520 };
            window.Show();
            Ui.Drain();
            Mapper.FollowCurrentRoom = false;
            Mapper.View.Scale = 0.1;
            var centre = Room(centreVnum);
            Mapper.View.Center = new Point(centre.X, centre.Y);
            Ui.Drain();
            return (window, window.Panel);
        }

        public void Dispose()
        {
            Vm.Dispose();
            Dir.Dispose();
        }
    }

    /// <summary>A point of the map view (relative to its centre, in pixels) in window coordinates.</summary>
    private static Point At(Window window, MapPanel panel, double dx, double dy)
    {
        var v = panel.MapView;
        return v.TranslatePoint(new Point(v.Bounds.Width / 2 + dx, v.Bounds.Height / 2 + dy), window)!.Value;
    }

    /// <summary>A press far away, so that the next press is not taken as the second click of a double-click.</summary>
    private static void ResetClicks(Window window)
    {
        window.MouseDown(new Point(2, window.Bounds.Height - 2), MouseButton.Middle);
        window.MouseUp(new Point(2, window.Bounds.Height - 2), MouseButton.Middle);
    }

    private static void Drag(Window window, Point from, Point to, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        ResetClicks(window);
        window.MouseDown(from, MouseButton.Left, modifiers);
        window.MouseMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2), modifiers);
        window.MouseMove(to, modifiers);
        window.MouseUp(to, MouseButton.Left, modifiers);
        Ui.Drain();
    }

    private static List<MenuItem> RightClick(Window window, MapPanel panel, Point at)
    {
        panel.MapView.ContextMenu?.Close(); // choosing an item closes the menu in the app
        Ui.Drain();
        ResetClicks(window);
        window.MouseDown(at, MouseButton.Right);
        window.MouseUp(at, MouseButton.Right);
        Ui.Drain();
        return panel.ContextMenuItems.ToList();
    }

    private static MenuItem Find(IEnumerable<MenuItem> items, string header) =>
        items.FirstOrDefault(i => i.Header as string == header || (i.Header as string)?.StartsWith(header, StringComparison.Ordinal) == true)
        ?? throw new Xunit.Sdk.XunitException($"No menu item '{header}' in: {string.Join(" / ", items.Select(i => i.Header))}");

    private static IEnumerable<MenuItem> Children(MenuItem item) => item.ItemsSource?.OfType<MenuItem>() ?? [];

    [AvaloniaFact]
    public async Task Relink_Link_turns_a_stub_into_a_link_to_the_room_clicked_next()
    {
        using var f = new Fixture();
        var (window, _) = await f.OpenAsync(1004);
        var mapper = f.Mapper;
        mapper.EditMode = true;
        var market = f.Room(1004);
        var library = f.Room(1012);
        var stub = mapper.Map!.Editor.AddStub(market.Id, MapDir.NorthWest);
        mapper.View.SelectExit(stub.Id);
        mapper.RelinkSelectionCommand.Execute(null); // Ctrl+R
        Assert.Equal(stub.Id, mapper.RelinkExitId);
        Assert.True(mapper.FinishRelink(library.Id));
        Assert.Equal(-1, mapper.RelinkExitId);
        var link = f.Db.FindExit(market.Id, MapDir.NorthWest)!;
        Assert.Equal((library.Id, false), (link.ToId, link.IsStub));
        Assert.True(link.ReverseId >= 0);
        mapper.StartRelink(link.Id);
        mapper.CancelRelink(); // Escape
        Assert.False(mapper.FinishRelink(market.Id));
        window.Close();
    }

    [AvaloniaFact]
    public async Task EditMode_DragRooms_LinkFromEdge_OneWay_Door_Delete_Undo()
    {
        using var f = new Fixture();
        var (window, panel) = await f.OpenAsync(1004); // Market Street in the middle
        var mapper = f.Mapper;
        var market = f.Room(1004);
        var library = f.Room(1012);
        var spice = f.Room(1005);

        // Follow mode: the map is locked (%maplocked); the Edit toggle unlocks it.
        Assert.False(mapper.EditMode);
        Assert.True(mapper.Map!.Locked);
        Drag(window, At(window, panel, 0, 0), At(window, panel, 0, 12)); // not in edit mode: pans
        Assert.Equal(480, market.Y);
        mapper.View.Center = new Point(market.X, market.Y);
        mapper.EditMode = true;
        Ui.Drain(); // the edit tools appear in the toolbar: let the layout settle
        Assert.False(mapper.Map.Locked);

        // Drag Market Street down one grid cell (12 px = 120 units at 10%).
        Drag(window, At(window, panel, 0, 0), At(window, panel, 1, 12));
        Assert.Equal((720, 600), (market.X, market.Y));
        Assert.Equal("Undo Move", mapper.UndoText);

        // Cmd+Z in the map view undoes, Shift+Cmd+Z redoes.
        window.KeyPress(Key.Z, RawInputModifiers.Meta, PhysicalKey.Z, "z");
        Assert.Equal(480, market.Y);
        window.KeyPress(Key.Z, RawInputModifiers.Meta | RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        Assert.Equal(600, market.Y);
        window.KeyPress(Key.Z, RawInputModifiers.Meta, PhysicalKey.Z, "z");

        // Multi-select drag: shift-click Spice Market, drag Market Street: both move.
        ResetClicks(window);
        window.MouseDown(At(window, panel, 24, 0), MouseButton.Left, RawInputModifiers.Shift);
        window.MouseUp(At(window, panel, 24, 0), MouseButton.Left, RawInputModifiers.Shift);
        Assert.Equal([market.Id, spice.Id], mapper.View.SelectedRoomIds.Order());
        Drag(window, At(window, panel, 0, 0), At(window, panel, 0, 24));
        Assert.Equal((720, 720, 960, 720), (market.X, market.Y, spice.X, spice.Y));
        mapper.UndoCommand.Execute(null);
        Assert.Equal((480, 480), (market.Y, spice.Y));

        // Alt-drag from the Library's south-east corner to Spice Market's north-west corner: a diagonal two-way link.
        Drag(window, At(window, panel, 6, -18), At(window, panel, 18, -6), RawInputModifiers.Alt);
        var link = f.Db.FindExit(library.Id, MapDir.SouthEast)!;
        Assert.Equal(spice.Id, link.ToId);
        Assert.Equal(MapDir.NorthWest, f.Db.Exits.Get(link.ReverseId)!.Direction);

        // cMUD's link menu: Delete link, Relink Link | One way, Door | Add bend, Delete bend | Properties; azMUD's own in Edit.
        var items = RightClick(window, panel, At(window, panel, 12, -12));
        Assert.Equal(["Delete link", "Relink Link", "One way", "Door", "Add bend", "Delete bend", "Edit", "Edit map", "Properties"],
            items.Select(i => i.Header as string));
        Assert.False(Find(items, "One way").IsChecked);
        MapPanel.Click(Find(items, "One way"));
        Assert.Equal(-1, link.ReverseId);
        items = RightClick(window, panel, At(window, panel, 12, -12));
        Assert.True(Find(items, "One way").IsChecked);
        MapPanel.Click(Find(items, "One way"));
        Assert.NotEqual(-1, link.ReverseId);
        MapPanel.Click(Find(RightClick(window, panel, At(window, panel, 12, -12)), "Door"));
        Assert.Equal(1, link.KindId);
        items = RightClick(window, panel, At(window, panel, 12, -12));
        Assert.True(Find(items, "Door").IsChecked);
        MapPanel.Click(Children(Find(items, "Edit")).Single(i => i.Header as string == "Locked Door"));
        Assert.Equal(2, link.KindId);
        Assert.Equal(2, f.Db.Exits.Get(link.ReverseId)!.KindId);
        f.Windows.TextAnswers.Enqueue("hatch");
        MapPanel.Click(Find(Children(Find(RightClick(window, panel, At(window, panel, 12, -12)), "Edit")), "Door Name"));
        await Ui.WaitUntil(() => link.DoorName == "hatch", what: "door name");
        MapPanel.Click(Find(RightClick(window, panel, At(window, panel, 12, -12)), "Delete link"));
        Assert.Null(f.Db.FindExit(library.Id, MapDir.SouthEast));
        mapper.UndoCommand.Execute(null);
        Assert.NotNull(f.Db.FindExit(library.Id, MapDir.SouthEast));

        // Room context menu: colour and kind pickers, link from the selected room, delete.
        mapper.View.Select(library.Id);
        items = RightClick(window, panel, At(window, panel, 0, 0));
        // azMUD's own editing items are in the Edit submenu, after cMUD's Properties.
        var more = Children(Find(items, "Edit")).ToList();
        MapPanel.Click(Children(Find(more, "Colour")).Single(i => i.Header as string == "Red"));
        Assert.Equal((255, 0, 0), (market.Color.R, market.Color.G, market.Color.B));
        Assert.Contains(Children(Find(more, "Kind")), i => i.IsChecked);
        Assert.Contains(more, i => i.Header as string == "Link from Library");
        Assert.Contains(Children(Find(more, "Unlink")), i => (i.Header as string)!.StartsWith("east → Spice Market"));
        MapPanel.Click(Find(items, "Delete Room"));
        Assert.Null(f.Db.GetRoom(market.Id));
        mapper.UndoCommand.Execute(null);
        mapper.UndoCommand.Execute(null);
        Assert.NotNull(f.Db.GetRoom(market.Id));
        Assert.True(market.Color.IsNone);
        window.Close();
    }

    [AvaloniaFact]
    public async Task EditMode_LinkBends_DragLinkEnd_And_MoveToLevel()
    {
        using var f = new Fixture();
        var (window, panel) = await f.OpenAsync(1004); // Market Street in the middle, Spice Market 24 px east
        var mapper = f.Mapper;
        var market = f.Room(1004);
        var spice = f.Room(1005);
        var docks = f.Room(1007);
        mapper.EditMode = true;
        Ui.Drain();
        var link = f.Db.FindExit(market.Id, MapDir.East)!;
        var back = f.Db.Exits.Get(link.ReverseId)!;

        void CloseMenu()
        {
            panel.MapView.ContextMenu?.Close();
            Ui.Drain();
        }

        // The link's menu: Add bend puts a bend where the menu was opened (snapped to half the grid).
        var items = RightClick(window, panel, At(window, panel, 12, 4));
        Assert.False(Find(Children(Find(items, "Edit")), "Straighten Link").IsEnabled);
        Assert.False(Find(items, "Delete bend").IsEnabled);
        MapPanel.Click(Find(items, "Add bend"));
        Assert.Equal([(840, 540)], link.Bends);
        Assert.True(link.MetaId > 0);
        Assert.Equal(link.MetaId, back.MetaId); // one MetaTbl row for both halves, as cMUD stores it
        CloseMenu();

        // Drag the bend's handle one cell down.
        Drag(window, At(window, panel, 12, 6), At(window, panel, 12, 12));
        Assert.Equal([(840, 600)], link.Bends);
        Assert.Equal("Undo Move bend", mapper.UndoText);

        // The bend's menu: Straighten Link (undo), Delete bend (undo).
        items = RightClick(window, panel, At(window, panel, 12, 12));
        MapPanel.Click(Find(Children(Find(items, "Edit")), "Straighten Link"));
        Assert.Empty(link.Bends);
        Assert.Equal((-1, -1), (link.MetaId, back.MetaId));
        mapper.UndoCommand.Execute(null);
        Assert.Equal([(840, 600)], link.Bends);
        items = RightClick(window, panel, At(window, panel, 12, 12));
        MapPanel.Click(Find(items, "Delete bend"));
        Assert.Empty(link.Bends);
        mapper.UndoCommand.Execute(null);
        CloseMenu();

        // Drag the link's end from Spice Market's west edge to the west edge of The Docks: both halves move.
        Drag(window, At(window, panel, 18, 0), At(window, panel, 43, 24));
        Assert.Equal((docks.Id, MapDir.West), (link.ToId, link.ArrivalDirection));
        Assert.Equal((docks.Id, market.Id, MapDir.West), (back.FromId, back.ToId, back.Direction));
        Assert.Null(f.Db.FindExit(spice.Id, MapDir.West));
        Assert.Equal([(840, 600)], link.Bends);
        Assert.Equal("Undo Move link end", mapper.UndoText);

        // Dropped on empty space, nothing changes; Cmd+Z puts the end back.
        Drag(window, At(window, panel, 42, 24), At(window, panel, 60, -40));
        Assert.Equal(docks.Id, link.ToId);
        Assert.Equal("Undo Move link end", mapper.UndoText);
        window.KeyPress(Key.Z, RawInputModifiers.Meta, PhysicalKey.Z, "z");
        Assert.Equal((spice.Id, spice.Id), (link.ToId, back.FromId));

        // The bend is saved in cMUD's schema.
        f.Db.Save();
        var saved = MapDatabase.Load(f.Profile.MapFile!);
        Assert.Equal([(840, 600)], saved.FindExit(market.Id, MapDir.East)!.Bends);

        // Move… (room menu): the Move dialog sends the room to another level (shifted east) and the view follows.
        mapper.View.Select(market.Id);
        f.Windows.EditMoveRooms = m =>
        {
            m.StepCommand.Execute("up");
            m.StepCommand.Execute("e"); // one grid step east
        };
        MapPanel.Click(Find(Children(Find(RightClick(window, panel, At(window, panel, 0, 0)), "Edit")), "Move…"));
        await Ui.WaitUntil(() => market.Z == 1, what: "room moved to level 1");
        Assert.Equal((720 + (int)f.Windows.MoveDialogs[^1].GridX, 480), (market.X, market.Y));
        Assert.Equal(1, mapper.View.Level);
        Assert.Equal("+1", mapper.LevelText);
        var dialog = f.Windows.MoveDialogs[^1];
        Assert.Equal("Move Selection", dialog.Title);
        Assert.Contains("Market Street", dialog.Summary);
        Assert.Equal("Undo Move", mapper.UndoText);
        mapper.UndoCommand.Execute(null);
        Assert.Equal((720, 480, 0), (market.X, market.Y, market.Z));

        // The selection (two rooms) goes in one step; cancelling moves nothing.
        mapper.View.Level = 0;
        Ui.Drain();
        mapper.View.SelectRooms([market.Id, spice.Id]);
        f.Windows.EditMoveRooms = m => m.DZ = -1;
        MapPanel.Click(Find(Children(Find(RightClick(window, panel, At(window, panel, 0, 0)), "Edit")), "Move 2 Rooms…"));
        await Ui.WaitUntil(() => spice.Z == -1, what: "selection moved to level -1");
        Assert.Equal((-1, -1), (market.Z, spice.Z));
        Assert.Contains("2 rooms", f.Windows.MoveDialogs[^1].Summary);
        mapper.UndoCommand.Execute(null);
        Assert.Equal((0, 0), (market.Z, spice.Z));
        mapper.View.Level = 0;
        Ui.Drain();
        f.Windows.EditMoveRooms = null;
        Assert.False(await mapper.MoveRoomsAsync(market.Id));
        Assert.Equal(0, market.Z);

        // Invalid input keeps the dialog open.
        var invalid = new MoveRoomsViewModel(mapper.Map!, [market.Id], [], mapper.View.ZoneId, 0) { DZ = 1.5m };
        invalid.OkCommand.Execute(null);
        Assert.False(invalid.Accepted);
        Assert.NotNull(invalid.Error);

        // Apply moves at once and keeps the dialog; Undo takes it back; Absolute steps are map units.
        var live = new MoveRoomsViewModel(mapper.Map!, [market.Id], [], mapper.View.ZoneId, 0);
        live.StepCommand.Execute("s");
        live.StepCommand.Execute("s");
        Assert.Equal(2, live.DY);
        live.ApplyNowCommand.Execute(null);
        Assert.Equal((720, 480 + 2 * (int)live.GridY), (market.X, market.Y));
        Assert.Equal(0, live.DY);
        Assert.True(live.UndoCommand.CanExecute(null));
        live.UndoCommand.Execute(null);
        Assert.Equal((720, 480), (market.X, market.Y));
        Assert.False(live.UndoCommand.CanExecute(null));
        live.Absolute = true;
        live.StepCommand.Execute("nw");
        Assert.Equal((-live.GridX, -live.GridY), (live.DX, live.DY));
        live.DX = 10;
        live.OkCommand.Execute(null);
        Assert.Equal((730, 480 - (int)live.GridY), (market.X, market.Y));
        Assert.True(live.Accepted);
        window.Close();
    }

    [AvaloniaFact]
    public async Task EditMode_AddRooms_And_Labels_With_The_Tools()
    {
        using var f = new Fixture();
        var (window, panel) = await f.OpenAsync(1004);
        var mapper = f.Mapper;
        mapper.EditMode = true;
        Ui.Drain();
        var rooms = f.Db.Rooms.Count;

        // Room tool: a click on empty grid adds a room there (snapped); double-click on empty grid does too.
        mapper.IsAddRoomTool = true;
        Assert.Equal(MapEditTool.AddRoom, mapper.View.Tool);
        window.MouseDown(At(window, panel, 11, 13), MouseButton.Left);
        window.MouseUp(At(window, panel, 11, 13), MouseButton.Left);
        Assert.Equal(rooms + 1, f.Db.Rooms.Count);
        var added = f.Db.Rooms.OrderBy(r => r.Id).Last();
        Assert.Equal((840, 600, 0), (added.X, added.Y, added.Z));
        Assert.Equal(added.Id, mapper.View.SelectedRoomId);

        // Text tool: the label text is asked for, the label goes where the click was.
        mapper.IsAddLabelTool = true;
        f.Windows.TextAnswers.Enqueue("Harbour District");
        window.MouseDown(At(window, panel, 30, 30), MouseButton.Left);
        window.MouseUp(At(window, panel, 30, 30), MouseButton.Left);
        await Ui.WaitUntil(() => f.Db.Labels.Any(l => l.Text == "Harbour District"), what: "label added");
        var label = f.Db.Labels.Single(l => l.Text == "Harbour District");
        Assert.Equal((1020, 780), (label.X, label.Y));
        Assert.Equal("Add Label", f.Windows.TextPrompts[^1].Title);

        // Drag the label with the select tool; double-click it to edit its text; undo both.
        mapper.IsSelectTool = true;
        Drag(window, At(window, panel, 32, 32), At(window, panel, 22, 42));
        Assert.Equal((920, 880), (label.X, label.Y));
        f.Windows.TextAnswers.Enqueue("The Docks");
        ResetClicks(window);
        window.MouseDown(At(window, panel, 24, 44), MouseButton.Left);
        window.MouseUp(At(window, panel, 24, 44), MouseButton.Left);
        window.MouseDown(At(window, panel, 24, 44), MouseButton.Left);
        window.MouseUp(At(window, panel, 24, 44), MouseButton.Left);
        await Ui.WaitUntil(() => label.Text == "The Docks", what: "label edited");
        Assert.Equal("Edit Label", f.Windows.TextPrompts[^1].Title);
        mapper.UndoCommand.Execute(null);
        Assert.Equal("Harbour District", label.Text);
        mapper.UndoCommand.Execute(null);
        Assert.Equal((1020, 780), (label.X, label.Y));

        // Empty-space context menu: Add Room Here, Add Label Here…, Zone Properties….
        var items = RightClick(window, panel, At(window, panel, -60, 60));
        Assert.Contains(items, i => i.Header as string == "Add Label Here…");
        MapPanel.Click(Find(items, "Add Room Here"));
        Assert.Equal(rooms + 2, f.Db.Rooms.Count);

        // Edit mode off: the map is locked again, clicks select instead of adding.
        mapper.EditMode = false;
        Ui.Drain();
        Assert.True(mapper.Map!.Locked);
        window.MouseDown(At(window, panel, -24, 24), MouseButton.Left);
        window.MouseUp(At(window, panel, -24, 24), MouseButton.Left);
        Assert.Equal(rooms + 2, f.Db.Rooms.Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Zones_Properties_MoveToNewZone_Breadcrumb_List_And_Overview()
    {
        using var f = new Fixture();
        var (window, _) = await f.OpenAsync(1001);
        var mapper = f.Mapper;
        mapper.EditMode = true; // Edit map on: the test changes the map
        var town = mapper.View.Zone!;

        // Zone Properties: name, background, grid, one undo step.
        f.Windows.EditZoneDialog = z =>
        {
            z.Name = "Old Town";
            z.BackgroundText = "#203040";
            z.GridX = 60;
            z.GridY = 60;
        };
        Assert.True(await mapper.EditZoneAsync());
        Assert.Equal(("Old Town", 60, 60), (town.Name, town.GridXInc, town.GridYInc));
        Assert.Equal((0x20, 0x30, 0x40), (town.Color.R, town.Color.G, town.Color.B));
        Assert.Equal("Old Town", mapper.ZonePath.Single().Name);
        // A zone with its own background is drawn in cMUD colours even with a theme.
        Assert.NotSame(mapper.View.Settings, mapper.View.Settings.ForZone(town));
        mapper.UndoCommand.Execute(null);
        Assert.Equal((LoopbackMud.ZoneName, 120), (town.Name, town.GridXInc));
        Assert.True(town.Color.IsNone);

        // Move the harbour rooms to a new zone (asked for by name), in the old zone's tree.
        var harbour = new[] { 1006, 1007, 1015 }.Select(v => f.Room(v).Id).ToList();
        mapper.View.SelectRooms(harbour);
        f.Windows.TextAnswers.Enqueue("Harbour");
        var zone = (await mapper.MoveRoomsToNewZoneAsync(harbour[0]))!;
        Assert.All(harbour, id => Assert.Equal(zone.Id, f.Db.GetRoom(id)!.ZoneId));
        Assert.Contains(mapper.ZoneItems, z => z.Name == "Harbour" && z.RoomCount == 3);
        Assert.Equal(12, mapper.ZoneItems.Single(z => z.Zone.Id == town.Id).RoomCount);
        // The link left behind (Spice Market - Harbour Walk) is a zone link now.
        Assert.True((f.Db.FindExit(f.Room(1005).Id, MapDir.East)!.Flags & ExitFlags.ZoneStub) != 0);

        // Parent zone → breadcrumb.
        f.Windows.EditZoneDialog = z => z.Parent = z.Parents.Single(p => p.Zone?.Id == town.Id);
        Assert.True(await mapper.EditZoneAsync(zone.Id));
        mapper.ShowZoneCommand.Execute(zone.Id);
        Assert.Equal([LoopbackMud.ZoneName, "Harbour"], mapper.ZonePath.Select(z => z.Name));
        Assert.Contains("3 rooms", mapper.ZoneDetail);
        Assert.False(mapper.FollowCurrentRoom);
        mapper.ShowZoneOfCommand.Execute(mapper.ZonePath[0]);
        Assert.Equal(town.Id, mapper.View.ZoneId);

        // Zone list selection and the zone overview (every level of the zone fits the view).
        mapper.ShowSidePane = true;
        mapper.SelectedZoneItem = mapper.ZoneItems.Single(z => z.Zone.Id == zone.Id);
        Assert.Equal(zone.Id, mapper.View.ZoneId);
        mapper.SelectedZoneItem = mapper.ZoneItems.Single(z => z.Zone.Id == town.Id);
        mapper.ZoneOverviewCommand.Execute(null);
        var bounds = mapper.View.Geometry!.Bounds;
        var viewport = mapper.ViewportSize;
        Assert.True(bounds.Width * mapper.View.Scale <= viewport.Width && bounds.Height * mapper.View.Scale <= viewport.Height);
        Assert.Equal(bounds.Center, mapper.View.Center);
        Ui.Drain();
        using var frame = window.CaptureRenderedFrame()!;
        MapperRenderTests.Save(frame, "mapper-zone-list.png");
        window.Close();
    }

    [AvaloniaFact]
    public async Task MapperPreferences_FromTheToolbar_ApplyAndPersistPerProfile_AndValidate()
    {
        using var f = new Fixture();
        await Ui.WaitUntil(() => f.Mapper.HasMap, what: "map opened");
        // The ⋯ menu's Map Preferences opens Map Preferences for this map and session.
        f.Windows.EditMapPreferences = p =>
        {
            Assert.Equal("Appearance", p.SelectedNode!.Category);
            ((ChoicePreferenceItem)p.Item("MapCapture")!).Selected = p.Item("MapCapture")!.Definition.Choices.Single(c => c.Value == "Text");
            ((TextPreferenceItem)p.Item("MapNameColor")!).Text = "bold yellow";
            ((MultilinePreferenceItem)p.Item("MapFailures")!).Text = "^Nope\n^Ouch";
            ((ChoicePreferenceItem)p.Item("MapWalkMode")!).Selected = p.Item("MapWalkMode")!.Definition.Choices.Single(c => c.Value == "Slow");
            ((BoolPreferenceItem)p.Item("MapCmudColors")!).IsChecked = true;
        };
        await f.Mapper.ShowPreferencesCommand.ExecuteAsync(null);
        Assert.Single(f.Windows.MapPreferencesDialogs);
        Assert.Empty(f.Windows.PreferencesShown);
        var settings = f.Vm.SessionMapper!.Settings;
        Assert.Equal(RoomCaptureMethod.Text, settings.CaptureMethod);
        Assert.Equal("bold yellow", settings.NameColor);
        Assert.Equal(["^Nope", "^Ouch"], settings.FailurePatterns);
        Assert.Equal(AzMud.Mapper.Walking.WalkMode.Slow, f.Mapper.WalkMode);
        Assert.Equal("Text", f.Profile.Options["azmud.mapper.capture"]);
        Assert.Equal("1", f.Profile.Options["azmud.mapper.cmudcolors"]);
        Assert.False(f.Mapper.View.Settings.UsesTheme); // cMUD colours

        // An invalid pattern is an error, which keeps OK and Apply from storing anything.
        f.Windows.EditMapPreferences = p =>
        {
            var exits = (TextPreferenceItem)p.Item("MapExitPattern")!;
            exits.Text = "(unclosed";
            Assert.True(exits.HasError);
            Assert.Contains("regular expression", exits.Error);
            Assert.False(p.ApplyCommand.CanExecute(null));
        };
        await f.Mapper.ShowPreferencesCommand.ExecuteAsync(null);
        Assert.False(f.Windows.MapPreferencesDialogs[^1].Accepted);
        Assert.NotEqual("(unclosed", f.Vm.SessionMapper.Settings.ExitPattern);
    }

    [AvaloniaFact]
    public async Task MapperDialogs_Render()
    {
        using var f = new Fixture();
        await Ui.WaitUntil(() => f.Mapper.HasMap, what: "map opened");
        var zone = new ZonePropertiesWindow { DataContext = new ZonePropertiesViewModel(f.Mapper.Map!, f.Mapper.View.Zone!) };
        zone.Show();
        Ui.Drain();
        Assert.StartsWith("Zone ", zone.Title);
        using (var frame = zone.CaptureRenderedFrame()!) MapperRenderTests.Save(frame, "mapper-zone-properties.png");
        zone.Close();

        var rooms = new[] { f.Room(1004).Id, f.Room(1005).Id };
        var sink = new BindingErrorSink();
        var previous = Logger.Sink;
        Logger.Sink = sink;
        try
        {
            var move = new MoveRoomsWindow { DataContext = new MoveRoomsViewModel(f.Mapper.Map!, rooms, [], f.Mapper.View.ZoneId, 0) };
            move.Show();
            Ui.Drain();
            Assert.Equal("Move Selection", move.Title);
            using (var frame = move.CaptureRenderedFrame()!) MapperRenderTests.Save(frame, "mapper-move-rooms.png");
            move.Close();
        }
        finally
        {
            Logger.Sink = previous;
        }
        Assert.Empty(sink.Errors);

        var room = new RoomPropertiesWindow { DataContext = new RoomPropertiesViewModel(f.Mapper.Map!, f.Room(1004)) };
        room.Show();
        Ui.Drain();
        using (var frame = room.CaptureRenderedFrame()!) MapperRenderTests.Save(frame, "mapper-room-properties.png");
        room.Close();
    }

    private sealed class BindingErrorSink : ILogSink
    {
        public List<string> Errors { get; } = [];

        public bool IsEnabled(LogEventLevel level, string area) =>
            level >= LogEventLevel.Warning && area is LogArea.Binding or LogArea.Property;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
            Log(level, area, source, messageTemplate, []);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            if (IsEnabled(level, area))
                lock (Errors) Errors.Add($"[{area}] {messageTemplate} ({string.Join(", ", propertyValues)}) on {source}");
        }
    }
}
