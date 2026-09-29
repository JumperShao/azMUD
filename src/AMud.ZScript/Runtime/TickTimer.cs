namespace AMud.ZScript.Runtime;

/// <summary>
/// zMUD's tick timer (<c>#TIMER</c>, <c>#TSET</c>, <c>#TZERO</c>, <c>#T?</c>, <c>%tick</c>): counts down a
/// MUD "tick" interval, warns a few seconds before it (<c>TICK IN 5 SECONDS.</c>, the <c>onTickWarning</c> event
/// and the warning command) and raises <c>onTick</c> when it elapses.
/// </summary>
internal sealed class TickTimer
{
    private readonly ZScriptEngine _engine;
    private IDisposable? _warning;
    private IDisposable? _tick;
    private DateTimeOffset _due;

    public TickTimer(ZScriptEngine engine) => _engine = engine;

    public TimeSpan Interval { get; private set; } = TimeSpan.FromSeconds(60);

    public TimeSpan Margin { get; set; } = TimeSpan.FromSeconds(5);

    public bool Running { get; private set; }

    public bool ShowMessage { get; set; } = true;

    public string? WarningCommand { get; set; }

    /// <summary>Seconds until the next tick (0 when stopped).</summary>
    public int SecondsLeft => Running ? Math.Max(0, (int)Math.Ceiling((_due - _engine.Options.Time.GetUtcNow()).TotalSeconds)) : 0;

    public void SetInterval(TimeSpan interval)
    {
        if (interval > TimeSpan.Zero) Interval = interval;
        Start();
    }

    public void Start()
    {
        Running = true;
        Schedule(Interval);
    }

    public void Stop()
    {
        Running = false;
        _warning?.Dispose();
        _tick?.Dispose();
    }

    /// <summary>#TZERO: restarts the countdown without changing the interval.</summary>
    public void Zero()
    {
        if (Running) Schedule(Interval);
    }

    private void Schedule(TimeSpan left)
    {
        _warning?.Dispose();
        _tick?.Dispose();
        var host = _engine.Host;
        if (host is null) return;
        _due = _engine.Options.Time.GetUtcNow() + left;
        if (left > Margin) _warning = host.Schedule(left - Margin, Warn);
        _tick = host.Schedule(left, Tick);
    }

    private void Warn()
    {
        if (!Running || _engine.Host is not { } host) return;
        if (ShowMessage) host.Show($"TICK IN {(int)Margin.TotalSeconds} SECONDS.");
        host.RaiseEvent("onTickWarning");
        if (!string.IsNullOrWhiteSpace(WarningCommand)) host.ExecuteInput(WarningCommand);
    }

    private void Tick()
    {
        if (!Running || _engine.Host is not { } host) return;
        Schedule(Interval);
        host.RaiseEvent("onTick");
    }
}
