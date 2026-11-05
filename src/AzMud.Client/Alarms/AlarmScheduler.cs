using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.Client.Alarms;

/// <summary>
/// Keeps timers in sync with the profile's enabled <see cref="Alarm"/> settings and runs their scripts on the
/// script thread (via <see cref="IClientHost.Schedule"/>). Call <see cref="Refresh"/> whenever settings change,
/// and <see cref="SetConnected"/> when the connection opens/closes (connection-time alarms only run while
/// connected). One-shot (<c>+N</c>) and <see cref="Alarm.Temporary"/> alarms delete themselves after firing.
/// See <see cref="AlarmSchedule"/> for the time pattern syntax.
/// </summary>
public sealed class AlarmScheduler : IAlarmControl, IDisposable
{
    private readonly IClientHost _host;
    private readonly TimeProvider _time;
    private readonly Dictionary<Alarm, Entry> _entries = new(ReferenceEqualityComparer.Instance);
    private DateTimeOffset? _connectedAt;
    private bool _running;

    public AlarmScheduler(IClientHost host, TimeProvider? time = null)
    {
        _host = host;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>An alarm fired (after its script ran).</summary>
    public event Action<Alarm>? AlarmFired;

    /// <summary>True if <paramref name="alarm"/> currently has a pending timer.</summary>
    public bool IsScheduled(Alarm alarm) => _entries.TryGetValue(alarm, out var e) && e.Timer is not null;

    /// <summary>When <paramref name="alarm"/> next fires, if scheduled.</summary>
    public DateTimeOffset? NextDue(Alarm alarm) => _entries.TryGetValue(alarm, out var e) && e.Timer is not null ? e.Due : null;

    /// <summary>Time left until <paramref name="alarm"/> fires (cMUD %alarm), or null if it is not scheduled.</summary>
    public TimeSpan? GetRemaining(Alarm alarm)
    {
        if (!_entries.TryGetValue(alarm, out var e)) return null;
        if (e.SuspendedRemaining is { } r) return r;
        return e.Timer is null ? null : e.Due - _time.GetLocalNow();
    }

    /// <summary>Changes the time left until the next firing only (cMUD %alarm(id, ms)); the pattern applies again afterwards.</summary>
    public bool SetRemaining(Alarm alarm, TimeSpan remaining)
    {
        if (!_entries.TryGetValue(alarm, out var e) || e.Schedule is null) return false;
        if (e.SuspendedRemaining is not null)
        {
            e.SuspendedRemaining = remaining;
            return true;
        }
        e.Timer?.Dispose();
        Arm(alarm, e, _time.GetLocalNow() + remaining);
        return true;
    }

    /// <summary>Pauses an alarm, remembering the time left (cMUD #SUSPEND).</summary>
    public bool Suspend(Alarm alarm)
    {
        if (!_entries.TryGetValue(alarm, out var e) || e.Timer is null) return false;
        e.SuspendedRemaining = e.Due - _time.GetLocalNow();
        e.Timer.Dispose();
        e.Timer = null;
        return true;
    }

    /// <summary>Resumes a suspended alarm (cMUD #RESUME).</summary>
    public bool Resume(Alarm alarm)
    {
        if (!_entries.TryGetValue(alarm, out var e) || e.SuspendedRemaining is not { } remaining) return false;
        e.SuspendedRemaining = null;
        Arm(alarm, e, _time.GetLocalNow() + remaining);
        return true;
    }

    /// <summary>Starts scheduling alarms (and performs an initial <see cref="Refresh"/>).</summary>
    public void Start()
    {
        _running = true;
        Refresh();
    }

    /// <summary>Cancels all timers.</summary>
    public void Stop()
    {
        _running = false;
        foreach (var e in _entries.Values) e.Timer?.Dispose();
        _entries.Clear();
    }

    /// <summary>Connection-time alarms are measured from <paramref name="connectedAt"/>; null when disconnected.</summary>
    public void SetConnected(DateTimeOffset? connectedAt)
    {
        _connectedAt = connectedAt;
        foreach (var (alarm, entry) in _entries.ToList())
        {
            if (entry.Schedule?.Kind != AlarmKind.ConnectionTime) continue;
            entry.Timer?.Dispose();
            _entries.Remove(alarm);
        }
        Refresh();
    }

    /// <summary>Reconciles timers with the settings tree: schedules new/changed alarms and cancels removed/disabled ones.</summary>
    public void Refresh()
    {
        if (!_running) return;
        var active = new HashSet<Alarm>(_host.Profile.Active<Alarm>(), ReferenceEqualityComparer.Instance);

        foreach (var (alarm, entry) in _entries.ToList())
        {
            if (active.Contains(alarm) && entry.Spec == alarm.TimeSpec) continue;
            entry.Timer?.Dispose();
            _entries.Remove(alarm);
        }

        foreach (var alarm in active)
        {
            if (_entries.ContainsKey(alarm)) continue;
            var entry = new Entry(alarm.TimeSpec);
            _entries[alarm] = entry;
            if (!AlarmSchedule.TryParse(alarm.TimeSpec, out var schedule, out var error))
            {
                _host.Error($"Alarm \"{Describe(alarm)}\": {error}");
                continue; // keep the entry so the error is reported once per change
            }
            entry.Schedule = schedule;
            if (schedule.Next(_time.GetLocalNow(), null, _connectedAt) is { } due) Arm(alarm, entry, due);
        }
    }

    private void Arm(Alarm alarm, Entry entry, DateTimeOffset due)
    {
        entry.Due = due;
        var delay = due - _time.GetLocalNow();
        entry.Timer = _host.Schedule(delay < TimeSpan.Zero ? TimeSpan.Zero : delay, () => Fire(alarm, entry));
    }

    private void Fire(Alarm alarm, Entry entry)
    {
        if (!_entries.TryGetValue(alarm, out var current) || current != entry) return; // superseded
        entry.Timer = null;
        var schedule = entry.Schedule!;

        var deletes = alarm.Temporary || schedule.Kind == AlarmKind.Once;
        if (deletes)
        {
            alarm.Parent?.Remove(alarm);
            _entries.Remove(alarm);
        }
        else if (schedule.Next(_time.GetLocalNow(), entry.Due, _connectedAt) is { } next)
        {
            Arm(alarm, entry, next);
        }

        if (alarm.Script.Length > 0)
            _host.RunScript(alarm.Script, alarm.Language, new ScriptContext { Source = alarm });
        AlarmFired?.Invoke(alarm);

        if (deletes) _host.NotifySettingsChanged(alarm);
    }

    private static string Describe(Alarm a) => a.Name.Length > 0 ? a.Name : a.TimeSpec;

    public void Dispose() => Stop();

    private sealed class Entry(string spec)
    {
        public string Spec { get; } = spec;
        public AlarmSchedule? Schedule;
        public DateTimeOffset Due;
        public IDisposable? Timer;
        public TimeSpan? SuspendedRemaining;
    }
}
