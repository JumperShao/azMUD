using System.Globalization;
using AzMud.Core.Text;

namespace AzMud.App.Output;

/// <summary>
/// cMUD's timestamps (help, "Timestamps"): each line's time in the <c>%time</c> format of the window, or with delta
/// timestamps the time since the previous line "in a very accurate format (sub-millisecond timing)".
/// </summary>
public static class OutputTimestamps
{
    /// <summary>The time in a <c>%time</c> format (<see cref="AzMud.ZScript.ZTime"/>).</summary>
    public static string Format(DateTime time, string format) =>
        AzMud.ZScript.ZTime.Format(time, string.IsNullOrWhiteSpace(format) ? Preferences.PreferenceCatalog.DefaultTimestampFormat : format);

    /// <summary>The time since <paramref name="previous"/> in seconds, to a microsecond (<c>+0.004125</c>); blank for the first line.</summary>
    public static string Delta(StyledLine line, StyledLine? previous)
    {
        if (previous is null) return "";
        var seconds = Math.Max(0, (line.Timestamp - previous.Timestamp).TotalSeconds);
        return "+" + Math.Min(seconds, 9999.999999).ToString("0.000000", CultureInfo.InvariantCulture);
    }
}
