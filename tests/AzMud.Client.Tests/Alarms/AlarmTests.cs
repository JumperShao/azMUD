using AzMud.Client.Alarms;
using AzMud.Client.Tests.Support;
using AzMud.Core.Model;

namespace AzMud.Client.Tests.Alarms;

public class AlarmScheduleTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset? Next(string spec, DateTimeOffset after, DateTimeOffset? last = null, DateTimeOffset? connected = null) =>
        AlarmSchedule.Parse(spec).Next(after, last, connected);

    [Fact]
    public void Missing_hours_and_minutes_are_wildcards()
    {
        var s = AlarmSchedule.Parse("30");
        Assert.Equal(AlarmKind.Clock, s.Kind);
        Assert.True(s.Hours.IsAny);
        Assert.True(s.Minutes.IsAny);
        Assert.Equal(new AlarmField(false, 30_000), s.Seconds);
    }

    [Theory]
    [InlineData("*5", "08:00:05")]           // every 5 seconds
    [InlineData("30", "08:00:30")]           // 30 seconds past every minute
    [InlineData("*5:00", "08:05:00")]        // every 5 minutes
    [InlineData("10:30", "08:10:30")]        // m:s — 10 minutes 30 seconds past every hour
    [InlineData("3:00:00", "2026-01-02 03:00:00")] // daily at 3am
    [InlineData("8:00:00", "2026-01-02 08:00:00")] // exactly now: strictly after, so tomorrow
    [InlineData("*2:*:15", "08:00:15")]
    [InlineData("*0.5", "08:00:00.5")]
    [InlineData("*", "08:00:01")]
    public void Next_clock_match(string spec, string expected)
    {
        var e = expected.Contains('-') ? DateTimeOffset.Parse(expected + "Z") : DateTimeOffset.Parse("2026-01-01 " + expected + "Z");
        Assert.Equal(e, Next(spec, T0));
    }

    [Fact]
    public void Repeating_alarms_cannot_fire_faster_than_half_a_second()
    {
        var first = Next("*0.5", T0)!.Value;
        Assert.Equal(T0.AddMilliseconds(500), first);
        Assert.Equal(T0.AddSeconds(1.5), Next("*0.5", first, last: first)); // 1.0 is too soon
        Assert.Equal(T0.AddSeconds(10), Next("*5", T0.AddSeconds(5), last: T0.AddSeconds(5)));
    }

    [Fact]
    public void One_shot_delays()
    {
        Assert.Equal(AlarmKind.Once, AlarmSchedule.Parse("+5").Kind);
        Assert.Equal(T0.AddSeconds(5), Next("+5", T0));
        Assert.Equal(T0.AddMinutes(1.5), Next("+1:30", T0));
        Assert.Equal(T0.AddHours(1).AddMinutes(2).AddSeconds(3.25), Next("+1:02:03.25", T0));
        Assert.Equal(T0.AddMilliseconds(100), Next("+0.1", T0)); // no minimum for one-shots
    }

    [Fact]
    public void Connection_time_interval()
    {
        var connected = T0.AddMinutes(-10);
        var s = AlarmSchedule.Parse("-30:00");
        Assert.Equal(AlarmKind.ConnectionTime, s.Kind);
        Assert.Equal(TimeSpan.FromMinutes(30), s.Interval);
        Assert.Equal(connected.AddMinutes(30), s.Next(T0, null, connected));
        Assert.Equal(connected.AddMinutes(60), s.Next(connected.AddMinutes(30), connected.AddMinutes(30), connected));
        Assert.Null(s.Next(T0)); // not connected
    }

    [Fact]
    public void Connection_time_with_wildcards_matches_elapsed_time()
    {
        var connected = T0.AddSeconds(3);
        Assert.Equal(connected.AddSeconds(10), Next("-*10", T0.AddSeconds(4), connected: connected));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("1:2:3:4")]
    [InlineData("25:00:00")]
    [InlineData("61")]
    [InlineData("+*5")]
    [InlineData("-0")]
    [InlineData("1.5:00")]
    [InlineData("10::00")]
    public void Invalid_specs(string spec)
    {
        Assert.False(AlarmSchedule.TryParse(spec, out _, out var error));
        Assert.NotNull(error);
        Assert.Throws<FormatException>(() => AlarmSchedule.Parse(spec));
    }
}

public class AlarmSchedulerTests
{
    private readonly SessionHarness _h = new(options: new ClientSessionOptions { PromptTimeout = TimeSpan.Zero });

    private Alarm AddAlarm(string spec, string script, bool temporary = false)
    {
        var a = _h.Profile.Root.Add(new Alarm { TimeSpec = spec, Script = script, Temporary = temporary });
        _h.Session.NotifySettingsChanged(a);
        return a;
    }

    private int Count(string script) => _h.Engine.Executed.Count(e => e == script);

