using AzMud.App.Mapping;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Mapper.Tracking;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using MapWalkMode = AzMud.Mapper.Walking.WalkMode;
using Button = Avalonia.Controls.Button;
using MenuItem = Avalonia.Controls.MenuItem;

namespace AzMud.App.Tests;

/// <summary>
/// The map panel's toolbars laid out as cMUD's AutoMapper window: the main toolbar's buttons in cMUD's order with cMUD's
/// hints, the mode and speedwalk radios, the zoom sizes, the zone row's level arrows, the trackers of Set current location,
/// the status bar (hint, "Dir:" queue, tracker) and the nearby pane.
/// </summary>
public class MapperToolbarTests
{
    private static MapHostWindow Show(MapperViewModel vm, double width = 760, double height = 540)
    {
        var window = new MapHostWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        Ui.Drain();
        return window;
    }

    private static T Find<T>(MapHostWindow window, string name) where T : Control => window.Panel.FindControl<T>(name)!;

    private static Point CentreOf(Window window, Control control) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    /// <summary>A real mouse click on the control (press and release in its centre).</summary>
    private static void Click(Window window, Control control)
    {
        var at = CentreOf(window, control);
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Ui.Drain();
    }

    private static string[] Headers(IEnumerable<Control> items) =>
        items.Select(i => i is Separator ? "---" : (string?)((MenuItem)i).Header ?? "").ToArray();

    // ------------------------------------------------------------------ the main toolbar

    [AvaloniaFact]
    public async Task The_toolbar_has_cMUDs_buttons_in_cMUDs_order_with_its_hints()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var window = Show(h.MapperView);
        // cMUD's mapper.tbz: Off1 Track1 Explore1 | Find2 Look1 SetPos1 Properties2 | Fast1 Safe1 Slow1 | UpZone1 |
        // ZoomIn1 ZoomOut1 | EditMap1 (docs/formats/cmud-other-files.md §4).
        var groups = Find<WrapPanel>(window, "ToolbarGroups").Children.Cast<StackPanel>().ToList();
        Assert.Equal(["ModeGroup", "RoomGroup", "WalkGroup", "ZoneGroup", "ZoomGroup", "EditGroup"], groups.Select(g => g.Name));
        // Every group after the first starts with a separator.
        Assert.All(groups.Skip(1), g => Assert.IsType<Avalonia.Controls.Shapes.Rectangle>(g.Children[0]));

        var buttons = groups.SelectMany(g => g.Children.OfType<Button>()).ToList();
        string[] tips = [.. buttons.Select(b => ToolTip.GetTip(b) as string ?? "")];
        Assert.Equal("Mapper off", tips[0]);
        Assert.Equal("Mapper follow mode", tips[1]);
        Assert.StartsWith("Mapper map mode", tips[2]);
        Assert.Equal(["Search map for room (Ctrl-F)", "Refresh current room: look, and read the room again (#LOOK; with Edit map off it only finds where you are)",
            "Set current location: the tracker chosen in ▾ is now in the selected room", "Choose the tracker Set current location moves",
            "Room properties: the selected room, else the current room (Ctrl-P)", "Fast speedwalk mode", "Safe speedwalk mode", "Slow speedwalk mode"],
            tips[3..11]);
        Assert.StartsWith("Up zone", tips[11]);
        Assert.Equal(["Zoom in", "Zoom out"], tips[12..14]);
        Assert.StartsWith("Zoom: 100%", tips[14]);
        Assert.StartsWith("Edit map", tips[15]);
        Assert.Equal(16, buttons.Count);
        Assert.All(buttons, b => Assert.Contains("mapIcon", b.Classes));
        Assert.All(buttons, b => Assert.IsType<PathIcon>(b.Content)); // icons, not captions

        // It fits a docked map: the whole toolbar is one row at 400 pixels, and wraps by groups when narrower.
        window.Width = 400;
        Ui.Drain();
        Assert.Single(buttons.Select(b => b.TranslatePoint(default, window)!.Value.Y).Distinct());
        window.Width = 260;
        Ui.Drain();
        var rows = groups.Select(g => g.TranslatePoint(default, window)!.Value.Y).Distinct().ToList();
        Assert.True(rows.Count > 1);
        Assert.All(buttons, b => Assert.True(b.TranslatePoint(new Point(b.Bounds.Width, 0), window)!.Value.X <= 260.5, "a button is cut off"));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Mode_and_speedwalk_buttons_show_the_view_models_choice_and_set_it()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var window = Show(vm);
        RadioButton R(string name) => Find<RadioButton>(window, name);

