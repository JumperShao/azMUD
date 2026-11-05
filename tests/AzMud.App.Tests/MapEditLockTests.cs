using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.Tracking;
using AzMud.Mapper.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// "Map edit mode trumps all": with Edit map off nothing changes the map, whatever asks: the menus, the toolbars, the
/// context menus, the keys, Room Properties (window and pane), the spreadsheet, link kinds, the door strings, Map mode's
/// automapping, #LOOK, and scripts.
/// </summary>
public sealed class MapEditLockTests
{
    private static MapPanel Panel(MapperViewModel vm)
    {
        var window = new MapHostWindow { DataContext = vm };
        window.Show();
        Ui.Drain();
        return window.Panel;
    }

    private static MenuItem Top(MapPanel panel, string header) => panel.Menu.Items.OfType<MenuItem>().Single(m => (string?)m.Header == header);

    private static MenuItem Item(MapPanel panel, string menu, string header) =>
        Top(panel, menu).Items.OfType<MenuItem>().Single(m => (string?)m.Header == header);

    [AvaloniaFact]
    public async Task Every_write_command_is_disabled_and_a_no_op_while_Edit_map_is_off()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        var db = map.Database;
        Assert.Equal(AzMud.Mapper.Tracking.MapperMode.Follow, vm.Mode);
        Assert.False(vm.EditMode); // Follow mode: locked
        Assert.False(vm.CanEditMap);
        Assert.Equal(MapperViewModel.LockedHint, vm.EditLockTip);
        var changes = 0;
        db.Changed += (_, _) => changes++;
        var square = h.Key(1001);
        var market = h.Key(1004);
        vm.View.Select(square);

        // The menus: every item that changes the map is disabled, and says why.
        var panel = Panel(vm);
        foreach (var (menu, header) in new[]
                 {
                     ("Edit", "Move…"), ("Edit", "Move Rooms to Zone…"), ("Edit", "Merge Rooms"), ("Edit", "Delete"), ("Edit", "Add Link"),
                     ("Edit", "Add Room"), ("Edit", "Portals…"), ("Edit", "Link Kinds…"), ("Zone", "New Zone…"), ("Zone", "Rename…"),
                     ("Zone", "Delete Zone…"), ("Zone", "Keyboard Creation"),
                 })
        {
            var item = Item(panel, menu, header);
            Assert.False(item.IsEnabled, $"{menu} › {header} is enabled with the map locked");
            Assert.Equal(MapperViewModel.LockedHint, ToolTip.GetTip(item));
        }
        // What does not change the map stays enabled.
        foreach (var (menu, header) in new[] { ("Edit", "Find Room"), ("Edit", "Room Properties…"), ("Actions", "Set Current Position"), ("Actions", "Find Location on MUD") })
            Assert.True(Item(panel, menu, header).IsEnabled, $"{menu} › {header}");
        // Refresh current room (#LOOK) stays: with the map locked it only finds where you are (below).
        Assert.True(panel.FindControl<Button>("RefreshButton")!.IsEffectivelyEnabled);

