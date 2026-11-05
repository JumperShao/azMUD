using AzMud.Core.Mapping;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;

namespace AzMud.Mapper.Tracking;

/// <summary>cMUD mapper modes.</summary>
public enum MapperMode
{
    /// <summary>Follow existing rooms and links; never create rooms (cMUD "Follow mode").</summary>
    Follow,

    /// <summary>Create rooms and links while moving into unknown territory (cMUD "Map mode").</summary>
    Map,

    /// <summary>Tracking disabled: movement commands are ignored.</summary>
    Off,
}

/// <summary>A movement command waiting for the MUD to confirm it (the cMUD "Direction Queue").</summary>
/// <param name="Command">The command as sent.</param>
/// <param name="Direction">Map direction of the move (<see cref="MapDir.Other"/> for non-standard commands and portals).</param>
/// <param name="FromRoomId">Predicted room the move starts from (-1 if unknown).</param>
/// <param name="Exit">Existing exit expected to be followed (may be a stub).</param>
/// <param name="ExpectedRoomId">Predicted destination (-1 if unknown).</param>
/// <param name="Portal">Portal used, if the command is a portal.</param>
/// <param name="Placement">For <c>&gt;cmd&gt;dir</c> map-dir syntax: where to place a new room.</param>
public sealed record PendingMove(string Command, MapDir Direction, int FromRoomId, MapExit? Exit, int ExpectedRoomId,
    MapPortal? Portal = null, MapDir? Placement = null);

/// <summary>Why the current room changed.</summary>
public enum RoomChangeReason
{
    /// <summary>A queued move was confirmed.</summary>
    Moved,
    /// <summary>Set explicitly (#TELEPORT, clicking on the map).</summary>
    Teleported,
    /// <summary>A new room was created by automapping.</summary>
    Created,
    /// <summary>The room was identified from MUD data (vnum or unique name/description) without a matching move.</summary>
    Relocated,
}

/// <summary>Event data for <see cref="RoomTracker.CurrentRoomChanged"/>.</summary>
public sealed class RoomChangedEventArgs(int previousRoomId, int currentRoomId, RoomChangeReason reason, MapExit? via) : EventArgs
{
    public int PreviousRoomId { get; } = previousRoomId;
    public int CurrentRoomId { get; } = currentRoomId;
    public RoomChangeReason Reason { get; } = reason;
    public MapExit? Via { get; } = via;
}

/// <summary>Outcome of processing a room observation.</summary>
public enum TrackOutcome
{
    /// <summary>Moved to an existing room.</summary>
    Moved,
    /// <summary>Stayed in the current room (e.g. <c>look</c>).</summary>
    Stayed,
    /// <summary>A new room was created (Map mode).</summary>
    Created,
    /// <summary>Moved to a room identified by vnum/name without a matching queued move.</summary>
    Relocated,
    /// <summary>The room could not be identified (Follow mode, unknown territory).</summary>
    Lost,
}

/// <summary>Result of <see cref="RoomTracker.OnRoomInfo"/>.</summary>
public sealed record TrackResult(TrackOutcome Outcome, MapRoom? Room, PendingMove? Move = null, bool NameMismatch = false);

/// <summary>cMUD's Auto Connect choice (Map Preferences › Interface): which neighbouring rooms a new room is linked to.</summary>
public enum AutoConnectMode
{
    /// <summary>None: new rooms are linked only by the move that made them.</summary>
    None,

    /// <summary>Not diagonals: the rooms north, east, south and west of it.</summary>
    NotDiagonals,

    /// <summary>All directions: the eight compass neighbours.</summary>
    AllDirections,
}

/// <summary>
/// cMUD's "Automatic step confirmation" (Map Preferences › Speedwalking): what the MUD must show to confirm a step of a
/// Safe or Slow walk in Follow mode (<see cref="TrackerOptions.StepConfirmation"/>).
/// </summary>
public enum StepConfirmation
{
    /// <summary>"Match first line of room Description": the step's room is recognised by its description's first line.</summary>
    Description,

    /// <summary>"Match Room Name" (cMUD's default): the step's room is recognised by its name (and vnum).</summary>
    Name,

    /// <summary>"Disable automatic confirmation": only <c>#OK</c> confirms a step (a trigger of your own, the Slow walk timeout).</summary>
    None,
}

/// <summary>Options for <see cref="RoomTracker"/>.</summary>
public sealed class TrackerOptions
{
    /// <summary>
    /// What confirms a step of a Safe or Slow walk in Follow mode (cMUD's Automatic step confirmation; while
    /// <see cref="RoomTracker.Speedwalking"/>). Map mode always takes the MUD's room data, and moves outside a walk are
    /// tracked as usual.
    /// </summary>
    public StepConfirmation StepConfirmation { get; set; } = StepConfirmation.Name;

    /// <summary>
    /// Use the MUD's room number to identify rooms (cMUD's "Use vNum to match rooms" on the Map Preferences' Speedwalking
    /// page; on by default). Off, rooms are found by the links walked and their names only (vnums are still recorded).
    /// </summary>
    public bool UseVnumMatching { get; set; } = true;

    /// <summary>
    /// Store the MUD's vnum on rooms that do not have a real one yet (cMUD 3 GMCP behaviour): in Map mode, and in Follow
    /// mode on each step confirmed along a link (in Fast mode only when moving one step at a time).
    /// </summary>
    public bool UpdateVnums { get; set; } = true;

    /// <summary>
    /// Also record the MUD's vnums in Follow mode while walking (cMUD v3's help: in Safe and Slow mode, and in Fast mode one
    /// step at a time). Off by default: in Follow mode azMUD writes to the map only when asked (#LOOK, an edit), as the user
    /// expects; <see cref="UpdateVnums"/> covers Map mode.
    /// </summary>
    public bool UpdateVnumsWhileFollowing { get; set; }

    /// <summary>Also compare descriptions when matching by name.</summary>
    public bool MatchDescription { get; set; }

    /// <summary>In Map mode, create unexplored stub exits for exits the MUD lists that the room does not have yet.</summary>
    public bool CreateStubs { get; set; } = true;

    /// <summary>Connect to an existing room at the target position when it has a stub (or no exit) back (cMUD <c>ConnectStub</c>).</summary>
    public bool ConnectStub { get; set; } = true;

    /// <summary>Always connect to an existing room at the target position, whatever its name (cMUD <c>AlwaysConnect</c>).</summary>
    public bool AlwaysConnect { get; set; }

