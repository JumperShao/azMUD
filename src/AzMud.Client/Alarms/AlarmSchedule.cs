using System.Globalization;

namespace AzMud.Client.Alarms;

public enum AlarmKind
{
    /// <summary>Fires whenever the wall clock matches the <c>h:m:s</c> field pattern ("*5", "30", "3:00:00", "*5:00").</summary>
    Clock,
    /// <summary>Leading <c>-</c>: fires every <see cref="AlarmSchedule.Interval"/> of connection time ("-30:00"); a
    /// pattern with wildcards is matched against the elapsed connection time instead.</summary>
    ConnectionTime,
    /// <summary>Leading <c>+</c>: fires once, <see cref="AlarmSchedule.Interval"/> after being set, then the alarm deletes itself.</summary>
    Once,
}

/// <summary>One field of an alarm time pattern: a value, <c>*</c> (any) or <c>*N</c> (value divisible by N).</summary>
/// <param name="IsWildcard">True for <c>*</c> and <c>*N</c>.</param>
/// <param name="Value">The value (or divisor). For the seconds field it is in milliseconds.</param>
public readonly record struct AlarmField(bool IsWildcard, long Value)
{
    public static readonly AlarmField Any = new(true, 0);

    public bool IsAny => IsWildcard && Value == 0;

    public bool Matches(long v) => IsWildcard ? Value == 0 || v % Value == 0 : v == Value;

    /// <summary>All matching values in [0, limit) in ascending order (seconds: step is one second for "*").</summary>
    public IEnumerable<long> Candidates(long limit, long anyStep = 1)
    {
        if (!IsWildcard)
        {
            if (Value < limit) yield return Value;
            yield break;
        }
        var step = Value == 0 ? anyStep : Value;
        for (var v = 0L; v < limit; v += step) yield return v;
    }

    public override string ToString() => IsWildcard ? Value == 0 ? "*" : "*" + Value : Value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// A parsed zMUD/cMUD <c>#ALARM</c> time pattern (cMUD help, "#ALARM").
/// </summary>
/// <remarks>
/// <para>The pattern is <c>hours:minutes:seconds</c>; hours and minutes are optional and default to <c>*</c>. Each field
/// is a number, <c>*</c> (any value) or <c>*N</c> (matches when the value is divisible by N). Seconds may be
/// fractional (millisecond resolution). Examples: <c>*5</c> every 5 seconds; <c>30</c> at 30 seconds past every
/// minute; <c>*5:00</c> every 5 minutes; <c>10:30</c> at 10 minutes 30 seconds past every hour; <c>3:00:00</c> daily
/// at 3am local time.</para>
/// <para>A leading <c>+</c> makes a one-shot alarm that fires after the given delay and deletes itself
/// (<c>+5</c>, <c>+1:30</c>). A leading <c>-</c> uses connection time: <c>-30:00</c> fires every 30 minutes of
/// connect time. A repeating alarm cannot fire more often than every half second.</para>
/// </remarks>
public sealed record AlarmSchedule(AlarmKind Kind, AlarmField Hours, AlarmField Minutes, AlarmField Seconds, TimeSpan Interval)
{
    /// <summary>Repeating alarms never fire twice within this interval (cMUD: "the fastest is #alarm 0.501").</summary>
    public static readonly TimeSpan MinimumRepeat = TimeSpan.FromMilliseconds(501);

    public static AlarmSchedule Parse(string spec) =>
        TryParse(spec, out var s, out var error) ? s : throw new FormatException(error);

    public static bool TryParse(string? spec, out AlarmSchedule schedule, out string? error)
    {
        schedule = null!;
        error = null;
        var s = (spec ?? "").Trim();
        if (s.Length == 0)
        {
            error = "Alarm time is empty.";
            return false;
        }

        var prefix = s[0] is '+' or '-' ? s[0] : '\0';
        var body = prefix == '\0' ? s : s[1..].Trim();
        var parts = body.Split(':');
        if (parts.Length > 3 || parts.Any(p => p.Trim().Length == 0))
        {
            error = $"Invalid alarm time \"{spec}\" (expected [hours:][minutes:]seconds).";
            return false;
        }

        var fields = new AlarmField[3];
        var offset = 3 - parts.Length;
        for (var i = 0; i < 3; i++)
        {
            if (i < offset)
            {
                fields[i] = AlarmField.Any;
                continue;
            }
            if (!TryParseField(parts[i - offset].Trim(), isSeconds: i == 2, out fields[i]))
            {
                error = $"Invalid alarm time \"{spec}\": bad field \"{parts[i - offset]}\".";
                return false;
            }
        }

        var hasWildcard = fields.Skip(offset).Any(f => f.IsWildcard);
        var interval = TimeSpan.Zero;
        if (!hasWildcard)
        {
            var h = offset == 0 ? fields[0].Value : 0;
            var m = offset <= 1 ? fields[1].Value : 0;
            interval = TimeSpan.FromHours(h) + TimeSpan.FromMinutes(m) + TimeSpan.FromMilliseconds(fields[2].Value);
        }

        switch (prefix)
        {
            case '+':
                if (hasWildcard)
                {
                    error = $"One-shot alarm \"{spec}\" cannot contain wildcards.";
                    return false;
                }
                schedule = new AlarmSchedule(AlarmKind.Once, fields[0], fields[1], fields[2], interval);
                return true;
            case '-':
                if (!hasWildcard && interval <= TimeSpan.Zero)
                {
                    error = $"Invalid connection-time alarm \"{spec}\".";
                    return false;
                }
                schedule = new AlarmSchedule(AlarmKind.ConnectionTime, fields[0], fields[1], fields[2], interval);
                return true;
            default:
                if (fields[0] is { IsWildcard: false, Value: > 23 } || fields[1] is { IsWildcard: false, Value: > 59 } || fields[2] is { IsWildcard: false, Value: >= 60_000 })
                {
                    error = $"Alarm time \"{spec}\" is out of range.";
                    return false;
                }
                schedule = new AlarmSchedule(AlarmKind.Clock, fields[0], fields[1], fields[2], TimeSpan.Zero);
                return true;
        }
    }

    private static bool TryParseField(string text, bool isSeconds, out AlarmField field)
    {
        field = default;
        var wildcard = text.StartsWith('*');
        var number = wildcard ? text[1..] : text;
        if (wildcard && number.Length == 0)
        {
            field = AlarmField.Any;
            return true;
        }
        if (!double.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) || v < 0) return false;
        if (!isSeconds && v != Math.Floor(v)) return false;
        var value = isSeconds ? (long)Math.Round(v * 1000) : (long)v;
        field = new AlarmField(wildcard, value); // "*0" behaves as "*"
        return true;
    }

    /// <summary>
    /// The next time the alarm should fire strictly after <paramref name="after"/>.
    /// </summary>
    /// <param name="after">Usually "now" (local time).</param>
    /// <param name="lastFired">When a repeating alarm last fired (enforces <see cref="MinimumRepeat"/>).</param>
    /// <param name="connectedAt">When the connection was established; required for <see cref="AlarmKind.ConnectionTime"/>.</param>
    /// <returns>The due time, or null if it cannot be determined (e.g. connection time while disconnected).</returns>
    public DateTimeOffset? Next(DateTimeOffset after, DateTimeOffset? lastFired = null, DateTimeOffset? connectedAt = null)
    {
        if (Kind != AlarmKind.Once && lastFired is { } last && after < last + MinimumRepeat - TimeSpan.FromTicks(1))
            after = last + MinimumRepeat - TimeSpan.FromTicks(1);

        switch (Kind)
        {
            case AlarmKind.Once:
                return after + Interval;
            case AlarmKind.ConnectionTime when connectedAt is not { } origin:
                return null;
            case AlarmKind.ConnectionTime when Interval > TimeSpan.Zero:
            {
                var elapsed = after - connectedAt.Value;
                var periods = Math.Floor(elapsed.Ticks / (double)Interval.Ticks) + 1;
                return connectedAt.Value + TimeSpan.FromTicks((long)(periods * Interval.Ticks));
            }
            case AlarmKind.ConnectionTime:
                return NextMatch(connectedAt.Value, after);
            default:
                return NextMatch(new DateTimeOffset(after.Date, after.Offset), after);
        }
    }

    /// <summary>Smallest origin + d days + h:m:s(ms) &gt; <paramref name="after"/> whose fields match.</summary>
    private DateTimeOffset? NextMatch(DateTimeOffset origin, DateTimeOffset after)
    {
        var startDay = Math.Max(0, (long)Math.Floor((after - origin).TotalDays));
        for (var day = startDay; day <= startDay + 2; day++)
        {
            var dayStart = origin + TimeSpan.FromDays(day);
            foreach (var h in Hours.Candidates(24))
            {
                var hourStart = dayStart + TimeSpan.FromHours(h);
                if (hourStart + TimeSpan.FromHours(1) <= after) continue;
                foreach (var m in Minutes.Candidates(60))
                {
                    var minuteStart = hourStart + TimeSpan.FromMinutes(m);
                    if (minuteStart + TimeSpan.FromMinutes(1) <= after) continue;
                    foreach (var ms in Seconds.Candidates(60_000, anyStep: 1000))
                    {
                        var t = minuteStart + TimeSpan.FromMilliseconds(ms);
                        if (t > after) return t;
                    }
                }
            }
        }
        return null;
    }

    public override string ToString() => Kind switch
    {
        AlarmKind.Once => "+" + Interval,
        AlarmKind.ConnectionTime when Interval > TimeSpan.Zero => "-" + Interval,
        _ => $"{(Kind == AlarmKind.ConnectionTime ? "-" : "")}{Hours}:{Minutes}:{Seconds}",
    };
}