        // The commands themselves do nothing (keys and scripts reach them without the menus).
        await vm.MoveSelectionToZoneAsync();
        vm.MergeSelectionCommand.Execute(null);
        vm.AddLinkCommand.Execute(null);
        vm.AddRoomToolCommand.Execute(null);
        Assert.False(vm.EditMode); // Add Room no longer unlocks the map behind the user's back
        Assert.False(await vm.ShowPortalsAsync());
        Assert.False(await vm.ShowLinkKindsAsync());
        Assert.Null(await vm.NewZoneAsync());
        Assert.False(await vm.RenameZoneAsync());
        Assert.False(await vm.DeleteZoneAsync());
        vm.ToggleKeyboardCreationCommand.Execute(null);
        Assert.False(vm.KeyboardCreation);
        vm.LookRoomCommand.Execute(null);
        vm.DeleteRoom(market);
        Assert.Null(vm.CreateRoomAt(new Point(5000, 5000)));
        vm.SetRoomColor(square, new CmudColor(0x00FF00));
        vm.SetRoomKind(square, 1);
        Assert.Null(vm.LinkRoomsBetween(square, h.Key(1012)));
        var east = db.FindExit(square, MapDir.East)!;
        vm.DeleteLink(east.Id);
        vm.SetDoor(east.Id, DoorKind.Door);
        vm.SetOneWay(east.Id);
        Assert.Equal(-1, vm.AddBendAt(east.Id, new Point(10, 10)) is var bend and >= 0 ? bend : -1);
        Assert.Null(await vm.AddToFavoritesAsync(square));
        Assert.Equal(0, vm.MergeRooms(square));
        Assert.False(vm.CanMergeRooms(square));
        Assert.Equal(0, vm.CutRooms(square));
        Assert.Equal(1, vm.CopyRooms(square)); // copying does not change the map
        Assert.Equal(0, vm.PasteRooms(new Point(3000, 3000)));
        Assert.Null(await vm.SetPortalAsync(square));
        Assert.False(vm.SetLabelPosition(square, MapDir.North));
        Assert.False(await vm.EditZoneAsync());
        Assert.False(vm.KeyboardMove(MapDir.North));
        Assert.False(vm.DeleteSelectionCommand.CanExecute(null));
        Assert.False(vm.UndoCommand.CanExecute(null));
        Assert.False(vm.CanEditSpreadsheet);
        Assert.Contains("turn on Edit map", vm.ActionText);
        // The map view: no drag, no link drawing, no room tool.
        Assert.False(vm.View.CanEdit);
        Assert.Null(vm.View.CreateRoomAt(new Point(0, 0)));
        Assert.False(vm.View.MoveBy([square], [], 240, 0));
        Assert.Equal(0, changes);

        // The editor itself refuses (anything else that reaches it), and undo does nothing.
        Assert.Throws<MapLockedException>(() => map.Editor.SetProperty(db.GetRoom(square)!, nameof(MapRoom.Name), "X"));
        Assert.False(map.Editor.Undo());
        Assert.Equal(0, changes);

        // Edit map on: the same commands work again.
        vm.EditMode = true;
        Assert.True(vm.CanEditMap);
        Assert.True(Item(panel, "Edit", "Add Link").IsEnabled);
        vm.SetRoomColor(square, new CmudColor(0x00FF00));
        Assert.True(changes > 0);
        Assert.True(vm.UndoCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task The_room_menu_is_cMUDs_in_cMUDs_order_and_greys_out_what_changes_the_map()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var room = h.Mapper.Map!.Database.GetRoom(h.Key(1004))!;
        var e = new MapContextEventArgs(room, new Point(0, 0), new Point(room.X, room.Y));
        var items = MapPanel.RoomItems(vm, e);
        static string Header(Control c) => c is Separator ? "---" : (string)((MenuItem)c).Header!;
        Assert.Equal(
        [
            "Set Current Position", "Center", "---", "Cut", "Copy", "Paste", "---", "Speedwalk to room", "Save path to room",
            "Highlight path", "---", "Add to favorites", "Set portal", "Merge rooms", "Execute Room Script", "Delete Room", "---",
            "Label", "---", "Edit", "Edit map", "---", "Properties", // Properties last, as in cMUD
        ], items.Select(Header));
        MenuItem Named(string header) => items.OfType<MenuItem>().Single(i => (string?)i.Header == header);
        Assert.Equal(["None", "---", "N", "NE", "E", "SE", "S", "SW", "W", "NW", "---", "Middle"], ((IEnumerable<Control>)Named("Label").ItemsSource!).Select(Header));
        Assert.True(((MenuItem)((IEnumerable<Control>)Named("Label").ItemsSource!).First()).IsChecked); // the room's label position: none
        Assert.Equal("Ctrl+G", Named("Merge rooms").InputGesture!.ToString());
        Assert.Equal("Ctrl+P", Named("Properties").InputGesture!.ToString());

        // Locked: what changes the map is disabled (with the reason); the rest is not.
        foreach (var header in new[] { "Cut", "Paste", "Add to favorites", "Set portal", "Merge rooms", "Delete Room", "Label" })
        {
            Assert.False(Named(header).IsEnabled, header);
            Assert.Equal(MapperViewModel.LockedHint, ToolTip.GetTip(Named(header)));
        }
        foreach (var header in new[] { "Set Current Position", "Center", "Copy", "Speedwalk to room", "Save path to room", "Highlight path", "Execute Room Script", "Properties" })
            Assert.True(Named(header).IsEnabled, header);

        // Unlocked: Cut and Paste move the room; Label sets where its name is drawn; Copy and Paste make a copy.
        vm.EditMode = true;
        items = MapPanel.RoomItems(vm, e);
        Assert.True(Named("Cut").IsEnabled);
        Assert.False(Named("Paste").IsEnabled); // nothing copied yet
        Assert.True(Named("Delete Room").IsEnabled);
        Assert.True(vm.SetLabelPosition(room.Id, MapDir.Other));
        Assert.Equal(MapDir.Other, room.LabelDir);
        Assert.Equal(1, vm.CopyRooms(room.Id));
        var before = h.Mapper.Map.Database.Rooms.Count(r => !r.IsDeleted);
        Assert.Equal(1, vm.PasteRooms(new Point(room.X + 480, room.Y + 480)));
        var copy = h.Mapper.Map.Database.GetRoom(vm.View.SelectedRoomId)!;
        Assert.Equal(before + 1, h.Mapper.Map.Database.Rooms.Count(r => !r.IsDeleted));
        Assert.Equal(room.Name, copy.Name);
        Assert.Equal(0, copy.Vnum);
        Assert.Equal(1, vm.CutRooms(copy.Id));
        Assert.Equal(1, vm.PasteRooms(new Point(room.X + 720, room.Y)));
        Assert.Equal(room.X + 720, copy.X);
        Assert.False(vm.HasRoomClipboard); // cut rooms are pasted once

        // Highlight path and Save path to room (a session setting, not the map).
        Assert.True(vm.HighlightPathTo(h.Key(1015)));
        Assert.Contains(h.Key(1015), h.Mapper.Map.HighlightedRooms);
        h.Windows.TextAnswers.Enqueue("lighthouse");
        var path = await vm.SavePathToRoomAsync(h.Key(1015));
        Assert.Equal("lighthouse", path!.Name);
        Assert.Equal(path.Speedwalk, h.Mapper.Map.GetSpeedwalk(h.Mapper.Map.CurrentRoomId, h.Key(1015)));
        Assert.Contains(h.Profile.All<AzMud.Core.Model.PathSetting>(), p => p.Name == "lighthouse");
    }

