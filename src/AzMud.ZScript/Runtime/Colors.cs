using System.Globalization;
using AzMud.Core.Text;

namespace AzMud.ZScript.Runtime;

/// <summary>A parsed zScript colour specification (<c>#COLOR bold,red</c>, <c>#CW $FF8000</c>, <c>%ansi(high,red,blue)</c>).</summary>
public readonly record struct ColorSpec(RgbColor? Foreground, RgbColor? Background, TextAttributes Attributes, bool Bright)
{
    /// <summary>Applies the specification to a style.</summary>
    public TextStyle Apply(TextStyle s) => new(Foreground ?? s.Foreground, Background ?? s.Background, s.Attributes | Attributes) { Link = s.Link, Image = s.Image };
}

/// <summary>
/// Colour names and numbers as used by zMUD/cMUD: the 16 DOS/ANSI colours (with <c>high</c>/<c>bold</c> modifiers),
/// DOS attribute numbers (<c>%color</c>), <c>$RRGGBB</c>/<c>#RRGGBB</c> hex, and the 140 HTML colour names.
/// </summary>
public static class Colors
{
    /// <summary>The 16 colours in DOS attribute order (0 black, 1 blue, 2 green, 3 cyan, 4 red, 5 magenta, 6 brown, 7 gray, 8-15 bright).</summary>
    public static readonly RgbColor[] Dos =
    [
        new(0, 0, 0), new(0, 0, 128), new(0, 128, 0), new(0, 128, 128), new(128, 0, 0), new(128, 0, 128), new(128, 128, 0), new(192, 192, 192),
        new(128, 128, 128), new(0, 0, 255), new(0, 255, 0), new(0, 255, 255), new(255, 0, 0), new(255, 0, 255), new(255, 255, 0), new(255, 255, 255),
    ];

    /// <summary>DOS colour index → ANSI SGR colour offset (30 + n).</summary>
    public static readonly int[] DosToAnsi = [0, 4, 2, 6, 1, 5, 3, 7];

    /// <summary>ANSI colour offset (0-7) → DOS index.</summary>
    public static readonly int[] AnsiToDos = [0, 4, 2, 6, 1, 5, 3, 7];

