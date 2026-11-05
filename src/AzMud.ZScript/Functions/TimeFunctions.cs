using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AzMud.ZScript.Functions;

/// <summary>Date and time functions.</summary>
internal static partial class FunctionRegistrations
{
    /// <summary>cMUD's default %time format.</summary>
    internal const string DefaultTimeFormat = "dddd mmmm d, yyyy h:nn:ss am/pm";

    private static void RegisterTime()
    {
        F("time", c => FormatTime(c.Engine.Options.Time.GetLocalNow().DateTime, c.Has(0) ? c.Text(0) : DefaultTimeFormat));
        Ext("date", "String?", c => FormatTime(c.Engine.Options.Time.GetLocalNow().DateTime, c.Has(0) ? c.Text(0) : "ddddd"),
            "azMUD extension (zMUD compatibility): the date, formatted like %time (default: short date)");
    }

    /// <summary>
    /// Formats a date/time with Delphi <c>FormatDateTime</c> codes, which cMUD's %time uses: <c>d dd ddd dddd ddddd dddddd</c>,
    /// <c>m mm mmm mmmm</c> (minutes after <c>h</c>), <c>yy yyyy</c>, <c>h hh</c>, <c>n nn</c>, <c>s ss</c>, <c>z zzz</c>,
    /// <c>t tt</c>, <c>c</c>, <c>aaa aaaa</c>, <c>am/pm</c> and <c>a/p</c>; quoted text is literal.
    /// </summary>
    internal static string FormatTime(DateTime t, string format)
    {
        var culture = CultureInfo.CurrentCulture;
        // The 12-hour clock comes from an am/pm code; quoted text is literal, so an "am/pm" inside quotes does not count.
        var codes = Regex.Replace(format, "\"[^\"]*(\"|$)|'[^']*('|$)", " ");
        var twelveHour = codes.Contains("am/pm", StringComparison.OrdinalIgnoreCase) || codes.Contains("a/p", StringComparison.OrdinalIgnoreCase) ||
                         codes.Contains("ampm", StringComparison.OrdinalIgnoreCase);
        var sb = new StringBuilder();
        var lastWasHour = false;
        var i = 0;
        while (i < format.Length)
        {
            var ch = format[i];
            if (ch is '"' or '\'')
            {
                var close = format.IndexOf(ch, i + 1);
                if (close < 0) close = format.Length;
                sb.Append(format, i + 1, close - i - 1);
                i = Math.Min(format.Length, close + 1);
                continue;
            }
            if (format.AsSpan(i).StartsWith("am/pm", StringComparison.OrdinalIgnoreCase))
            {
                var ampm = t.Hour < 12 ? "am" : "pm";
                sb.Append(char.IsUpper(ch) ? ampm.ToUpperInvariant() : ampm);
                i += 5;
                continue;
            }
            if (format.AsSpan(i).StartsWith("a/p", StringComparison.OrdinalIgnoreCase))
            {
                var ap = t.Hour < 12 ? "a" : "p";
                sb.Append(char.IsUpper(ch) ? ap.ToUpperInvariant() : ap);
                i += 3;
                continue;
            }
            if (format.AsSpan(i).StartsWith("ampm", StringComparison.OrdinalIgnoreCase))
            {
                sb.Append(t.Hour < 12 ? culture.DateTimeFormat.AMDesignator : culture.DateTimeFormat.PMDesignator);
                i += 4;
                continue;
            }
            var lower = char.ToLowerInvariant(ch);
            var run = 1;
            while (i + run < format.Length && char.ToLowerInvariant(format[i + run]) == lower) run++;
            var hour = twelveHour ? (t.Hour % 12 == 0 ? 12 : t.Hour % 12) : t.Hour;
            switch (lower)
            {
                case 'd':
                    sb.Append(run switch
                    {
                        1 => t.Day.ToString(CultureInfo.InvariantCulture),
                        2 => t.Day.ToString("00", CultureInfo.InvariantCulture),
                        3 => culture.DateTimeFormat.GetAbbreviatedDayName(t.DayOfWeek),
                        4 => culture.DateTimeFormat.GetDayName(t.DayOfWeek),
                        5 => t.ToString("d", culture),
                        _ => t.ToString("D", culture),
                    });
                    break;
                case 'a' when run >= 3:
                    sb.Append(run == 3 ? culture.DateTimeFormat.GetAbbreviatedDayName(t.DayOfWeek) : culture.DateTimeFormat.GetDayName(t.DayOfWeek));
                    break;
                case 'm':
                    if (lastWasHour && run <= 2) sb.Append(run == 1 ? t.Minute.ToString(CultureInfo.InvariantCulture) : t.Minute.ToString("00", CultureInfo.InvariantCulture));
                    else
                        sb.Append(run switch
                        {
                            1 => t.Month.ToString(CultureInfo.InvariantCulture),
                            2 => t.Month.ToString("00", CultureInfo.InvariantCulture),
                            3 => culture.DateTimeFormat.GetAbbreviatedMonthName(t.Month),
                            _ => culture.DateTimeFormat.GetMonthName(t.Month),
                        });
                    break;
                case 'y' or 'e':
                    sb.Append(run <= 2 ? t.ToString("yy", CultureInfo.InvariantCulture) : t.Year.ToString(CultureInfo.InvariantCulture));
                    break;
                case 'h':
                    sb.Append(run == 1 ? hour.ToString(CultureInfo.InvariantCulture) : hour.ToString("00", CultureInfo.InvariantCulture));
                    break;
                case 'n':
                    sb.Append(run == 1 ? t.Minute.ToString(CultureInfo.InvariantCulture) : t.Minute.ToString("00", CultureInfo.InvariantCulture));
                    break;
                case 's':
                    sb.Append(run == 1 ? t.Second.ToString(CultureInfo.InvariantCulture) : t.Second.ToString("00", CultureInfo.InvariantCulture));
                    break;
                case 'z':
                    sb.Append(run >= 3 ? t.Millisecond.ToString("000", CultureInfo.InvariantCulture) : t.Millisecond.ToString(CultureInfo.InvariantCulture));
                    break;
                case 't':
                    sb.Append(run == 1 ? t.ToString("t", culture) : t.ToString("T", culture));
                    break;
                case 'c':
                    sb.Append(t.ToString("d", culture)).Append(' ').Append(t.ToString("T", culture));
                    break;
                default:
                    sb.Append(format, i, run);
                    break;
            }
            lastWasHour = lower == 'h' || lastWasHour && lower is ':' or ' ';
            if (lower is not ('h' or ':' or ' ')) lastWasHour = false;
            i += run;
        }
        return sb.ToString();
    }
}