    [AvaloniaFact]
    public async Task No_Portal_and_No_Recall_in_the_room_menu_apply_to_the_selection_and_need_Edit_map()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var db = h.Mapper.Map!.Database;
        var market = db.GetRoom(h.Key(1004))!;
        var temple = db.GetRoom(h.Key(1003))!;
        market.UserString = "ImmortalHomes";
        List<Control> Menu(MapRoom room) => MapPanel.RoomItems(vm, new MapContextEventArgs(room, new Point(0, 0), new Point(room.X, room.Y)));
        static MenuItem Named(IEnumerable<Control> items, string header) => items.OfType<MenuItem>().Single(i => (string?)i.Header == header);
        static IEnumerable<Control> Edit(List<Control> items) => (IEnumerable<Control>)Named(items, "Edit").ItemsSource!;

        // Locked: disabled, the tooltip saying why; the toggle writes nothing.
        var items = Menu(market);
        Assert.Equal("Properties", (string?)((MenuItem)items[^1]).Header); // still the last item
        foreach (var header in new[] { "No Portal", "No Recall" })
        {
            var item = Named(Edit(items), header);
            Assert.False(item.IsEnabled, header);
            Assert.Equal(MapperViewModel.LockedHint, ToolTip.GetTip(item));
        }
        Assert.False(await vm.ToggleTravelFlagAsync(market.Id, PortalType.Portal));
        Assert.Equal("ImmortalHomes", market.UserString);

        // Unlocked: a check item; with two rooms selected it sets both, one undo step, and clears both when both have it.
        vm.EditMode = true;
        vm.View.SelectRooms([market.Id, temple.Id]);
        items = Menu(market);
        var noPortal = Named(Edit(items), "No Portal");
        Assert.True(noPortal.IsEnabled);
        Assert.Equal(MenuItemToggleType.CheckBox, noPortal.ToggleType);
        Assert.False(noPortal.IsChecked);
        Assert.True(await vm.ToggleTravelFlagAsync(market.Id, PortalType.Portal));
        Assert.Equal("ImmortalHomes NoPortal", market.UserString);
        Assert.Equal("NoPortal", temple.UserString);
        Assert.True(Named(Edit(Menu(market)), "No Portal").IsChecked);
        Assert.False(Named(Edit(Menu(market)), "No Recall").IsChecked);
        Assert.Equal("No Portal", h.Mapper.Map.Editor.UndoDescription);
        Assert.True(await vm.ToggleTravelFlagAsync(market.Id, PortalType.Portal));
        Assert.Equal("ImmortalHomes", market.UserString);
        Assert.Equal("", temple.UserString);
        h.Mapper.Map.Editor.Undo();
        Assert.True(market.IsNoPortal && temple.IsNoPortal);

