using AzMud.Mapper.Pathing;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Walking;

/// <summary>cMUD's speedwalk modes (<c>%walkmode</c>, <c>[Options] MapSpeed</c>).</summary>
public enum WalkMode
{
    /// <summary>All steps are sent at once and the location marker jumps to the destination.</summary>
    Fast = 0,

    /// <summary>All steps are sent at once; the marker moves one room at a time as each step is confirmed.</summary>
    Safe = 1,

    /// <summary>One step is sent; the next is sent once the MUD confirms it (cMUD's recommended mode, <c>#SLOW</c>).</summary>
    Slow = 2,
}

/// <summary>Why a walk ended.</summary>
public enum WalkEndReason
{
    Arrived,
    /// <summary>Stopped by the user or a script.</summary>
    Stopped,
    /// <summary>The location moved to a room that is not on the path.</summary>
    LeftPath,
    /// <summary>The location was set by hand (<c>#TELEPORT</c>, Set Current Position).</summary>
    Teleported,
    /// <summary>A step failed (a failure message or <c>#NODIR</c>) during a Safe walk.</summary>
    Failed,
}

/// <summary>Event data for <see cref="MapWalker.Ended"/>.</summary>
public sealed class WalkEndedEventArgs(MapPath path, WalkEndReason reason) : EventArgs
{
    public MapPath Path { get; } = path;
    public WalkEndReason Reason { get; } = reason;
}

/// <summary>
/// Walks a <see cref="MapPath"/> the way cMUD's mapper does (help, "Speedwalking with the Map"):
/// <list type="bullet">
/// <item><b>Fast</b>: every step is sent at once and the marker jumps to the destination; the MUD's output is ignored
/// (a locked door or a lag spike desyncs the map).</item>
/// <item><b>Safe</b>: the steps are sent in bursts (<see cref="SafeBurst"/>; all at once by default); the marker moves only
/// as the MUD confirms each room, and a blocked step stops the walk. With <see cref="WaitForPromptSafe"/> the next burst
/// goes on the prompt after the last one is confirmed.</item>
/// <item><b>Slow</b>: one step is sent, and the next only when the tracker confirms the room (room data, or <c>#OK</c>).
/// A failed step (failure message, <c>#NODIR</c>) or a step that is not confirmed within <see cref="SlowTimeout"/>
/// pauses the walk (cMUD <c>#STOP</c>: the step is repeated by <see cref="Resume"/>, cMUD <c>#STEP</c>); with
/// <see cref="TimeoutAbortsWalk"/> off, a timed-out step is confirmed instead (<c>#OK</c>). With
/// <see cref="WaitForPromptSlow"/> the next step goes on the prompt after the room is confirmed.</item>
/// </list>
/// The host reports prompts with <see cref="OnPrompt"/>. A prompt wait that gets no prompt within <see cref="SlowTimeout"/>
/// sends the next step anyway (the last one was confirmed). Fast walks never wait. While a Safe or Slow walk is in progress
/// the tracker's <see cref="RoomTracker.Speedwalking"/> is set, so its steps are confirmed as
/// <see cref="TrackerOptions.StepConfirmation"/> says.
/// Sending is left to the host (<see cref="Start"/>'s callback), which reports each movement to the tracker.
/// Single-threaded like the tracker: the timeout is marshalled through <c>post</c>.
/// </summary>
public sealed class MapWalker : IDisposable
{
    private readonly RoomTracker _tracker;
    private readonly TimeProvider _time;
    private readonly Action<Action> _post;
    private Action<IReadOnlyList<PathStep>>? _send;
    private ITimer? _timer;
    private int _stepVersion;
    private bool _teleporting;
    private bool _awaitingPrompt;

    public MapWalker(RoomTracker tracker, TimeProvider? time = null, Action<Action>? post = null)
    {
        _tracker = tracker;
        _time = time ?? TimeProvider.System;
        _post = post ?? (a => a());
    }

    /// <summary>The walk in progress, or null.</summary>
    public MapPath? Path { get; private set; }

    public WalkMode Mode { get; private set; }

    public bool IsWalking => Path is not null;

    /// <summary>A Slow walk waiting for <see cref="Resume"/> (a step failed, timed out, or <see cref="Pause"/>).</summary>
    public bool IsPaused { get; private set; }

    /// <summary>Why the walk is paused ("timed out", "failed"...), or null.</summary>
    public string? PauseReason { get; private set; }

    /// <summary>Steps sent to the MUD.</summary>
    public int StepsSent { get; private set; }

    /// <summary>Steps confirmed (the marker reached the step's room).</summary>
    public int StepsConfirmed { get; private set; }

    /// <summary>Steps not sent yet (Slow walks).</summary>
    public IReadOnlyList<PathStep> UnsentSteps => Path is { } p ? p.Steps.Skip(StepsSent).ToList() : [];

    /// <summary>
    /// Safe walk: how many steps are sent before waiting for the MUD to confirm them all (0 = every step at once). The next
    /// burst goes when the last room of this one is confirmed.
    /// </summary>
    public int SafeBurst { get; set; }