    /// <summary>
    /// cMUD's Auto Connect (Map Preferences › Interface; the map's <c>AutoConnect</c> and <c>AutoDiag</c>): a room made in
    /// Map mode is linked to the rooms next to it on the grid (<see cref="RoomTracker.AutoConnect"/>).
    /// </summary>
    public AutoConnectMode AutoConnect { get; set; }

    /// <summary>"Only autoconnect using keypad": <see cref="AutoConnect"/> only for rooms made with Keyboard Creation (cMUD's default).</summary>
    public bool AutoConnectKeypadOnly { get; set; } = true;

    /// <summary>"Auto Door creation" (the map's <c>AutoDoor</c>): an exit the MUD shows as closed becomes a door stub.</summary>
    public bool AutoDoorCreation { get; set; } = true;

    /// <summary>Create the reverse half of new links (cMUD default: two-way).</summary>
    public bool TwoWayLinks { get; set; } = true;

    /// <summary>
    /// When a room arrives without a queued move and without a vnum, relocate if exactly one room matches its name and
    /// (non-empty) description.
    /// </summary>
    public bool RelocateByDescription { get; set; } = true;

    /// <summary>Create zones named after <see cref="RoomObservation.Zone"/> when no zone of that name exists (Map mode).</summary>
    public bool CreateZonesFromObservation { get; set; }

    /// <summary>Prefix for non-standard movement while mapping (<c>&gt;enter</c>, <c>&gt;enter&gt;e</c>), cMUD's MapDir char.</summary>
    public char MapDirChar { get; set; } = '>';

    /// <summary>
    /// cMUD's Fast mode (<c>MapSpeed</c> 0, <c>%walkmode</c>): in Follow mode every movement command moves the marker along
    /// the map's link as it is sent, and the MUD's room output (room text, GMCP, MXP tags) is not used to confirm, correct
    /// or relocate it. A blocked move desyncs the map; <c>#FIND</c> and <c>#LOOK</c> still read the room. Map mode
    /// always follows the room output (it needs it to create rooms).
    /// </summary>
    public bool FastMoves { get; set; }

    /// <summary>Record automapping changes on the editor's undo stack.</summary>
    public bool RecordUndo { get; set; } = true;

    /// <summary>
    /// cMUD's parse mode (<c>%parsemode</c>): 0 full, 1 brief (descriptions are never used), 2 look (descriptions are
    /// only taken from room text that arrives without a move, i.e. from the look command).
    /// </summary>
    public int ParseMode { get; set; }
}

/// <summary>
/// The location tracker / automapper. The session calls <see cref="NotifyMove"/> for every command sent (it ignores
/// non-movement commands), <see cref="OnRoomInfo"/> when room data arrives (GMCP, MXP tags, #TAG, text capture), and
/// <see cref="CancelMove"/> for failed moves (#NODIR). See README.md for the matching rules.
/// </summary>
public sealed class RoomTracker
{
    private readonly List<PendingMove> _queue = new();
    private readonly List<IRoomTextCapture> _captures = new();
    private int _currentRoomId = -1;
    private int _forcedRoomId = -1;
    private int _ignoreRoomInfo;
    // Fast moves sent whose room output has not arrived yet: the room each reached, and whether it was sent on its own.
    private readonly Queue<(int RoomId, bool Single)> _fastInFlight = new();
    private MapperMode _mode = MapperMode.Follow;

    public RoomTracker(MapDatabase db, DirectionTable? directions = null, MapEditor? editor = null)
    {
        Database = db;
        Directions = directions ?? DirectionTable.FromMap(db);
        Editor = editor ?? new MapEditor(db);
    }

    public MapDatabase Database { get; }
    public DirectionTable Directions { get; set; }
    public MapEditor Editor { get; }
    public TrackerOptions Options { get; } = new();