    [Fact]
    public void Repeating_alarm_fires_on_the_pattern()
    {
        var a = AddAlarm("*5", "tick");
        Assert.True(_h.Session.Alarms.IsScheduled(a));
        _h.Advance(TimeSpan.FromSeconds(4.9));
        Assert.Equal(0, Count("tick"));
        for (var i = 0; i < 4; i++) _h.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, Count("tick"));
        for (var i = 0; i < 10; i++) _h.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(3, Count("tick"));
        var ctx = _h.Engine.Executions.First().Context;
        Assert.Same(a, ctx.Source);
    }

    [Fact]
    public void One_shot_alarm_fires_once_and_deletes_itself()
    {
        var a = AddAlarm("+2", "once");
        _h.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(1, Count("once"));
        Assert.Null(a.Parent);
        _h.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(1, Count("once"));
    }

    [Fact]
    public void Temporary_repeating_alarm_is_deleted_after_firing()
    {
        var a = AddAlarm("*1", "temp", temporary: true);
        _h.Advance(TimeSpan.FromSeconds(1));
        _h.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, Count("temp"));
        Assert.DoesNotContain(a, _h.Profile.All<Alarm>());
    }

    [Fact]
    public void Daily_alarm_at_wall_clock_time()
    {
        AddAlarm("8:00:10", "morning"); // harness clock starts at 08:00:00
        _h.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(1, Count("morning"));
        _h.Advance(TimeSpan.FromHours(23));
        Assert.Equal(1, Count("morning"));
        _h.Advance(TimeSpan.FromHours(1));
        Assert.Equal(2, Count("morning"));
    }

    [Fact]
    public void Disabling_or_removing_cancels_and_editing_reschedules()
    {
        var a = AddAlarm("*1", "x");
        a.Enabled = false;
        _h.Session.NotifySettingsChanged(a);
        Assert.False(_h.Session.Alarms.IsScheduled(a));
        _h.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(0, Count("x"));

        a.Enabled = true;
        a.TimeSpec = "+10";
        _h.Session.NotifySettingsChanged(a);
        _h.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(0, Count("x"));
        _h.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, Count("x"));
    }

    [Fact]
    public void Disabled_class_suppresses_alarms()
    {
        var cls = _h.Profile.Root.Add(new ClassFolder { Name = "Timers" });
        var a = cls.Add(new Alarm { TimeSpec = "*1", Script = "x" });
        cls.SetEnabledTree(false); // a folder toggle writes the whole subtree
        _h.Session.NotifySettingsChanged(a);
        _h.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(0, Count("x"));
    }

    [Fact]
    public void Invalid_spec_is_reported_once()
    {
        AddAlarm("nonsense", "x");
        _h.Session.NotifySettingsChanged();
        Assert.Single(_h.Texts, t => t.Contains("Alarm \"nonsense\""));
    }

    [Fact]
    public void Remaining_time_can_be_read_changed_suspended_and_resumed()
    {
        var a = AddAlarm("*10", "x");
        var alarms = _h.Session.Alarms;
        Assert.Equal(TimeSpan.FromSeconds(10), alarms.GetRemaining(a));

        Assert.True(alarms.SetRemaining(a, TimeSpan.FromSeconds(1))); // %alarm(id, 1000)
        _h.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, Count("x"));
        Assert.Equal(TimeSpan.FromSeconds(9), alarms.GetRemaining(a)); // back on the pattern: 08:00:10

        Assert.True(alarms.Suspend(a));
        _h.Advance(TimeSpan.FromSeconds(60));
        Assert.Equal(1, Count("x"));
        Assert.Equal(TimeSpan.FromSeconds(9), alarms.GetRemaining(a));
        Assert.True(alarms.Resume(a));
        _h.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(2, Count("x"));
    }

    [Fact]
    public async Task Connection_time_alarms_run_only_while_connected()
    {
        var a = AddAlarm("-10", "save");
        Assert.False(_h.Session.Alarms.IsScheduled(a));
        _h.Advance(TimeSpan.FromSeconds(3));
        await _h.ConnectAsync();
        Assert.True(_h.Session.Alarms.IsScheduled(a));
        _h.Advance(TimeSpan.FromSeconds(10));
        _h.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(2, Count("save"));

        await _h.Session.DisconnectAsync();
        await _h.WaitUntilAsync(() => !_h.Session.IsConnected);
        Assert.False(_h.Session.Alarms.IsScheduled(a));
    }

    [Fact]
    public void Throwing_alarm_script_does_not_stop_the_alarm()
    {
        _h.Engine.On("boom", _ => throw new InvalidOperationException("alarm failed"));
        AddAlarm("*1", "boom");
        _h.Advance(TimeSpan.FromSeconds(1));
        _h.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(2, Count("boom"));
        Assert.Equal(2, _h.Texts.Count(t => t.Contains("alarm failed")));
    }
}
