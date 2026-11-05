using AzMud.App.Mapping;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.Views;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;
using AzMud.Mapper.UI;
using AzMud.Mapper.Walking;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// The mapper against the in-process loopback MUD: plain-text room capture (no GMCP), failure messages, Fast/Safe/Slow
/// walks with the direction-queue indicator, the map search and the theme.
/// </summary>
public class MapperCaptureWalkTests
{
    private static int Moves(LoopbackHarness h, string command) => h.Mud.Received.Count(c => c == command);

    [AvaloniaFact]
    public async Task Menu_with_a_mapper_path_runs_the_map_windows_menu_item()
    {
        await using var h = await LoopbackHarness.StartAsync();
        Assert.Equal(MapperMode.Follow, h.MapperView.Mode);
        // cMUD's Mapper package: #menu {mapper|file|map} unlocks the map (Map mode) before it edits a room.
        h.ViewModel.Input.Submit("#menu {mapper|file|map}");
        await Ui.WaitUntil(() => h.MapperView.Mode == MapperMode.Map, what: "Map mode");
        h.ViewModel.Input.Submit("#menu {Mapper|File|Follow}");
        await Ui.WaitUntil(() => h.MapperView.Mode == MapperMode.Follow, what: "Follow mode");
        Assert.False(h.MapperView.ExecuteMenuPath(["file", "nothing like it"]));
    }

