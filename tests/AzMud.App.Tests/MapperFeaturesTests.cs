using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using MenuItem = Avalonia.Controls.MenuItem;

namespace AzMud.App.Tests;

/// <summary>
/// The mapper's remaining cMUD editing features in the App: every #LOCATION marker drawn in its colour, Merge Rooms in the
/// room menu, favourite rooms (add, show, walk, rename, remove, folders), the fuller Room Properties (description, exits,
/// room script, reload flags, Force Entry, label), zone scripts with onZoneEnter, and PNG export of the shown zone.
/// </summary>
public class MapperFeaturesTests
{
    private static string? Var(LoopbackHarness h, string name) => h.Profile.FindVariable(name)?.Value;

    [AvaloniaFact]
    public async Task Every_location_marker_is_drawn_in_its_colour_but_not_the_tracked_one()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var temple = h.Key(1003);
        var docks = h.Key(1007);
        h.ViewModel.Input.Submit($"#LOC dog {temple} red");
        h.ViewModel.Input.Submit($"#LOC cat {docks}");
        await Ui.WaitUntil(() => h.MapperView.View.Locations.Count == 2, what: "the markers");
        var markers = h.MapperView.View.Locations.OrderBy(m => m.Name).ToList();
        Assert.Equal(("cat", docks), (markers[0].Name, markers[0].RoomId));
        Assert.Equal(AzMud.Mapper.UI.MapLocationMarker.DefaultColor, markers[0].Color);   // cMUD's blue
        Assert.Equal(("dog", temple), (markers[1].Name, markers[1].RoomId));
        Assert.Equal(AzMud.Mapper.UI.MapLocationMarker.FromRgb("dog", temple, h.Profile.All<LocationSetting>().Single(l => l.Name == "dog").Color), markers[1]);
        Assert.True(markers[1].Color is { R: > 0, G: 0, B: 0 }); // cMUD's red
        Assert.DoesNotContain(markers, m => m.Name == AzMud.App.Mapping.SessionMapper.LocationName); // the session's own
        Assert.Equal("dog", h.MapperView.LocationNamesAt(temple));