    public MapperMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            ModeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Skips the next <paramref name="count"/> room observations (a Fast walk ignores the MUD's output). The next queued
    /// move ends the skipping.
    /// </summary>
    public void IgnoreRoomInfo(int count) => _ignoreRoomInfo = Math.Max(0, count);

    /// <summary>Room observations still to be skipped (<see cref="IgnoreRoomInfo"/>).</summary>
    public int IgnoredRoomInfo => _ignoreRoomInfo;

    /// <summary>
    /// A Safe or Slow walk is in progress (set by <see cref="Walking.MapWalker"/>): its steps are confirmed as
    /// <see cref="TrackerOptions.StepConfirmation"/> says.
    /// </summary>
    public bool Speedwalking { get; set; }

    /// <summary>Raised when <see cref="Mode"/> changes.</summary>
    public event EventHandler? ModeChanged;

    /// <summary>
    /// What the next room text without a queued move is for (<c>#LOOK</c> / <c>#FIND</c>), or null. Cleared when that
    /// text arrives.
    /// </summary>
    public MapLookMode? PendingLook { get; set; }

    /// <summary>Current room key, or -1.</summary>
    public int CurrentRoomId => _currentRoomId;

    /// <summary>The current room record.</summary>
    public MapRoom? CurrentRoom => Database.GetRoom(_currentRoomId);

    /// <summary>The direction queue (oldest first).</summary>
    public IReadOnlyList<PendingMove> Queue => _queue;

    /// <summary>The last observation processed.</summary>
    public RoomObservation? LastObservation { get; private set; }

    public event EventHandler<RoomChangedEventArgs>? CurrentRoomChanged;

    /// <summary>Raised when automapping creates a room (cMUD <c>onRoomCreate</c>).</summary>
    public event EventHandler<MapRoom>? RoomCreated;

    /// <summary>Raised when the direction queue changes.</summary>
    public event EventHandler? QueueChanged;

    /// <summary>Raised when queued moves are cancelled (<c>#NODIR</c>, a failure message, a cleared queue), with the removed moves.</summary>
    public event EventHandler<IReadOnlyList<PendingMove>>? MovesCancelled;

    // ------------------------------------------------------------------ movement queue

    /// <summary>
    /// Called for each command sent to the MUD. Movement commands (direction commands, a non-standard exit command of
    /// the predicted room, a portal name, or the <c>&gt;cmd[&gt;dir]</c> map-dir syntax) are queued; returns true if
    /// the command was treated as a movement.
    /// </summary>
    public bool NotifyMove(string command)
    {
        if (Mode == MapperMode.Off) return false;
        var cmd = command.Trim();
        if (cmd.Length == 0) return false;
        var from = PredictedRoomId;

        MapDir? placement = null;
        var forceOther = false;
        if (cmd[0] == Options.MapDirChar && cmd.Length > 1)
        {
            var parts = cmd[1..].Split(Options.MapDirChar, 2);
            cmd = parts[0].Trim();
            if (parts.Length > 1 && MapDirs.TryParse(parts[1], out var pd)) placement = pd;
            else if (parts.Length > 1 && Directions.TryGetDirection(parts[1], out var pd2)) placement = pd2;
            forceOther = true;
        }

        // 1. A non-standard exit (or command override) of the predicted room.
        if (from >= 0 && Database.FindExitByCommand(from, cmd) is { } byCommand)
        {
            Enqueue(new PendingMove(cmd, byCommand.IsOther ? MapDir.Other : byCommand.Direction, from, byCommand,
                byCommand.IsStub ? -1 : byCommand.ToId, null, placement));
            return true;
        }

        // 2. A direction command.
        if (!forceOther && Directions.TryGetDirection(cmd, out var dir))
        {
            var exit = from >= 0 ? FindDirectionExit(from, dir) : null;
            Enqueue(new PendingMove(cmd, dir, from, exit, exit is null || exit.IsStub ? -1 : exit.ToId));
            return true;
        }

        // 3. A portal.
        var portal = Database.Portals.FirstOrDefault(p => p.Enabled && p.Command.Equals(cmd, StringComparison.OrdinalIgnoreCase));
        if (portal is not null)
        {
            Enqueue(new PendingMove(cmd, MapDir.Other, from, null, portal.ToId, portal));
            return true;
        }

        // 4. Explicit map-dir syntax for a new non-standard exit.
        if (forceOther)
        {
            Enqueue(new PendingMove(cmd, MapDir.Other, from, null, -1, null, placement));
            return true;
        }
        return false;
    }

    /// <summary>
    /// Removes the <b>last</b> queued move (<c>#NODIR</c>), or the whole queue (<c>#NODIR 1</c>).
    /// </summary>
    public void CancelMove(bool all = false)
    {
        if (_queue.Count == 0) return;
        List<PendingMove> removed;
        if (all)
        {
            removed = _queue.ToList();
            _queue.Clear();
        }
        else
        {
            removed = [_queue[^1]];
            _queue.RemoveAt(_queue.Count - 1);
        }
        QueueChanged?.Invoke(this, EventArgs.Empty);
        MovesCancelled?.Invoke(this, removed);
    }

    /// <summary>Clears the direction queue.</summary>
    public void ClearQueue() => CancelMove(all: true);

    /// <summary>Removes and returns the oldest queued move (<c>#MAKEROOM</c> without arguments uses it), or null.</summary>
    public PendingMove? DequeueMove()
    {
        if (_queue.Count == 0) return null;
        var move = _queue[0];
        _queue.RemoveAt(0);
        QueueChanged?.Invoke(this, EventArgs.Empty);
        return move;
    }

    /// <summary>
    /// <c>#QUEUE [path]</c>: puts <paramref name="commands"/> in front of the queue, then recomputes every queued move
    /// (its start room, exit and expected room) from the current room. Commands that are no longer movements are dropped.
    /// </summary>
    public void RequeueMoves(IEnumerable<string> commands)
    {
        var all = commands.Concat(_queue.Select(m => m.Placement is { } p && m.Exit is null && m.Portal is null
            ? $"{Options.MapDirChar}{m.Command}{Options.MapDirChar}{p.ShortName()}"
            : m.Command)).ToList();
        _queue.Clear();
        foreach (var c in all) NotifyMove(c);
        QueueChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Text captures attached with <see cref="RoomTrackerExtensions.Attach"/> (they receive <see cref="IgnoreLine"/>).</summary>
    public IReadOnlyList<IRoomTextCapture> Captures => _captures;

    internal void AddCapture(IRoomTextCapture capture) => _captures.Add(capture);

    internal void RemoveCapture(IRoomTextCapture capture) => _captures.Remove(capture);

    /// <summary><c>#NOMAP</c>: every attached text capture ignores this line.</summary>
    public void IgnoreLine(string text)
    {
        foreach (var c in _captures) c.IgnoreLine(text);
    }

    /// <summary>The direction at the top of the queue (<c>%lastdir</c>), or null.</summary>
    public PendingMove? NextPendingMove => _queue.Count > 0 ? _queue[0] : null;

    /// <summary>Where the character will be once all queued moves succeed (or -1 when unknown).</summary>
    public int PredictedRoomId
    {
        get
        {
            if (_queue.Count == 0) return _currentRoomId;
            return _queue[^1].ExpectedRoomId;
        }
    }

    /// <summary>Sets the current room without moving (#TELEPORT). Clears the queue unless <paramref name="clearQueue"/> is false.</summary>
    public bool SetCurrentRoom(int roomId, bool clearQueue = true)
    {
        if (roomId != -1 && Database.GetRoom(roomId) is null) return false;
        if (clearQueue) ClearQueue();
        _fastInFlight.Clear(); // room output still on its way belongs to where we were
        PendingLook = null;
        ChangeRoom(roomId, RoomChangeReason.Teleported, null);
        return true;
    }

    /// <summary>
    /// Moves the marker one step along an existing link without sending anything (<c>#MOVE dir</c>). Returns false when
    /// there is no such link.
    /// </summary>
    public bool Move(string direction, bool clearQueue = false)
    {
        var from = _currentRoomId;
        if (from < 0) return false;
        var exit = FindMoveExit(from, direction);
        if (exit is null || exit.IsStub) return false;
        if (clearQueue) ClearQueue();
        ChangeRoom(exit.ToId, RoomChangeReason.Moved, exit);
        return true;
    }

    /// <summary>The exit a movement command follows from a room: an exit command first, then a direction (stubs included).</summary>
    public MapExit? FindMoveExit(int roomId, string direction)
    {
        var exit = Database.FindExitByCommand(roomId, direction.Trim());
        if (exit is null && Directions.TryGetDirection(direction.Trim(), out var dir)) exit = FindDirectionExit(roomId, dir);
        if (exit is null && MapDirs.TryParse(direction.Trim(), out var md) && md.IsStandard()) exit = FindDirectionExit(roomId, md);
        return exit;
    }

    /// <summary>Confirms the oldest queued move without room data (<c>#OK</c>, dark rooms).</summary>
    public TrackResult ConfirmMove() => OnRoomInfo(new RoomObservation { Source = "#OK" });

    // ------------------------------------------------------------------ room arrival

    /// <summary>
    /// Processes room data from the MUD: pops the oldest queued move, identifies the room (vnum → expected link → name,
    /// exits and zone fallbacks), and in Map mode creates rooms and links for unknown territory.
    /// </summary>
    public TrackResult OnRoomInfo(RoomObservation observation)
    {
        if (Options.FastMoves && Mode == MapperMode.Follow && _queue.Count == 0 && PendingLook is null)
        {
            LastObservation = observation;
            // cMUD: "In Fast mode, the vNum will only update if you move one step at a time."
            if (_fastInFlight.TryDequeue(out var step) && step.Single && Database.GetRoom(step.RoomId) is { } reached)
                UpdateVnumOnWalk(reached, observation);
            return new TrackResult(TrackOutcome.Stayed, CurrentRoom);
        }
        if (_ignoreRoomInfo > 0 && Mode != MapperMode.Off)
        {
            _ignoreRoomInfo--;
            LastObservation = observation;
            return new TrackResult(TrackOutcome.Stayed, CurrentRoom);
        }
        // Automatic step confirmation disabled: during a walk only #OK confirms the step waiting in the queue.
        if (StepRule == StepConfirmation.None && _queue.Count > 0 && observation.Source != "#OK")
        {
            LastObservation = observation;
            return new TrackResult(TrackOutcome.Stayed, CurrentRoom);
        }
        var forced = _forcedRoomId;
        _forcedRoomId = -1;
        var result = Identify(observation, forced);
        // The move now at the head of the queue may lead into a Force Entry room.
        ConfirmForcedMoves();
        return result;
    }

    private TrackResult Identify(RoomObservation observation, int forcedRoomId)
    {
        if (Mode == MapperMode.Off) return new TrackResult(TrackOutcome.Stayed, CurrentRoom);
        PendingMove? move = null;
        if (_queue.Count > 0)
        {
            move = _queue[0];
            _queue.RemoveAt(0);
            QueueChanged?.Invoke(this, EventArgs.Empty);
        }
        // %parsemode: brief never uses descriptions, look only uses them from look output (no move).
        if (observation.Description is not null && (Options.ParseMode == 1 || Options.ParseMode == 2 && move is not null))
            observation = observation with { Description = null };
        LastObservation = observation;

        if (move is null && PendingLook is { } look && observation.Source != "#OK")
        {
            PendingLook = null;
            return look == MapLookMode.Find ? FindFromLook(observation) : ReloadFromLook(observation);
        }

        var fromId = _currentRoomId;
        var from = Database.GetRoom(fromId);
        var exit = move is null ? null : ResolveExit(move, fromId);
        var expected = exit is not null && !exit.IsStub ? Database.GetRoom(exit.ToId) : null;
        if (expected is null && move?.Portal is { } portal) expected = Database.GetRoom(portal.ToId);

        // 1. Identify by vnum.
        MapRoom? target = null;
        if (Options.UseVnumMatching && observation.Vnum is { } vnum)
            target = FindByVnum(vnum, observation.Zone, expected, from, observation);

        // 2. The link we expected to follow.
        var mismatch = false;
        if (target is null && expected is not null)
        {
            if (StepMatches(expected, observation)) target = expected;
            else
            {
                // Several links in that direction? Pick one whose destination matches.
                var alt = move is null ? null : Database.ExitsFrom(fromId)
                    .Where(e => !e.IsStub && e != exit && (e.Direction == move.Direction || e.Command.Equals(move.Command, StringComparison.OrdinalIgnoreCase)))
                    .Select(e => Database.GetRoom(e.ToId)).FirstOrDefault(r => r is not null && StepMatches(r, observation));
                if (alt is not null) target = alt;
                else
                {
                    target = expected; // trust the map, but report the mismatch
                    mismatch = true;
                }
            }
        }

        // 3. No move: "look", or an unsolicited room change.
        if (target is null && move is null)
        {
            // A Force Entry room was entered without waiting for the MUD: its room text is taken as that room's.
            if (from is not null && (observation.Name is null || NameMatches(from, observation) || forcedRoomId == fromId))
                return Finish(new TrackResult(TrackOutcome.Stayed, from), from, observation, null, fromId);
            var located = LocateByText(observation);
            if (located is not null)
            {
                ChangeRoom(located.Id, RoomChangeReason.Relocated, null);
                return new TrackResult(TrackOutcome.Relocated, located);
            }
            return new TrackResult(TrackOutcome.Lost, from);
        }

        // 4. Unknown territory.
        if (target is null && move is not null)
        {
            if (Mapping && from is not null)
                return CreateOrConnect(move, from, exit, observation);
            var located = LocateByText(observation);
            if (located is not null)
            {
                ChangeRoom(located.Id, RoomChangeReason.Relocated, null);
                return new TrackResult(TrackOutcome.Relocated, located, move);
            }
            return new TrackResult(TrackOutcome.Lost, from, move);
        }

        var outcome = move is null
            ? (target!.Id == fromId ? TrackOutcome.Stayed : TrackOutcome.Relocated)
            : (target!.Id == expected?.Id ? TrackOutcome.Moved : TrackOutcome.Relocated);
        var result = new TrackResult(outcome, target, move, mismatch);

        // In Map mode, record a newly discovered link (e.g. vnum match without an existing exit).
        if (Mapping && move is not null && from is not null && target.Id != from.Id &&
            (exit is null || exit.IsStub) && move.Portal is null)
        {
            using (RecordScope())
                exit = CreateLink(move, from, target, observation, exit);
            result = result with { Outcome = TrackOutcome.Moved };
        }
        else if (exit is not null && !exit.Tested && Mapping && exit.ToId == target.Id)
        {
            using (RecordScope()) Editor.SetProperty(exit, nameof(MapExit.Tested), true);
        }

        return Finish(result, target, observation, exit is not null && exit.ToId == target.Id ? exit : null, fromId);
    }

    /// <summary><c>#LOOK</c>: loads the observed name, description and exits into the current room.</summary>
    private TrackResult ReloadFromLook(RoomObservation obs)
    {
        var room = CurrentRoom;
        if (room is null) return FindFromLook(obs);
        // With the map locked (Edit map off), #LOOK writes nothing: it only finds where you are, as #FIND does. (A session
        // in Follow mode with the marker on the wrong room once renamed that room and gave it the other room's exits.)
        if (!Editor.CanWrite) return FindFromLook(obs);
        // The MUD's number is another room's real vnum: the marker is on the wrong room (two rooms of the same name), and
        // writing this text into it would corrupt the map. Find the room it describes instead, as #FIND does.
        if (obs.Vnum is { } seen && Database.RoomsByVnum(seen).Any(r => r.Id != room.Id && (r.Flags & RoomFlags.RealVnum) != 0))
            return FindFromLook(obs);
        using (RecordScope())
        using (Editor.Group("Look"))
        {
            if (obs.Name is { Length: > 0 } name && room.Name != name) Editor.SetProperty(room, nameof(MapRoom.Name), name);
            if (obs.Description is { Length: > 0 } desc && room.Description != desc) Editor.SetProperty(room, nameof(MapRoom.Description), desc);
            // The MUD's number goes into the room unless another room of the zone has it, or any room has it as its real
            // vnum (flag 1024: then the marker is in the wrong room, and overwriting would give two rooms one vnum, as a
            // session did to the user's 2021 map: room 5993 took the Aardwolf Plaza Hotel's 26151 from room 803).
            if (obs.Vnum is { } v && room.Vnum != v &&
                !Database.RoomsByVnum(v).Any(r => r.Id != room.Id && (r.ZoneId == room.ZoneId || (r.Flags & RoomFlags.RealVnum) != 0)))
            {
                Editor.SetProperty(room, nameof(MapRoom.Vnum), v);
                Editor.SetProperty(room, nameof(MapRoom.Flags), room.Flags | RoomFlags.RealVnum);
            }
            if (obs.Flags is { } flags && room.UserString != flags) Editor.SetProperty(room, nameof(MapRoom.UserString), flags);
            if (obs.Exits is not null) AddObservedExits(room, obs);
            var cleared = room.Flags & ~RoomFlags.ReloadAll;
            if (cleared != room.Flags) Editor.SetProperty(room, nameof(MapRoom.Flags), cleared);
        }
        return new TrackResult(TrackOutcome.Stayed, room);
    }

    /// <summary><c>#FIND</c>: finds the room matching the observed vnum, or name and description, and moves there.</summary>
    private TrackResult FindFromLook(RoomObservation obs)
    {
        var from = CurrentRoom;
        MapRoom? found = null;
        if (obs.Vnum is { } vnum) found = FindByVnum(vnum, obs.Zone, null, from, obs);
        found ??= LocateByText(obs, force: true);
        if (found is null) return new TrackResult(TrackOutcome.Lost, from);
        if (found.Id == _currentRoomId) return new TrackResult(TrackOutcome.Stayed, found);
        ClearQueue();
        ChangeRoom(found.Id, RoomChangeReason.Relocated, null);
        return new TrackResult(TrackOutcome.Relocated, found);
    }

    private TrackResult Finish(TrackResult result, MapRoom room, RoomObservation obs, MapExit? via, int previous)
    {
        if (Mapping) UpdateRoomFromObservation(room, obs);
        // cMUD v3: "automatically update the vNum of rooms on your existing maps as you walk around in Map mode and Safe or
        // Slow speedwalking mode" (help, GMCP Support): a step confirmed along a link records the MUD's number.
        else if (Mode == MapperMode.Follow && result.Outcome == TrackOutcome.Moved && via is not null) UpdateVnumOnWalk(room, obs);
        if (room.Id != previous)
            ChangeRoom(room.Id, result.Outcome == TrackOutcome.Created ? RoomChangeReason.Created
                : result.Outcome == TrackOutcome.Relocated ? RoomChangeReason.Relocated : RoomChangeReason.Moved, via);
        return result;
    }

    // ------------------------------------------------------------------ automapping

    private TrackResult CreateOrConnect(PendingMove move, MapRoom from, MapExit? stub, RoomObservation obs)
    {
        using var scope = RecordScope();
        using var group = Editor.Group("Map room");
        var zone = ChooseZone(from, obs);
        var placeDir = move.Placement ?? (move.Direction.IsStandard() ? move.Direction : (MapDir?)null);
        var (x, y, z) = zone.Id == from.ZoneId
            ? PlaceNear(from, zone, placeDir)
            : (0, 0, 0);

        // ConnectStub / AlwaysConnect: an existing room at the target position.
        MapRoom? existing = null;
        if (zone.Id == from.ZoneId && placeDir is { } pd)
        {
            var (tx, ty, tz) = Offset(from, zone, pd);
            foreach (var r in Database.RoomsAt(zone.Id, tx, ty, tz))
            {
                if (Options.AlwaysConnect) { existing = r; break; }
                if (!Options.ConnectStub || !NameMatches(r, obs)) continue;
                var back = pd.Reverse();
                var backExit = back == MapDir.None ? null : FindDirectionExit(r.Id, back);
                if (backExit is null || backExit.IsStub || backExit.ToId == from.Id) { existing = r; break; }
            }
        }

        if (existing is not null)
        {
            var link = CreateLink(move, from, existing, obs, stub);
            group.Dispose();
            return Finish(new TrackResult(TrackOutcome.Moved, existing, move), existing, obs, link, from.Id);
        }

        var room = Editor.AddRoom(zone.Id, x, y, z, obs.Name ?? "", obs.Description ?? "", obs.Vnum);
        if (obs.Vnum is not null) Editor.SetProperty(room, nameof(MapRoom.Flags), room.Flags | RoomFlags.RealVnum);
        var via = CreateLink(move, from, room, obs, stub);
        if (Options.CreateStubs && obs.Exits is not null) AddObservedExits(room, obs);
        if (!Options.AutoConnectKeypadOnly) AutoConnect(room, from.Id, exitsObserved: Options.CreateStubs && obs.Exits is not null);
        group.Dispose();
        RoomCreated?.Invoke(this, room);
        return Finish(new TrackResult(TrackOutcome.Created, room, move), room, obs, via, from.Id);
    }

    /// <summary>
    /// cMUD's Auto Connect for a room just made in Map mode: links it both ways to the room one grid step away in each
    /// compass direction (<see cref="TrackerOptions.AutoConnect"/>: all eight, or not the diagonals; never up or down) that
    /// has no link of its own that way. With "Only autoconnect stub exits" (<see cref="TrackerOptions.ConnectStub"/>) the
    /// neighbour must have an unexplored stub pointing back; with <paramref name="exitsObserved"/> (the MUD listed the
    /// room's exits) the room must have that exit. The links are untested. Does nothing outside Map mode, so Follow mode
    /// never changes the map. Returns the number of links made.
    /// </summary>
    public int AutoConnect(MapRoom room, int cameFromId = -1, bool exitsObserved = false)
    {
        if (!Mapping || Options.AutoConnect == AutoConnectMode.None || room.Zone is not { } zone) return 0;
        using var scope = RecordScope();
        using var group = Editor.Group("Auto connect");
        var linked = 0;
        foreach (var dir in MapDirs.Standard)
        {
            if (!dir.IsCompass() || (Options.AutoConnect == AutoConnectMode.NotDiagonals && dir is not (MapDir.North or MapDir.East or MapDir.South or MapDir.West)))
                continue;
            var here = FindDirectionExit(room.Id, dir);
            if (here is { IsStub: false } || (exitsObserved && here is null)) continue;
            var back = dir.Reverse();
            var (x, y, z) = Offset(room, zone, dir);
            foreach (var neighbour in Database.RoomsAt(zone.Id, x, y, z))
            {
                if (neighbour.Id == room.Id || neighbour.Id == cameFromId || neighbour.IsDeleted) continue;
                var theirs = FindDirectionExit(neighbour.Id, back);
                if (theirs is { IsStub: false } || (Options.ConnectStub && theirs is null)) continue;
                Editor.LinkRooms(room.Id, dir, neighbour.Id, back, twoWay: Options.TwoWayLinks, tested: false);
                linked++;
                break;
            }
        }
        return linked;
    }

    private MapExit CreateLink(PendingMove move, MapRoom from, MapRoom to, RoomObservation obs, MapExit? stub)
    {
        var standard = move.Direction.IsStandard() && move.Portal is null;
        var drawDir = standard ? move.Direction : move.Placement ?? MapDir.Other;
        var command = standard ? "" : move.Command;
        var reverse = standard ? move.Direction.Reverse() : MapDir.None;
        var twoWay = Options.TwoWayLinks && reverse != MapDir.None &&
                     (obs.Exits is null || obs.Exits.Any(e => ExitDirection(e) == reverse)) &&
                     FindDirectionExit(to.Id, reverse) is null or { IsStub: true };
        // LinkRooms reuses an unexplored stub in drawDir (the stub parameter), so no duplicate exit is created.
        _ = stub;
        var (forward, back) = Editor.LinkRooms(from.Id, drawDir, to.Id, standard ? reverse : MapDir.None, twoWay, command);
        if (back is null && reverse != MapDir.None && FindDirectionExit(to.Id, reverse) is { IsStub: false, ReverseId: < 0 } existingBack &&
            existingBack.ToId == from.Id)
        {
            // The destination already links back to us (e.g. we went up and now come down): pair the halves.
            Editor.SetProperty(existingBack, nameof(MapExit.ReverseId), forward.Id);
            Editor.SetProperty(forward, nameof(MapExit.ReverseId), existingBack.Id);
        }
        return forward;
    }

    private void AddObservedExits(MapRoom room, RoomObservation obs)
    {
        foreach (var oe in obs.Exits!)
        {
            var dir = ExitDirection(oe);
            if (dir == MapDir.None)
            {
                if (Database.FindExitByCommand(room.Id, oe.Direction) is null)
                    Editor.AddStub(room.Id, MapDir.Other, oe.Direction);
                continue;
            }
            if (FindDirectionExit(room.Id, dir) is not null) continue;
            // GMCP gives destination vnums: link straight to known rooms.
            if (oe.ToVnum is { } tv && FindByVnum(tv, obs.Zone, null, room, null) is { } dest && dest.Id != room.Id)
            {
                var back = FindDirectionExit(dest.Id, dir.Reverse());
                var twoWay = back is null || back.IsStub;
                Editor.LinkRooms(room.Id, dir, dest.Id, dir.Reverse(), twoWay: twoWay && Options.TwoWayLinks, tested: false);
                continue;
            }
            var ex = Editor.AddStub(room.Id, dir);
            if (oe.IsDoor && Options.AutoDoorCreation) Editor.SetProperty(ex, nameof(MapExit.KindId), 1);
        }
    }

    /// <summary>
    /// Map mode: fills in what the room lacks from the observation and applies its reload flags (Room Properties ›
    /// Other: "reload part of the room information the next time the room is entered while in Map Mode"). Each reload
    /// flag is cleared once that part was loaded, so it reloads once. Exits reload by adding the observed exits the room
    /// lacks and removing unexplored stubs the MUD no longer lists (real links stay).
    /// </summary>
    private void UpdateRoomFromObservation(MapRoom room, RoomObservation obs)
    {
        using var scope = RecordScope();
        using var group = Editor.Group("Update room");
        var flags = room.Flags;
        if (obs.Name is { Length: > 0 } name)
        {
            if ((room.Name.Length == 0 || room.ReloadName) && room.Name != name) Editor.SetProperty(room, nameof(MapRoom.Name), name);
            flags &= ~RoomFlags.ReloadName;
        }
        if (obs.Description is { Length: > 0 } desc)
        {
            if ((room.Description.Length == 0 || room.ReloadDescription) && room.Description != desc)
                Editor.SetProperty(room, nameof(MapRoom.Description), desc);
            flags &= ~RoomFlags.ReloadDescription;
        }
        if (obs.Exits is not null)
        {
            if (room.ReloadExits) ReloadExits(room, obs);
            flags &= ~RoomFlags.ReloadExits;
        }
        if (flags != room.Flags) Editor.SetProperty(room, nameof(MapRoom.Flags), flags);
        if (Options.UpdateVnums && obs.Vnum is { } v && room.Vnum != v && (room.Flags & RoomFlags.RealVnum) == 0 &&
            !Database.RoomsByVnum(v).Any(r => r.ZoneId == room.ZoneId && r.Id != room.Id))
        {
            Editor.SetProperty(room, nameof(MapRoom.Vnum), v);
            Editor.SetProperty(room, nameof(MapRoom.Flags), room.Flags | RoomFlags.RealVnum);
        }
        if (obs.Flags is { } userFlags && room.UserString != userFlags) Editor.SetProperty(room, nameof(MapRoom.UserString), userFlags);
    }

    /// <summary>
    /// Records the MUD's room number on <paramref name="room"/> while walking in Follow mode, as cMUD does: when the room has
    /// no real vnum yet (<see cref="RoomFlags.RealVnum"/>), its name matches the MUD's, and no other room of its zone has
    /// that number. The room gets the RealVnum flag, so the number is trusted from then on.
    /// </summary>
    private void UpdateVnumOnWalk(MapRoom room, RoomObservation obs)
    {
        if (!Options.UpdateVnumsWhileFollowing || !Editor.CanWrite || obs.Vnum is not { } v || (room.Flags & RoomFlags.RealVnum) != 0) return;
        if (obs.Name is not { Length: > 0 } || !NameMatches(room, obs)) return;
        if (Database.RoomsByVnum(v).Any(r => r.ZoneId == room.ZoneId && r.Id != room.Id)) return;
        using var scope = RecordScope();
        using var group = Editor.Group("Room vnum");
        if (room.Vnum != v) Editor.SetProperty(room, nameof(MapRoom.Vnum), v);
        Editor.SetProperty(room, nameof(MapRoom.Flags), room.Flags | RoomFlags.RealVnum);
    }

    /// <summary>"Reload exits": adds the observed exits the room lacks and removes the unexplored stubs it no longer lists.</summary>
    private void ReloadExits(MapRoom room, RoomObservation obs)
    {
        AddObservedExits(room, obs);
        var dirs = new HashSet<MapDir>();
        var commands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var oe in obs.Exits!)
        {
            var d = ExitDirection(oe);
            if (d == MapDir.None) commands.Add(oe.Direction.Trim());
            else dirs.Add(d);
        }
        foreach (var stub in Database.ExitsFrom(room.Id).Where(e => e.IsStub).ToList())
        {
            var listed = stub.Command.Length > 0 && !Directions.TryGetDirection(stub.Command, out _)
                ? commands.Contains(stub.Command.Trim())
                : dirs.Contains(stub.Direction);
            if (!listed) Editor.Unlink(stub.Id);
        }
    }

    private MapZone ChooseZone(MapRoom from, RoomObservation obs)
    {
        var fromZone = Database.Zones.Get(from.ZoneId);
        if (obs.Zone is { Length: > 0 } zn)
        {
            if (fromZone is not null && fromZone.Name.Equals(zn, StringComparison.OrdinalIgnoreCase)) return fromZone;
            var match = Database.Zones.FirstOrDefault(z => z.Name.Equals(zn, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
            if (Options.CreateZonesFromObservation) return Editor.AddZone(zn);
        }
        return fromZone ?? Database.Zones.FirstOrDefault() ?? Editor.AddZone("New Zone");
    }

    /// <summary>Grid position one step from <paramref name="from"/> in <paramref name="dir"/> (cMUD spacing: 2 room sizes).</summary>
    public static (int X, int Y, int Z) Offset(MapRoom from, MapZone zone, MapDir dir)
    {
        var (dx, dy, dz) = dir.Delta();
        return (from.X + dx * zone.SpacingX, from.Y + dy * zone.SpacingY, from.Z + dz);
    }

    /// <summary>
    /// Position for a new room: one step in <paramref name="dir"/>; when the direction is unknown (non-standard exit),
    /// the first vacant neighbouring cell (e, s, w, n, diagonals, then two steps away). An occupied target position is
    /// used anyway (the room is stacked, as cMUD does).
    /// </summary>
    public (int X, int Y, int Z) PlaceNear(MapRoom from, MapZone zone, MapDir? dir)
    {
        if (dir is { } d && d.IsStandard()) return Offset(from, zone, d);
        MapDir[] order = [MapDir.East, MapDir.South, MapDir.West, MapDir.North, MapDir.SouthEast, MapDir.SouthWest, MapDir.NorthWest, MapDir.NorthEast];
        for (var ring = 1; ring <= 3; ring++)
            foreach (var o in order)
            {
                var (dx, dy, _) = o.Delta();
                var (x, y) = (from.X + dx * zone.SpacingX * ring, from.Y + dy * zone.SpacingY * ring);
                if (!Database.RoomsAt(zone.Id, x, y, from.Z).Any()) return (x, y, from.Z);
            }
        return (from.X + zone.SpacingX, from.Y + zone.SpacingY, from.Z);
    }

    // ------------------------------------------------------------------ matching helpers

    private MapExit? ResolveExit(PendingMove move, int fromId)
    {
        if (fromId < 0) return null;
        if (move.FromRoomId == fromId && move.Exit is not null && Database.Exits.Contains(move.Exit.Id)) return move.Exit;
        return Database.FindExitByCommand(fromId, move.Command)
               ?? (move.Direction.IsStandard() ? FindDirectionExit(fromId, move.Direction) : null);
    }

    /// <summary>Exit in a standard direction that is traversed with the direction command (no command override).</summary>
    private MapExit? FindDirectionExit(int roomId, MapDir dir)
    {
        MapExit? stub = null;
        foreach (var e in Database.ExitsFrom(roomId))
        {
            if (e.Direction != dir || e.Command.Length > 0 && !Directions.TryGetDirection(e.Command, out _)) continue;
            if (!e.IsStub) return e;
            stub ??= e;
        }
        return stub;
    }

    private MapDir ExitDirection(ObservedExit e) =>
        Directions.TryGetDirection(e.Direction, out var d) ? d : MapDir.None;

    /// <summary>
    /// The room with the MUD's room number <paramref name="vnum"/>, or null. A room whose vnum was loaded from the MUD
    /// (<see cref="RoomFlags.RealVnum"/>) is trusted. Any other room's number may be a zMUD-era per-zone number (cMUD's
    /// <c>RefNum</c> is only meant to be unique within a zone, and old maps number rooms 1, 2, 3… in each zone), so such a
    /// room is only taken when its name matches <paramref name="named"/>'s (never without a name to compare), and never
    /// in place of the <paramref name="expected"/> room of the link just followed when that room's name matches (whatever
    /// number the map gives that room: in maps like the 2009 Aardwolf one it is the room's key copied, in the same range as
    /// the MUD's real numbers).
    /// </summary>
    private MapRoom? FindByVnum(int vnum, string? zoneName, MapRoom? expected, MapRoom? near, RoomObservation? named)
    {
        var candidates = Database.RoomsByVnum(vnum);
        if (candidates.Count == 0)
        {
            var key = vnum.ToString(System.Globalization.CultureInfo.InvariantCulture);
            candidates = Database.Rooms.Where(r => !r.IsDeleted && r.ShortName == key).ToList();
            if (candidates.Count == 0) return null;
        }
        var trusted = candidates.Where(r => (r.Flags & RoomFlags.RealVnum) != 0).ToList();
        if (trusted.Count > 0) candidates = trusted;
        else
        {
            if (named?.Name is not { Length: > 0 }) return null;
            if (expected is not null && !candidates.Contains(expected) && NameMatches(expected, named)) return null;
            candidates = candidates.Where(r => NameMatches(r, named)).ToList();
            if (candidates.Count == 0) return null;
        }
        if (candidates.Count == 1) return candidates[0];
        if (expected is not null && candidates.Contains(expected)) return expected;
        if (zoneName is { Length: > 0 })
        {
            var inZone = candidates.Where(r => Database.Zones.Get(r.ZoneId)?.Name.Equals(zoneName, StringComparison.OrdinalIgnoreCase) == true).ToList();
            if (inZone.Count > 0) return inZone[0];
        }
        if (near is not null)
        {
            var neighbours = Database.ExitsFrom(near.Id).Select(e => e.ToId).ToHashSet();
            var adj = candidates.FirstOrDefault(r => neighbours.Contains(r.Id));
            if (adj is not null) return adj;
            var sameZone = candidates.FirstOrDefault(r => r.ZoneId == near.ZoneId);
            if (sameZone is not null) return sameZone;
        }
        return candidates[0];
    }

    /// <summary>The step confirmation in force: the option during a Safe or Slow walk in Follow mode, else by name.</summary>
    private StepConfirmation StepRule =>
        Speedwalking && Mode == MapperMode.Follow ? Options.StepConfirmation : StepConfirmation.Name;

    /// <summary>
    /// Whether the room a move leads to is the one the MUD shows: by name, or during a walk that matches descriptions by
    /// the first line of the description (by name when either has none).
    /// </summary>
    private bool StepMatches(MapRoom room, RoomObservation obs)
    {
        if (StepRule == StepConfirmation.Description && FirstLine(obs.Description) is { Length: > 0 } seen && FirstLine(room.Description) is { Length: > 0 } known)
            return string.Equals(Normalize(seen), Normalize(known), StringComparison.OrdinalIgnoreCase);
        return NameMatches(room, obs);
    }

    private static string? FirstLine(string? text) =>
        text?.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);

    private bool NameMatches(MapRoom room, RoomObservation obs)
    {
        if (obs.Name is null || room.Name.Length == 0) return true;
        if (!string.Equals(Normalize(room.Name), Normalize(obs.Name), StringComparison.OrdinalIgnoreCase)) return false;
        if (Options.MatchDescription && obs.Description is { Length: > 0 } d && room.Description.Length > 0)
            return string.Equals(Normalize(room.Description), Normalize(d), StringComparison.OrdinalIgnoreCase);
        return true;
    }

    private MapRoom? LocateByText(RoomObservation obs, bool force = false)
    {
        if (!Options.RelocateByDescription && !force || obs.Name is not { Length: > 0 } name) return null;
        var desc = obs.Description;
        if (desc is not { Length: > 0 } && !force) return null;
        var n = Normalize(name);
        var d = desc is { Length: > 0 } ? Normalize(desc) : null;
        MapRoom? found = null;
        foreach (var r in Database.Rooms)
        {
            if (r.IsDeleted || !Normalize(r.Name).Equals(n, StringComparison.OrdinalIgnoreCase)) continue;
            if (d is not null && !Normalize(r.Description).Equals(d, StringComparison.OrdinalIgnoreCase)) continue;
            if (found is not null) return null; // ambiguous
            found = r;
        }
        return found;
    }

    private static string Normalize(string s) =>
        string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private void Enqueue(PendingMove move)
    {
        PendingLook = null; // a #LOOK/#FIND answers only the room it was asked in: a move makes it stale
        if (Options.FastMoves && Mode == MapperMode.Follow)
        {
            // Fast: the move is taken as made, along the map's link, without waiting for the MUD. Nothing is queued.
            if (move.ExpectedRoomId >= 0 && move.ExpectedRoomId != _currentRoomId)
            {
                // A step sent while another is still in flight is part of a run: its room output is not attributed.
                var single = _fastInFlight.Count == 0;
                if (!single)
                {
                    var run = _fastInFlight.ToArray();
                    _fastInFlight.Clear();
                    foreach (var (roomId, _) in run) _fastInFlight.Enqueue((roomId, false));
                }
                _fastInFlight.Enqueue((move.ExpectedRoomId, single));
                ChangeRoom(move.ExpectedRoomId, RoomChangeReason.Moved, move.Exit);
            }
            return;
        }
        _ignoreRoomInfo = 0; // a new move: the MUD's room output is tracked again (see IgnoreRoomInfo)
        _queue.Add(move);
        QueueChanged?.Invoke(this, EventArgs.Empty);
        ConfirmForcedMoves();
    }

    /// <summary>
    /// "Force Entry" (Room Properties › Other: "forces the mapper to move you to this room without checking the MUD
    /// output first"): while the oldest queued move leads along a known link (or portal) into a room with
    /// <see cref="MapRoom.ForceEntry"/>, it is confirmed at once. Room text that then arrives without a queued move is
    /// taken as that room's, even when its name does not match.
    /// </summary>
    private void ConfirmForcedMoves()
    {
        while (Mode != MapperMode.Off && _queue.Count > 0 && _currentRoomId >= 0)
        {
            var move = _queue[0];
            var exit = ResolveExit(move, _currentRoomId);
            var target = exit is { IsStub: false } ? Database.GetRoom(exit.ToId)
                : move.Portal is { } portal ? Database.GetRoom(portal.ToId) : null;
            if (target is not { ForceEntry: true }) return;
            _queue.RemoveAt(0);
            QueueChanged?.Invoke(this, EventArgs.Empty);
            if (exit is { Tested: false } && Mapping && exit.ToId == target.Id)
                using (RecordScope()) Editor.SetProperty(exit, nameof(MapExit.Tested), true);
            var via = exit is not null && exit.ToId == target.Id ? exit : null;
            _forcedRoomId = target.Id;
            ChangeRoom(target.Id, RoomChangeReason.Moved, via);
        }
    }

    private void ChangeRoom(int roomId, RoomChangeReason reason, MapExit? via)
    {
        var previous = _currentRoomId;
        _currentRoomId = roomId;
        if (previous != roomId || reason == RoomChangeReason.Teleported)
            CurrentRoomChanged?.Invoke(this, new RoomChangedEventArgs(previous, roomId, reason, via));
    }

    private IDisposable RecordScope() => new RecordUndoScope(Editor, Options.RecordUndo);

    /// <summary>
    /// Map mode with the map writable: rooms and links are made and updated as you move. With the map locked (the App's
    /// Edit map off, the master switch for every change) Map mode tracks as Follow mode does and writes nothing.
    /// </summary>
    private bool Mapping => Mode == MapperMode.Map && Editor.CanWrite;

    private sealed class RecordUndoScope : IDisposable
    {
        private readonly MapEditor _editor;
        private readonly bool _old;

        public RecordUndoScope(MapEditor editor, bool record)
        {
            _editor = editor;
            _old = editor.RecordUndo;
            editor.RecordUndo = _old && record;
        }

        public void Dispose() => _editor.RecordUndo = _old;
    }
}