    [AvaloniaFact]
    public async Task A_direction_towards_an_exit_with_its_own_command_sends_that_command()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var map = h.Mapper.Map!;
        await Ui.WaitUntil(() => h.CurrentVnum == 1001, what: "the start room");
        // cMUD's map: room 37981's north exit is "enter underbrush"; here Town Square's north exit gets a command.
        var square = map.Database.RoomsByVnum(1001).Single().Id;
        await Ui.WaitUntil(() => map.CurrentRoomId == square, what: "Town Square on the map");
        var north = map.Database.ExitsFrom(square).Single(x => x.Direction == MapDir.North);
        h.MapperView.EditMode = true;
        map.Editor.SetProperty(north, nameof(MapExit.Command), "enter gate");
        h.MapperView.EditMode = false;
        Assert.Equal("enter gate", map.ExitCommandFor("n"));
        h.ViewModel.Input.Submit("n");
        await Ui.WaitUntil(() => h.Mud.Received.Contains("enter gate"), what: "the exit's command sent");
        Assert.DoesNotContain("n", h.Mud.Received);
        Assert.Equal(north.Id, map.Tracker.Queue.Single().Exit?.Id); // the mapper expects that exit
        h.ViewModel.Input.Submit("e"); // an exit without a command: sent as it is
        await Ui.WaitUntil(() => h.Mud.Received.Contains("e"), what: "east sent as typed");
    }

    [AvaloniaFact]
    public async Task The_status_bar_shows_a_selected_room_until_a_move_selects_yours_again()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        await Ui.WaitUntil(() => h.CurrentVnum == 1001, what: "the start room");
        Assert.StartsWith("Town Square", vm.StatusText);
        var library = map.Database.RoomsByVnum(1012).Single();
        vm.View.Select(library.Id);
        Assert.StartsWith("Library · vnum 1012", vm.StatusText); // cMUD: the selected room's details
        h.ViewModel.Input.Submit("east");
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "east");
        Assert.Equal(map.CurrentRoomId, vm.View.SelectedRoomId); // moving selects your room
        Assert.StartsWith("Market Street", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task With_GMCP_the_room_text_is_the_fallback_for_a_room_without_Room_Info()
    {
        var mud = new LoopbackMud();
        mud.NoRoomInfo.Add(1012); // the Library sends no Room.Info (a maze room, say)
        await using var h = await LoopbackHarness.StartAsync(mud: mud, configure: p =>
            new MapperSettings { CaptureMethod = RoomCaptureMethod.Auto, NameColor = "bold yellow" }.Save(p.Options));
        var map = h.Mapper.Map!;
        await Ui.WaitUntil(() => h.Mapper.HasGmcpRoomData && h.CurrentVnum == 1001, what: "GMCP room on connect");

        h.ViewModel.Input.Submit("east");
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "GMCP room east");
        Assert.Equal("GMCP", map.Tracker.LastObservation!.Source); // the text of the same room was not used as well
        h.ViewModel.Input.Submit("north");
        await Ui.WaitUntil(() => h.CurrentVnum == 1012, what: "text room north (no Room.Info)");
        Assert.Equal("Text", map.Tracker.LastObservation!.Source);
        Assert.Empty(map.Tracker.Queue);
        h.ViewModel.Input.Submit("south");
        await Ui.WaitUntil(() => h.CurrentVnum == 1004 && map.Tracker.LastObservation!.Source == "GMCP", what: "back on GMCP");
        Assert.Empty(map.Tracker.Queue); // each move confirmed once

        // GMCP only: no fallback.
        h.Mapper.Settings = new MapperSettings { CaptureMethod = RoomCaptureMethod.Gmcp, NameColor = "bold yellow" };
        h.ViewModel.Input.Submit("north");
        await Ui.WaitUntil(() => Moves(h, "north") == 2);
        await Task.Delay(200);
        Ui.Drain();
        Assert.Equal(1004, h.CurrentVnum);
    }

    [AvaloniaFact]
    public async Task TextCapture_WithoutGmcp_TracksRooms_AndFailureMessagesCancelMoves()
    {
        var mud = new LoopbackMud { UseGmcp = false };
        await using var h = await LoopbackHarness.StartAsync(mud: mud, configure: p =>
        {
            // cMUD configuration for the loopback MUD: rooms are the paragraphs whose name is in bold yellow.
            new MapperSettings { CaptureMethod = RoomCaptureMethod.Text, NameColor = "bold yellow" }.Save(p.Options);
            // The text starts before the map is loaded: start from the last known room, as a returning player does.
            p.Options[SessionMapper.RoomOptionKey] = MapDatabase.Load(p.MapFile!).RoomsByVnum(1001).Single().Id.ToString();
        });
        var map = h.Mapper.Map!;
        // Each move waits for the last response's prompt: the loopback MUD sends the next room straight after it, with no
        // line break, so a move sent before the prompt arrives puts the room's name on the prompt's line (seen on Linux CI).
        Task Prompted() => Ui.WaitUntil(() => h.ViewModel.Output.Prompt?.Text.StartsWith("<100hp", StringComparison.Ordinal) == true,
            what: "the prompt");
        Assert.True(h.Mapper.TextCaptureActive);
        Assert.Equal(1001, h.CurrentVnum);

        h.ViewModel.Input.Submit("east");
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "text room east");
        Assert.Equal("Market Street", map.Tracker.LastObservation!.Name);
        Assert.Equal("Colourful stalls line both sides of the street.", map.Tracker.LastObservation.Description);
        Assert.Equal("Text", map.Tracker.LastObservation.Source);
        await Prompted();
        h.ViewModel.Input.Submit("north");
        try { await Ui.WaitUntil(() => h.CurrentVnum == 1012, what: "text room north"); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // What the tracker saw, for a failure on another platform (seen once on Linux CI).
            Assert.Fail($"{ex.Message} At vnum {h.CurrentVnum}; queue [{string.Join(", ", map.Tracker.Queue.Select(q => q.Command))}]; " +
                        $"last room '{map.Tracker.LastObservation?.Name}' ({map.Tracker.LastObservation?.Source}); sent [{string.Join(", ", h.Mud.Received)}]; " +
                        $"output: {string.Join(" | ", Enumerable.Range(0, h.ViewModel.Output.Count).Select(i => h.ViewModel.Output[h.ViewModel.Output.FirstIndex + i].Text).TakeLast(10))}");
        }

        // "look" (no move) keeps the location; the room paragraph is recognised again.
        await Prompted();
        h.ViewModel.Input.Submit("look");
        await Ui.WaitUntil(() => Moves(h, "look") == 1);
        await Task.Delay(100);
        Ui.Drain();
        Assert.Equal(1012, h.CurrentVnum);

        // The Library has no exit north: "Alas, you cannot go that way." cancels the move, even in Map mode.
        h.MapperView.Mode = MapperMode.Map;
        var rooms = map.NumRooms;
        await Prompted();
        h.ViewModel.Input.Submit("north");
        await Ui.WaitUntil(() => Moves(h, "north") == 2 && map.Tracker.Queue.Count == 0, what: "failed move cancelled");
        await Task.Delay(100);
        Ui.Drain();
        Assert.Equal(1012, h.CurrentVnum);
        Assert.Equal(rooms, map.NumRooms); // no room was created to the north

        // Tracking carries on in sync: south goes back to Market Street.
        await Prompted();
        h.ViewModel.Input.Submit("south");
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "back south");
        Assert.Equal(rooms, map.NumRooms);

        // #NOMAP: a trigger on the room name hides the line from the mapper; the capture then finds no room name.
        h.MapperView.Mode = MapperMode.Follow;
        await Prompted();
        h.ViewModel.Input.Submit("#TRIGGER {^Town Square} {#NOMAP}");
        h.ViewModel.Input.Submit("west");
        await Ui.WaitUntil(() => Moves(h, "west") == 1);
        await Task.Delay(200);
        Ui.Drain();
        Assert.Equal(1004, h.CurrentVnum); // not confirmed: the name line was ignored
        Assert.Single(map.Tracker.Queue);
    }

    [AvaloniaFact]
    public async Task SlowWalk_SendsOneStepAtATime_WithQueueIndicator()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.Mud.ResponseDelay = TimeSpan.FromMilliseconds(40);
        var map = h.Mapper.Map!;
        h.MapperView.WalkMode = WalkMode.Slow;
        Assert.Equal(2, map.WalkMode); // %walkmode
        Assert.Equal("Slow", h.Profile.Options["azmud.mapper.walk"]);
        var maxQueue = 0;
        map.Tracker.QueueChanged += (_, _) => maxQueue = Math.Max(maxQueue, map.Tracker.Queue.Count);
        var events = new List<string>();
        h.Client.EventRaised += (_, e) => events.Add(e.Name);
        var lighthouse = h.Key(1015);

        Assert.Equal(WalkResult.Started, h.MapperView.WalkTo(lighthouse));
        Assert.True(h.MapperView.IsWalking);
        Assert.Equal(["e", "(e)", "(e)", "(n)"], h.MapperView.QueueItems);
        Assert.True(h.MapperView.HasQueue);
        Assert.Contains("slow · 0/4", h.MapperView.WalkText);
        Assert.Equal(5, h.MapperView.View.PathRoomIds.Count); // the walk path is highlighted
        var window = new MapHostWindow { DataContext = h.MapperView, Width = 700, Height = 520 };
        window.Show();
        Ui.Drain();
        Assert.True(window.Panel.FindControl<StackPanel>("QueuePanel")!.IsVisible);
        using (var frame = window.CaptureRenderedFrame()!) MapperRenderTests.Save(frame, "mapper-slow-walk-queue.png");
        window.Close();

        await Ui.WaitUntil(() => h.CurrentVnum == 1015, what: "slow walk arrival");
        Assert.Equal(1, maxQueue); // never more than one step in flight
        Assert.Equal(["e", "e", "e", "n"], h.Mud.Received.Where(c => c is "e" or "n").ToList());
        Assert.Equal(3, events.Count(e => e == "onRoomWalk"));
        Assert.Contains("onWalkEnd", events);
        Assert.False(h.MapperView.IsWalking);
        Assert.Empty(h.MapperView.View.PathRoomIds);
        Assert.False(h.MapperView.HasQueue);
    }

    [AvaloniaFact]
    public async Task SlowWalk_PausesOnAFailedStep_ResumeRepeatsIt_ClearStops()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var map = h.Mapper.Map!;
        // The map has a link the MUD does not: north-east from the Town Square straight to the Library.
        map.Editor.LinkRooms(h.Key(1001), MapDir.NorthEast, h.Key(1012));
        h.MapperView.WalkMode = WalkMode.Slow;
        Assert.Equal(WalkResult.Started, h.MapperView.WalkTo(h.Key(1012)));
        await Ui.WaitUntil(() => h.MapperView.IsWalkPaused, what: "walk paused by the failure message");
        Assert.Contains("paused (the move failed)", h.MapperView.WalkText);
        Assert.Equal(["(ne)"], h.MapperView.QueueItems);
        Assert.Equal(1001, h.CurrentVnum);

        h.MapperView.ResumeWalkCommand.Execute(null); // #STEP: the failed step is sent again
        await Ui.WaitUntil(() => Moves(h, "ne") == 2 && h.MapperView.IsWalkPaused, what: "second attempt");

        h.MapperView.ClearQueueCommand.Execute(null);
        Assert.False(h.MapperView.IsWalking);
        Assert.False(h.MapperView.HasQueue);
        Assert.Empty(h.MapperView.View.PathRoomIds);
    }

    [AvaloniaFact]
    public async Task SafeAndFastWalks_QueueIndicator_AndClear()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.Mud.ResponseDelay = TimeSpan.FromMilliseconds(80);
        var map = h.Mapper.Map!;

        // Safe (the map default): every step is sent and queued; the clear button empties the queue and stops the walk.
        Assert.Equal(WalkMode.Safe, h.MapperView.WalkMode);
        Assert.Equal(WalkResult.Started, h.MapperView.WalkTo(h.Key(1015)));
        Assert.Equal(["e", "e", "e", "n"], h.MapperView.QueueItems);
        Assert.Equal("e e e n", h.MapperView.QueueText);
        h.MapperView.ClearQueueCommand.Execute(null);
        Assert.Empty(map.Tracker.Queue);
        Assert.False(h.MapperView.IsWalking);
        await Ui.WaitUntil(() => Moves(h, "n") == 1 && h.Mud.CurrentVnum == 1015, what: "the MUD finishes the sent steps");
        h.Mud.ResponseDelay = TimeSpan.Zero;
        h.ViewModel.Input.Submit("look");
        await Ui.WaitUntil(() => h.CurrentVnum == 1015, what: "relocated by vnum");

        // Fast: the marker jumps to the destination at once.
        h.MapperView.WalkMode = WalkMode.Fast;
        Assert.Equal(WalkResult.Started, h.MapperView.WalkTo(h.Key(1001)));
        Assert.Equal(h.Key(1001), map.CurrentRoomId);
        Assert.False(h.MapperView.IsWalking);
        await Ui.WaitUntil(() => h.Mud.CurrentVnum == 1001 && h.CurrentVnum == 1001, what: "fast walk done");
    }

    [AvaloniaFact]
    public async Task RUN_walks_with_the_run_command_and_WALK_a_line_per_step()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.Profile.Options[AzMud.App.ViewModels.MapperViewModel.RunCommandOptionKey] = "run";

        h.ViewModel.Input.Submit($"#run {h.Key(1015)}");
        await Ui.WaitUntil(() => h.Mud.Received.Contains("run 3en"), what: $"the run sent; sent [{string.Join(", ", h.Mud.Received)}]");
        Assert.DoesNotContain("e", h.Mud.Received);

        // #WALK is unchanged: a line per step (the loopback MUD walks them).
        h.Mapper.Map!.SetCurrentRoom(h.Key(1001));
        h.ViewModel.Input.Submit($"#walk {h.Key(1015)}");
        await Ui.WaitUntil(() => Moves(h, "n") == 1, what: $"the walk sent; sent [{string.Join(", ", h.Mud.Received)}]");
        Assert.Equal(3, Moves(h, "e"));
    }

    [AvaloniaFact]
    public async Task A_walk_stops_at_a_maze_and_goes_on_once_you_are_out()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // the test marks the maze
        var map = h.Mapper.Map!;
        var full = map.PathToRoom(h.Key(1015))!; // e e e n
        var maze = full.Rooms[1];
        var mazeRoom = map.Database.GetRoom(maze)!;
        map.Editor.SetProperty(mazeRoom, nameof(MapRoom.UserString), RoomTravelFlags.SetMaze(mazeRoom.UserString, true));
        Assert.Equal(full.Rooms, map.PathToRoom(h.Key(1015))!.Rooms); // no way round it
        var events = new List<string>();
        h.Client.EventRaised += (_, e) => events.Add(e.Name);
        string? status = null;
        h.Mapper.StatusChanged += (_, s) => status = s;

        Assert.Equal(WalkResult.Started, h.MapperView.WalkTo(h.Key(1015))); // Safe (the default): into the maze, then it stops
        await Ui.WaitUntil(() => map.CurrentRoomId == maze && !h.MapperView.IsWalking, what: "the walk stops in the maze's first room");
        Assert.Equal(1, Moves(h, "e"));
        Assert.Contains("onWalkMaze", events);
        Assert.DoesNotContain("onWalkEnd", events);
        Assert.Contains("stops at a maze", status);

        h.ViewModel.Input.Submit("e"); // out of the maze by hand
        await Ui.WaitUntil(() => h.CurrentVnum == 1015, what: $"the walk goes on; sent [{string.Join(", ", h.Mud.Received)}]");
        Assert.Equal(3, Moves(h, "e"));
        Assert.Equal(1, Moves(h, "n"));
        Assert.Contains("onWalkEnd", events);
    }

    [AvaloniaFact]
    public async Task A_walk_pauses_in_a_Pause_room_until_Resume()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // the test marks the room
        var map = h.Mapper.Map!;
        var full = map.PathToRoom(h.Key(1015))!; // e e e n
        var pause = full.Rooms[2];
        map.Editor.SetProperty(map.Database.GetRoom(pause)!, nameof(MapRoom.PauseWalk), true);
        var events = new List<string>();
        h.Client.EventRaised += (_, e) => events.Add(e.Name);

        Assert.Equal(WalkResult.Started, h.MapperView.WalkTo(h.Key(1015)));
        await Ui.WaitUntil(() => h.MapperView.IsWalkPaused, what: "the walk pauses in the Pause room");
        Assert.Equal(pause, map.CurrentRoomId);
        Assert.Equal(2, Moves(h, "e"));
        Assert.True(h.MapperView.HasQueue); // the queue shows the paused walk, with its Resume button
        Assert.Contains("paused (Pause room)", h.MapperView.WalkText);
        Assert.Contains("onWalkPause", events);
        Assert.DoesNotContain("onWalkEnd", events);

        h.MapperView.ResumeWalkCommand.Execute(null);
        await Ui.WaitUntil(() => h.CurrentVnum == 1015, what: $"the walk goes on; sent [{string.Join(", ", h.Mud.Received)}]");
        Assert.Contains("onWalkResume", events);
        Assert.Contains("onWalkEnd", events);
        Assert.False(h.MapperView.IsWalkPaused);
    }

    [AvaloniaFact]
    public async Task Search_FindsRooms_ShowsAndWalks()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        vm.SearchText = "market";
        Assert.True(vm.ShowSearch);
        Assert.Equal(["Market Street", "Spice Market"], vm.SearchResults.Select(r => r.Name).Order());
        Assert.Equal("2 rooms", vm.SearchSummary);
        Assert.Contains("vnum 1004", vm.SearchResults.Single(r => r.Name == "Market Street").Detail);

        vm.SearchText = "1015"; // a vnum
        var lighthouse = Assert.Single(vm.SearchResults, r => r.Room.Vnum == 1015);
        vm.ShowResultCommand.Execute(lighthouse);
        Assert.True(vm.View.FollowPaused); // the view stays on the result until you move
        Assert.True(vm.FollowCurrentRoom);
        Assert.Equal(lighthouse.Room.Id, vm.View.SelectedRoomId);
        Assert.Equal(new Avalonia.Point(lighthouse.Room.X, lighthouse.Room.Y), vm.View.Center);

        vm.SearchText = "nowhere at all";
        Assert.Equal("No rooms match", vm.SearchSummary);
        vm.SearchText = "Lighthouse";
        vm.WalkToResultCommand.Execute(vm.SearchResults.Single());
        await Ui.WaitUntil(() => h.CurrentVnum == 1015, what: "walk to the search result");
        Assert.False(vm.View.FollowPaused); // moving: the view follows again

        // The results panel in the window, with Show/Walk buttons per room.
        var window = new MapHostWindow { DataContext = vm, Width = 700, Height = 520 };
        window.Show();
        vm.SearchText = "road";
        Ui.Drain();
        var panel = window.Panel;
        Assert.True(panel.FindControl<Border>("SearchResultsPanel")!.IsVisible);
        using var frame = window.CaptureRenderedFrame()!;
        MapperRenderTests.Save(frame, "mapper-search.png");
        vm.CloseSearchCommand.Execute(null);
        Assert.False(vm.ShowSearch);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Theme_And_CmudColours_Select_The_Map_Palette()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        vm.Theme = MapTheme.Dark;
        Assert.True(vm.View.Settings.UsesTheme);
        Assert.Equal(MapTheme.Dark.Background, vm.View.Settings.Background);
        vm.Theme = MapTheme.Light;
        Assert.Equal(MapTheme.Light.Background, vm.View.Settings.Background);
        vm.UseCmudColors = true;
        Assert.False(vm.View.Settings.UsesTheme);
        Assert.Equal(Avalonia.Media.Colors.White, vm.View.Settings.Background);
        Assert.Equal("1", h.Profile.Options["azmud.mapper.cmudcolors"]);
        vm.UseCmudColors = false;
        Assert.Equal(MapTheme.Light.Background, vm.View.Settings.Background);
    }
}
