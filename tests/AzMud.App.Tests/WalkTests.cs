using AzMud.App.Mapping;
using AzMud.App.Tests.Support;
using AzMud.App.Views;
using AzMud.Core.Scripting;
using AzMud.Mapper.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;

namespace AzMud.App.Tests;

public class WalkTests
{
    [AvaloniaFact]
    public async Task WalkTo_SendsPathCommands_HighlightsAndFollows()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.Mud.ResponseDelay = TimeSpan.FromMilliseconds(30);
        var events = new List<string>();
        h.Client.EventRaised += (_, e) => events.Add(e.Name);
        var lighthouse = h.Key(1015);

        Assert.Equal(WalkResult.Started, h.MapperView.WalkTo(lighthouse));
        // Path highlight while walking.
        Assert.Contains(lighthouse, h.MapperView.View.PathRoomIds);
        Assert.Equal(5, h.MapperView.View.PathRoomIds.Count);
        Assert.Equal(4, h.Mapper.Map!.Tracker.Queue.Count);

        await Ui.WaitUntil(() => h.CurrentVnum == 1015, what: "arrival");
        Assert.Equal(["e", "e", "e", "n"], h.Mud.Received.Where(c => c.Length > 0 && c != "look").ToList());
        Assert.Empty(h.MapperView.View.PathRoomIds); // cleared at the destination
        Assert.Equal(3, events.Count(e => e == "onRoomWalk"));
        Assert.Equal("onWalkEnd", events.Last(e => e.StartsWith("onRoom") || e.StartsWith("onWalk")));
        Assert.Contains("Walking to Lighthouse", h.ViewModel.StatusText);
    }

    [AvaloniaFact]
    public async Task WalkTo_WithCommandProcessor_SubmitsASpeedwalk()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var inputs = new List<string>();
        h.Client.CommandProcessor = new Processor(inputs);
        Assert.Equal(WalkResult.Started, h.MapperView.WalkTo(h.Key(1015)));
        Assert.Equal([".3en"], inputs);
    }

    [AvaloniaFact]
    public async Task WalkTo_ReportsProblems()
    {
        await using var h = await LoopbackHarness.StartAsync();
        Assert.Equal(WalkResult.AlreadyThere, h.MapperView.WalkTo(h.Key(1001)));
        h.MapperView.Teleport(-1);
        Assert.Equal(WalkResult.UnknownLocation, h.MapperView.WalkTo(h.Key(1015)));
        Assert.Contains("unknown", h.ViewModel.StatusText);
        Assert.True(h.MapperView.Teleport(h.Key(1011)));
        Assert.Equal("The Prancing Pony", h.MapperView.RoomName);
    }

    [AvaloniaFact]
    public async Task DoubleClickOnMap_WalksThere()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.Mud.ResponseDelay = TimeSpan.FromMilliseconds(20);
        var window = new MapHostWindow { DataContext = h.MapperView, Width = 700, Height = 520 };
        window.Show();
        Ui.Drain();
        var panel = window.Panel;
        var view = h.MapperView.View;
        view.FollowCurrentRoom = false;
        view.Scale = 0.1;
        var target = h.Mapper.Map!.Database.GetRoom(h.Key(1004))!;
        view.Center = new Point(target.X, target.Y); // Market Street in the middle of the map view
        Ui.Drain();
        var mapView = panel.MapView;
        var centre = mapView.TranslatePoint(new Point(mapView.Bounds.Width / 2, mapView.Bounds.Height / 2), window)!.Value;
        Assert.Equal(target.Id, view.HitTestRoom(new Point(mapView.Bounds.Width / 2, mapView.Bounds.Height / 2), mapView.Bounds.Size)?.Id);

        // The map's DoubleSpeed=0 ("Speedwalk when double-click on room" off): a double-click does not walk.
        h.MapperView.View.WalkOnDoubleClick = false;
        window.MouseDown(centre, MouseButton.Left);
        window.MouseUp(centre, MouseButton.Left);
        window.MouseDown(centre, MouseButton.Left);
        window.MouseUp(centre, MouseButton.Left);
        Ui.Drain();
        Assert.Empty(h.Mapper.Map!.Tracker.Queue);
        h.MapperView.View.WalkOnDoubleClick = true;

        await Task.Delay(600); // a new click pair, not a triple click
        window.MouseDown(centre, MouseButton.Left);
        window.MouseUp(centre, MouseButton.Left);
        window.MouseDown(centre, MouseButton.Left);
        window.MouseUp(centre, MouseButton.Left);

        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "walk by double-click");
        Assert.Contains("e", h.Mud.Received);
        window.Close();
    }

    [AvaloniaFact]
    public async Task ContextMenu_WalkHere_And_Properties_And_Undo()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var window = new MapHostWindow { DataContext = h.MapperView, Width = 700, Height = 520 };
        window.Show();
        Ui.Drain();
        var panel = window.Panel;
        var view = h.MapperView.View;
        view.FollowCurrentRoom = false;
        view.Scale = 0.1;
        var room = h.Mapper.Map!.Database.GetRoom(h.Key(1010))!; // Tavern Lane
        view.Center = new Point(room.X, room.Y);
        Ui.Drain();
        var mapView = panel.MapView;
        var centre = mapView.TranslatePoint(new Point(mapView.Bounds.Width / 2, mapView.Bounds.Height / 2), window)!.Value;

        window.MouseDown(centre, MouseButton.Right);
        window.MouseUp(centre, MouseButton.Right);
        Ui.Drain();
        var items = panel.ContextMenuItems.ToList();
        // cMUD's room menu (MapEditLockTests checks its order).
        Assert.Contains(items, i => (string?)i.Header == "Speedwalk to room");
        Assert.Contains(items, i => (string?)i.Header == "Set Current Position");
        Assert.Contains(items, i => (string?)i.Header == "Properties");
        Assert.Contains(items, i => (string?)i.Header == "Delete Room" && !i.IsEnabled); // the map is locked

        // Room properties: rename + Do Not Enter, written as they are made (with Edit map on); the rest when the window closes.
        h.MapperView.EditMode = true;
        h.Windows.EditRoomDialog = dialog =>
        {
            dialog.Name = "Tavern Alley";
            dialog.DoNotEnter = true;
            dialog.ColorText = "#FF8000";
            dialog.Notes = "smells of ale";
        };
        Assert.True(await h.MapperView.EditRoomAsync(room.Id));
        Assert.Equal("Tavern Alley", room.Name);
        Assert.True(room.DoNotEnter);
        Assert.Equal("smells of ale", room.NoteText);
        Assert.True(h.MapperView.UndoCommand.CanExecute(null));
        h.MapperView.UndoCommand.Execute(null);                 // the colour and notes, written on closing
        h.MapperView.UndoCommand.Execute(null);                 // the name with Do Not Enter
        Assert.Equal("Tavern Lane", room.Name);
        Assert.False(room.DoNotEnter);

        MapPanel.Click(items.First(i => (string?)i.Header == "Speedwalk to room"));
        await Ui.WaitUntil(() => h.CurrentVnum == 1010, what: "walk via context menu");

        // Delete + undo (the menu opened again, now that the map is unlocked).
        var again = MapPanel.RoomItems(h.MapperView, new AzMud.Mapper.UI.MapContextEventArgs(room, default, new Point(room.X, room.Y)));
        MapPanel.Click(again.OfType<MenuItem>().First(i => (string?)i.Header == "Delete Room"));
        Assert.Null(h.Mapper.Map.Database.GetRoom(room.Id));
        h.MapperView.UndoCommand.Execute(null);
        Assert.NotNull(h.Mapper.Map.Database.GetRoom(room.Id));
        window.Close();
    }

    [AvaloniaFact]
    public void RoomProperties_ValidatesInput()
    {
        using var dir = new TempDir();
        Session.LoopbackMud.CreateMap(dir.File("m.dbm"));
        var map = AzMud.Mapper.Services.MapService.Open(dir.File("m.dbm"));
        var room = map.Database.Rooms.First();
        var vm = new ViewModels.RoomPropertiesViewModel(map, room) { Vnum = "abc" };
        Assert.False(vm.Commit());
        Assert.Contains("vnum", vm.Error);
        vm.Vnum = "42";
        vm.ColorText = "not a colour";
        Assert.False(vm.Commit());
        vm.ColorText = "red";
        vm.Cost = "5";
        Assert.True(vm.Commit());
        Assert.Equal(42, room.Vnum);
        Assert.Equal(5, room.Cost);
        Assert.False(room.Color.IsNone);
    }

    [AvaloniaFact]
    public void RoomProperties_EditsTheContentsCrossLinkVerbatim()
    {
        using var dir = new TempDir();
        var path = dir.File("c.dbm");
        Session.LoopbackMud.CreateMap(path);
        var map = AzMud.Mapper.Services.MapService.Open(path);
        var room = map.Database.Rooms.First();
        map.SetRoomProperty(room.Id, "contents", "2sa|6sa");

        var vm = new ViewModels.RoomPropertiesViewModel(map, room);
        Assert.Equal("2sa|6sa", vm.Contents);
        Assert.Equal(["record 2 of the sa database", "record 6 of the sa database"], vm.ContentItems.Select(i => i.Description));
        vm.Contents = "1eq|3mo|odd";                                        // written at once
        Assert.Equal("\"odd\" (not a record reference)", vm.ContentItems[^1].Description);
        Assert.Equal("1eq|3mo|odd", room.Content);
        Assert.Equal("1eq|3mo|odd", map.GetRoomProperty(room.Id, "contents")); // what %roomcontents reads
        map.Editor.Undo();
        Assert.Equal("2sa|6sa", room.Content);

        // The Contents page lists the references.
        var window = new Views.RoomPropertiesWindow { DataContext = new ViewModels.RoomPropertiesViewModel(map, room) { SelectedPageIndex = 4 } };
        window.Show();
        Ui.Drain();
        Assert.Equal(2, window.FindControl<Avalonia.Controls.ListBox>("ContentList")!.ItemCount);
        window.Close();
    }

    private sealed class Processor(List<string> inputs) : ICommandProcessor
    {
        public void ProcessInput(string input, ScriptContext? context = null) => inputs.Add(input);
    }
}
