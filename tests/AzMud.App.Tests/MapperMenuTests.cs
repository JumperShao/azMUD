using AzMud.App.Mapping;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;
using AzMud.Mapper.UI;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using MapWalkMode = AzMud.Mapper.Walking.WalkMode;
using MenuItem = Avalonia.Controls.MenuItem;

namespace AzMud.App.Tests;

/// <summary>
/// The map panel's menu bar, laid out as cMUD's AutoMapper window menus (File, Edit, View, Zone, Actions, Config, Help):
/// every item has a command, the check marks follow the view model, and each command does what cMUD's item does.
/// </summary>
public class MapperMenuTests
{
    private static MapHostWindow Show(MapperViewModel vm)
    {
        var window = new MapHostWindow { DataContext = vm, Width = 760, Height = 540 };
        window.Show();
        Ui.Drain();
        return window;
    }

    private static IEnumerable<MenuItem> Items(ItemsControl parent) => parent.Items.OfType<MenuItem>();

    private static MenuItem Top(MapPanel panel, string header) => Items(panel.Menu).Single(i => (string?)i.Header == header);

    /// <summary>The item at a path of headers ("View", "Grid", "Snap to Grid").</summary>
    private static MenuItem Item(MapPanel panel, params string[] path)
    {
        var item = Top(panel, path[0]);
        foreach (var header in path.Skip(1)) item = Items(item).Single(i => (string?)i.Header == header);
        return item;
    }

    private static IEnumerable<MenuItem> AllItems(ItemsControl parent) =>
        Items(parent).SelectMany(i => new[] { i }.Concat(AllItems(i)));

    /// <summary>Headers of a menu's entries, separators as "---".</summary>
    private static string[] Headers(ItemsControl menu) =>
        menu.Items.Cast<object>().Select(i => i is Separator ? "---" : (string?)((MenuItem)i).Header ?? "").ToArray();

    private static void Click(MenuItem item)
    {
        MapPanel.Click(item);
        Ui.Drain();
    }

    // ------------------------------------------------------------------ the menu bar

    [AvaloniaFact]
    public async Task The_menu_bar_has_cMUDs_seven_menus_and_every_item_has_a_command_or_a_submenu()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var window = Show(h.MapperView);
        var panel = window.Panel;
        Assert.Equal(["File", "Edit", "View", "Zone", "Actions", "Config", "Help"], Headers(panel.Menu));
        Assert.Equal(["New", "Open…", "Save As…", "Print…", "---", "Off", "Follow", "Map", "---", "Exit"], Headers(Top(panel, "File")));
        Assert.Equal(["Move…", "Move Rooms to Zone…", "Merge Rooms", "---", "Delete", "---", "Add Link", "Add Room", "---", "Find Room", "---",
            "Portals…", "Link Kinds…", "Room Types…", "Room Properties…", "Map Properties…"], Headers(Top(panel, "Edit")));
        Assert.Equal(["Toolbars", "Grid", "Show Panels", "Drag to Select Rooms", "---", "Zoom In", "Zoom Out", "Normal Size", "---",
            "Center on Selected Room", "Center on Current Room", "---", "Spreadsheet View…", "Room Properties Pane", "---", "Stay on Top"], Headers(Top(panel, "View")));
        Assert.Equal(["Main Toolbar", "Draw", "Tracking", "Room Name", "Zone"], Headers(Item(panel, "View", "Toolbars")));
        Assert.Equal(["Grid", "Snap to Grid"], Headers(Item(panel, "View", "Grid"))); // X/Y spacing: Map Properties
        Assert.Equal(["New Zone…", "---", "Rename…", "Delete Zone…", "---", "Zone Script…", "Keyboard Creation", "Refresh"], Headers(Top(panel, "Zone")));
        Assert.Equal(["Speedwalk Mode", "---", "Recall", "Set Current Position", "---", "Set Recall Location", "Set Start Location",
            "Clear Start Location", "---", "Look (Reload Room Info)", "Find Location on MUD"], Headers(Top(panel, "Actions")));
        Assert.Equal(["Fast Mode", "Safe Mode", "Slow Mode"], Headers(Item(panel, "Actions", "Speedwalk Mode")));
        Assert.Equal(["New Configuration…", "Reconfigure…", "---", "Import Config", "Export Config", "Save Config", "---", "Configuration Settings…"],
            Headers(Top(panel, "Config")));
        Assert.Equal(["From zfg File…", "From txt File…", "From Clipboard"], Headers(Item(panel, "Config", "Import Config")));
        Assert.Equal(["To txt File…", "To Clipboard"], Headers(Item(panel, "Config", "Export Config")));
        Assert.Equal(5, Top(panel, "Help").Items.Count);

        foreach (var item in AllItems(panel.Menu))
            Assert.True(item.Items.Count > 0 || item.Command is not null, $"“{item.Header}” has neither a command nor a submenu");

