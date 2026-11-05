using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Pathing;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;
using AzMud.Mapper.UI;
using AzMud.Mapper.Walking;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AzMud.Mapper.Tests;

/// <summary>
/// Map Preferences' Appearance and Speedwalking options in the mapper: the prompt waits of Safe and Slow walks, the
/// automatic step confirmation, the map font's style and the rooms without a real vnum, the link kinds' colours and line
/// styles (ExitKindTbl), and Follow mode never writing the map with any of them.
/// </summary>
[Collection(ReferenceMapCollection.Name)]
public sealed class MapAppearanceAndWalkOptionsTests
{
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);

    private RoomTracker Tracker => _map.Tracker;

    private sealed class ManualTime : TimeProvider
    {
        public List<(TimerCallback Callback, object? State)> Timers { get; } = new();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var entry = (callback, state);
            Timers.Add(entry);
            return new Timer(() => Timers.Remove(entry));
        }

        public void Fire()
        {
            foreach (var (callback, state) in Timers.ToList()) callback(state);
        }

        private sealed class Timer(Action dispose) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() => dispose();
            public ValueTask DisposeAsync()
            {
                dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    /// <summary>Walks from room 1 to room 9: e, s, (open gate) e, s.</summary>
    private (MapWalker Walker, List<string> Sent) Walk(WalkMode mode, Action<MapWalker>? configure = null, ManualTime? time = null)
    {
        Tracker.SetCurrentRoom(1);
        // Through the gate: of the three paths of 4 steps on the grid, the one that avoids rooms 3 and 4.
        var path = _map.PathFinder.FindPath(1, 9, _map.PathOptions with { RoomFilter = r => r.Id is not (3 or 4) })!;
        var walker = new MapWalker(Tracker, time);
        configure?.Invoke(walker);
        var sent = new List<string>();
        walker.Start(path, mode, steps =>
        {
            foreach (var step in steps)
                foreach (var command in path.CommandsFor(step))
                {
                    sent.Add(command);
                    _map.NotifyMove(command);
                }
        });
        return (walker, sent);
    }

    private TrackResult Arrive(string name, string? desc = null, int? vnum = null) =>
        Tracker.OnRoomInfo(new RoomObservation { Name = name, Description = desc, Vnum = vnum });

    // ------------------------------------------------------------------ prompt waits (PromptStepSlow, PromptStepSafe)

    [Fact]
    public void Slow_walk_waits_for_the_prompt_after_each_confirmed_step()
    {
        var (walker, sent) = Walk(WalkMode.Slow, w => w.WaitForPromptSlow = true);
        Assert.Equal(["e"], sent);
        walker.OnPrompt(); // a prompt before the room: the step is not confirmed yet
        Assert.Equal(["e"], sent);
        Arrive("Room 2");
        Assert.Equal(2, Tracker.CurrentRoomId);
        Assert.True(walker.IsWaitingForPrompt);
        Assert.Equal(["e"], sent); // confirmed, but the next step waits for the prompt
        walker.OnPrompt();
        Assert.False(walker.IsWaitingForPrompt);
        Assert.Equal(["e", "s"], sent);
        walker.OnPrompt(); // another prompt while the step is in flight changes nothing
        Assert.Equal(["e", "s"], sent);
    }

    [Fact]
    public void A_prompt_wait_without_a_prompt_goes_on_after_the_timeout()
    {
        var time = new ManualTime();
        var (walker, sent) = Walk(WalkMode.Slow, w => w.WaitForPromptSlow = true, time);
        Arrive("Room 2");
        Assert.True(walker.IsWaitingForPrompt);
        time.Fire();
        Assert.False(walker.IsPaused); // the step was confirmed: the walk goes on rather than pausing
        Assert.Equal(["e", "s"], sent);
    }

    [Fact]
    public void Safe_walk_sends_the_next_burst_on_the_prompt()
    {
        var (walker, sent) = Walk(WalkMode.Safe, w =>
        {
            w.SafeBurst = 2;
            w.WaitForPromptSafe = true;
        });
        Assert.Equal(["e", "s"], sent);
        Arrive("Room 2");
        Arrive("Room 5");
        Assert.Equal(["e", "s"], sent); // the burst is confirmed; the next one waits for the prompt
        walker.OnPrompt();
        Assert.Equal(["e", "s", "open gate", "e", "s"], sent);
        Arrive("Room 6");
        Arrive("Room 9");
        Assert.False(walker.IsWalking);
    }

    [Fact]
    public void Without_the_prompt_waits_the_walks_go_on_at_once()
    {
        var (_, slowSent) = Walk(WalkMode.Slow);
        Arrive("Room 2");
        Assert.Equal(["e", "s"], slowSent);
    }

    [Fact]
    public void Fast_walk_is_unchanged_by_the_prompt_waits_and_the_step_confirmation()
    {
        Tracker.Options.FastMoves = true; // the map's Fast mode
        Tracker.Options.StepConfirmation = StepConfirmation.None;
        var (walker, sent) = Walk(WalkMode.Fast, w =>
        {
            w.WaitForPromptSafe = true;
            w.WaitForPromptSlow = true;
        });
        // Every step at once, the map at the destination at once, and the MUD's output ignored.
        Assert.Equal(["e", "s", "open gate", "e", "s"], sent);
        Assert.Equal(9, Tracker.CurrentRoomId);
        Assert.False(walker.IsWalking);
        Assert.False(Tracker.Speedwalking);
        walker.OnPrompt();
        foreach (var name in new[] { "Room 2", "Room 5", "Room 6", "Room 9" }) Arrive(name);
        Assert.Equal(9, Tracker.CurrentRoomId);
    }

    // ------------------------------------------------------------------ automatic step confirmation

    [Fact]
    public void Disabled_step_confirmation_moves_a_walk_only_on_OK()
    {
        Tracker.Options.StepConfirmation = StepConfirmation.None;
        var (walker, sent) = Walk(WalkMode.Slow);
        Assert.True(Tracker.Speedwalking);
        Arrive("Room 2", vnum: 102);
        Assert.Equal(1, Tracker.CurrentRoomId); // the room text does not confirm the step
        Assert.Single(Tracker.Queue);
        Tracker.ConfirmMove(); // #OK
        Assert.Equal(2, Tracker.CurrentRoomId);
        Assert.Equal(["e", "s"], sent);
        walker.Stop();
        Assert.False(Tracker.Speedwalking);

        // Outside a walk the moves are confirmed by the room as usual.
        Tracker.ClearQueue();
        Tracker.NotifyMove("s");
        Arrive("Room 5");
        Assert.Equal(5, Tracker.CurrentRoomId);
    }

    [Fact]
    public void Description_step_confirmation_recognises_the_room_by_its_first_description_line()
    {
        Tracker.Options.StepConfirmation = StepConfirmation.Description;
        Walk(WalkMode.Slow);
        // The name differs but the first line is room 2's: the step is the room expected.
        var r = Arrive("Somewhere", "Description of room 2.\r\nThe rest is different.");
        Assert.Equal((2, false), (Tracker.CurrentRoomId, r.NameMismatch));
        // The name matches but the first line does not: reported as a mismatch (the map is trusted, as with names).
        r = Arrive("Room 5", "A different room altogether.");
        Assert.Equal((5, true), (Tracker.CurrentRoomId, r.NameMismatch));
        // No description (GMCP without one): the name decides.
        Tracker.ConfirmMove(); // past the door
        r = Arrive("Room 9");
        Assert.False(r.NameMismatch);

        // Match Room Name (the default) compares the names.
        Tracker.Options.StepConfirmation = StepConfirmation.Name;
        Walk(WalkMode.Slow);
        r = Arrive("Somewhere", "Description of room 2.\r\nSecond line.");
        Assert.True(r.NameMismatch);
    }

    [Fact]
    public void The_step_confirmation_is_a_session_setting()
    {
        var options = new Dictionary<string, string>();
        new MapperSettings { StepConfirmation = StepConfirmation.Description }.Save(options);
        Assert.Equal("Description", options["azmud.mapper.walk.confirm"]);
        Assert.Equal(StepConfirmation.Description, MapperSettings.Load(options).StepConfirmation);
        Assert.Equal(StepConfirmation.Name, MapperSettings.Load(new Dictionary<string, string>()).StepConfirmation);
        Assert.Equal(StepConfirmation.Name, MapperSettings.Load(new Dictionary<string, string> { ["azmud.mapper.walk.confirm"] = "7" }).StepConfirmation);
    }

    // ------------------------------------------------------------------ Follow mode never writes the map

    [Fact]
    public void Follow_mode_walks_with_every_option_never_write_the_map()
    {
        _map.ApplyPreferences(MapPreferences.Parse("[Options]\r\nPromptStepSafe=1\r\nPromptStepSlow=1\r\nBlankPrompt=1\r\nWalkRefresh=1\r\n" +
                                                   "WarnWalk=1\r\nShowPath=1\r\nDoubleSpeed=1\r\nColorvNum=1\r\nAutoConnect=1\r\nAutoDiag=1\r\nAutoConnectKeypad=0\r\n"));
        Assert.Equal(MapperMode.Follow, Tracker.Mode);
        var revision = _map.Database.Revision;
        foreach (var confirm in Enum.GetValues<StepConfirmation>())
            foreach (var mode in new[] { WalkMode.Safe, WalkMode.Slow, WalkMode.Fast })
            {
                Tracker.Options.StepConfirmation = confirm;
                Tracker.Options.FastMoves = mode == WalkMode.Fast;
                var (walker, _) = Walk(mode, w =>
                {
                    w.WaitForPromptSafe = w.WaitForPromptSlow = true;
                    w.SafeBurst = 2;
                });
                // The MUD shows other numbers, descriptions and exits than the map has: nothing of it is recorded.
                foreach (var (name, vnum) in new[] { ("Room 2", 9002), ("Room 5", 9005), ("Room 6", 9006), ("Room 9", 9009) })
                {
                    Tracker.OnRoomInfo(new RoomObservation
                    {
                        Name = name, Vnum = vnum, Description = "New text from the MUD.",
                        Exits = [new ObservedExit("north"), new ObservedExit("up")],
                    });
                    walker.OnPrompt();
                    if (walker.IsWalking && Tracker.Queue.Count > 0) Tracker.ConfirmMove();
                    walker.OnPrompt();
                }
                walker.Stop();
                Tracker.Options.FastMoves = false;
            }
        Assert.Equal(revision, _map.Database.Revision);
        Assert.False(_map.Database.HasChanges);
        Assert.Equal(102, _map.Database.GetRoom(2)!.Vnum);
    }

    // ------------------------------------------------------------------ appearance (the map's .ini)

    [Fact]
    public void The_new_ini_keys_are_read_and_written()
    {
        var p = MapPreferences.Parse("[Options]\r\nWarnWalkSteps=12\r\nFontStyle=7\r\nColorvNum=1\r\nRealCol=255\r\n");
        Assert.Equal(12, p.WarnWalkSteps);
        Assert.Equal(MapPreferences.DefaultWarnWalkSteps, new MapPreferences().WarnWalkSteps);
        Assert.Equal("12", p.IniValues()["Options.WarnWalkSteps"]);
        var s = MapRenderSettings.FromPreferences(p);
        Assert.True(s.FontBold);
        Assert.True(s.FontItalic); // 7 = bold, italic and underline (not drawn)
        Assert.True(s.ColorRoomsWithoutRealVnum);
        Assert.Equal(Colors.Red, s.RealVnumColor);
        Assert.False(MapRenderSettings.FromPreferences(new MapPreferences()).FontBold);
    }

    [Fact]
    public void Rooms_without_a_real_vnum_are_drawn_in_the_RealCol_colour()
    {
        var db = _map.Database;
        _map.Editor.SetProperty(db.GetRoom(2)!, nameof(MapRoom.Flags), db.GetRoom(2)!.Flags | RoomFlags.RealVnum);
        _map.Editor.SetProperty(db.GetRoom(3)!, nameof(MapRoom.Color), new CmudColor(0x00FF00)); // a colour of its own
        var p = new MapPreferences { ColorRoomsWithoutRealVnum = true, RealVnumColor = new CmudColor(0x0000FF) }; // red (BGR)
        var g = ZoneGeometry.Build(db, 1, MapRenderSettings.FromPreferences(p));
        Assert.Equal(Colors.Red, g.GetRoom(1)!.Fill);
        Assert.Equal(Colors.Red, g.GetRoom(3)!.Fill); // over the room's own colour, so it stands out
        Assert.Equal(Color.FromRgb(192, 192, 192), g.GetRoom(2)!.Fill); // the MUD gave its number: the usual colour

        var off = ZoneGeometry.Build(db, 1, MapRenderSettings.FromPreferences(new MapPreferences()));
        Assert.Equal(Color.FromRgb(192, 192, 192), off.GetRoom(1)!.Fill);
    }

    // ------------------------------------------------------------------ link kinds (ExitKindTbl)

    [Fact]
    public void Link_kinds_give_their_links_colour_line_style_inner_line_and_door_border()
    {
        var db = _map.Database;
        var road = db.ExitKinds.Get(0)!;
        _map.Editor.SetProperty(road, nameof(MapExitKind.Color), new CmudColor(0x0000FF));
        _map.Editor.SetProperty(road, nameof(MapExitKind.Style), 1);
        _map.Editor.SetProperty(road, nameof(MapExitKind.InnerWidth), 3);
        _map.Editor.SetProperty(road, nameof(MapExitKind.InnerColor), new CmudColor(0x00FFFF)); // yellow
        var door = db.ExitKinds.Get(1)!;
        _map.Editor.SetProperty(door, nameof(MapExitKind.DoorColor), new CmudColor(0xFF0000)); // blue
        _map.Editor.SetProperty(door, nameof(MapExitKind.Style), 42); // unknown: solid

        var g = ZoneGeometry.Build(db, 1, new MapRenderSettings());
        var links = g.GetLevel(0)!.Links;
        var normal = links.First(l => l.Exit.FromId == 1 && l.Exit.ToId == 2);
        Assert.Equal((Colors.Red, LinkLineStyle.Dash, 3, Colors.Yellow), (normal.Color, normal.Style, normal.InnerWidth, normal.InnerColor));
        var gate = links.Single(l => l.Doors.Count > 0);
        Assert.Equal(LinkLineStyle.Solid, gate.Style);
        Assert.Equal(Colors.Blue, gate.Doors.Single().Border);
        Assert.Equal([6.0, 3.0], MapRenderer.DashesOf(LinkLineStyle.Dash)!);
        Assert.Null(MapRenderer.DashesOf(LinkLineStyle.Solid));
        Assert.Equal(LinkLineStyle.Clear, ZoneGeometry.StyleOf(new MapExitKind { Style = 5 }));
    }

    private static Task Ui(Action action) => HeadlessRenderApp.Session.Dispatch(action, CancellationToken.None);

    [Fact]
    public Task Link_kinds_are_drawn_in_their_colours_and_a_clear_link_is_not_drawn() => Ui(() =>
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var editor = new AzMud.Mapper.Editing.MapEditor(db);
        var kind = db.ExitKinds.Get(0)!;
        editor.SetProperty(kind, nameof(MapExitKind.Color), new CmudColor(0x0000FF)); // red
        editor.SetProperty(kind, nameof(MapExitKind.InnerWidth), 2);
        editor.SetProperty(kind, nameof(MapExitKind.InnerColor), new CmudColor(0x00FFFF)); // yellow
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false };
        vm.ShowZone(1);
        vm.Scale = 0.2; // 24px rooms on a 48px grid
        vm.Center = new Point(240, 240);
        using (var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400)))
        {
            // The link from 5 west to 4 runs along y=200: a red band with a yellow line in its middle.
            var middle = Pixel(bmp, 200 - 24, 200);
            Assert.True(middle.R > 200 && middle.G > 200 && middle.B < 80, $"inner line pixel {middle}");
            var edge = Pixel(bmp, 200 - 24, 203);
            Assert.True(edge.R > 200 && edge.G < 80 && edge.B < 80, $"outer line pixel {edge}");
        }

        editor.SetProperty(kind, nameof(MapExitKind.Style), (int)LinkLineStyle.Clear);
        vm.Settings = new MapRenderSettings(); // rebuild
        using (var bmp = MapImageExporter.Render(vm, new PixelSize(400, 400)))
            Assert.Equal(Colors.White, Pixel(bmp, 200 - 24, 200)); // a clear link is not drawn
    });

    private static Color Pixel(RenderTargetBitmap bmp, int x, int y)
    {
        var buffer = new byte[4];
        unsafe
        {
            fixed (byte* p = buffer)
                bmp.CopyPixels(new PixelRect(x, y, 1, 1), (nint)p, 4, 4);
        }
        return bmp.Format == PixelFormat.Rgba8888
            ? Color.FromRgb(buffer[0], buffer[1], buffer[2])
            : Color.FromRgb(buffer[2], buffer[1], buffer[0]);
    }
}
