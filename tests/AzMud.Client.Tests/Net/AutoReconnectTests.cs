using AzMud.Client.Net;
using AzMud.Client.Tests.Support;

namespace AzMud.Client.Tests.Net;

/// <summary>cMUD's auto-reconnect: 20 tries, the first 10 ConnTime seconds apart, the rest ConnTime2 apart.</summary>
public class AutoReconnectTests
{
    private sealed class Harness
    {
        public Harness(ReconnectSettings? settings = null)
        {
            Reconnect = new AutoReconnect(Time) { Settings = settings ?? new ReconnectSettings() };
            Reconnect.Reconnecting += (_, _) => Tries.Add(Time.GetUtcNow() - Start);
            Reconnect.GaveUp += (_, _) => GaveUp++;
            Reconnect.Changed += (_, _) => Changes++;
        }

        public ManualTimeProvider Time { get; } = new();
        public DateTimeOffset Start => new(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);
        public AutoReconnect Reconnect { get; }
        public List<TimeSpan> Tries { get; } = new();
        public int GaveUp { get; private set; }
        public int Changes { get; private set; }
    }

    [Fact]
    public void An_unexpected_disconnect_counts_down_and_tries_after_the_first_interval()
    {
        var h = new Harness();
        Assert.True(h.Reconnect.OnDisconnected(unexpected: true));
        Assert.Equal(ReconnectState.Waiting, h.Reconnect.State);
        Assert.Equal(1, h.Reconnect.Attempt);
        Assert.Equal(20, h.Reconnect.MaxAttempts);
        Assert.Equal(10, h.Reconnect.RemainingSeconds);

        h.Time.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(7, h.Reconnect.RemainingSeconds);
        Assert.Empty(h.Tries);
        h.Time.Advance(TimeSpan.FromSeconds(7));
        Assert.Equal([TimeSpan.FromSeconds(10)], h.Tries);
        Assert.Equal(ReconnectState.Connecting, h.Reconnect.State);
        Assert.True(h.Changes >= 10); // one change a second for the countdown

        h.Reconnect.OnConnected();
        Assert.Equal(ReconnectState.Idle, h.Reconnect.State);
        Assert.True(h.Reconnect.Reconnected);
    }

    [Fact]
    public void A_requested_disconnect_or_auto_reconnect_off_never_tries()
    {
        var h = new Harness();
        Assert.False(h.Reconnect.OnDisconnected(unexpected: false));
        var off = new Harness(new ReconnectSettings(Enabled: false));
        Assert.False(off.Reconnect.OnDisconnected(unexpected: true));
        h.Time.Advance(TimeSpan.FromMinutes(10));
        off.Time.Advance(TimeSpan.FromMinutes(10));
        Assert.Empty(h.Tries);
        Assert.Empty(off.Tries);
        Assert.Equal(ReconnectState.Idle, h.Reconnect.State);
    }

    [Fact]
    public void Twenty_tries_then_it_gives_up_with_the_second_interval_after_ten()
    {
        var h = new Harness();
        h.Reconnect.OnDisconnected(unexpected: true);
        for (var i = 0; i < 25 && h.GaveUp == 0; i++)
        {
            h.Time.Advance(TimeSpan.FromSeconds(60));
            if (h.Reconnect.State == ReconnectState.Connecting) h.Reconnect.OnConnectFailed();
        }
        Assert.Equal(20, h.Tries.Count);
        Assert.Equal(1, h.GaveUp);
        Assert.Equal(ReconnectState.Idle, h.Reconnect.State);
        // The first ten 10 s apart (the ManualTimeProvider fires each at its due time), then 60 s apart.
        var gaps = h.Tries.Zip(h.Tries.Skip(1), (a, b) => b - a).ToList();
        Assert.All(gaps.Take(9), g => Assert.True(g <= TimeSpan.FromSeconds(60)));
        Assert.Equal(TimeSpan.FromSeconds(10), h.Tries[0]);
        Assert.Equal(TimeSpan.FromSeconds(60), gaps[^1]);
        h.Time.Advance(TimeSpan.FromHours(1));
        Assert.Equal(20, h.Tries.Count);
    }

    [Fact]
    public void The_retry_count_is_capped_at_cmuds_twenty()
    {
        Assert.Equal(20, new ReconnectSettings(MaxAttempts: 500).Attempts);
        Assert.Equal(1, new ReconnectSettings(MaxAttempts: 0).Attempts);
        var h = new Harness(new ReconnectSettings(FirstInterval: 2, SecondInterval: 5, MaxAttempts: 3));
        h.Reconnect.OnDisconnected(unexpected: true);
        for (var i = 0; i < 10; i++)
        {
            h.Time.Advance(TimeSpan.FromSeconds(5));
            if (h.Reconnect.State == ReconnectState.Connecting) h.Reconnect.OnConnectFailed();
        }
        Assert.Equal(3, h.Tries.Count);
        Assert.Equal(1, h.GaveUp);
    }

    [Fact]
    public void Cancel_and_reconnect_now()
    {
        var h = new Harness();
        h.Reconnect.OnDisconnected(unexpected: true);
        h.Reconnect.Cancel();
        h.Time.Advance(TimeSpan.FromMinutes(5));
        Assert.Empty(h.Tries);
        Assert.Equal(0, h.Reconnect.Attempt);

        h.Reconnect.OnDisconnected(unexpected: true);
        h.Reconnect.ReconnectNow();
        Assert.Single(h.Tries);
        Assert.Equal(ReconnectState.Connecting, h.Reconnect.State);
        // A manual connect meanwhile: not an automatic reconnect.
        h.Reconnect.Cancel();
        h.Reconnect.OnConnected();
        Assert.False(h.Reconnect.Reconnected);
    }

    [Fact]
    public void A_connect_failure_outside_a_series_is_ignored()
    {
        var h = new Harness();
        Assert.False(h.Reconnect.OnConnectFailed());
        h.Time.Advance(TimeSpan.FromMinutes(1));
        Assert.Empty(h.Tries);
    }
}
