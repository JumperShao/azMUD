using System.Globalization;
using AzMud.Client.Mxp;
using AzMud.Core.Text;

namespace AzMud.Client.Ansi;

/// <summary>
/// cMUD colour specifications as used by trigger "line color" (<c>line=red</c>), colour codes and similar settings:
/// a zMUD colour number (0..15, DOS order: 1 blue, 2 green, 3 cyan, 4 red, 5 magenta, 6 brown, 7 grey, 8..15 bright),
/// an ANSI colour name with an optional <c>high</c>/<c>bright</c>/<c>light</c> prefix, <c>#rrggbb</c>, or an
/// HTML colour name.
/// </summary>
public static class CmudColors
{
    /// <summary>ANSI palette index of each DOS colour number 0..7 (add 8 for the bright half).</summary>
    private static readonly int[] DosToAnsi = [0, 4, 2, 6, 1, 5, 3, 7];

    private static readonly Dictionary<string, int> AnsiNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = 0, ["red"] = 1, ["green"] = 2, ["yellow"] = 3, ["brown"] = 3, ["blue"] = 4, ["magenta"] = 5,
        ["purple"] = 5, ["cyan"] = 6, ["white"] = 7, ["gray"] = 7, ["grey"] = 7, ["silver"] = 7,
    };

    /// <summary>The ANSI palette index (0..15) of a DOS/zMUD colour number (0..15).</summary>
    public static int AnsiIndexOfDos(int dos) => dos is < 0 or > 15 ? 7 : DosToAnsi[dos & 7] + (dos >= 8 ? 8 : 0);

    /// <summary>Parses a colour specification using <paramref name="palette"/> for numbered and named ANSI colours.</summary>
    public static bool TryParse(string? spec, AnsiPalette palette, out RgbColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(spec)) return false;
        var s = spec.Trim().ToLowerInvariant().Replace(",", " ");
        if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n is >= 0 and <= 15)
        {
            color = palette[AnsiIndexOfDos(n)];
            return true;
        }
        var bright = false;
        foreach (var prefix in new[] { "high ", "bright ", "light ", "bold " })
            if (s.StartsWith(prefix, StringComparison.Ordinal))
            {
                bright = true;
                s = s[prefix.Length..].Trim();
                break;
            }
        if (AnsiNames.TryGetValue(s, out var index))
        {
            color = palette[index + (bright ? 8 : 0)];
            return true;
        }
        return !bright && MxpColors.TryParse(s, out color);
    }
}