        Assert.Equal(MapperMode.Follow, vm.Mode);
        Assert.Equal([false, true, false], new[] { "ModeOffButton", "ModeFollowButton", "ModeMapButton" }.Select(n => R(n).IsChecked));
        vm.Mode = MapperMode.Map;
        Ui.Drain();
        Assert.Equal([false, false, true], new[] { "ModeOffButton", "ModeFollowButton", "ModeMapButton" }.Select(n => R(n).IsChecked));
        Assert.True(vm.EditMode); // Map mode unlocks the map (%maplocked follows the mode) …
        Assert.True(Find<ToggleButton>(window, "EditMapButton").IsChecked); // … so Edit map shows pressed
        Assert.True(Find<Border>(window, "DrawBar").IsVisible);

        Click(window, R("ModeOffButton"));
        Assert.Equal(MapperMode.Off, h.Mapper.Mode);
        Assert.Equal([true, false, false], new[] { "ModeOffButton", "ModeFollowButton", "ModeMapButton" }.Select(n => R(n).IsChecked));
        Click(window, R("ModeOffButton")); // pressing the checked one keeps it
        Assert.Equal(MapperMode.Off, h.Mapper.Mode);
        Assert.True(R("ModeOffButton").IsChecked);
        Click(window, R("ModeFollowButton"));
        Assert.Equal(MapperMode.Follow, h.Mapper.Mode);
        Assert.False(vm.EditMode);

        // Edit map: unlocks the map in any mode (the Draw toolbar comes with it).
        Click(window, Find<ToggleButton>(window, "EditMapButton"));
        Assert.True(vm.EditMode);
        Assert.False(h.Mapper.Map!.Locked);
        Assert.Equal(MapperMode.Follow, h.Mapper.Mode);
        Assert.True(Find<Border>(window, "DrawBar").IsVisible);
        Click(window, Find<ToggleButton>(window, "EditMapButton"));
        Assert.False(vm.EditMode);
        Assert.False(Find<Border>(window, "DrawBar").IsVisible);

        // Speedwalk mode (Safe by default).
        Assert.Equal([false, true, false], new[] { "WalkFastButton", "WalkSafeButton", "WalkSlowButton" }.Select(n => R(n).IsChecked));
        Click(window, R("WalkSlowButton"));
        Assert.Equal(MapWalkMode.Slow, h.Mapper.WalkMode);
        Assert.Equal("Slow", h.Profile.Options["azmud.mapper.walk"]);
        vm.WalkMode = MapWalkMode.Fast;
        Ui.Drain();
        Assert.Equal([true, false, false], new[] { "WalkFastButton", "WalkSafeButton", "WalkSlowButton" }.Select(n => R(n).IsChecked));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Search_refresh_up_zone_and_room_properties_buttons()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var vm = h.MapperView;
        var window = Show(vm);

        // Search map for room opens the room search over the map; Refresh current room is #LOOK: it sends the look command
        // and reads the answer into the room (with Edit map on).
        Click(window, Find<Button>(window, "FindButton"));
        Assert.True(vm.IsSearchOpen);
        vm.CloseSearchCommand.Execute(null);
        var sent = h.Mud.Received.Count(c => c == "look");
        Click(window, Find<Button>(window, "RefreshButton"));
        await Ui.WaitUntil(() => h.Mud.Received.Count(c => c == "look") > sent, what: "#LOOK's look sent");
        Assert.Contains("read again", vm.ActionText);

        // The room search field is Edit › Find Room / Ctrl-F / ⋯ › Find Room.
        MapPanel.Click(MapPanel.MoreItems(vm).OfType<MenuItem>().First());
        Ui.Drain();
        Assert.True(vm.IsSearchOpen);
        Assert.True(Find<TextBox>(window, "SearchBox").IsFocused);
        vm.CloseSearchCommand.Execute(null);
        Ui.Drain();
        Assert.False(Find<Border>(window, "SearchResultsPanel").IsVisible);

