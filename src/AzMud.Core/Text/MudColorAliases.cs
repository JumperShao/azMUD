using System.Globalization;
using System.Text.RegularExpressions;

namespace AzMud.Core.Text;

/// <summary>
/// Converts MUD-style <c>$TOKEN$</c> colour aliases into ANSI SGR sequences for local script output.
/// Supports 16-colour foreground/background/high aliases, <c>$NOR$</c> reset, <c>$BNK$</c> blink,
/// <c>$REV$</c> reverse video, 256-colour <c>$C&lt;n&gt;$</c>/<c>$BC&lt;n&gt;$</c> and
/// 24-bit RGB <c>$#RRGGBB$</c>/<c>$B#RRGGBB$</c>.
/// Unrecognised tokens are left untouched; no trailing reset is appended.
/// </summary>
/// <remarks>
/// Runs at every local-output entry point: the zScript <c>DisplayText</c> parser and the client's
/// <c>ParseLocal</c> (Lua <c>print</c>/<c>Print</c>/<c>azmud.say</c>, <c>#SHOW</c>/<c>#SHOWPROMPT</c>).
/// Lines received from the server go through <c>AnsiParser</c> directly and are not converted.
/// </remarks>
public static partial class MudColorAliases
{
    private const string Esc = "\u001b[";

    private static readonly Dictionary<string, string> Fixed = BuildFixed();

    [GeneratedRegex(@"\$(.*?)\$")]
    private static partial Regex TokenPattern();

    /// <summary>Replaces every recognised <c>$TOKEN$</c> with its ANSI SGR sequence.</summary>
    public static string Parse(string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('$') < 0) return text;
        return TokenPattern().Replace(text, static m => Convert(m.Groups[1].Value, m.Value));
    }

    private static string Convert(string token, string original)
    {
        if (Fixed.TryGetValue(token, out var sgr)) return sgr;

        // 24-bit RGB: $#RRGGBB$ (foreground) and $B#RRGGBB$ (background). 3-digit #RGB shorthand is allowed.
        if (token.Length > 0 && token[0] == '#' && TryParseRgb(token.AsSpan(1), out var rgb))
            return $"{Esc}38;2;{rgb.R};{rgb.G};{rgb.B}m";
        if (token.Length > 1 && token[0] == 'B' && token[1] == '#' && TryParseRgb(token.AsSpan(2), out rgb))
            return $"{Esc}48;2;{rgb.R};{rgb.G};{rgb.B}m";

        // 256-colour foreground: $C<n>$. BC-prefixed tokens never match this (they start with B).
        if (token.Length > 1 && token[0] == 'C' && TryParse256(token.AsSpan(1), out var n))
            return $"{Esc}38;5;{n}m";

        // 256-colour background: $BC<n>$.
        if (token.Length > 2 && token[0] == 'B' && token[1] == 'C' && TryParse256(token.AsSpan(2), out n))
            return $"{Esc}48;5;{n}m";

        return original;
    }

    /// <summary>
    /// Parses a 1-3 digit value: decimal first, then hexadecimal if it contains A-F; clamped to 0-255.
    /// </summary>
    private static bool TryParse256(ReadOnlySpan<char> raw, out int value)
    {
        value = 0;
        if (raw.Length is < 1 or > 3) return false;

        var allDigits = true;
        var allHex = true;
        foreach (var c in raw)
        {
            if (!char.IsAsciiDigit(c)) allDigits = false;
            if (!char.IsAsciiHexDigit(c)) allHex = false;
        }

        if (allDigits)
        {
            if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out value)) return false;
        }
        else if (allHex)
        {
            if (!int.TryParse(raw, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value)) return false;
        }
        else return false;

        return value is >= 0 and <= 255;
    }

    /// <summary>Parses a validated 3- or 6-digit hexadecimal RGB value.</summary>
    private static bool TryParseRgb(ReadOnlySpan<char> raw, out RgbColor color)
    {
        color = default;
        if (raw.Length is not (3 or 6)) return false;
        foreach (var c in raw)
            if (!char.IsAsciiHexDigit(c)) return false;
        color = RgbColor.FromHex(new string(raw));
        return true;
    }

    private static Dictionary<string, string> BuildFixed()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        string[] fg = ["BLK", "RED", "GRN", "YEL", "BLU", "MAG", "CYN", "WHT"];
        for (var i = 0; i < fg.Length; i++)
        {
            var code = 30 + i;
            map[fg[i]] = $"{Esc}{code}m";
            map["B_" + fg[i]] = $"{Esc}{code + 10}m";
        }
        string[] hi = ["HIK", "HIR", "HIG", "HIY", "HIB", "HIM", "HIC", "HIW"];
        for (var i = 0; i < hi.Length; i++)
            map[hi[i]] = $"{Esc}{90 + i}m";
        map["NOR"] = Esc + "0m";
        map["BNK"] = Esc + "5m"; // slow blink; $NOR$ (SGR 0) turns it off
        map["REV"] = Esc + "7m"; // reverse video; $NOR$ (SGR 0) turns it off
        return map;
    }
}
