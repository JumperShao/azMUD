namespace AzMud.Client.Net;

/// <summary>
/// cMUD's auto-reconnect settings (Preferences › Connection, <c>AutoConnect</c>, <c>ConnTime</c>, <c>ConnTime2</c>): up
/// to <see cref="MaxAttempts"/> tries, the first <see cref="AttemptsPerInterval"/> <see cref="FirstInterval"/> seconds
/// apart and the others <see cref="SecondInterval"/> seconds apart.
/// </summary>
/// <remarks>cMUD always makes 20 tries and never more, "to prevent unattended CMUD sessions left overnight from
/// constantly spamming the MUD server with connect attempts"; azMUD allows fewer, not more.</remarks>
public sealed record ReconnectSettings(bool Enabled = true, int FirstInterval = 10, int SecondInterval = 60, int MaxAttempts = 20)
{
    /// <summary>The tries that use <see cref="FirstInterval"/> (cMUD: the first 10).</summary>
    public const int AttemptsPerInterval = 10;

    /// <summary>cMUD's limit.</summary>
    public const int MostAttempts = 20;

    /// <summary>The wait before try <paramref name="attempt"/> (1-based).</summary>
    public TimeSpan DelayBefore(int attempt) =>
        TimeSpan.FromSeconds(Math.Max(1, attempt <= AttemptsPerInterval ? FirstInterval : SecondInterval));

    /// <summary>The number of tries, within cMUD's limit.</summary>
    public int Attempts => Math.Clamp(MaxAttempts, 1, MostAttempts);
}

/// <summary>What <see cref="AutoReconnect"/> is doing.</summary>
public enum ReconnectState
{
    /// <summary>Nothing: connected, or disconnected for good.</summary>
    Idle,
    /// <summary>Counting down to the next try (<see cref="AutoReconnect.Remaining"/>).</summary>
    Waiting,
    /// <summary>A try is being made (the owner is connecting).</summary>
    Connecting,
}

/// <summary>
/// Automatic reconnection after the connection dropped (cMUD's "Auto reconnect"): counts down to each try, asks its owner
/// to connect (<see cref="Reconnecting"/>), and schedules the next try when one fails, until
/// <see cref="ReconnectSettings.Attempts"/> tries were made (<see cref="GaveUp"/>). It never starts after a disconnect
/// the user or a script asked for; the owner says which disconnects were unexpected.
/// </summary>
/// <remarks>
/// UI-free. The countdown runs on <see cref="TimeProvider"/> timers (one tick a second, so a countdown can be shown), and
/// every callback goes through the <c>post</c> action, which moves it to the owner's thread.
/// </remarks>
public sealed class AutoReconnect : IDisposable
{
    private readonly TimeProvider _time;
    private readonly Action<Action> _post;
    private ITimer? _timer;
    private DateTimeOffset _due;
    private int _generation;

    public AutoReconnect(TimeProvider? time = null, Action<Action>? post = null)
    {
        _time = time ?? TimeProvider.System;
        _post = post ?? (a => a());
    }

    /// <summary>The settings used for the next disconnect (read again for each one).</summary>
    public ReconnectSettings Settings { get; set; } = new();

    public ReconnectState State { get; private set; }

    /// <summary>The try being waited for or made (1-based); 0 when idle.</summary>
    public int Attempt { get; private set; }

    /// <summary>The tries of this series (<see cref="ReconnectSettings.Attempts"/> when it started).</summary>
    public int MaxAttempts { get; private set; }

    /// <summary>The time left before the next try (zero unless <see cref="ReconnectState.Waiting"/>).</summary>
    public TimeSpan Remaining => State == ReconnectState.Waiting && _due > _time.GetUtcNow() ? _due - _time.GetUtcNow() : TimeSpan.Zero;

    /// <summary>Whole seconds left (rounded up), for a countdown.</summary>
    public int RemainingSeconds => (int)Math.Ceiling(Remaining.TotalSeconds);

    /// <summary>The current connection was made by an automatic try (cMUD's yellow tab dot).</summary>
    public bool Reconnected { get; private set; }

    /// <summary>A try is waiting or being made.</summary>
    public bool IsActive => State != ReconnectState.Idle;

    /// <summary>The state or the countdown changed (every second while waiting).</summary>
    public event EventHandler? Changed;

    /// <summary>Time for a try: the owner connects, then reports <see cref="OnConnected"/> or <see cref="OnConnectFailed"/>.</summary>
    public event EventHandler? Reconnecting;

    /// <summary>The last try failed: no more tries.</summary>
    public event EventHandler? GaveUp;

    /// <summary>
    /// The connection closed. <paramref name="unexpected"/>: the MUD closed it or the network failed, and nobody asked for
    /// it (not Disconnect, #DISCONNECT or a quit command). Starts the countdown when that is so and auto-reconnect is on;
    /// otherwise stops any countdown. Returns true when a try was scheduled.
    /// </summary>
    public bool OnDisconnected(bool unexpected)
    {
        Reconnected = false;
        if (!unexpected || !Settings.Enabled)
        {
            Cancel();
            return false;
        }
        if (State == ReconnectState.Connecting) return ScheduleNext(); // dropped again right after a try
        Stop();
        Attempt = 0;
        MaxAttempts = Settings.Attempts;
        return ScheduleNext();
    }

    /// <summary>A try failed to connect: the next one is scheduled (or the series ends). False when nothing was scheduled.</summary>
    public bool OnConnectFailed() => State == ReconnectState.Connecting && ScheduleNext();

    /// <summary>The session connected (by a try, or by the user).</summary>
    public void OnConnected()
    {
        var automatic = State == ReconnectState.Connecting;
        Stop();
        State = ReconnectState.Idle;
        Attempt = 0;
        Reconnected = automatic;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Stops the countdown (the Cancel link, Disconnect, a manual reconnect, closing the session).</summary>
    public void Cancel()
    {
        if (State == ReconnectState.Idle) return;
        Stop();
        State = ReconnectState.Idle;
        Attempt = 0;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Makes the try now instead of at the end of the countdown.</summary>
    public void ReconnectNow()
    {
        if (State == ReconnectState.Waiting) Fire();
    }

    private bool ScheduleNext()
    {
        Stop();
        if (Attempt >= MaxAttempts)
        {
            State = ReconnectState.Idle;
            Attempt = 0;
            GaveUp?.Invoke(this, EventArgs.Empty);
            Changed?.Invoke(this, EventArgs.Empty);
            return false;
        }
        Attempt++;
        State = ReconnectState.Waiting;
        _due = _time.GetUtcNow() + Settings.DelayBefore(Attempt);
        var generation = ++_generation;
        _timer = _time.CreateTimer(_ => _post(() => Tick(generation)), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void Tick(int generation)
    {
        if (generation != _generation || State != ReconnectState.Waiting) return;
        if (_time.GetUtcNow() >= _due) Fire();
        else Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Fire()
    {
        Stop();
        State = ReconnectState.Connecting;
        Changed?.Invoke(this, EventArgs.Empty);
        Reconnecting?.Invoke(this, EventArgs.Empty);
    }

    private void Stop()
    {
        _generation++;
        _timer?.Dispose();
        _timer = null;
    }

    public void Dispose()
    {
        Stop();
        State = ReconnectState.Idle;
        Attempt = 0;
    }
}