        // Up zone: the parent zone (disabled without one).
        Assert.False(vm.HasParentZone);
        Assert.False(Find<Button>(window, "UpZoneButton").IsEffectivelyEnabled);
        var map = h.Mapper.Map!;
        var town = vm.View.Zone!;
        var harbour = map.Editor.AddZone("Harbour", town.Id);
        vm.ShowZoneCommand.Execute(harbour.Id);
        Ui.Drain();
        Assert.True(vm.HasParentZone);
        Click(window, Find<Button>(window, "UpZoneButton"));
        Assert.Equal(town.Id, vm.View.ZoneId);

        // Room properties: the selected room's, else the current room's.
        var market = h.Key(1004);
        vm.View.Select(market);
        Ui.Drain();
        Click(window, Find<Button>(window, "RoomPropertiesButton"));
        await Ui.WaitUntil(() => h.Windows.RoomDialogs.Count == 1, what: "room properties");
        Assert.Equal(market, h.Windows.RoomDialogs.Single().Room.Id);
        vm.View.Select(-1);
        Assert.True(vm.HasTargetRoom); // the current room
        h.Mapper.Teleport(-1);
        Ui.Drain();
        Assert.False(vm.HasTargetRoom);
        Assert.False(Find<Button>(window, "RoomPropertiesButton").IsEffectivelyEnabled);
        window.Close();
    }

    // ------------------------------------------------------------------ zoom

    [AvaloniaFact]
    public async Task Zoom_out_lists_cMUDs_sizes_with_the_current_one_checked_and_slots_in_a_zoom_that_is_none_of_them()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        string[] sizes = ["16%", "25%", "33%", "40%", "50%", "60%", "75%", "85%", "100%", "120%", "150%", "200%", "300%", "400%", "600%",
            "800%", "1200%", "1600%", "2400%", "4800%"];

        vm.SetZoomCommand.Execute(100.0);
        var items = MapPanel.ZoomItems(vm);
        Assert.Equal([.. sizes, "---", "Zoom to Fit", "Zone Overview"], Headers(items));
        var checkedItems = items.OfType<MenuItem>().Where(i => i.IsChecked).Select(i => (string?)i.Header).ToList();
        Assert.Equal(["100%"], checkedItems);
        Assert.All(items.OfType<MenuItem>().Take(sizes.Length), i => Assert.Equal(MenuItemToggleType.Radio, i.ToggleType));

        // Zoom In and Zoom Out step through the sizes.
        vm.ZoomInCommand.Execute(null);
        Assert.Equal(120, vm.View.ZoomPercent, 3);
        vm.ZoomOutCommand.Execute(null);
        vm.ZoomOutCommand.Execute(null);
        Assert.Equal(85, vm.View.ZoomPercent, 3);

        // A zoom that is none of the sizes (the mouse wheel, Zoom to Fit) is listed in order and checked, as cMUD's 3243%.
        vm.View.Scale = vm.View.Settings.ReferenceScale * 32.43;
        items = MapPanel.ZoomItems(vm);
        var headers = Headers(items);
        Assert.Equal([.. sizes[..19], "3243%", "4800%", "---", "Zoom to Fit", "Zone Overview"], headers);
        Assert.Equal(["3243%"], items.OfType<MenuItem>().Where(i => i.IsChecked).Select(i => (string?)i.Header));

        // Choosing a size zooms to it (the largest, 4800%, is reachable).
        MapPanel.Click(items.OfType<MenuItem>().Single(i => (string?)i.Header == "4800%"));
        Assert.Equal(4800, vm.View.ZoomPercent, 3);
        MapPanel.Click(MapPanel.ZoomItems(vm).OfType<MenuItem>().Single(i => (string?)i.Header == "50%"));
        Assert.Equal(50, vm.View.ZoomPercent, 3);
        Assert.Equal("50%", vm.ZoomText);

        // The drop-down opens from its arrow.
        var window = Show(vm);
        Click(window, Find<Button>(window, "ZoomMenuButton"));
        var menu = Find<Button>(window, "ZoomMenuButton").ContextMenu;
        Assert.NotNull(menu);
        Assert.True(menu.IsOpen);
        menu.Close();
        window.Close();
    }

    // ------------------------------------------------------------------ zone row

    [AvaloniaFact]
    public async Task The_zone_row_shows_the_zone_and_level_and_its_arrows_change_the_level()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var window = Show(vm);
        var zone = Find<ComboBox>(window, "ZonePicker");
        Assert.Same(vm.View.Zone, zone.SelectedItem);
        Assert.Equal("Lvl 0", Find<TextBlock>(window, "LevelLabel").Text);
        Assert.Equal("View level above", ToolTip.GetTip(Find<Button>(window, "LevelUpButton")));
        Assert.Equal("View level below", ToolTip.GetTip(Find<Button>(window, "LevelDownButton")));
        Assert.Contains(LoopbackMud.ZoneName, ToolTip.GetTip(zone) as string);

        Click(window, Find<Button>(window, "LevelUpButton"));
        Assert.Equal(1, vm.View.Level);
        Assert.Equal("Lvl 1", Find<TextBlock>(window, "LevelLabel").Text);
        Click(window, Find<Button>(window, "LevelDownButton"));
        Assert.Equal(0, vm.View.Level);
        Assert.Equal("Lvl 0", Find<TextBlock>(window, "LevelLabel").Text);

        // The zone drop-down stretches over the row.
        Assert.True(zone.Bounds.Width > window.Bounds.Width / 2, $"zone picker {zone.Bounds.Width}");
        window.Close();
    }

    // ------------------------------------------------------------------ trackers

    [AvaloniaFact]
    public async Task Set_current_location_moves_the_chosen_tracker_this_session_first()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        // Another session on the same map file (it shares the database), and a #LOCATION marker.
        using var other = new SessionMapper(new Profile { Name = "Alt" }) { Registry = h.Mapper.Registry };
        Assert.True(other.Open(h.Mapper.Lease!.Path)); // the session's map, shared through the registry
        Assert.Same(map.Database, other.Map!.Database);
        vm.SessionMappers = () => [h.Mapper, other];
        h.Profile.Root.Add(new LocationSetting { Name = "boat", RoomId = h.Key(1003) });

        var items = MapPanel.TrackerItems(vm);
        var me = h.Profile.Character is { Length: > 0 } character ? character : h.Profile.Name;
        Assert.Equal([me, "---", "Alt (other session)", "---", "boat (marker)"], Headers(items));
        Assert.Equal(MapTrackerKind.Session, vm.Trackers[0].Kind);
        Assert.Same(vm.Trackers[0], vm.SelectedTracker); // this session by default
        Assert.True(((MenuItem)items[0]).IsChecked);

        // This session: Set Current Position.
        var market = h.Key(1004);
        vm.View.Select(market);
        var window = Show(vm);
        Click(window, Find<Button>(window, "SetLocationButton"));
        Assert.Equal(market, map.CurrentRoomId);

        // Another session on the map: its own current room moves; this session stays.
        var tavern = h.Key(1011);
        MapPanel.Click((MenuItem)MapPanel.TrackerItems(vm)[2]);
        Assert.Equal(MapTrackerKind.OtherSession, vm.SelectedTracker!.Kind);
        vm.View.Select(tavern);
        Assert.True(vm.MoveTrackerToSelectedRoom());
        Assert.Equal(tavern, other.Map.CurrentRoomId);
        Assert.Equal(market, map.CurrentRoomId);
        Assert.Contains("Alt is now in", vm.ActionText);
        // Choosing it in the status bar shows its room, and the map follows it (its location is the map's tracked one).
        var tavernRoom = map.Database.GetRoom(tavern)!;
        vm.View.CenterOnRoom(market);
        vm.ShowTracker(vm.SelectedTracker);
        Assert.True(vm.FollowCurrentRoom);
        Assert.Same(other, vm.ViewedSession);
        Assert.Equal(tavern, vm.View.CurrentRoomId);
        Assert.Equal(new Point(tavernRoom.X, tavernRoom.Y), vm.View.Center);
        vm.ShowTracker(vm.Trackers[0]); // this session's again
        Assert.Null(vm.ViewedSession);

        // A marker: moved as #LOCATION moves it, and drawn there.
        vm.SelectedTracker = vm.Trackers.Single(t => t.Kind == MapTrackerKind.Marker);
        vm.View.Select(tavern);
        Assert.True(vm.MoveTrackerToSelectedRoom());
        Assert.Equal(tavern, h.Profile.Root.Children.OfType<LocationSetting>().Single(l => l.Name == "boat").RoomId);
        Assert.Equal(tavern, map.Locations["boat"]);
        Assert.Contains(vm.View.Locations, m => m.Name == "boat" && m.RoomId == tavern);

        // The status bar's "Select tracking location" is the same choice.
        var picker = Find<ComboBox>(window, "TrackerPicker");
        Assert.Equal("Select tracking location", ToolTip.GetTip(picker));
        Assert.Same(vm.SelectedTracker, picker.SelectedItem);
        picker.SelectedItem = vm.Trackers[0];
        Ui.Drain();
        Assert.Equal(MapTrackerKind.Session, vm.SelectedTracker!.Kind);

        // Nothing selected: nothing moves.
        vm.View.Select(-1);
        Assert.False(vm.MoveTrackerToSelectedRoom());
        Assert.Contains("Select the room first", vm.ActionText);
        window.Close();
        other.Close(save: false);
    }

    // ------------------------------------------------------------------ status bar and side pane

    [AvaloniaFact]
    public async Task The_status_bar_shows_the_hovered_buttons_hint_and_the_direction_queue()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Refresh current room is enabled only with Edit map on
        var vm = h.MapperView;
        var window = Show(vm);
        var status = Find<TextBlock>(window, "StatusLineText");
        Assert.Equal(vm.StatusText, status.Text);

        window.MouseMove(CentreOf(window, Find<Button>(window, "RefreshButton")));
        Ui.Drain();
        Assert.Equal("Refresh current room: look, and read the room again (#LOOK; with Edit map off it only finds where you are)", status.Text);
        window.MouseMove(CentreOf(window, Find<RadioButton>(window, "WalkSlowButton")));
        Ui.Drain();
        Assert.Equal("Slow speedwalk mode", status.Text);
        window.MouseMove(CentreOf(window, window.Panel.MapView)); // the map has no hint: the room is shown again
        Ui.Drain();
        Assert.Equal(vm.StatusText, status.Text);

        // "Dir: <none>", then the moves waiting for the MUD.
        Assert.True(Find<TextBlock>(window, "QueueNone").IsVisible);
        h.Mud.ResponseDelay = TimeSpan.FromSeconds(5);
        vm.WalkMode = MapWalkMode.Slow;
        vm.WalkTo(h.Key(1015));
        Ui.Drain();
        Assert.False(Find<TextBlock>(window, "QueueNone").IsVisible);
        Assert.Equal(["e", "(e)", "(e)", "(n)"], vm.QueueItems);
        var queue = Find<StackPanel>(window, "QueuePanel");
        Assert.Contains(queue.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "Dir:");
        Assert.True(Find<Button>(window, "ClearQueueButton").IsVisible);
        vm.ClearQueueCommand.Execute(null);
        Ui.Drain();
        Assert.True(Find<TextBlock>(window, "QueueNone").IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_nearby_pane_lists_nearby_rooms_zones_and_favourites_and_folds_away()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var window = Show(vm);
        Assert.False(Find<Border>(window, "SidePane").IsVisible);
        Assert.Equal("Show nearby pane", ToolTip.GetTip(Find<Button>(window, "PaneToggleButton")));
        Click(window, Find<Button>(window, "PaneToggleButton"));
        Assert.True(vm.ShowSidePane);
        Assert.True(Find<Border>(window, "SidePane").IsVisible);
        Assert.InRange(Find<Border>(window, "SidePane").Bounds.Width, 150, 420);
        Assert.Equal("Hide nearby pane", ToolTip.GetTip(Find<Button>(window, "PaneToggleButton")));

        // Nearby: the rooms around the current room, nearest first, with the moves there.
        Assert.True(vm.IsNearbyTab);
        Assert.NotEmpty(vm.NearbyRooms);
        Assert.Equal(1, vm.NearbyRooms[0].Steps);
        Assert.True(vm.NearbyRooms.Select(n => n.Steps).SequenceEqual(vm.NearbyRooms.Select(n => n.Steps).Order()));
        Assert.All(vm.NearbyRooms, n => Assert.InRange(n.Steps, 1, MapperViewModel.NearbySteps));
        var first = vm.NearbyRooms[0];
        Assert.Contains("1 step", first.Detail);
        vm.ShowNearbyCommand.Execute(first);
        Assert.Equal(first.Room.Id, vm.View.SelectedRoomId);

        // Zones, and Favorites.
        Click(window, Find<RadioButton>(window, "ZonesTab"));
        Assert.True(vm.IsZonesTab);
        Assert.True(Find<ListBox>(window, "ZoneList").IsEffectivelyVisible);
        Assert.Same(vm.SelectedZoneItem, Find<ListBox>(window, "ZoneList").SelectedItem);
        Click(window, Find<RadioButton>(window, "FavoritesTab"));
        Assert.True(vm.IsFavoritesTab);
        Assert.True(Find<ListBox>(window, "FavoritesList").IsEffectivelyVisible);

        // ‹ folds it away.
        Click(window, Find<Button>(window, "PaneCollapseButton"));
        Assert.False(vm.ShowSidePane);
        Assert.False(Find<Border>(window, "SidePane").IsVisible);
        window.Close();
    }

    // ------------------------------------------------------------------ binding errors and screenshots

    [AvaloniaFact]
    public async Task The_toolbars_pane_and_status_bar_bind_without_errors_in_both_themes()
    {
        var app = Application.Current!;
        var variant = app.RequestedThemeVariant;
        try
        {
            foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Dark, Avalonia.Styling.ThemeVariant.Light })
            {
                await using var h = await LoopbackHarness.StartAsync();
                app.RequestedThemeVariant = theme; // after the session applied the Theme preference
                var vm = h.MapperView;
                using var errors = new BindingErrors();
                var window = Show(vm, 400, 560);
                vm.ShowSidePane = true;
                foreach (var tab in new[] { 0, 1, 2 })
                {
                    vm.SidePaneTab = tab;
                    Ui.Drain();
                }
                vm.SidePaneTab = 0;
                vm.Mode = MapperMode.Map; // the Draw toolbar
                vm.SearchText = "road";
                Ui.Drain();
                window.MouseMove(CentreOf(window, Find<Button>(window, "SetLocationButton")));
                Ui.Drain();
                using (var frame = window.CaptureRenderedFrame()!) TestShots.Save(frame, $"map-toolbar-narrow-{theme}.png");
                vm.CloseSearchCommand.Execute(null);
                vm.Mode = MapperMode.Follow;
                vm.ShowSidePane = false;
                window.Width = 760;
                Ui.Drain();
                using (var frame = window.CaptureRenderedFrame()!) TestShots.Save(frame, $"map-toolbar-wide-{theme}.png");
                window.Close();
                Assert.Empty(errors.Errors);
            }
        }
        finally
        {
            app.RequestedThemeVariant = variant;
        }
    }

    [AvaloniaFact]
    public async Task The_map_renders_docked_and_floating_in_both_themes()
    {
        var app = Application.Current!;
        var variant = app.RequestedThemeVariant;
        try
        {
            foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Dark, Avalonia.Styling.ThemeVariant.Light })
            {
                await using var h = await LoopbackHarness.StartAsync();
                app.RequestedThemeVariant = theme; // after the session applied the Theme preference
                var main = new MainWindow { DataContext = h.ViewModel, Width = 1200, Height = 760 };
                main.Show();
                await Ui.WaitUntil(() => main.GetVisualDescendants().OfType<MapPanel>().Any(), what: "the docked map");
                Ui.Drain();
                var docked = main.GetVisualDescendants().OfType<MapPanel>().First();
                Assert.InRange(docked.Bounds.Width, 250, 700);
                // The docked map's toolbar is one row.
                var toolbar = docked.FindControl<WrapPanel>("ToolbarGroups")!;
                Assert.True(toolbar.Children.Select(g => g.TranslatePoint(default, docked)!.Value.Y).Distinct().Count() == 1,
                    $"docked {docked.Bounds.Width}, toolbar {toolbar.Bounds.Width}, groups {string.Join("+", toolbar.Children.Select(g => g.Bounds.Width))}");
                using (var frame = main.CaptureRenderedFrame()!) TestShots.Save(frame, $"map-docked-{theme}.png");

                var layout = h.ViewModel.Active.Layout;
                layout.Float(layout.Map);
                Ui.Drain();
                var host = Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.Map)!.Host);
                host.Width = 720;
                host.Height = 560;
                h.MapperView.ShowSidePane = true;
                Ui.Drain();
                using (var frame = host.CaptureRenderedFrame()!) TestShots.Save(frame, $"map-floating-{theme}.png");
                layout.DockAll();
                Ui.Drain();
                main.Close();
                Ui.Drain();
            }
        }
        finally
        {
            app.RequestedThemeVariant = variant;
        }
    }
}