    /// <summary>Slow walk: how long to wait for a step to be confirmed.</summary>
    public TimeSpan SlowTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Slow walk: a timed-out step pauses the walk (cMUD default); off = it is confirmed.</summary>
    public bool TimeoutAbortsWalk { get; set; } = true;

    /// <summary>Safe walk: the next burst is sent on the prompt after the last one is confirmed (cMUD <c>PromptStepSafe</c>).</summary>
    public bool WaitForPromptSafe { get; set; }

    /// <summary>Slow walk: the next step is sent on the prompt after the room is confirmed (cMUD <c>PromptStepSlow</c>).</summary>
    public bool WaitForPromptSlow { get; set; }

    /// <summary>The last step was confirmed and the next waits for the MUD's prompt (<see cref="OnPrompt"/>).</summary>
    public bool IsWaitingForPrompt => _awaitingPrompt;

    /// <summary>The walk started, advanced, paused or resumed.</summary>
    public event EventHandler? Changed;

    /// <summary>The marker reached a room of the path other than the destination (<c>onRoomWalk</c>).</summary>
    public event EventHandler<int>? RoomReached;

    /// <summary>The walk ended (<c>onWalkEnd</c> when it arrived).</summary>
    public event EventHandler<WalkEndedEventArgs>? Ended;

    /// <summary>
    /// Starts walking <paramref name="path"/>. <paramref name="send"/> sends steps to the MUD (all of them, or one for
    /// Slow walks) and reports the movement commands to the tracker. A walk in progress is stopped first.
    /// </summary>
    public void Start(MapPath path, WalkMode mode, Action<IReadOnlyList<PathStep>> send)
    {
        if (IsWalking) End(WalkEndReason.Stopped);
        if (path.Steps.Count == 0) return;
        Path = path;
        Mode = mode;
        _send = send;
        IsPaused = false;
        PauseReason = null;
        _awaitingPrompt = false;
        StepsSent = StepsConfirmed = 0;
        _tracker.Speedwalking = mode != WalkMode.Fast;
        _tracker.CurrentRoomChanged += OnRoomChanged;
        _tracker.MovesCancelled += OnMovesCancelled;
        Changed?.Invoke(this, EventArgs.Empty);

        switch (mode)
        {
            case WalkMode.Slow:
                SendNext();
                break;
            case WalkMode.Safe:
                SendBurst();
                break;
            case WalkMode.Fast:
                StepsSent = path.Steps.Count;
                // cMUD: the marker jumps to the destination at once. The walk's own moves (which, with the tracker's
                // FastMoves, move the marker as they are sent) are not tracked as confirmations.
                _teleporting = true;
                try
                {
                    send(path.Steps);
                    _tracker.SetCurrentRoom(path.Rooms[^1]);
                    // Fast: the MUD's output is ignored. The room text of each step would otherwise move the marker back
                    // along the path (or elsewhere, on a desync); it is skipped until the next move.
                    _tracker.IgnoreRoomInfo(path.Steps.Count);
                }
                finally
                {
                    _teleporting = false;
                }
                StepsConfirmed = path.Steps.Count;
                End(WalkEndReason.Arrived);
                break;
        }
    }