    private static readonly Dictionary<string, int> DosNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = 0, ["blue"] = 1, ["green"] = 2, ["cyan"] = 3, ["red"] = 4, ["magenta"] = 5, ["brown"] = 6,
        ["gray"] = 7, ["grey"] = 7, ["silver"] = 7, ["yellow"] = 14, ["white"] = 15,
    };

    private static readonly Dictionary<string, RgbColor> Html = BuildHtml();

    /// <summary>True if <paramref name="name"/> is one of the basic zMUD colour names.</summary>
    public static bool TryGetDosIndex(string name, out int index) => DosNames.TryGetValue(name.Trim(), out index);

    /// <summary>The HTML colour names and their colours, by name (the <c>grey</c> spellings left out).</summary>
    public static IEnumerable<KeyValuePair<string, RgbColor>> HtmlColors =>
        Html.Where(p => !p.Key.Contains("grey", StringComparison.Ordinal)).OrderBy(p => p.Key, StringComparer.Ordinal);

    /// <summary>Looks up an HTML colour name (<c>gold</c>, <c>aliceblue</c>...).</summary>
    public static bool TryGetHtml(string name, out RgbColor color) => Html.TryGetValue(name.Trim(), out color);

    public static bool TryParseHex(string s, out RgbColor color)
    {
        color = default;
        s = s.Trim();
        if (s.Length is 7 && s[0] is '$' or '#') s = s[1..];
        else if (s.Length != 6) return false;
        if (!int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return false;
        color = new RgbColor((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    /// <summary>
    /// Parses a colour specification. Returns false if nothing in it is recognised. <paramref name="styles"/>
    /// resolves user styles defined with <c>#STYLE</c>.
    /// </summary>
    public static bool TryParse(string spec, out ColorSpec result, Func<string, ColorSpec?>? styles = null)
    {
        result = default;
        spec = spec.Trim();
        if (spec.Length == 0) return false;
        if (styles?.Invoke(spec) is { } style)
        {
            result = style;
            return true;
        }
        if (long.TryParse(spec, NumberStyles.Integer, CultureInfo.InvariantCulture, out var attr))
        {
            result = FromAttribute(attr);
            return true;
        }

        RgbColor? fg = null, bg = null;
        var attrs = TextAttributes.None;
        var bright = false;
        var any = false;
        foreach (var raw in spec.Split(',', ' ', '|'))
        {
            var word = raw.Trim();
            if (word.Length == 0) continue;
            switch (word.ToLowerInvariant())
            {
                case "high" or "hi" or "bold" or "bright":
                    bright = true;
                    attrs |= TextAttributes.Bold;
                    any = true;
                    continue;
                case "blink":
                    attrs |= TextAttributes.Blink;
                    any = true;
                    continue;
                case "under" or "underline" or "underlined":
                    attrs |= TextAttributes.Underline;
                    any = true;
                    continue;
                case "rev" or "reverse":
                    attrs |= TextAttributes.Reverse;
                    any = true;
                    continue;
                case "italic":
                    attrs |= TextAttributes.Italic;
                    any = true;
                    continue;
                case "default" or "def" or "norm" or "normal" or "reset":
                    fg ??= RgbColor.Default;
                    any = true;
                    continue;
            }
            RgbColor? c = null;
            if (word.StartsWith("mxp", StringComparison.OrdinalIgnoreCase) && TryGetHtml(word[3..], out var mxp)) c = mxp;
            else if (TryGetDosIndex(word, out var dos)) c = Dos[bright && fg is null && dos < 8 ? dos + 8 : dos];
            else if (TryParseHex(word, out var hex)) c = hex;
            else if (TryGetHtml(word, out var html)) c = html;
            else if (int.TryParse(word, out var n) && n is >= 0 and < 16) c = Dos[n];
            if (c is null) continue;
            any = true;
            if (fg is null) fg = c;
            else bg ??= c;
        }
        if (!any) return false;
        result = new ColorSpec(fg, bg, attrs, bright);
        return true;
    }

    /// <summary>The attribute bit of <c>%color(bold)</c>.</summary>
    public const long BoldBit = 128;

    /// <summary>The attribute bit of <c>%color(under)</c>.</summary>
    public const long UnderlineBit = 256;

    /// <summary>The attribute bit of <c>%color(blink)</c>.</summary>
    public const long BlinkBit = 512;

    /// <summary>The attribute bit of <c>%color(rev)</c>.</summary>
    public const long ReverseBit = 1024;

    /// <summary>
    /// Converts a colour attribute (as returned by <c>%color</c>) to a colour spec. The zMUD/cMUD table: foreground 0-15,
    /// background 0-7 × 16, <c>hi</c> 8 (the bright half of the foreground), <c>bold</c> 128, <c>under</c> 256,
    /// <c>blink</c> 512, <c>rev</c> 1024. So <c>#COLOR 159</c> is bold white on blue, as cMUD's help says.
    /// </summary>
    public static ColorSpec FromAttribute(long attr)
    {
        var fg = (int)(attr & 15);
        var bg = (int)((attr >> 4) & 7);
        var attrs = TextAttributes.None;
        if ((attr & BoldBit) != 0) attrs |= TextAttributes.Bold;
        if ((attr & UnderlineBit) != 0) attrs |= TextAttributes.Underline;
        if ((attr & BlinkBit) != 0) attrs |= TextAttributes.Blink;
        if ((attr & ReverseBit) != 0) attrs |= TextAttributes.Reverse;
        return new ColorSpec(Dos[fg], bg == 0 ? null : Dos[bg], attrs, fg >= 8);
    }

    /// <summary>
    /// The colour attribute of a colour description (<c>%color(red,magenta)</c> = 84), in the table of
    /// <see cref="FromAttribute"/>: <c>hi</c> 8, <c>bold</c> 128, <c>under</c> 256, <c>blink</c> 512, <c>rev</c> 1024.
    /// </summary>
    public static long ToAttribute(string fore, string? back)
    {
        long value = 0;
        var high = false;
        foreach (var w in fore.Split(',', ' '))
        {
            var word = w.Trim().ToLowerInvariant();
            if (word.Length == 0) continue;
            if (word is "hi" or "high" or "bright") { high = true; continue; }
            if (word == "bold") { value |= BoldBit; continue; }
            if (word == "blink") { value |= BlinkBit; continue; }
            if (word is "rev" or "reverse") { value |= ReverseBit; continue; }
            if (word is "under" or "underline") { value |= UnderlineBit; continue; }
            if (TryGetDosIndex(word, out var i)) value = (value & ~15L) | (uint)i;
            else if (int.TryParse(word, out var n)) value = (value & ~15L) | (uint)(n & 15);
        }
        if (high) value |= 8;
        if (!string.IsNullOrWhiteSpace(back))
        {
            var b = back.Trim();
            if (TryGetDosIndex(b, out var bi)) value |= (long)(bi & 7) << 4;
            else if (int.TryParse(b, out var bn)) value |= (long)(bn & 7) << 4;
        }
        return value;
    }

    /// <summary>Windows <c>TColor</c> (<c>0x00BBGGRR</c>) of a colour, as returned by <c>%colorname</c>/<c>%rgb</c>.</summary>
    public static long ToBgr(RgbColor c) => c.R | ((long)c.G << 8) | ((long)c.B << 16);

    public static RgbColor FromBgr(long v) => new((byte)(v & 255), (byte)((v >> 8) & 255), (byte)((v >> 16) & 255));

    /// <summary>The ANSI escape sequence for a colour spec (used by <c>%ansi</c>).</summary>
    public static string ToAnsi(ColorSpec spec)
    {
        var codes = new List<string>();
        if (spec.Foreground is { IsDefault: true }) codes.Add("0");
        var fgIndex = spec.Foreground is { IsDefault: false } f ? Array.IndexOf(Dos, f) : -1;
        if (spec.Attributes.HasFlag(TextAttributes.Bold) || fgIndex >= 8) codes.Add("1");
        if (spec.Attributes.HasFlag(TextAttributes.Italic)) codes.Add("3");
        if (spec.Attributes.HasFlag(TextAttributes.Underline)) codes.Add("4");
        if (spec.Attributes.HasFlag(TextAttributes.Blink)) codes.Add("5");
        if (spec.Attributes.HasFlag(TextAttributes.Reverse)) codes.Add("7");
        if (spec.Foreground is { IsDefault: false } fg)
            codes.Add(fgIndex >= 0 ? (30 + DosToAnsi[fgIndex & 7]).ToString(CultureInfo.InvariantCulture) : $"38;2;{fg.R};{fg.G};{fg.B}");
        if (spec.Background is { IsDefault: false } bg)
        {
            var bgIndex = Array.IndexOf(Dos, bg);
            codes.Add(bgIndex >= 0 ? (40 + DosToAnsi[bgIndex & 7]).ToString(CultureInfo.InvariantCulture) : $"48;2;{bg.R};{bg.G};{bg.B}");
        }
        return codes.Count == 0 ? "" : "\u001b[" + string.Join(';', codes) + "m";
    }

    private static Dictionary<string, RgbColor> BuildHtml()
    {
        const string table =
            "aliceblue:F0F8FF antiquewhite:FAEBD7 aqua:00FFFF aquamarine:7FFFD4 azure:F0FFFF beige:F5F5DC bisque:FFE4C4 " +
            "black:000000 blanchedalmond:FFEBCD blue:0000FF blueviolet:8A2BE2 brown:A52A2A burlywood:DEB887 cadetblue:5F9EA0 " +
            "chartreuse:7FFF00 chocolate:D2691E coral:FF7F50 cornflowerblue:6495ED cornsilk:FFF8DC crimson:DC143C cyan:00FFFF " +
            "darkblue:00008B darkcyan:008B8B darkgoldenrod:B8860B darkgray:A9A9A9 darkgrey:A9A9A9 darkgreen:006400 darkkhaki:BDB76B " +
            "darkmagenta:8B008B darkolivegreen:556B2F darkorange:FF8C00 darkorchid:9932CC darkred:8B0000 darksalmon:E9967A " +
            "darkseagreen:8FBC8F darkslateblue:483D8B darkslategray:2F4F4F darkslategrey:2F4F4F darkturquoise:00CED1 darkviolet:9400D3 " +
            "deeppink:FF1493 deepskyblue:00BFFF dimgray:696969 dimgrey:696969 dodgerblue:1E90FF firebrick:B22222 floralwhite:FFFAF0 " +
            "forestgreen:228B22 fuchsia:FF00FF gainsboro:DCDCDC ghostwhite:F8F8FF gold:FFD700 goldenrod:DAA520 gray:808080 grey:808080 " +
            "green:008000 greenyellow:ADFF2F honeydew:F0FFF0 hotpink:FF69B4 indianred:CD5C5C indigo:4B0082 ivory:FFFFF0 khaki:F0E68C " +
            "lavender:E6E6FA lavenderblush:FFF0F5 lawngreen:7CFC00 lemonchiffon:FFFACD lightblue:ADD8E6 lightcoral:F08080 " +
            "lightcyan:E0FFFF lightgoldenrodyellow:FAFAD2 lightgreen:90EE90 lightgray:D3D3D3 lightgrey:D3D3D3 lightpink:FFB6C1 " +
            "lightsalmon:FFA07A lightseagreen:20B2AA lightskyblue:87CEFA lightslategray:778899 lightslategrey:778899 " +
            "lightsteelblue:B0C4DE lightyellow:FFFFE0 lime:00FF00 limegreen:32CD32 linen:FAF0E6 magenta:FF00FF maroon:800000 " +
            "mediumaquamarine:66CDAA mediumblue:0000CD mediumorchid:BA55D3 mediumpurple:9370DB mediumseagreen:3CB371 " +
            "mediumslateblue:7B68EE mediumspringgreen:00FA9A mediumturquoise:48D1CC mediumvioletred:C71585 midnightblue:191970 " +
            "mintcream:F5FFFA mistyrose:FFE4E1 moccasin:FFE4B5 navajowhite:FFDEAD navy:000080 oldlace:FDF5E6 olive:808000 " +
            "olivedrab:6B8E23 orange:FFA500 orangered:FF4500 orchid:DA70D6 palegoldenrod:EEE8AA palegreen:98FB98 " +
            "paleturquoise:AFEEEE palevioletred:DB7093 papayawhip:FFEFD5 peachpuff:FFDAB9 peru:CD853F pink:FFC0CB plum:DDA0DD " +
            "powderblue:B0E0E6 purple:800080 red:FF0000 rosybrown:BC8F8F royalblue:4169E1 saddlebrown:8B4513 salmon:FA8072 " +
            "sandybrown:F4A460 seagreen:2E8B57 seashell:FFF5EE sienna:A0522D silver:C0C0C0 skyblue:87CEEB slateblue:6A5ACD " +
            "slategray:708090 slategrey:708090 snow:FFFAFA springgreen:00FF7F steelblue:4682B4 tan:D2B48C teal:008080 thistle:D8BFD8 " +
            "tomato:FF6347 turquoise:40E0D0 violet:EE82EE wheat:F5DEB3 white:FFFFFF whitesmoke:F5F5F5 yellow:FFFF00 yellowgreen:9ACD32";
        var d = new Dictionary<string, RgbColor>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in table.Split(' '))
        {
            var colon = entry.IndexOf(':');
            d[entry[..colon]] = RgbColor.FromHex(entry[(colon + 1)..]);
        }
        return d;
    }
}