        // #TRACK: the tracked marker is the current room, so it is not drawn as a marker.
        h.ViewModel.Input.Submit("#TRACK cat");
        await Ui.WaitUntil(() => h.MapperView.View.Locations.All(m => m.Name != "cat"), what: "the tracked marker hidden");
        Assert.Single(h.MapperView.View.Locations);
    }

    [AvaloniaFact]
    public async Task Merge_rooms_merges_the_selection_or_the_stacked_rooms_as_one_undo_step()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var map = h.Mapper.Map!;
        var square = map.Database.GetRoom(h.Key(1001))!;
        var copy = map.Editor.AddRoom(square.ZoneId, square.X, square.Y, square.Z, "Town Square (copy)");
        map.Editor.AddStub(copy.Id, MapDir.Up);
        var vm = h.MapperView;
        Assert.True(vm.CanMergeRooms(square.Id));
        Assert.Equal(1, vm.MergeRooms(square.Id));
        Assert.Null(map.Database.GetRoom(copy.Id));
        Assert.Contains(map.Database.ExitsFrom(square.Id), x => x.Direction == MapDir.Up); // its exits moved over
        Assert.Contains("1 room merged", h.ViewModel.StatusText);
        Assert.False(vm.CanMergeRooms(square.Id));
        Assert.Equal(0, vm.MergeRooms(square.Id));
        map.Editor.Undo();
        Assert.NotNull(map.Database.GetRoom(copy.Id));

        // The room menu (edit mode) offers it.
        var window = new MapHostWindow { DataContext = vm, Width = 700, Height = 520 };
        window.Show();
        Ui.Drain();
        vm.EditMode = true;
        vm.FollowCurrentRoom = false;
        vm.View.Scale = 0.1;
        vm.View.Center = new Avalonia.Point(square.X, square.Y);
        Ui.Drain();
        var menu = RoomMenu(window, window.Panel);
        var merge = menu.First(i => (string?)i.Header == "Merge rooms"); // cMUD's room menu
        Assert.True(merge.IsEnabled);
        MapPanel.Click(merge);
        // The room under the pointer (the one drawn on top) is kept and the other merged into it.
        Assert.Single(map.Database.RoomsAt(square.ZoneId, square.X, square.Y, square.Z));
        window.Close();
    }

    /// <summary>Right-clicks the middle of the map view (the room centred there) and returns the context menu's items.</summary>
    private static List<MenuItem> RoomMenu(Window window, MapPanel panel)
    {
        var v = panel.MapView;
        var at = v.TranslatePoint(new Avalonia.Point(v.Bounds.Width / 2, v.Bounds.Height / 2), window)!.Value;
        Avalonia.Headless.HeadlessWindowExtensions.MouseDown(window, at, Avalonia.Input.MouseButton.Right);
        Avalonia.Headless.HeadlessWindowExtensions.MouseUp(window, at, Avalonia.Input.MouseButton.Right);
        Ui.Drain();
        return panel.ContextMenuItems.ToList();
    }

    [AvaloniaFact]
    public async Task Favourites_are_added_shown_walked_to_renamed_and_removed()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var vm = h.MapperView;
        var temple = h.Key(1003);
        h.Windows.TextAnswers.Enqueue("The Temple");
        var fav = await vm.AddToFavoritesAsync(temple);
        Assert.NotNull(fav);
        var item = Assert.Single(vm.Favorites);
        Assert.Equal("The Temple", item.Name);
        Assert.Equal("Temple of the Dawn", item.RoomText);
        Assert.Equal(temple, h.Mapper.Map!.Database.FavoriteFor(temple)!.RoomId); // in FavTbl

        vm.ShowFavorite(item);
        Assert.Equal(temple, vm.View.SelectedRoomId);
        vm.WalkToFavorite(item);
        await Ui.WaitUntil(() => h.CurrentVnum == 1003, what: "walked to the favourite");

        h.Windows.TextAnswers.Enqueue("Dawn Temple");
        Assert.True(await vm.RenameFavoriteAsync(item));
        Assert.Equal("Dawn Temple", vm.Favorites.Single().Name);

        // A folder, and the Favorites tab's menus.
        h.Windows.TextAnswers.Enqueue("Shops");
        Assert.NotNull(await vm.AddFavoriteFolderAsync());
        Assert.Contains(vm.Favorites, f => f.Name == "Dawn Temple");
        var folder = Assert.Single(vm.Favorites, f => f.IsFolder);
        Assert.Equal("Shops", folder.Name);
        Assert.Equal(["Show on Map", "Walk To Room", "Rename…", "Remove"],
            MapPanel.FavoriteMenu(vm, vm.Favorites.First(f => !f.IsFolder)).OfType<MenuItem>().Select(m => (string?)m.Header));
        Assert.Equal(["Rename Folder…", "Remove Folder"], MapPanel.FavoriteMenu(vm, folder).OfType<MenuItem>().Select(m => (string?)m.Header));

        vm.RemoveFavorite(vm.Favorites.First(f => !f.IsFolder));
        Assert.DoesNotContain(vm.Favorites, f => !f.IsFolder);
        h.Mapper.Map.Editor.Undo();
        Assert.Contains(vm.Favorites, f => f.Name == "Dawn Temple");

        // Saved with the map and read again.
        Assert.True(h.Mapper.Save());
        var reread = MapDatabase.Load(h.Profile.MapFile!);
        Assert.Contains(reread.Favorites, f => f.Name == "Dawn Temple" && f.RoomId == temple);
    }

    [AvaloniaFact]
    public async Task Room_properties_edit_the_description_exits_script_and_flags()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var map = h.Mapper.Map!;
        var market = map.Database.GetRoom(h.Key(1004))!;
        var dialog = new RoomPropertiesViewModel(map, market, h.Mapper);
        Assert.True(dialog.CanEditScript);
        Assert.Equal("", dialog.RoomScript);
        Assert.Contains(dialog.Exits, x => x.DirectionText == "east" && x.ToText == "Spice Market");

        dialog.Description = "Stalls everywhere.\nA juggler.";
        dialog.ReloadName = true;
        dialog.ForceEntry = true;
        dialog.LabelPosition = MapDir.North;
        var east = dialog.Exits.First(x => x.DirectionText == "east");
        east.DoorName = "gate";
        Assert.True(dialog.Commit());
        // The script page shows the room folder's OnEnable (edited in the settings editor, as in cMUD 3).
        Assert.True(h.Mapper.SetRoomScript(market.Id, "#ADD visits 1"));
        dialog.RefreshScript();
        Assert.Equal("#ADD visits 1", dialog.RoomScript);

        Assert.Equal("Stalls everywhere.\r\nA juggler.", market.Description);
        Assert.True(market.ReloadName);
        Assert.True(market.ForceEntry);
        Assert.Equal(MapDir.North, market.LabelDir);
        Assert.Equal("gate", east.Exit!.DoorName);
        Assert.Equal("gate", east.Exit.Reverse!.DoorName);                 // both halves, as the link menu does
        Assert.Equal(1, east.Exit.KindId);                                  // a name makes the link a door
        var folder = RoomFolders.Find(h.Profile, market.Id);
        Assert.NotNull(folder);
        Assert.Equal("#ADD visits 1", folder.OnEnableScript);                // cMUD 3: the room folder's OnEnable

        h.ViewModel.Input.Submit("east");
        await Ui.WaitUntil(() => Var(h, "visits") == "1", what: "the room script on entry");

        // The map edits are written as they are made (the picks at once, the typed fields together); the script lives in
        // the settings.
        while (map.Editor.CanUndo) map.Editor.Undo();
        Assert.False(market.ForceEntry);
        Assert.DoesNotContain("juggler", market.Description);
        Assert.Equal("#ADD visits 1", new RoomPropertiesViewModel(map, market, h.Mapper).RoomScript);

        // The window renders its pages.
        using var errors = new BindingErrors();
        var window = new RoomPropertiesWindow { DataContext = new RoomPropertiesViewModel(map, market, h.Mapper) };
        window.Show();
        var pages = window.FindControl<ListBox>("PageTabs")!;
        foreach (var index in Enumerable.Range(0, pages.ItemCount))
        {
            pages.SelectedIndex = index;
            Ui.Drain();
        }
        window.Close();
        Assert.Empty(errors.Errors);
    }

    [AvaloniaFact]
    public async Task Zone_scripts_run_on_entering_a_zone_with_onZoneEnter()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var map = h.Mapper.Map!;
        var market = map.Database.GetRoom(h.Key(1004))!;
        var bazaar = map.Editor.AddZone("Bazaar");
        map.Editor.MoveRoomsToZone([market.Id], bazaar.Id);
        h.Profile.Root.Add(new EventSetting { EventName = "onZoneEnter", Script = "#VAR zones {%1<-%2}" });
        h.Client.NotifySettingsChanged(null);

        // Zone Script (the Zone menu): the zone's folder in the map object, opened in the package editor.
        h.MapperView.View.ShowZone(bazaar.Id);
        Assert.True(h.MapperView.EditZoneScript());
        var folder = ZoneFolders.Find(h.Profile, bazaar.Id, map.Database)!;
        Assert.NotNull(folder);
        Assert.Equal("Bazaar", folder.Name);
        Assert.Same(folder, h.Windows.SettingsEditors.Last().Selected!.Model);
        folder.OnEnableScript = "#ADD bazaar 1";
        folder.OnDisableScript = "#ADD leftbazaar 1";
        h.Client.NotifySettingsChanged(folder);

        h.ViewModel.Input.Submit("east");
        await Ui.WaitUntil(() => Var(h, "bazaar") == "1", what: "the zone's OnEnable");
        Assert.True(folder.Enabled);
        await Ui.WaitUntil(() => Var(h, "zones") == "Bazaar<-Loopback Town", what: "onZoneEnter");
        Assert.Equal(bazaar.Id, h.Mapper.CurrentZoneId);

        h.ViewModel.Input.Submit("west");
        await Ui.WaitUntil(() => Var(h, "leftbazaar") == "1", what: "the zone's OnDisable");
        Assert.False(folder.Enabled);
        Assert.Equal("Loopback Town<-Bazaar", Var(h, "zones"));
    }

    [AvaloniaFact]
    public async Task Edit_and_execute_room_script_from_the_room_menu()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var temple = h.Key(1003);
        Assert.False(h.MapperView.ExecuteRoomScript(temple));
        Assert.Contains("no script", h.ViewModel.StatusText);
        Assert.True(h.MapperView.EditRoomScript(temple));
        var folder = RoomFolders.Find(h.Profile, temple)!;
        Assert.Same(folder, h.Windows.SettingsEditors.Last().Selected!.Model);
        folder.OnEnableScript = "#ADD ran 1";
        h.Client.NotifySettingsChanged(folder);
        Assert.True(h.MapperView.ExecuteRoomScript(temple));
        await Ui.WaitUntil(() => Var(h, "ran") == "1", what: "Execute Room Script");
    }

    [AvaloniaFact]
    public async Task File_Export_Map_Image_writes_a_PNG_of_the_shown_zone()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.ViewModel.Input.Submit($"#LOC dog {h.Key(1003)} red");
        var path = h.Dir.File("town.png");
        h.Windows.SaveResult = path;
        await h.ViewModel.ExportMapImageCommand.ExecuteAsync(null);
        Assert.True(File.Exists(path));
        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length > 1000);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, bytes[..4]);
        Assert.Contains("Map image saved", h.ViewModel.StatusText);
        Assert.Contains(h.Windows.SavePrompts, p => p.Contains("Loopback Town", StringComparison.Ordinal));
    }
}