        // Every Help item opens a topic that exists in the embedded mapper reference.
        foreach (var help in Items(Top(panel, "Help")))
        {
            var topic = Assert.IsType<string>(help.CommandParameter);
            Assert.Equal(topic, AzMud.App.Services.HelpLibrary.Default.Find(topic)?.Title);
        }
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_menu_works_in_the_map_window_docked_in_the_session_too()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var main = new MainWindow { DataContext = h.ViewModel, Width = 1100, Height = 700 };
        main.Show();
        h.ViewModel.IsMapperVisible = true;
        await Ui.WaitUntil(() => main.GetVisualDescendants().OfType<MapPanel>().Any(), what: "the docked map panel");
        var panel = main.GetVisualDescendants().OfType<MapPanel>().First();
        Assert.Same(h.MapperView, panel.DataContext);
        Click(Item(panel, "File", "Map"));
        Assert.Equal(MapperMode.Map, h.Mapper.Mode);
        Click(Item(panel, "File", "Exit"));
        Assert.False(h.ViewModel.IsMapperVisible);
        main.Close();
    }

    [AvaloniaFact]
    public async Task Check_marks_follow_the_view_model()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var window = Show(vm);
        var panel = window.Panel;
        MenuItem Mode(string m) => Item(panel, "File", m);
        MenuItem Walk(string m) => Item(panel, "Actions", "Speedwalk Mode", m + " Mode");

        // File › Off / Follow / Map: one of three.
        Assert.All(new[] { "Off", "Follow", "Map" }, m => Assert.Equal(MenuItemToggleType.Radio, Mode(m).ToggleType));
        vm.Mode = MapperMode.Follow;
        Ui.Drain();
        Assert.Equal([false, true, false], new[] { "Off", "Follow", "Map" }.Select(m => Mode(m).IsChecked));
        Click(Mode("Map"));
        Assert.Equal(MapperMode.Map, h.Mapper.Mode);
        Assert.Equal([false, false, true], new[] { "Off", "Follow", "Map" }.Select(m => Mode(m).IsChecked));
        vm.Mode = MapperMode.Off; // from elsewhere (the toolbar, #MAP scripts)
        Ui.Drain();
        Assert.Equal([true, false, false], new[] { "Off", "Follow", "Map" }.Select(m => Mode(m).IsChecked));

        // Actions › Speedwalk Mode: one of three, per session.
        Click(Walk("Slow"));
        Assert.Equal(MapWalkMode.Slow, h.Mapper.WalkMode);
        Assert.Equal("Slow", h.Profile.Options["azmud.mapper.walk"]);
        Assert.Equal([false, false, true], new[] { "Fast", "Safe", "Slow" }.Select(m => Walk(m).IsChecked));
        vm.WalkMode = MapWalkMode.Fast;
        Ui.Drain();
        Assert.Equal([true, false, false], new[] { "Fast", "Safe", "Slow" }.Select(m => Walk(m).IsChecked));

        // Toggles: the toolbars, the grid options, Show Panels, Drag to Select rooms, Keyboard Creation.
        foreach (var item in new[]
                 {
                     Item(panel, "View", "Toolbars", "Draw"), Item(panel, "View", "Grid", "Grid"), Item(panel, "View", "Grid", "Snap to Grid"),
                     Item(panel, "View", "Show Panels"), Item(panel, "View", "Drag to Select Rooms"), Item(panel, "Zone", "Keyboard Creation"),
                 })
            Assert.Equal(MenuItemToggleType.CheckBox, item.ToggleType);
        Assert.True(Item(panel, "View", "Toolbars", "Draw").IsChecked);
        Click(Item(panel, "View", "Toolbars", "Draw"));
        Assert.False(vm.ShowDrawToolbar);
        Assert.False(Item(panel, "View", "Toolbars", "Draw").IsChecked);
        vm.ShowDrawToolbar = true;
        Ui.Drain();
        Assert.True(Item(panel, "View", "Toolbars", "Draw").IsChecked);

        Assert.False(Item(panel, "View", "Grid", "Grid").IsChecked);
        Click(Item(panel, "View", "Grid", "Grid"));
        Assert.True(vm.ShowGrid);
        Assert.True(Item(panel, "View", "Grid", "Grid").IsChecked);

        Assert.False(Item(panel, "View", "Show Panels").IsChecked);
        vm.ShowSidePane = true;
        Ui.Drain();
        Assert.True(Item(panel, "View", "Show Panels").IsChecked);
        Click(Item(panel, "View", "Show Panels"));
        Assert.False(vm.ShowSidePane);
        Assert.False(Item(panel, "View", "Show Panels").IsChecked);
        window.Close();
    }

    // ------------------------------------------------------------------ File

    [AvaloniaFact]
    public async Task Save_as_copies_the_map_and_switches_the_session_to_the_copy()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var map = h.Mapper.Map!;
        var original = map.Database.FilePath!;
        File.WriteAllText(Path.ChangeExtension(original, ".ini"), "[Options]\r\nShowRoomNum=1\r\n");
        map.Editor.AddRoom(map.Database.Zones.First().Id, 2400, 2400, 0, "Unsaved Room");
        var copy = h.Dir.File("copy of loopback.dbm");
        h.Windows.SaveResult = h.Dir.File("copy of loopback"); // the extension is added
        Assert.True(await h.MapperView.SaveMapAsAsync());
        Assert.True(File.Exists(copy));
        Assert.Contains("ShowRoomNum=1", File.ReadAllText(Path.ChangeExtension(copy, ".ini")));
        Assert.Equal(Path.GetFullPath(copy), h.Mapper.Map!.Database.FilePath);
        Assert.Equal(Path.GetFullPath(copy), h.Profile.MapFile);
        Assert.Single(h.Mapper.Map.Database.Rooms, r => r.Name == "Unsaved Room"); // saved before the copy
        Assert.Single(MapDatabase.Load(original).Rooms, r => r.Name == "Unsaved Room");
        Assert.False(SharedMapRegistry.Shared.IsOpen(original)); // the old map was let go
        Assert.True(h.Mapper.Map.CurrentRoomId >= 0);

        // Cancelled: nothing changes.
        h.Windows.SaveResult = null;
        Assert.False(await h.MapperView.SaveMapAsAsync());
    }

    // ------------------------------------------------------------------ Edit

    [AvaloniaFact]
    public async Task Edit_menu_moves_merges_links_and_adds_rooms()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        var db = map.Database;

        // Move Rooms to Zone: a zone picked from the list, or a new one.
        var other = map.Editor.AddZone("Outskirts");
        var gate = h.Key(1009);
        vm.View.Select(gate);
        h.Windows.PickAnswers.Enqueue(1 + vm.Zones.Where(z => z.Id != db.GetRoom(gate)!.ZoneId).ToList().FindIndex(z => z.Id == other.Id));
        Assert.True(await vm.MoveSelectionToZoneAsync());
        Assert.Equal(other.Id, db.GetRoom(gate)!.ZoneId);
        Assert.Equal("New Zone…", h.Windows.Picks[^1].Choices[0]);
        vm.View.Select(gate);
        h.Windows.PickAnswers.Enqueue(0);
        h.Windows.TextAnswers.Enqueue("Beyond the Gate");
        Assert.True(await vm.MoveSelectionToZoneAsync());
        Assert.Equal("Beyond the Gate", db.Zones.Get(db.GetRoom(gate)!.ZoneId)!.Name);
        vm.View.ClearSelection();
        Assert.False(await vm.MoveSelectionToZoneAsync());
        Assert.Contains("Select the rooms", vm.ActionText);

        // Merge Rooms: the rooms stacked on the selected one.
        var square = db.GetRoom(h.Key(1001))!;
        var copy = map.Editor.AddRoom(square.ZoneId, square.X, square.Y, square.Z, "Town Square (copy)");
        vm.View.Select(square.Id);
        vm.MergeSelectionCommand.Execute(null);
        Assert.Null(db.GetRoom(copy.Id));

        // Add Link: the two selected rooms, both ways.
        var a = map.Editor.AddRoom(square.ZoneId, 2400, 0, 0, "A");
        var b = map.Editor.AddRoom(square.ZoneId, 2640, 0, 0, "B");
        vm.View.SelectRooms([a.Id, b.Id]);
        vm.AddLinkCommand.Execute(null);
        Assert.Equal(b.Id, db.FindExit(a.Id, MapDir.East)!.ToId);
        Assert.Equal(a.Id, db.FindExit(b.Id, MapDir.West)!.ToId);
        Assert.True(vm.EditMode);

        // Add Room: the Room tool, with Edit map on (with it off, Add Room does nothing: Edit map is the master switch).
        vm.EditMode = false;
        vm.AddRoomToolCommand.Execute(null);
        Assert.False(vm.EditMode);
        Assert.False(vm.IsAddRoomTool);
        vm.EditMode = true;
        vm.AddRoomToolCommand.Execute(null);
        Assert.True(vm.IsAddRoomTool);

        // Move…: the Move dialog for the selection; Room Properties…: the selected room's.
        vm.View.Select(a.Id);
        await vm.MoveSelectionCommand.ExecuteAsync(null);
        Assert.Equal([a.Id], h.Windows.MoveDialogs.Single().RoomIds);
        await vm.RoomPropertiesCommand.ExecuteAsync(null);
        Assert.Equal(a.Id, h.Windows.RoomDialogs.Single().Room.Id);
    }

    [AvaloniaFact]
    public async Task Find_room_focuses_the_search_box()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var window = Show(h.MapperView);
        h.MapperView.ShowMainToolbar = false; // the search field is over the map, not in the toolbar
        Click(Item(window.Panel, "Edit", "Find Room"));
        Assert.True(h.MapperView.IsSearchOpen);
        Assert.True(window.Panel.FindControl<Border>("SearchResultsPanel")!.IsVisible);
        Assert.True(window.Panel.FindControl<TextBox>("SearchBox")!.IsFocused);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Portals_are_listed_renamed_switched_off_removed_and_added_as_one_undo_step()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        var temple = h.Key(1003);
        var docks = h.Key(1007);
        map.Editor.SetPortal("pray", temple);
        map.Editor.SetPortal("swim", docks);
        vm.View.Select(docks);
        h.Windows.EditPortals = p =>
        {
            Assert.Equal(["pray", "swim"], p.Rows.Select(r => r.Command));
            Assert.Contains("Temple of the Dawn", p.Rows[0].RoomText);
            Assert.Equal(docks, p.TargetRoomId);
            p.Rows[0].Command = "pray to the dawn";
            p.Rows[0].Enabled = false;
            p.Selected = p.Rows[1];
            p.RemoveCommand.Execute(null);
            p.NewCommand = "sail";
            p.AddCommand.Execute(null);
            p.Selected!.Cost = 5;
        };
        Assert.True(await vm.ShowPortalsAsync());
        var portals = map.Database.Portals.OrderBy(p => p.Command).ToList();
        Assert.Equal(["pray to the dawn", "sail"], portals.Select(p => p.Command));
        Assert.False(portals[0].Enabled);
        Assert.Equal((docks, 5, true), (portals[1].ToId, portals[1].Cost, portals[1].Enabled));
        Assert.Equal("Portals", map.Editor.UndoDescription);
        map.Editor.Undo();
        Assert.Equal(["pray", "swim"], map.Database.Portals.OrderBy(p => p.Command).Select(p => p.Command));

        // The type (Portal or Recall) and cost: recall and home are recalls by their command; a type bit only where needed.
        map.Editor.SetPortal("recall", temple);
        map.Database.Portals.Single(p => p.Command == "pray").Flags = 0x4; // a bit azMUD does not know: kept
        h.Windows.EditPortals = p =>
        {
            Assert.Equal([PortalType.Portal, PortalType.Recall, PortalType.Portal], p.Rows.Select(r => r.Type));
            p.Rows[0].Type = PortalType.Recall;  // pray
            p.Rows[1].Cost = 40;                 // recall: dear
            p.NewCommand = "home";
            p.AddCommand.Execute(null);
            Assert.Equal(PortalType.Recall, p.Selected!.Type);
            p.Selected.Cost = 1;
        };
        Assert.True(await vm.ShowPortalsAsync());
        var pray = map.Database.Portals.Single(p => p.Command == "pray");
        Assert.Equal((PortalType.Recall, MapPortal.RecallTypeFlag | 0x4), (pray.PortalType, pray.Flags));
        var recall = map.Database.Portals.Single(p => p.Command == "recall");
        Assert.Equal((PortalType.Recall, 0, 40), (recall.PortalType, recall.Flags, recall.Cost));
        var home = map.Database.Portals.Single(p => p.Command == "home");
        Assert.Equal((PortalType.Recall, 0, 1), (home.PortalType, home.Flags, home.Cost));
        h.Windows.EditPortals = p => p.Rows.Single(r => r.Command == "home").Type = PortalType.Portal;
        Assert.True(await vm.ShowPortalsAsync());
        Assert.Equal((PortalType.Portal, MapPortal.PortalTypeFlag), (home.PortalType, home.Flags));
        map.Editor.Undo();
        Assert.Equal(PortalType.Recall, home.PortalType);
        map.Editor.Undo();
        map.Editor.Undo(); // the recall portal added above
        map.Database.Portals.Single(p => p.Command == "pray").Flags = 0;

        // Invalid input keeps the dialog open; Cancel changes nothing.
        h.Windows.EditPortals = p => p.Rows[0].Command = " ";
        Assert.False(await vm.ShowPortalsAsync());
        Assert.NotNull(h.Windows.PortalDialogs[^1].Error);
        h.Windows.EditPortals = null;
        Assert.False(await vm.ShowPortalsAsync());
        Assert.Equal(2, map.Database.Portals.Count);
    }

    [AvaloniaFact]
    public async Task Map_properties_opens_map_preferences_and_saves_to_the_maps_ini_with_the_zones_grid_spacing()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        var ini = Path.ChangeExtension(map.Database.FilePath!, ".ini");
        var zone = vm.View.Zone!;
        h.Windows.EditMapPreferences = p =>
        {
            // Edit › Map Properties opens Map Preferences at Appearance (cMUD's one window for both).
            Assert.Equal("Appearance/General", p.SelectedNode!.Path);
            Assert.Equal(MapZone.DefaultRoomSize.ToString(System.Globalization.CultureInfo.InvariantCulture), p.Item("GridXInc")!.Value);
            ((BoolPreferenceItem)p.Item("ShowRoomNum")!).IsChecked = true;
            ((BoolPreferenceItem)p.Item("FillBelow")!).IsChecked = false;
            ((TextPreferenceItem)p.Item("LookCommand")!).Text = "l";
            ((IntegerPreferenceItem)p.Item("GridXInc")!).Number = 240;
            ((IntegerPreferenceItem)p.Item("GridYInc")!).Number = 200;
        };
        Assert.True(await vm.ShowMapPropertiesAsync());
        var text = File.ReadAllText(ini);
        Assert.Contains("ShowRoomNum=1", text);
        Assert.Contains("FillBelow=0", text);
        Assert.Contains("LookCommand=l", text);
        Assert.DoesNotContain("[Colors]", text);
        Assert.True(map.Preferences.ShowRoomNum);
        Assert.True(vm.View.Settings.ShowRoomNumbers);
        Assert.Equal("l", map.LookCommand);
        Assert.Equal((240, 200), (zone.GridXInc, zone.GridYInc));
        Assert.Equal("Grid spacing", map.Editor.UndoDescription);

        // An empty look command is an error, which keeps OK from storing anything; Cancel changes nothing.
        h.Windows.EditMapPreferences = p => ((TextPreferenceItem)p.Item("LookCommand")!).Text = " ";
        Assert.False(await vm.ShowMapPropertiesAsync());
        Assert.True(h.Windows.MapPreferencesDialogs[^1].HasErrors);
        Assert.False(h.Windows.MapPreferencesDialogs[^1].Accepted);
        Assert.Equal("l", map.LookCommand);
        h.Windows.EditMapPreferences = null;
        Assert.False(await vm.ShowMapPropertiesAsync());
        Assert.Equal(240, zone.GridXInc);
    }

    // ------------------------------------------------------------------ View

    [AvaloniaFact]
    public async Task View_menu_toolbars_grid_snap_drag_select_zoom_and_centre()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        var ini = Path.ChangeExtension(map.Database.FilePath!, ".ini");

        // Toolbars are kept per session.
        vm.ToggleToolbarCommand.Execute("Tracking");
        vm.ToggleToolbarCommand.Execute("RoomName");
        Assert.False(vm.ShowTrackingToolbar);
        Assert.False(vm.ShowRoomNameBar);
        Assert.Equal("Tracking,RoomName", h.Profile.Options[MapperViewModel.ToolbarsOptionKey]);
        var other = new MapperViewModel();
        other.Attach(h.Mapper);
        Assert.False(other.ShowTrackingToolbar);
        Assert.True(other.ShowMainToolbar);
        other.Attach(null);
        vm.ToggleToolbarCommand.Execute("Tracking");
        vm.ToggleToolbarCommand.Execute("RoomName");
        Assert.False(h.Profile.Options.ContainsKey(MapperViewModel.ToolbarsOptionKey));
        vm.ToggleToolbarCommand.Execute("Main");
        vm.ToggleToolbarCommand.Execute("Draw");
        vm.ToggleToolbarCommand.Execute("Zone");
        Assert.True(vm.ShowTrackingToolbar);
        vm.ToggleToolbarCommand.Execute("Tracking");
        Assert.False(vm.HasToolbar);
        foreach (var bar in new[] { "Main", "Draw", "Tracking", "Zone" }) vm.ToggleToolbarCommand.Execute(bar);
        Assert.True(vm.HasToolbar);

        // Grid, Snap to Grid and Drag to Select rooms are the map's (its .ini).
        vm.ToggleGridCommand.Execute(null);
        Assert.True(vm.View.Settings.ShowGrid);
        vm.ToggleSnapToGridCommand.Execute(null);
        Assert.False(vm.View.SnapToGrid);
        vm.ToggleDragSelectCommand.Execute(null);
        Assert.False(vm.View.DragSelect);
        var text = File.ReadAllText(ini);
        Assert.Contains("ShowGrid=1", text);
        Assert.Contains("Snap=0", text);
        Assert.Contains("DragSelect=0", text);
        Assert.False(MapPreferences.ForMap(map.Database.FilePath!).Snap);

        // Show Panels: the zone list.
        vm.ToggleSidePaneCommand.Execute(null);
        Assert.True(vm.ShowSidePane);

        // Normal Size and Centre on selected room.
        vm.View.Scale *= 3;
        vm.NormalSizeCommand.Execute(null);
        Assert.Equal(100, vm.View.ZoomPercent, 3);
        var docks = map.Database.GetRoom(h.Key(1007))!;
        vm.FollowCurrentRoom = true;
        vm.View.Select(docks.Id);
        vm.CenterOnSelectedCommand.Execute(null);
        Assert.True(vm.View.FollowPaused); // until the next move
        Assert.Equal((docks.X, docks.Y), ((int)vm.View.Center.X, (int)vm.View.Center.Y));
    }

    [AvaloniaFact]
    public async Task Spreadsheet_view_lists_sorts_and_filters_rooms_and_opens_one()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        var zoneRooms = map.Database.RoomsInZone(vm.View.ZoneId).Count;
        h.Windows.UseRoomList = async list =>
        {
            Assert.Equal(zoneRooms, list.Rows.Count);
            Assert.Equal(list.Rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).Select(r => r.Key), list.Rows.Select(r => r.Key));
            list.SortByCommand.Execute("Vnum");
            Assert.Equal(1001, list.Rows[0].Vnum);
            list.SortByCommand.Execute("Vnum"); // again: the other way round
            Assert.Equal(1015, list.Rows[0].Vnum);
            list.Filter = "market";
            Assert.Equal(["Market Street", "Spice Market"], list.Rows.Select(r => r.Name).Order());
            list.Filter = "1007";
            var docks = Assert.Single(list.Rows);
            list.Selected = docks;
            list.ShowCommand.Execute(null);
            Assert.Equal(docks.Key, vm.View.SelectedRoomId);
            await list.EditCommand.ExecuteAsync(null); // double-click: Room Properties
            Assert.Equal(docks.Key, h.Windows.RoomDialogs.Single().Room.Id);
            list.Filter = "";
            map.Editor.AddZone("Elsewhere");
            list.AllZones = true;
            Assert.Equal(map.Database.Rooms.Count(r => !r.IsDeleted), list.Rows.Count);
        };
        Assert.NotNull(await vm.ShowSpreadsheetAsync());
        Assert.Single(h.Windows.RoomLists);
    }

    // ------------------------------------------------------------------ Zone

    [AvaloniaFact]
    public async Task Zone_menu_adds_renames_and_deletes_zones()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        h.Windows.TextAnswers.Enqueue("Harbour District");
        var zone = await vm.NewZoneAsync();
        Assert.NotNull(zone);
        Assert.Equal(zone!.Id, vm.View.ZoneId);
        Assert.Contains(vm.Zones, z => z.Name == "Harbour District");

        h.Windows.TextAnswers.Enqueue("The Harbour");
        Assert.True(await vm.RenameZoneAsync());
        Assert.Equal("The Harbour", zone.Name);
        Assert.Contains(vm.ZoneItems, z => z.Name == "The Harbour");

        // Delete Zone asks first; No keeps it.
        map.Editor.AddRoom(zone.Id, 0, 0, 0, "Pier");
        Assert.False(await vm.DeleteZoneAsync());
        Assert.NotNull(map.Database.Zones.Get(zone.Id));
        Assert.Contains("The Harbour", h.Windows.Confirmations.Single());
        h.Windows.ConfirmAnswers.Enqueue(true);
        Assert.True(await vm.DeleteZoneAsync());
        Assert.Null(map.Database.Zones.Get(zone.Id));
        Assert.DoesNotContain(map.Database.Rooms, r => r.Name == "Pier" && !r.IsDeleted);
        Assert.NotEqual(zone.Id, vm.View.ZoneId);
        map.Editor.Undo();
        Assert.NotNull(map.Database.Zones.Get(zone.Id));

        // Zone Script and Refresh.
        vm.RefreshCommand.Execute(null);
        Assert.NotNull(Item(Show(vm).Panel, "Zone", "Zone Script…").Command);
    }

    [AvaloniaFact]
    public async Task Keyboard_creation_moves_along_links_and_creates_rooms_from_the_keypad()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        var square = h.Key(1001);
        Assert.Equal(square, map.CurrentRoomId);
        Assert.False(vm.KeyboardMove(MapDir.North)); // off
        vm.ToggleKeyboardCreationCommand.Execute(null);
        Assert.True(vm.KeyboardCreation);
        Assert.Equal(MapperMode.Map, h.Mapper.Mode);

        Assert.Equal(MapDir.NorthWest, MapPanel.KeypadDirection(Avalonia.Input.Key.NumPad7));
        Assert.Null(MapPanel.KeypadDirection(Avalonia.Input.Key.NumPad5));
        var rooms = map.NumRooms;
        Assert.True(vm.KeyboardMove(MapDir.NorthWest)); // nothing there: a new room, linked both ways
        Assert.Equal(rooms + 1, map.NumRooms);
        var created = map.CurrentRoomId;
        Assert.NotEqual(square, created);
        Assert.Equal(created, map.Database.FindExit(square, MapDir.NorthWest)!.ToId);
        Assert.True(vm.KeyboardMove(MapDir.SouthEast)); // back along the link
        Assert.Equal(square, map.CurrentRoomId);
        Assert.True(vm.KeyboardMove(MapDir.North));
        Assert.Equal(h.Key(1002), map.CurrentRoomId);
        Assert.Equal(rooms + 1, map.NumRooms);
        Assert.DoesNotContain(h.Mud.Received, c => c is "n" or "north" or "nw"); // nothing is sent to the MUD

        // The keypad in the map panel.
        var window = Show(vm);
        window.Panel.MapView.Focus();
        Avalonia.Headless.HeadlessWindowExtensions.KeyPress(window, Avalonia.Input.Key.NumPad2, Avalonia.Input.RawInputModifiers.None,
            Avalonia.Input.PhysicalKey.NumPad2, null);
        Ui.Drain();
        Assert.Equal(square, map.CurrentRoomId);
        window.Close();
    }

    // ------------------------------------------------------------------ Actions

    [AvaloniaFact]
    public async Task Recall_and_start_locations_are_the_maps_and_recall_moves_only_the_marker()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        var path = map.Database.FilePath!;
        var temple = h.Key(1003);
        var docks = h.Key(1007);

        vm.RecallCommand.Execute(null);
        Assert.Contains("no recall location", vm.ActionText);
        vm.View.Select(temple);
        vm.SetRecallLocationCommand.Execute(null);
        Assert.Equal(temple, map.RecallRoomId);
        Assert.Contains("RecallRoom=" + temple, File.ReadAllText(Path.ChangeExtension(path, ".ini")));
        vm.View.ClearSelection();
        var sent = h.Mud.Received.Count;
        vm.RecallCommand.Execute(null);
        Assert.Equal(temple, map.CurrentRoomId);
        Assert.Equal(sent, h.Mud.Received.Count); // nothing sent: the MUD's recall command is the user's

        // Set current position: the selected room.
        vm.View.Select(docks);
        vm.SetCurrentPositionCommand.Execute(null);
        Assert.Equal(docks, map.CurrentRoomId);

        // Set start location: a session opening the map starts there, not where it last was.
        Assert.False(vm.HasStartLocation);
        vm.SetStartLocationCommand.Execute(null);
        Assert.True(vm.HasStartLocation);
        Assert.Equal(docks, map.StartRoomId);
        var profile = new Profile { Name = "Other" };
        using (var other = new SessionMapper(profile))
        {
            Assert.True(other.Open(path));
            Assert.Equal(docks, other.Map!.CurrentRoomId);
            other.Teleport(temple); // where this session was when it closed the map
        }
        using (var other = new SessionMapper(profile))
        {
            Assert.True(other.Open(path));
            Assert.Equal(docks, other.Map!.CurrentRoomId); // the start location wins
        }

        // Clear start location: sessions start where they last were again.
        vm.ClearStartLocationCommand.Execute(null);
        Assert.False(vm.HasStartLocation);
        Assert.Contains("DoStart=0", File.ReadAllText(Path.ChangeExtension(path, ".ini")));
        using (var other = new SessionMapper(profile))
        {
            Assert.True(other.Open(path));
            other.Teleport(temple);
        }
        using (var other = new SessionMapper(profile))
        {
            Assert.True(other.Open(path));
            Assert.Equal(temple, other.Map!.CurrentRoomId);
        }
    }

    [AvaloniaFact]
    public async Task Look_and_find_send_the_maps_look_command()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        vm.LookRoomCommand.Execute(null);
        await Ui.WaitUntil(() => h.Mud.Received.Contains("look"), what: "look sent");

        // Find location on MUD: the map is wrong about where we are; the MUD's answer puts it right.
        h.MapperView.Teleport(h.Key(1007));
        var looks = h.Mud.Received.Count(c => c == "look");
        vm.FindLocationCommand.Execute(null);
        await Ui.WaitUntil(() => h.Mud.Received.Count(c => c == "look") > looks, what: "look sent again");
        await Ui.WaitUntil(() => map.CurrentRoomId == h.Key(1001), what: "located from the look");

        // The map's look command (%look, Map Properties) is what is sent.
        map.LookCommand = "glance";
        vm.LookRoomCommand.Execute(null);
        await Ui.WaitUntil(() => h.Mud.Received.Contains("glance"), what: "the map's look command sent");
    }

    // ------------------------------------------------------------------ Config

    [AvaloniaFact]
    public async Task Mapper_configuration_is_exported_and_imported_as_text_files_and_through_the_clipboard()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var clipboard = new FakeClipboard();
        h.ViewModel.Clipboard = clipboard;

        Assert.True(await vm.ExportConfigAsync("clipboard"));
        Assert.Contains("[Mapper]", clipboard.Text);
        clipboard.Text = clipboard.Text!.Replace("capture.name.color=", "capture.name.color=bold yellow");
        Assert.True(await vm.ImportConfigAsync("clipboard"));
        Assert.Equal("bold yellow", h.Mapper.Settings.NameColor);
        Assert.Equal("bold yellow", h.Profile.Options["azmud.mapper.capture.name.color"]);

        var file = h.Dir.File("mapper.txt");
        h.Windows.SaveResult = file;
        Assert.True(await vm.ExportConfigAsync("txt"));
        Assert.Contains("capture.name.color=bold yellow", File.ReadAllText(file));
        File.WriteAllText(file, "[Mapper]\r\ncapture=Text\r\nfailure=You bump into a wall.\r\n");
        h.Windows.PickResult = file;
        Assert.True(await vm.ImportConfigAsync("txt"));
        Assert.Equal(RoomCaptureMethod.Text, h.Mapper.Settings.CaptureMethod);
        Assert.Equal(["You bump into a wall."], h.Mapper.Settings.FailurePatterns);

        // cMUD's blank binary .zfg (61 bytes, 0xD3 then zeros) holds nothing; the 2021 layout (version 0xD6) gives its
        // prompt trigger pattern; a text one is read, [Options] as #CONFIG does.
        var zfg = h.Dir.File("aardmap.zfg");
        File.WriteAllBytes(zfg, [0xD3, .. new byte[60]]);
        h.Windows.PickResult = zfg;
        Assert.False(await vm.ImportConfigAsync("zfg"));
        Assert.Contains("blank cMUD configuration", vm.ActionText);
        File.WriteAllBytes(zfg, Zfg214("exit", @"^\[ \w+\: \w+    \]"));
        Assert.True(await vm.ImportConfigAsync("zfg"));
        Assert.Equal(@"^\[ \w+\: \w+    \]", h.Mapper.Settings.PromptPattern);
        Assert.Contains("prompt pattern", vm.ActionText);
        File.WriteAllText(zfg, "[Options]\r\nLookCommand=peer\r\n[Mapper]\r\ncapture.desc=0\r\n");
        Assert.True(await vm.ImportConfigAsync("zfg"));
        Assert.Equal("peer", h.Mapper.Map!.LookCommand);
        Assert.False(h.Mapper.Settings.CaptureDescription);

        // Text with no mapper keys is refused.
        clipboard.Text = "hello";
        Assert.False(await vm.ImportConfigAsync("clipboard"));

        vm.SaveConfigCommand.Execute(null);
        Assert.Contains("saved with the session", vm.ActionText);
    }

    /// <summary>A version-214 cMUD .zfg laid out like the 2021 sample (docs/formats/cmud-other-files.md §1).</summary>
    private static byte[] Zfg214(string exitKeyword, string promptPattern)
    {
        var b = new List<byte> { 0xD6 };
        foreach (var n in new[] { 0, -1, -1, 0, 0, 1, 0 }) b.AddRange(BitConverter.GetBytes(n));
        b.AddRange([0, 0, 0, 0, 0, 0, 0, 1, 0, 0]);
        void Str(string s)
        {
            b.AddRange(BitConverter.GetBytes((ushort)s.Length));
            b.AddRange(System.Text.Encoding.ASCII.GetBytes(s));
        }
        Str(exitKeyword);
        b.AddRange([0, 1, 0, 0, 0, 0, 2, (byte)'s', 0, 0, 0, 0, 1]);
        Str(promptPattern);
        b.AddRange([0, 1, 0, 0, 0, 0, 0, 0]);
        return b.ToArray();
    }

    [AvaloniaFact]
    public async Task The_menu_bar_and_the_new_dialogs_render_without_binding_errors()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var map = h.Mapper.Map!;
        map.Editor.SetPortal("pray", h.Key(1003));
        using var errors = new BindingErrors();
        var panel = Show(h.MapperView);
        foreach (var top in Items(panel.Panel.Menu))
        {
            top.Open();
            Ui.Drain();
            top.Close();
        }
        panel.Close();
        Window[] dialogs =
        [
            new MapPreferencesWindow
            {
                DataContext = new MapPreferencesViewModel(new MapPreferencesContext(map, h.MapperView.View.Zone,
                    h.ViewModel.CreatePreferencesContext(h.ViewModel.Active)))
            },
            new PortalsWindow { DataContext = new PortalsViewModel(map, h.Key(1001)) },
            new RoomListWindow { DataContext = new RoomListViewModel(map, h.MapperView.View.ZoneId) },
        ];
        foreach (var dialog in dialogs)
        {
            dialog.Show();
            Ui.Drain();
            dialog.CaptureRenderedFrame();
            dialog.Close();
        }
        Assert.Empty(errors.Errors);
    }

    [AvaloniaFact]
    public async Task Configuration_settings_and_help_open_the_mapper_preferences_and_reference()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var window = Show(h.MapperView);
        // Config › Configuration Settings is Map Preferences at Configuration › Room Name (cMUD's help says so).
        Click(Item(window.Panel, "Config", "Configuration Settings…"));
        await Ui.WaitUntil(() => h.Windows.MapPreferencesDialogs.Count == 1, what: "map preferences");
        Assert.Equal("Configuration/Room Name", h.Windows.MapPreferencesDialogs[0].SelectedNode!.Path);
        Assert.Empty(h.Windows.PreferencesShown);
        Click(Item(window.Panel, "Help", "Using Zones"));
        Assert.Equal("8. Zones", h.Windows.HelpShown.Single().SelectedTopic?.Title);
        window.Close();
    }
}