        // Clearing a bracketed form asks first (its command may be used by scripts).
        vm.View.Select(market.Id);
        market.UserString = "NoRecall(ERROR)";
        h.Windows.ConfirmAnswers.Enqueue(false);
        Assert.False(await vm.ToggleTravelFlagAsync(market.Id, PortalType.Recall));
        Assert.Contains("NoRecall(ERROR)", h.Windows.Confirmations[^1]);
        Assert.Equal("NoRecall(ERROR)", market.UserString);
        h.Windows.ConfirmAnswers.Enqueue(true);
        Assert.True(await vm.ToggleTravelFlagAsync(market.Id, PortalType.Recall));
        Assert.Equal("", market.UserString);

        // Room Properties: the check boxes are read only while the map is locked.
        vm.EditMode = false;
        var props = new RoomPropertiesViewModel(h.Mapper.Map, market, h.Mapper);
        var window = new RoomPropertiesWindow { DataContext = props };
        window.Show();
        props.SelectedPageIndex = 3;
        Ui.Drain();
        Assert.False(window.FindControl<CheckBox>("NoPortalBox")!.IsEnabled);
        Assert.False(window.FindControl<CheckBox>("NoRecallBox")!.IsEnabled);
        props.NoPortal = true;
        Assert.Contains("turn on Edit map", props.Error);
        Assert.Equal("", market.UserString);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Map_mode_with_Edit_map_off_makes_no_rooms_and_look_writes_nothing()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        var db = map.Database;
        vm.Mode = AzMud.Mapper.Tracking.MapperMode.Map;
        Assert.True(vm.EditMode); // cMUD: Map mode unlocks the map
        vm.EditMode = false; // ... but Edit map is the master switch
        Assert.Equal(AzMud.Mapper.Tracking.MapperMode.Map, vm.Mode);
        var changes = 0;
        db.Changed += (_, _) => changes++;
        var rooms = db.Rooms.Count;
        map.Tracker.NotifyMove("nw");
        map.Tracker.OnRoomInfo(new RoomObservation { Name = "A Room Not On The Map", Description = "New.", Exits = [new ObservedExit("southeast", null, false)] });
        Assert.Equal(rooms, db.Rooms.Count);
        // #LOOK's reload and recorded room numbers write nothing either.
        map.ExpectLook(AzMud.Core.Mapping.MapLookMode.Reload);
        map.Tracker.OnRoomInfo(new RoomObservation { Name = "Renamed By Look", Vnum = 1001 });
        Assert.Equal(0, changes);
        Assert.NotEqual("Renamed By Look", db.GetRoom(map.CurrentRoomId)?.Name);