    /// <summary><c>#PAUSE</c>: no further step is sent until <see cref="Resume"/>.</summary>
    public void Pause(string? reason = null)
    {
        if (!IsWalking || IsPaused) return;
        IsPaused = true;
        PauseReason = reason;
        _awaitingPrompt = false; // Resume sends the next step at once
        StopTimer();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary><c>#STEP</c>: resumes a paused Slow walk, sending the step that was not confirmed (or the next one).</summary>
    public void Resume()
    {
        if (!IsWalking || !IsPaused) return;
        IsPaused = false;
        PauseReason = null;
        if (Mode == WalkMode.Slow)
        {
            // The step in flight was not confirmed: send it again.
            if (StepsSent > StepsConfirmed && !_tracker.Queue.Any()) StepsSent = StepsConfirmed;
            if (StepsSent == StepsConfirmed) SendNext();
        }
        else if (Mode == WalkMode.Safe && StepsSent == StepsConfirmed) SendBurst();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The MUD's prompt arrived (or, with cMUD's <c>BlankPrompt</c>, a blank line): a walk waiting for it after a confirmed
    /// step sends the next one. Anything else ignores it (Fast walks, a step still in flight).
    /// </summary>
    public void OnPrompt()
    {
        if (!IsWalking || !_awaitingPrompt || IsPaused) return;
        _awaitingPrompt = false;
        StopTimer();
        SendAfterConfirmation();
    }

    /// <summary>Stops the walk (the commands already sent are not recalled).</summary>
    public void Stop() => End(WalkEndReason.Stopped);

    /// <summary>Safe walk: the next <see cref="SafeBurst"/> steps (or all that are left).</summary>
    private void SendBurst()
    {
        var path = Path!;
        var left = path.Steps.Count - StepsSent;
        if (left <= 0) return;
        var count = SafeBurst > 0 ? Math.Min(SafeBurst, left) : left;
        var steps = path.Steps.Skip(StepsSent).Take(count).ToList();
        StepsSent += count;
        Changed?.Invoke(this, EventArgs.Empty);
        _send!(steps);
    }

    private void SendNext()
    {
        var path = Path!;
        if (StepsSent >= path.Steps.Count) return;
        var step = path.Steps[StepsSent];
        StepsSent++;
        StartTimer();
        Changed?.Invoke(this, EventArgs.Empty);
        _send!([step]);
    }

    private void OnRoomChanged(object? sender, RoomChangedEventArgs e)
    {
        if (Path is not { } path || _teleporting) return;
        if (e.Reason == RoomChangeReason.Teleported)
        {
            End(WalkEndReason.Teleported);
            return;
        }
        var index = IndexOnPath(path, e.CurrentRoomId);
        if (index < 0)
        {
            End(WalkEndReason.LeftPath);
            return;
        }
        if (index > StepsConfirmed) StepsConfirmed = Math.Min(index, StepsSent);
        if (index == path.Rooms.Count - 1)
        {
            StepsConfirmed = path.Steps.Count;
            End(WalkEndReason.Arrived);
            return;
        }
        RoomReached?.Invoke(this, e.CurrentRoomId);
        if (!IsWalking) return; // a handler stopped the walk
        if (Mode == WalkMode.Slow && StepsConfirmed == StepsSent)
        {
            StopTimer();
            if (!IsPaused) Advance();
        }
        else if (Mode == WalkMode.Safe && StepsConfirmed == StepsSent && !IsPaused) Advance();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Every step sent is confirmed: the next goes now, or on the prompt (<see cref="WaitForPromptSafe"/>, <see cref="WaitForPromptSlow"/>).</summary>
    private void Advance()
    {
        if (StepsSent >= Path!.Steps.Count) return;
        if (Mode == WalkMode.Slow ? WaitForPromptSlow : Mode == WalkMode.Safe && WaitForPromptSafe)
        {
            _awaitingPrompt = true;
            StartTimer(); // no prompt in time: the walk goes on
            return;
        }
        SendAfterConfirmation();
    }

    private void SendAfterConfirmation()
    {
        if (Mode == WalkMode.Slow) SendNext();
        else if (Mode == WalkMode.Safe) SendBurst();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnMovesCancelled(object? sender, IReadOnlyList<PendingMove> moves)
    {
        if (!IsWalking || _teleporting) return; // a Fast walk's own jump clears the queue
        if (Mode == WalkMode.Slow)
        {
            if (StepsSent > StepsConfirmed)
            {
                StepsSent = StepsConfirmed; // the failed step is repeated on Resume
                Pause("the move failed");
            }
        }
        // Safe walk: one cancelled move is a failed step (#NODIR, a failure message); a cleared queue (#NODIR 1, a
        // teleport, the queue's clear button) stops the walk.
        else End(moves.Count == 1 ? WalkEndReason.Failed : WalkEndReason.Stopped);
    }

    private int IndexOnPath(MapPath path, int roomId)
    {
        // Search from the last confirmed room onwards, so a path that crosses itself keeps its place.
        for (var i = StepsConfirmed; i < path.Rooms.Count; i++)
            if (path.Rooms[i] == roomId) return i;
        return -1;
    }

    private void StartTimer()
    {
        StopTimer();
        if (SlowTimeout <= TimeSpan.Zero) return;
        var version = ++_stepVersion;
        _timer = _time.CreateTimer(_ => _post(() => OnTimeout(version)), null, SlowTimeout, Timeout.InfiniteTimeSpan);
    }

    private void StopTimer()
    {
        _stepVersion++;
        _timer?.Dispose();
        _timer = null;
    }

    private void OnTimeout(int version)
    {
        if (version != _stepVersion || !IsWalking) return;
        if (_awaitingPrompt)
        {
            // The prompt did not come; the step was confirmed, so the walk goes on.
            _awaitingPrompt = false;
            SendAfterConfirmation();
            return;
        }
        if (Mode != WalkMode.Slow || StepsSent <= StepsConfirmed) return;
        if (TimeoutAbortsWalk)
        {
            // The move may still arrive: drop it from the queue so it cannot be matched to a later room.
            _tracker.MovesCancelled -= OnMovesCancelled;
            try
            {
                _tracker.CancelMove(all: true);
            }
            finally
            {
                _tracker.MovesCancelled += OnMovesCancelled;
            }
            StepsSent = StepsConfirmed;
            Pause("timed out");
        }
        else
        {
            // cMUD: "If disabled ... the slow walk step is automatically confirmed" (#OK).
            _tracker.ConfirmMove();
        }
    }

    private void End(WalkEndReason reason)
    {
        if (Path is not { } path) return;
        StopTimer();
        _tracker.CurrentRoomChanged -= OnRoomChanged;
        _tracker.MovesCancelled -= OnMovesCancelled;
        _tracker.Speedwalking = false;
        _awaitingPrompt = false;
        Path = null;
        IsPaused = false;
        PauseReason = null;
        _send = null;
        Ended?.Invoke(this, new WalkEndedEventArgs(path, reason));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => End(WalkEndReason.Stopped);
}
