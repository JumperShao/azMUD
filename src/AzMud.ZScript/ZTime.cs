namespace AzMud.ZScript;

/// <summary>cMUD's date and time formats (<c>%time</c>), for the rest of the client (timestamps, logs).</summary>
public static class ZTime
{
    /// <summary>cMUD's default <c>%time</c> format.</summary>
    public const string DefaultFormat = Functions.FunctionRegistrations.DefaultTimeFormat;

    /// <summary>
    /// Formats <paramref name="time"/> with <c>%time</c>'s (Delphi <c>FormatDateTime</c>) codes: <c>hh:nn:ss</c>,
    /// <c>zzz</c> milliseconds, <c>yyyy-mm-dd</c>, <c>am/pm</c>, quoted literal text…
    /// </summary>
    public static string Format(DateTime time, string format) =>
        Functions.FunctionRegistrations.FormatTime(time, string.IsNullOrEmpty(format) ? DefaultFormat : format);
}