        // Edit map on again: Map mode maps.
        vm.EditMode = true;
        map.Tracker.NotifyMove("nw");
        map.Tracker.OnRoomInfo(new RoomObservation { Name = "A Room Not On The Map", Description = "New." });
        Assert.Equal(rooms + 1, db.Rooms.Count);
    }

    [AvaloniaFact]
    public async Task Refresh_with_Edit_map_off_and_the_marker_on_the_wrong_room_only_finds_the_room()
    {
        // The user's session (October 2026): Follow mode, Edit map off, the marker on another room than the player's;
        // Refresh current room (#LOOK) renamed that room and gave it the player's room's exits. Now: the map is unchanged,
        // byte for byte, and the marker moves to the room the MUD describes.
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        var file = map.Database.FilePath!;
        Assert.False(vm.EditMode);
        var before = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));
        var changes = 0;
        map.Database.Changed += (_, _) => changes++;
        var square = h.Key(1001); // where the loopback character is
        var tower = h.Key(1014);  // Tower Top: another name, an exit down
        h.Mapper.Teleport(tower);
        var window = new MapHostWindow { DataContext = vm };
        window.Show();
        Ui.Drain();
        window.Panel.FindControl<Button>("RefreshButton")!.Command!.Execute(null);
        await Ui.WaitUntil(() => map.CurrentRoomId == square, what: "the marker found in Town Square");
        Assert.Equal("Tower Top", map.Database.GetRoom(tower)!.Name);
        Assert.Contains("only finds where you are", vm.ActionText);
        Assert.Equal(0, changes);
        Assert.False(map.Database.HasChanges);
        Assert.True(h.Mapper.Save());
        Assert.Equal(before, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file))));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Room_Properties_and_the_pane_are_read_only_while_the_map_is_locked()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        var room = map.Database.GetRoom(h.Key(1001))!;
        var props = new RoomPropertiesViewModel(map, room, h.Mapper);
        Assert.True(props.IsReadOnly);
        props.Name = "Changed";
        props.DoNotEnter = true;                                       // a pick is written at once, when it can be
        Assert.Contains("turn on Edit map", props.Error);
        Assert.False(props.Commit());
        Assert.Contains("turn on Edit map", props.Error);
        Assert.Equal("Town Square", room.Name);
        Assert.False(room.DoNotEnter);
        Assert.False(map.Editor.CanUndo);
        var window = new RoomPropertiesWindow { DataContext = props };
        window.Show();
        Ui.Drain();
        Assert.True(window.FindControl<Border>("ReadOnlyBar")!.IsVisible);
        window.Close();

        var pane = vm.RoomPane;
        Assert.False(pane.CanEdit);
        Assert.NotNull(pane.ReadOnlyText);
        pane.Name = "Changed";
        Assert.False(pane.ApplyCommand.CanExecute(null));
        vm.EditMode = true;
        Assert.True(pane.CanEdit);
        Assert.True(pane.ApplyCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Scripts_cannot_change_a_locked_map_and_say_why()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var map = h.Mapper.Map!;
        var north = map.Database.FindExit(map.CurrentRoomId, MapDir.North)!;
        h.Session.SubmitInput("#DOOR n gate");
        h.Session.SubmitInput("#SHOW done");
        await Ui.WaitUntil(() => TransportHarness.Lines(h.ViewModel.Active).Contains("done"), what: "the script");
        Assert.Equal("", north.DoorName);
        Assert.Contains(TransportHarness.Lines(h.ViewModel.Active), l => l.Contains("map is locked", StringComparison.OrdinalIgnoreCase));

        h.MapperView.EditMode = true;
        h.Session.SubmitInput("#DOOR n gate");
        h.Session.SubmitInput("#SHOW again");
        await Ui.WaitUntil(() => TransportHarness.Lines(h.ViewModel.Active).Contains("again"), what: "the script");
        Assert.Equal("gate", north.DoorName);
    }

    [AvaloniaFact]
    public async Task The_toolbar_buttons_do_what_their_tooltips_say()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var panel = Panel(vm);
        Button B(string name) => panel.FindControl<Button>(name)!;
        // Search map for room opens the room search over the map (cMUD's #FIND is Actions › Find Location on MUD).
        Assert.Same(vm.FindRoomCommand, B("FindButton").Command);
        Assert.StartsWith("Search map for room", (string)ToolTip.GetTip(B("FindButton"))!);
        B("FindButton").Command!.Execute(null);
        Assert.True(vm.IsSearchOpen);
        Assert.Same(vm.FindLocationCommand, Item(panel, "Actions", "Find Location on MUD").Command);
        // The others.
        foreach (var (name, command, tip) in new (string, System.Windows.Input.ICommand, string)[]
                 {
                     ("RefreshButton", vm.LookRoomCommand, "Refresh current room"), ("SetLocationButton", vm.SetTrackerLocationCommand, "Set current location"),
                     ("RoomPropertiesButton", vm.RoomPropertiesCommand, "Room properties"), ("UpZoneButton", vm.UpZoneCommand, "Up zone"),
                     ("ZoomInButton", vm.ZoomInCommand, "Zoom in"), ("ZoomOutButton", vm.ZoomOutCommand, "Zoom out"),
                 })
        {
            Assert.Same(command, B(name).Command);
            Assert.StartsWith(tip, (string)ToolTip.GetTip(B(name))!);
        }
        Assert.StartsWith("Edit map", (string)ToolTip.GetTip(panel.FindControl<Avalonia.Controls.Primitives.ToggleButton>("EditMapButton")!)!);
        // A touch of room around the buttons.
        Assert.True(B("ZoomInButton").Margin.Left > 0);
        Assert.True(panel.FindControl<Border>("MainToolbar")!.Padding.Left >= 4);
    }
}
