using System.Globalization;
using AzMud.Core.Model;

namespace AzMud.App.Services;

/// <summary>
/// cMUD's Last Connected and Total Time (Edit Session's status bar): when the session last connected and how long it has
/// been connected in all, kept in the profile (<c>azmud.lastConnected</c>, an ISO 8601 UTC time, and
/// <c>azmud.totalSeconds</c>). The session tab records them as its connection opens and ends; an imported cMUD session
/// brings its <c>LastTime</c> and <c>Secs</c> over.
/// </summary>
public static class SessionPlayTime
{
    public const string LastConnectedKey = "azmud.lastConnected";
    public const string TotalSecondsKey = "azmud.totalSeconds";

    /// <summary>When the session last connected, or null when it never has.</summary>
    public static DateTimeOffset? LastConnected(Profile profile) =>
        profile.Options.TryGetValue(LastConnectedKey, out var text)
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
            ? at
            : null;

    /// <summary>How long the session has been connected in all.</summary>
    public static TimeSpan Total(Profile profile) =>
        profile.Options.TryGetValue(TotalSecondsKey, out var text)
        && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.Zero;

    /// <summary>The session connected at <paramref name="at"/>.</summary>
    public static void SetLastConnected(Profile profile, DateTimeOffset at) =>
        profile.Options[LastConnectedKey] = at.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>Adds a connection's length to the total (whole seconds; nothing for a negative or empty span).</summary>
    public static void Add(Profile profile, TimeSpan connected)
    {
        if (connected <= TimeSpan.Zero) return;
        SetTotal(profile, Total(profile) + connected);
    }

    public static void SetTotal(Profile profile, TimeSpan total)
    {
        var seconds = (long)Math.Floor(Math.Max(0, total.TotalSeconds));
        if (seconds == 0) profile.Options.Remove(TotalSecondsKey);
        else profile.Options[TotalSecondsKey] = seconds.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A total as the connection timer shows time: hours:mm:ss (80:05:05).</summary>
    public static string FormatTotal(TimeSpan total) =>
        $"{(long)total.TotalHours}:{total.Minutes:00}:{total.Seconds:00}";

    /// <summary>A time as the sessions list shows it: local, <c>yyyy-MM-dd HH:mm</c>.</summary>
    public static string FormatWhen(DateTimeOffset at, TimeZoneInfo? zone = null) =>
        TimeZoneInfo.ConvertTime(at, zone ?? TimeZoneInfo.Local).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
