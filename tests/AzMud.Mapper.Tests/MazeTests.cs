using AzMud.Core.Mapping;
using AzMud.Core.Scripting;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.ZScript;

namespace AzMud.Mapper.Tests;

/// <summary>
/// Maze rooms (a <c>Maze</c> word in <c>%roomflags</c>): paths avoid them when they can, and a walk through one stops at
/// the maze (in its first room, or before it) and goes on once the player is out.
/// </summary>
/// <remarks>
/// The grid map: rooms 1-3 (top row), 4-6 (middle) and 7-9 (bottom), 240 apart, linked 1-2-3, 4-5-6, 7-8-9 across and
/// 1-4-7, 2-5, 3-6-9 down. Here the middle row is the maze, so every way from the top row to the bottom crosses it.
/// </remarks>
public sealed class MazeTests
{
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);

    // The grid's room 8 is Do Not Enter, which costs more than a maze: here it is an ordinary room, so the way round the
    // maze along the bottom row is open.
    public MazeTests() => _map.Editor.SetProperty(_map.Database.GetRoom(8)!, nameof(MapRoom.Cost), 0);

    private void Maze(params int[] rooms)
    {
        foreach (var id in rooms) _map.Editor.SetProperty(_map.Database.GetRoom(id)!, nameof(MapRoom.UserString), RoomTravelFlags.SetMaze(_map.Database.GetRoom(id)!.UserString, true));
    }

    [Theory]
    [InlineData("Maze", true)]
    [InlineData("shop maze", true)]
    [InlineData("Maze(east side)", true)]
    [InlineData("Mazes", false)]
    [InlineData("NoPortal", false)]
    public void Maze_is_a_whole_word_of_the_user_string(string flags, bool maze) =>
        Assert.Equal(maze, RoomTravelFlags.IsMaze(flags));

    [Fact]
    public void Setting_and_clearing_Maze_keeps_the_other_words()
    {
        Assert.Equal("NoPortal Maze", RoomTravelFlags.SetMaze("NoPortal", true));
        Assert.Equal("NoPortal", RoomTravelFlags.SetMaze("NoPortal Maze", false));
        Assert.Equal("Maze", RoomTravelFlags.SetMaze("Maze", true));
    }

    [Fact]
    public void Paths_go_round_a_maze_when_they_can_and_through_it_when_they_must()
    {
        Maze(2);
        Assert.Equal([1, 4, 5, 6, 3], _map.PathFinder.FindPath(1, 3)!.Rooms); // round it
        Maze(4, 5, 6);
        Assert.Equal([1, 4, 7], _map.PathFinder.FindPath(1, 7)!.Rooms);     // the only way is through it
    }

    [Fact]
    public void A_walk_stops_in_the_mazes_first_room_or_before_it()
    {
        Maze(4, 5, 6);
        var path = _map.PathFinder.FindPath(1, 7)!;

        var inside = _map.PlanWalk(path, out var stops, out var resumes);
        Assert.Equal(WalkStop.Maze, stops);
        Assert.True(resumes);
        Assert.Equal([1, 4], inside.Rooms);
        Assert.Equal(["s"], inside.Commands);

        _map.StopBeforeMaze = true;
        var before = _map.PlanWalk(path, out stops, out resumes);
        Assert.Equal(WalkStop.Maze, stops);
        Assert.True(resumes);
        Assert.Equal([1], before.Rooms);
        Assert.Empty(before.Commands);

        // A destination inside the maze: the walk ends at the maze, with nothing to go on to (stopping in the maze's
        // first room, room 5 is that room, so the walk gets there).
        var into = _map.PathFinder.FindPath(1, 5)!;
        Assert.Equal([1, 2], _map.PlanWalk(into, out stops, out resumes).Rooms);
        Assert.Equal(WalkStop.Maze, stops);
        Assert.False(resumes);
        _map.StopBeforeMaze = false;
        Assert.Same(into, _map.PlanWalk(into, out stops, out _));
        Assert.Equal(WalkStop.None, stops);

        // No maze in the way: the whole path.
        var round = _map.PathFinder.FindPath(1, 3)!;
        Assert.Same(round, _map.PlanWalk(round, out stops, out _));
        Assert.Equal(WalkStop.None, stops);
    }

    [Fact]
    public void The_wait_goes_on_once_the_player_has_been_in_the_maze_and_is_out()
    {
        Maze(4, 5, 6);
        _map.SetCurrentRoom(1);
        var resumed = 0;
        _map.WaitOutMaze(7, () => resumed++);
        Assert.Equal(7, _map.MazeWaitDestination);
        _map.SetCurrentRoom(2); // not in the maze yet: nothing
        _map.SetCurrentRoom(4);
        _map.SetCurrentRoom(5);
        Assert.Equal(0, resumed);
        _map.SetCurrentRoom(9); // out
        Assert.Equal(1, resumed);
        Assert.Equal(-1, _map.MazeWaitDestination);
        _map.SetCurrentRoom(6);
        _map.SetCurrentRoom(3);
        Assert.Equal(1, resumed); // once

        _map.WaitOutMaze(7, () => resumed++);
        _map.CancelMazeWait();
        _map.SetCurrentRoom(4);
        _map.SetCurrentRoom(1);
        Assert.Equal(1, resumed);
    }

    [Theory]
    [InlineData(false, new[] { "s" })]
    [InlineData(true, new string[0])]
    public void WALK_stops_at_the_maze_and_goes_on_from_where_the_player_comes_out(bool before, string[] first)
    {
        Maze(4, 5, 6);
        _map.StopBeforeMaze = before;
        _map.SetCurrentRoom(1);
        var host = new ZScriptMapperTests.ScriptHost(_map);
        var engine = new ZScriptEngine();
        engine.Initialize(host);
        engine.Execute("#CALL %walkmode(fast);#WALK 7", new ScriptContext());
        Assert.Equal(first, host.Sent);
        Assert.Equal(before ? 1 : 4, _map.CurrentRoomId); // the map jumps to where the walk stops
        Assert.Contains(host.Events, e => e.Name == "onWalkMaze" && e.Args[0] == "7");
        Assert.DoesNotContain(host.Events, e => e.Name == "onWalkEnd");
        Assert.Contains(host.Echoes, e => e.Contains("stops at a maze", StringComparison.Ordinal));

        // The player finds the way by hand: in, east, east, and out south to room 9.
        host.Sent.Clear();
        if (before) _map.SetCurrentRoom(4);
        _map.SetCurrentRoom(5);
        _map.SetCurrentRoom(6);
        Assert.Empty(host.Sent);
        _map.SetCurrentRoom(9);
        host.RunScheduled(); // the walk goes on after the move has been handled
        Assert.True(host.Sent.SequenceEqual(["w", "w"]), $"sent [{string.Join(", ", host.Sent)}]; errors [{string.Join(" | ", host.Errors)}]; room {_map.CurrentRoomId}");
        Assert.Equal(7, _map.CurrentRoomId);
    }

    [Fact]
    public void A_new_walk_or_STOP_forgets_the_walk_waiting_at_a_maze()
    {
        Maze(4, 5, 6);
        _map.SetCurrentRoom(1);
        var host = new ZScriptMapperTests.ScriptHost(_map);
        var engine = new ZScriptEngine();
        engine.Initialize(host);
        engine.Execute("#WALK 7", new ScriptContext());
        Assert.Equal(7, _map.MazeWaitDestination);
        engine.Execute("#STOP", new ScriptContext());
        Assert.Equal(-1, _map.MazeWaitDestination);
        engine.Execute("#TE 1;#WALK 7;#TE 1;#WALK 3", new ScriptContext());
        Assert.Equal(-1, _map.MazeWaitDestination);
    }

    // ------------------------------------------------------------------ Pause rooms

    private void Pause(int room) => _map.Editor.SetProperty(_map.Database.GetRoom(room)!, nameof(MapRoom.PauseWalk), true);

    [Fact]
    public void A_walk_pauses_in_a_Pause_room_but_not_when_it_is_the_destination()
    {
        Pause(2);
        var path = _map.PathFinder.FindPath(1, 3)!; // 1 → 2 → 3
        Assert.Equal([1, 2], _map.PlanWalk(path, out var stop, out var resumes).Rooms);
        Assert.Equal(WalkStop.Pause, stop);
        Assert.True(resumes);
        var toPause = _map.PathFinder.FindPath(1, 2)!;
        Assert.Same(toPause, _map.PlanWalk(toPause, out stop, out _));
        Assert.Equal(WalkStop.None, stop);
        // Starting in a Pause room does not pause.
        var from = _map.PathFinder.FindPath(2, 3)!;
        Assert.Same(from, _map.PlanWalk(from, out stop, out _));
    }

    [Fact]
    public void WALK_pauses_in_a_Pause_room_raises_the_events_and_STEP_goes_on()
    {
        Pause(2);
        _map.SetCurrentRoom(1);
        var host = new ZScriptMapperTests.ScriptHost(_map);
        var engine = new ZScriptEngine();
        engine.Initialize(host);
        string Eval(string e) => engine.EvaluateExpression(e).AsString();
        engine.Execute("#CALL %walkmode(fast);#WALK 3", new ScriptContext());
        Assert.Equal(["e"], host.Sent);
        Assert.Equal(2, _map.CurrentRoomId);
        Assert.Contains(host.Events, e => e.Name == "onWalkPause" && e.Args[0] == "2" && e.Args[1] == "3");
        Assert.True(_map.WalkPausedInRoom);
        Assert.Equal("0", Eval("%walkactive"));

        engine.Execute("#STEP", new ScriptContext());
        Assert.Equal(["e", "e"], host.Sent);
        Assert.Equal(3, _map.CurrentRoomId);
        Assert.Contains(host.Events, e => e.Name == "onWalkResume" && e.Args[0] == "3");
        Assert.False(_map.WalkWaiting);
        Assert.Equal("1", Eval("%walkactive"));
    }

    [Fact]
    public void A_safe_WALK_pauses_when_the_mapper_reaches_the_Pause_room_not_when_it_starts()
    {
        Pause(2);
        _map.SetCurrentRoom(1);
        var host = new ZScriptMapperTests.ScriptHost(_map);
        var engine = new ZScriptEngine();
        engine.Initialize(host);
        engine.Execute("#CALL %walkmode(safe);#WALK 3", new ScriptContext());
        Assert.Equal(["e"], host.Sent);
        Assert.DoesNotContain(host.Events, e => e.Name == "onWalkPause");
        Assert.False(_map.WalkPausedInRoom);

        _map.SetCurrentRoom(2); // the MUD's room text puts the mapper in the Pause room
        Assert.Contains(host.Events, e => e.Name == "onWalkPause" && e.Args[0] == "2" && e.Args[1] == "3");
        Assert.True(_map.WalkPausedInRoom);
    }

    [Fact]
    public void STEP_also_goes_on_with_a_walk_waiting_at_a_maze()
    {
        Maze(4, 5, 6);
        _map.SetCurrentRoom(1);
        var host = new ZScriptMapperTests.ScriptHost(_map);
        var engine = new ZScriptEngine();
        engine.Initialize(host);
        engine.Execute("#CALL %walkmode(fast);#WALK 7", new ScriptContext());
        Assert.Equal(["s"], host.Sent);
        _map.SetCurrentRoom(5); // still in the maze: #STEP goes on from here, and stops at the maze again
        host.Sent.Clear();
        engine.Execute("#STEP", new ScriptContext());
        host.RunScheduled(); // a maze walk goes on after the command, as after the move out of it
        Assert.Contains(host.Events, e => e.Name == "onWalkResume" && e.Args[0] == "7");
        Assert.Empty(host.Sent);
        Assert.Equal(7, _map.MazeWaitDestination);
    }
}
