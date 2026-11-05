using AzMud.App.Mapping;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Client.Threading;
using AzMud.Core.Model;
using AzMud.Mapper.Model;
using AzMud.Mapper.Tracking;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Button = Avalonia.Controls.Button;

namespace AzMud.App.Tests;

/// <summary>
/// The dockable Room Properties pane (cMUD 3's docked Room Properties): it follows the current room, its compass sends the
/// moves to the MUD (offline it moves along the map's links), and its fields are a draft applied as one undo step.
/// </summary>
public sealed class RoomPaneTests
{
    private static T Find<T>(Control root, string name) where T : Control => root.FindControl<T>(name) ?? throw new InvalidOperationException(name);

    [AvaloniaFact]
    public async Task The_pane_docks_follows_the_current_room_and_its_compass_moves_the_character()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var session = h.ViewModel.Active;
        var pane = h.MapperView.RoomPane;
        Assert.Same(h.Mapper, pane.Mapper);
        Assert.Equal(h.Key(1001), pane.Room!.Id);
        Assert.Equal("Town Square", pane.Name);

        // A dock tool, opened from the map's View menu (and Tools › Room Properties Pane).
        Assert.False(session.Layout.IsOpen(session.Layout.RoomPane));
        h.MapperView.OpenRoomPaneCommand.Execute(null);
        Assert.True(session.Layout.IsOpen(session.Layout.RoomPane));
        Assert.Same(session.Layout.RoomPane, session.Layout.FindTool(AzMud.App.Docking.ToolIds.RoomPane));

        var view = new RoomPaneView { DataContext = pane };
        var window = new Window { Content = view, Width = 480, Height = 360 };
        window.Show();
        Ui.Drain();
        Assert.Equal("Town Square", Find<TextBox>(view, "NameBox").Text);
        Assert.Equal(h.Key(1001).ToString(), Find<TextBlock>(view, "KeyLabel").Text);
        Assert.Equal(4, Find<ItemsControl>(view, "ExitList").ItemCount);
        // Connected: every direction can be sent (the MUD answers), as cMUD's compass does.
        Assert.True(Find<Button>(view, "MoveEast").IsEffectivelyEnabled);
        Assert.True(Find<Button>(view, "MoveUp").IsEffectivelyEnabled);

        // The compass sends the move; the mapper follows the MUD, and the pane follows the mapper.
        var sent = h.Mud.Received.Count;
        Find<Button>(view, "MoveEast").Command!.Execute(Find<Button>(view, "MoveEast").CommandParameter);
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "the move east");
        Assert.Contains("e", h.Mud.Received.Skip(sent));
        Assert.Equal("Market Street", pane.Name);
        Assert.Equal("Market Street", Find<TextBox>(view, "NameBox").Text);

        // The rose shows the room on the map.
        h.MapperView.View.CenterOnRoom(h.Key(1011));
        Find<Button>(view, "CenterButton").Command!.Execute(null);
        var market = h.Mapper.Map!.Database.GetRoom(h.Key(1004))!;
        Assert.Equal(new Avalonia.Point(market.X, market.Y), h.MapperView.View.Center);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Changes_are_a_draft_that_holds_the_pane_until_applied_as_one_undo_step()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var pane = h.MapperView.RoomPane;
        var map = h.Mapper.Map!;
        var square = map.Database.GetRoom(h.Key(1001))!;
        Assert.False(pane.HasChanges);
        Assert.False(pane.ApplyCommand.CanExecute(null));

        pane.Name = "Fountain Square";
        pane.Notes = "meet here";
        Assert.True(pane.HasChanges);
        Assert.Equal("Town Square", square.Name); // nothing written yet

        // The character moves: the pane stays on the room with the draft, and says so.
        h.Mapper.Teleport(h.Key(1004));
        Assert.True(pane.IsHeld);
        Assert.Equal(square, pane.Room);
        Assert.Contains("Changes not applied", pane.HeldText);

        // Apply: one undo step, then the pane follows the current room again.
        pane.ApplyCommand.Execute(null);
        Assert.Equal("Fountain Square", square.Name);
        Assert.Equal("meet here", square.NoteText);
        Assert.False(pane.IsHeld);
        Assert.Equal(h.Key(1004), pane.Room!.Id);
        Assert.Equal("Room properties", map.Editor.UndoDescription);
        map.Editor.Undo();
        Assert.Equal("Town Square", square.Name);
        Assert.Equal("", square.NoteText);

        // Revert drops a draft.
        pane.Description = "Changed.";
        pane.RevertCommand.Execute(null);
        Assert.False(pane.HasChanges);
        Assert.Equal("Colourful stalls line both sides of the street.", pane.Description);

        // An edit made elsewhere (the map panel, another session) is shown at once when there is no draft.
        map.Editor.SetProperty(map.Database.GetRoom(h.Key(1004))!, nameof(MapRoom.Name), "Market Row");
        Assert.Equal("Market Row", pane.Name);
    }

    [AvaloniaFact]
    public void Offline_the_compass_moves_along_the_maps_links_and_never_writes_the_map()
    {
        using var dir = new TempDir();
        var path = dir.File("offline.dbm");
        LoopbackMud.CreateMap(path);
        using var mapper = new SessionMapper(new Profile { Name = "Offline" }, dispatcher: new ManualDispatcher())
            { Registry = new SharedMapRegistry(), AutoSaveInterval = TimeSpan.Zero };
        Assert.True(mapper.Open(path));
        var db = mapper.Map!.Database;
        int Key(int vnum) => db.RoomsByVnum(vnum).Single().Id;
        mapper.Teleport(Key(1001));
        var pane = new RoomPaneViewModel();
        pane.Attach(mapper);
        var changes = 0;
        db.Changed += (_, _) => changes++;

        // Only the directions with a link (no MUD to answer).
        Assert.True(pane.GoCommand.CanExecute(MapDir.East));
        Assert.False(pane.GoCommand.CanExecute(MapDir.NorthEast));
        pane.GoCommand.Execute(MapDir.East);
        Assert.Equal(Key(1004), mapper.Map.CurrentRoomId);
        Assert.Equal("Market Street", pane.Name);

        // In Map mode too, a direction without a link makes nothing.
        mapper.Mode = MapperMode.Map;
        Assert.False(mapper.SendMove(MapDir.SouthEast));
        Assert.Equal(Key(1004), mapper.Map.CurrentRoomId);
        Assert.Equal(0, changes);
        mapper.Close(save: false);
        Assert.False(pane.HasRoom);
        Assert.Equal("No map is open.", pane.EmptyText);
    }
}
