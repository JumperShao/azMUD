using AzMud.Core.Text;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Pathing;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;
using AzMud.Mapper.Walking;

namespace AzMud.Mapper.Tests;

/// <summary>Plain-text room capture (cMUD configuration), failure messages, the walker (Fast/Safe/Slow) and the mapper settings.</summary>
public sealed class CaptureAndWalkTests
{
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);

    private RoomTracker Tracker => _map.Tracker;

    private static readonly RgbColor Yellow = new(255, 255, 85);

    private static StyledLine Line(string text, RgbColor? color = null)
    {
        var line = new StyledLine();
        line.Append(text, color is { } c ? new TextStyle(c, RgbColor.Default) : TextStyle.Default);
        return line;
    }

    // ------------------------------------------------------------------ text capture

    [Fact]
    public void Room_name_colour_picks_the_name_line_out_of_a_paragraph()
    {
        var capture = new ParagraphRoomCapture(new TextCaptureOptions { NameColor = Yellow, IsExpectingRoom = () => true });
        var rooms = new List<RoomObservation>();
        capture.RoomDetected += (_, o) => rooms.Add(o);
        // The MUD's greeting runs straight into the first room (no blank line): the colour finds the name.
        capture.ProcessLine(Line("Welcome to the test MUD!", new RgbColor(85, 255, 255)));
        capture.ProcessLine(Line("Room 4", Yellow));
        capture.ProcessLine(Line("Description of room 4."));
        capture.ProcessLine(Line("Second line."));
        capture.ProcessLine(Line("[Exits: north east south]", new RgbColor(0, 170, 0)));
        var room = Assert.Single(rooms);
        Assert.Equal("Room 4", room.Name);
        Assert.Equal("Description of room 4.\r\nSecond line.", room.Description);
        Assert.Equal(["north", "east", "south"], room.Exits!.Select(e => e.Direction));
        Assert.Equal(Yellow, capture.LastNameColor);

        // Without a line in that colour the paragraph is no room (e.g. a "who" list mentioning exits).
        capture.ProcessLine(Line("Bob says: the exits are over there"));
        capture.ProcessLine(Line("Exits: none"));
        Assert.Single(rooms);
    }

    [Fact]
    public void Name_line_position_prompt_in_front_period_and_vnum_options()
    {
        var capture = new ParagraphRoomCapture(new TextCaptureOptions
        {
            NameLineIndex = 1, VnumInName = new System.Text.RegularExpressions.Regex(@"\[(\d+)\]"), IsExpectingRoom = () => true,
        });
        RoomObservation? room = null;
        capture.RoomDetected += (_, o) => room = o;
        capture.ProcessLine("You follow the road.");
        capture.ProcessLine("<100hp 80mv> Market Street [1004]"); // a prompt printed in front of the name (cMUD: match at end of line)
        capture.ProcessLine("Stalls line the street.");
        capture.ProcessLine("Obvious exits: east, west.");
        Assert.Equal("Market Street", room!.Name);
        Assert.Equal(1004, room.Vnum);
        Assert.Equal("Stalls line the street.", room.Description);

        room = null;
        var strict = new ParagraphRoomCapture(new TextCaptureOptions { NameEndsWithPeriod = true, IsExpectingRoom = () => true });
        strict.RoomDetected += (_, o) => room = o;
        strict.ProcessLine("the road");
        strict.ProcessLine("[Exits: n]");
        Assert.Null(room);
        strict.ProcessLine("On the road.");
        strict.ProcessLine("[Exits: n]");
        Assert.Equal("On the road.", room!.Name);

        // The prompt char and an explicit prompt pattern end the paragraph.
        var custom = new ParagraphRoomCapture(new TextCaptureOptions { PromptChar = '*', AutoPromptDetect = false });
        Assert.True(custom.IsPromptLine("* 100hp"));
        Assert.False(custom.IsPromptLine("<100hp>"));
    }

    [Fact]
    public void Nomap_lines_are_ignored_by_an_attached_capture()
    {
        var capture = new ParagraphRoomCapture(new TextCaptureOptions { NameLineIndex = 0 });
        using var link = Tracker.Attach(capture);
        Tracker.SetCurrentRoom(1);
        Tracker.NotifyMove("s");
        capture.ProcessLine("(It is raining)");
        _map.IgnoreLine("(It is raining)"); // #NOMAP from a trigger on that line
        capture.ProcessLine("Room 4");
        capture.ProcessLine("[Exits: north east south]");
        Assert.Equal(4, Tracker.CurrentRoomId);
    }

    // ------------------------------------------------------------------ failed moves

    [Fact]
    public void A_failure_message_cancels_the_move_like_nodir()
    {
        var detector = new MoveFailureDetector();
        var cancelled = new List<PendingMove>();
        Tracker.MovesCancelled += (_, moves) => cancelled.AddRange(moves);
        Tracker.SetCurrentRoom(1);
        Tracker.Mode = MapperMode.Map;
        Tracker.NotifyMove("n"); // room 1 has no exit north
        Assert.False(detector.Process("You see nothing special.", Tracker));
        Assert.Single(Tracker.Queue);
        Assert.True(detector.Process("Alas, you cannot go that way.", Tracker));
        Assert.Empty(Tracker.Queue);
        Assert.Equal("n", Assert.Single(cancelled).Command);
        // The next room text is the look output of the same room: no room is created to the north.
        var rooms = _map.NumRooms;
        Tracker.OnRoomInfo(new RoomObservation { Name = "Room 1" });
        Assert.Equal(1, Tracker.CurrentRoomId);
        Assert.Equal(rooms, _map.NumRooms);
        // Nothing queued: a failure message changes nothing.
        Assert.False(detector.Process("You can't go that way.", Tracker));

        foreach (var text in new[] { "You can't go that way.", "You cannot go that direction.", "There is no exit in that direction.", "The door is closed." })
            Assert.True(detector.IsFailure(text), text);
        // Custom patterns, and text that is not a valid regex is matched literally.
        var custom = new MoveFailureDetector(["^Ouch", "you bump into [a wall"]);
        Assert.True(custom.IsFailure("Ouch! A wall."));
        Assert.True(custom.IsFailure("Oops, you bump into [a wall."));
        Assert.False(custom.IsFailure("You walk east."));
    }

    // ------------------------------------------------------------------ walking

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

    /// <summary>Walks from room 1 to room 9 on the grid: e, s, (open gate) e, s (the link 5-6 is a door named "gate").</summary>
    private (MapWalker Walker, MapPath Path, List<string> Sent, List<string> Events) Walk(WalkMode mode, ManualTime? time = null, int safeBurst = 0)
    {
        Tracker.SetCurrentRoom(1);
        // Through the gate: of the three paths of 4 steps on the grid, the one that avoids rooms 3 and 4.
        var path = _map.PathFinder.FindPath(1, 9, _map.PathOptions with { RoomFilter = r => r.Id is not (3 or 4) })!;
        var walker = new MapWalker(Tracker, time) { SafeBurst = safeBurst };
        var sent = new List<string>();
        var events = new List<string>();
        walker.RoomReached += (_, id) => events.Add($"walk {id}");
        walker.Ended += (_, e) => events.Add($"end {e.Reason}");
        walker.Start(path, mode, steps =>
        {
            foreach (var step in steps)
                foreach (var command in path.CommandsFor(step))
                {
                    sent.Add(command);
                    _map.NotifyMove(command);
                }
        });
        return (walker, path, sent, events);
    }

    private void Arrive(string name) => Tracker.OnRoomInfo(new RoomObservation { Name = name });

    [Fact]
    public void Slow_walk_sends_the_next_step_only_after_the_room_is_confirmed()
    {
        var (walker, path, sent, events) = Walk(WalkMode.Slow);
        Assert.Equal(["e", "s", "open gate", "e", "s"], path.Commands);
        Assert.Equal(["e"], sent);
        Assert.Single(Tracker.Queue);
        Assert.Equal(3, walker.UnsentSteps.Count);
        Arrive("Room 2");
        Assert.Equal(["e", "s"], sent);
        Assert.Equal(1, walker.StepsConfirmed);
        Arrive("Room 5");
        Assert.Equal(["e", "s", "open gate", "e"], sent); // the door command goes with its step
        Assert.Single(Tracker.Queue);
        Tracker.ConfirmMove(); // #OK (a dark room) confirms the step too
        Assert.Equal(6, Tracker.CurrentRoomId);
        Assert.Equal(["e", "s", "open gate", "e", "s"], sent);
        Arrive("Room 9");
        Assert.False(walker.IsWalking);
        Assert.Equal(["walk 2", "walk 5", "walk 6", "end Arrived"], events);
    }

    [Fact]
    public void Slow_walk_pauses_on_a_failed_step_and_resumes_by_repeating_it()
    {
        var (walker, _, sent, events) = Walk(WalkMode.Slow);
        Arrive("Room 2");
        Assert.Equal(["e", "s"], sent);
        Assert.True(new MoveFailureDetector().Process("You can't go that way.", Tracker));
        Assert.True(walker.IsPaused);
        Assert.Equal("the move failed", walker.PauseReason);
        Assert.Equal(1, walker.StepsSent); // the failed step will be sent again
        walker.Resume(); // #STEP
        Assert.Equal(["e", "s", "s"], sent);
        Arrive("Room 5");
        Arrive("Room 6");
        walker.Pause(); // #PAUSE: the step in flight still completes, no new step is sent
        Arrive("Room 9");
        Assert.Contains("end Arrived", events);
    }

    [Fact]
    public void Slow_walk_timeout_aborts_or_confirms()
    {
        var time = new ManualTime();
        var (walker, _, sent, _) = Walk(WalkMode.Slow, time);
        time.Fire();
        Assert.True(walker.IsPaused);
        Assert.Equal("timed out", walker.PauseReason);
        Assert.Empty(Tracker.Queue); // the move is dropped so a late room cannot be taken for a later step
        walker.Resume();
        Assert.Equal(["e", "e"], sent);
        walker.TimeoutAbortsWalk = false;
        time.Fire(); // cMUD: "the slow walk step is automatically confirmed"
        Assert.Equal(2, Tracker.CurrentRoomId);
        Assert.Equal(["e", "e", "s"], sent);
        walker.Stop();
        Assert.False(walker.IsWalking);
    }

    [Fact]
    public void Safe_walk_sends_everything_and_follows_confirmations_fast_walk_jumps()
    {
        var (walker, _, sent, events) = Walk(WalkMode.Safe);
        Assert.Equal(["e", "s", "open gate", "e", "s"], sent);
        Assert.Equal(4, Tracker.Queue.Count); // "open gate" is not a movement
        Assert.Equal(1, Tracker.CurrentRoomId);
        Arrive("Room 2");
        Assert.Equal(2, Tracker.CurrentRoomId);
        Tracker.SetCurrentRoom(5); // teleported: the queue is cleared and the walk ends
        Assert.False(walker.IsWalking);
        Assert.Equal(["walk 2", "end Stopped"], events);

        var (fast, _, fastSent, fastEvents) = Walk(WalkMode.Fast);
        Assert.Equal(5, fastSent.Count);
        Assert.Equal(9, Tracker.CurrentRoomId); // the marker jumps to the destination
        Assert.Empty(Tracker.Queue);
        Assert.False(fast.IsWalking);
        Assert.Equal(["end Arrived"], fastEvents);
    }

    [Fact]
    public void Fast_walk_ignores_the_muds_room_output_until_the_next_move()
    {
        var (fast, _, _, _) = Walk(WalkMode.Fast);
        Assert.Equal(9, Tracker.CurrentRoomId);
        // The room text of each step arrives after the jump: it must not pull the marker back along the path.
        foreach (var name in new[] { "Room 2", "Room 5", "Room 6", "Room 9" }) Arrive(name);
        Assert.Equal(9, Tracker.CurrentRoomId);
        Assert.False(fast.IsWalking);
        // The next move is tracked again.
        Tracker.NotifyMove("n");
        Assert.Equal(0, Tracker.IgnoredRoomInfo);
        Arrive("Room 6");
        Assert.Equal(6, Tracker.CurrentRoomId);
    }

    [Fact]
    public void Safe_walk_sends_its_steps_in_bursts_and_the_next_burst_after_the_last_is_confirmed()
    {
        var (walker, _, sent, _) = Walk(WalkMode.Safe, safeBurst: 2);
        Assert.Equal(["e", "s"], sent);
        Arrive("Room 2");
        Assert.Equal(2, sent.Count); // the burst's last room is not confirmed yet
        Arrive("Room 5");
        Assert.Equal(["e", "s", "open gate", "e", "s"], sent);
        Arrive("Room 6");
        Arrive("Room 9");
        Assert.Equal(9, Tracker.CurrentRoomId);
        Assert.False(walker.IsWalking);
    }

    [Fact]
    public void Safe_walk_ends_when_a_move_fails_or_leaves_the_path()
    {
        var (walker, _, _, events) = Walk(WalkMode.Safe);
        Tracker.CancelMove(); // #NODIR
        Assert.False(walker.IsWalking);
        Assert.Equal(["end Failed"], events);

        var (walker2, _, _, events2) = Walk(WalkMode.Safe);
        Tracker.OnRoomInfo(new RoomObservation { Name = "Room 4", Vnum = 104 }); // somewhere else
        Assert.False(walker2.IsWalking);
        Assert.Equal(["end LeftPath"], events2);
    }

    // ------------------------------------------------------------------ settings

    [Fact]
    public void Mapper_settings_round_trip_through_profile_options()
    {
        var s = new MapperSettings
        {
            CaptureMethod = RoomCaptureMethod.Text, NameColor = "bold yellow", NameLine = 2, NamePattern = @"^(\w.*)$",
            VnumPattern = @"#(\d+)", ExitPattern = @"^Exits: (.*)$", ExitsBeforeDescription = true, PromptPattern = @"^\d+hp",
            PromptChar = ">", AutoPromptDetect = false, BlankLineEndsParagraph = false, FailurePatterns = ["^Nope", "^Ouch"],
            WalkMode = WalkMode.Slow, SlowWalkTimeoutMs = 2500, TimeoutAbortsWalk = false, UseCmudColors = true, CaptureDescription = false,
            SafeWalkBurst = 3,
        };
        var options = new Dictionary<string, string>();
        s.Save(options);
        var back = MapperSettings.Load(options);
        Assert.Equal(RoomCaptureMethod.Text, back.CaptureMethod);
        Assert.Equal(("bold yellow", 2, @"^(\w.*)$", @"#(\d+)"), (back.NameColor, back.NameLine, back.NamePattern, back.VnumPattern));
        Assert.Equal((@"^Exits: (.*)$", true, @"^\d+hp", ">"), (back.ExitPattern, back.ExitsBeforeDescription, back.PromptPattern, back.PromptChar));
        Assert.Equal((false, false, false), (back.AutoPromptDetect, back.BlankLineEndsParagraph, back.CaptureDescription));
        Assert.Equal(["^Nope", "^Ouch"], back.FailurePatterns);
        Assert.Equal(3, back.SafeWalkBurst);
        Assert.Equal((WalkMode.Slow, 2500, false, true), (back.WalkMode, back.SlowWalkTimeoutMs, back.TimeoutAbortsWalk, back.UseCmudColors));
        Assert.Equal(MoveFailureDetector.DefaultPatterns, MapperSettings.Load(new Dictionary<string, string>()).FailurePatterns);
        Assert.Null(MapperSettings.Load(new Dictionary<string, string>()).WalkMode);

        var options2 = back.ToTextCaptureOptions(spec => spec == "bold yellow" ? Yellow : null);
        Assert.Equal(Yellow, options2.NameColor);
        Assert.Equal('>', options2.PromptChar);
        Assert.Equal(2, options2.NameLineIndex);
        Assert.Matches(options2.ExitLine, "Exits: north");
        Assert.Equal(new RgbColor(0x12, 0x34, 0x56), new MapperSettings { NameColor = "#123456" }.ToTextCaptureOptions().NameColor);
        Assert.NotNull(MapperSettings.ValidatePattern("(unclosed"));
        Assert.Null(MapperSettings.ValidatePattern(""));
    }
}
