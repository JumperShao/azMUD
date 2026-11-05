using System.Globalization;
using System.Text;
using AzMud.Core.Text;

namespace AzMud.Lua;

/// <summary>A parsed colour/style specification such as <c>"bold yellow on blue"</c> or <c>"#ff8800"</c>.</summary>
/// <param name="Foreground">Foreground colour, or null to leave unchanged.</param>
/// <param name="Background">Background colour, or null to leave unchanged.</param>
/// <param name="Attributes">Attributes to add.</param>
/// <param name="Reset">True for <c>"reset"</c>: return to the default style.</param>
public readonly record struct StyleSpec(RgbColor? Foreground, RgbColor? Background, TextAttributes Attributes, bool Reset = false)
{
    /// <summary>Applies this spec on top of <paramref name="style"/>.</summary>
    public TextStyle ApplyTo(TextStyle style)
    {
        if (Reset) style = TextStyle.Default;
        return style with
        {
            Foreground = Foreground ?? style.Foreground,
            Background = Background ?? style.Background,
            Attributes = style.Attributes | Attributes,
        };
    }
}

/// <summary>Colour names and the style-spec mini language used by the <c>azmud</c> Lua API.</summary>
/// <remarks>
/// Grammar: whitespace/comma separated words. Attribute words: <c>bold</c>, <c>italic</c>, <c>underline</c>, <c>blink</c>,
/// <c>reverse</c>, <c>strike</c>, <c>faint</c>/<c>dim</c>. Colours: a name (<c>red</c>, <c>bright red</c>, <c>lightblue</c>,
/// <c>orange</c>, ...), <c>#rgb</c>/<c>#rrggbb</c>, an ANSI index 0–15, or <c>default</c>. The first colour is the foreground;
/// a colour after <c>on</c> is the background. <c>reset</c> returns to the default style.
/// </remarks>
public static class LuaStyles
{
    private static readonly Dictionary<string, RgbColor> Named = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The 16 ANSI colours (xterm defaults), indices 0–15.</summary>
    public static IReadOnlyList<RgbColor> AnsiPalette { get; } =
    [
        Hex("000000"), Hex("cd0000"), Hex("00cd00"), Hex("cdcd00"), Hex("0000ee"), Hex("cd00cd"), Hex("00cdcd"), Hex("e5e5e5"),
        Hex("7f7f7f"), Hex("ff0000"), Hex("00ff00"), Hex("ffff00"), Hex("5c5cff"), Hex("ff00ff"), Hex("00ffff"), Hex("ffffff"),
    ];

    private static readonly string[] AnsiNames = ["black", "red", "green", "yellow", "blue", "magenta", "cyan", "white"];

    static LuaStyles()
    {
        for (var i = 0; i < 8; i++)
        {
            Named[AnsiNames[i]] = AnsiPalette[i];
            foreach (var prefix in new[] { "bright", "light", "hi", "high" })
                Named[prefix + AnsiNames[i]] = AnsiPalette[i + 8];
        }
        Named["gray"] = Named["grey"] = Named["brightblack"] = AnsiPalette[8];
        Named["lightgray"] = Named["lightgrey"] = Named["silver"] = Hex("c0c0c0");
        Named["darkgray"] = Named["darkgrey"] = Hex("555555");
        Named["purple"] = Hex("800080");
        Named["orange"] = Hex("ffa500");
        Named["pink"] = Hex("ffc0cb");
        Named["brown"] = Hex("a52a2a");
        Named["gold"] = Hex("ffd700");
        Named["navy"] = Hex("000080");
        Named["teal"] = Hex("008080");
        Named["maroon"] = Hex("800000");
        Named["olive"] = Hex("808000");
        Named["lime"] = Hex("00ff00");
        Named["aqua"] = Hex("00ffff");
        Named["fuchsia"] = Hex("ff00ff");
        Named["violet"] = Hex("ee82ee");
        Named["indigo"] = Hex("4b0082");
        Named["default"] = RgbColor.Default;
        for (var i = 0; i < 8; i++) Named.TryAdd("dark" + AnsiNames[i], AnsiPalette[i]);
    }

    /// <summary>All colour names understood by <see cref="TryParseColor"/>.</summary>
    public static IEnumerable<string> ColorNames => Named.Keys.OrderBy(k => k, StringComparer.Ordinal);

    /// <summary>Parses a single colour: name, <c>#hex</c>, ANSI index 0–15 or <c>default</c>.</summary>
    public static bool TryParseColor(string text, out RgbColor color)
    {
        text = text.Trim().Replace(" ", "").Replace("_", "").Replace("-", "");
        color = default;
        if (text.Length == 0) return false;
        if (Named.TryGetValue(text, out color)) return true;
        if (text[0] == '#' && text.Length is 4 or 7 && text.Skip(1).All(Uri.IsHexDigit))
        {
            color = RgbColor.FromHex(text);
            return true;
        }
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var idx) && idx is >= 0 and < 16)
        {
            color = AnsiPalette[idx];
            return true;
        }
        return false;
    }

    /// <summary>Parses a style spec (see the class remarks). Returns false if any word is not understood.</summary>
    public static bool TryParse(string spec, out StyleSpec result)
    {
        result = default;
        RgbColor? fg = null, bg = null;
        var attrs = TextAttributes.None;
        var reset = false;
        var onBackground = false;
        string? pendingPrefix = null;
        foreach (var raw in spec.Split([' ', ',', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            var word = raw.ToLowerInvariant();
            if (pendingPrefix is null)
            {
                switch (word)
                {
                    case "on": onBackground = true; continue;
                    case "reset" or "normal": reset = true; continue;
                    case "bold": attrs |= TextAttributes.Bold; continue;
                    case "italic": attrs |= TextAttributes.Italic; continue;
                    case "underline" or "underlined": attrs |= TextAttributes.Underline; continue;
                    case "blink": attrs |= TextAttributes.Blink; continue;
                    case "reverse" or "inverse": attrs |= TextAttributes.Reverse; continue;
                    case "strike" or "strikethrough": attrs |= TextAttributes.Strikethrough; continue;
                    case "faint" or "dim": attrs |= TextAttributes.Faint; continue;
                    case "bright" or "light" or "hi" or "high" or "dark": pendingPrefix = word; continue;
                }
            }
            var name = pendingPrefix is null ? word : pendingPrefix + word;
            pendingPrefix = null;
            if (!TryParseColor(name, out var color)) return false;
            if (onBackground) bg = color;
            else if (fg is null) fg = color;
            else bg = color;
        }
        if (pendingPrefix is not null) return false;
        result = new StyleSpec(fg, bg, attrs, reset);
        return true;
    }

    /// <summary>Parses a spec or throws <see cref="ArgumentException"/> with a helpful message.</summary>
    public static StyleSpec Parse(string spec) =>
        TryParse(spec, out var s) ? s : throw new ArgumentException($"unknown colour or style '{spec}'");

    /// <summary>Builds an ANSI SGR escape sequence (24-bit colour) for a spec.</summary>
    public static string ToAnsi(StyleSpec spec)
    {
        var codes = new List<string>();
        if (spec.Reset) codes.Add("0");
        if (spec.Attributes.HasFlag(TextAttributes.Bold)) codes.Add("1");
        if (spec.Attributes.HasFlag(TextAttributes.Faint)) codes.Add("2");
        if (spec.Attributes.HasFlag(TextAttributes.Italic)) codes.Add("3");
        if (spec.Attributes.HasFlag(TextAttributes.Underline)) codes.Add("4");
        if (spec.Attributes.HasFlag(TextAttributes.Blink)) codes.Add("5");
        if (spec.Attributes.HasFlag(TextAttributes.Reverse)) codes.Add("7");
        if (spec.Attributes.HasFlag(TextAttributes.Strikethrough)) codes.Add("9");
        if (spec.Foreground is { } f) codes.Add(f.IsDefault ? "39" : $"38;2;{f.R};{f.G};{f.B}");
        if (spec.Background is { } b) codes.Add(b.IsDefault ? "49" : $"48;2;{b.R};{b.G};{b.B}");
        return codes.Count == 0 ? "" : "\u001b[" + string.Join(';', codes) + "m";
    }

    /// <summary>
    /// Parses colour markup: <c>&lt;red&gt;Warning:&lt;reset&gt; text</c>. Tags contain a style spec; <c>&lt;/&gt;</c> also resets.
    /// A tag that is not a valid spec is kept as literal text; <c>&lt;&lt;</c> is a literal '&lt;'.
    /// </summary>
    public static StyledLine ParseMarkup(string markup, TextStyle? baseStyle = null)
    {
        var start = baseStyle ?? TextStyle.Default;
        var line = new StyledLine { IsLocal = true };
        var style = start;
        var sb = new StringBuilder();
        var i = 0;
        while (i < markup.Length)
        {
            var c = markup[i];
            if (c == '<')
            {
                if (i + 1 < markup.Length && markup[i + 1] == '<')
                {
                    sb.Append('<');
                    i += 2;
                    continue;
                }
                var close = markup.IndexOf('>', i + 1);
                if (close > i)
                {
                    var tag = markup[(i + 1)..close];
                    StyleSpec spec = default;
                    bool ok;
                    if (tag == "/") { spec = new StyleSpec(null, null, TextAttributes.None, true); ok = true; }
                    else ok = tag.Length > 0 && TryParse(tag, out spec);
                    if (ok)
                    {
                        line.Append(sb.ToString(), style);
                        sb.Clear();
                        style = spec.Reset && spec.Foreground is null && spec.Background is null && spec.Attributes == 0
                            ? start
                            : spec.ApplyTo(style);
                        i = close + 1;
                        continue;
                    }
                }
            }
            sb.Append(c);
            i++;
        }
        line.Append(sb.ToString(), style);
        return line;
    }

    /// <summary>Converts a cMUD BGR integer colour (as used by button properties) to RGB.</summary>
    public static RgbColor FromBgr(long bgr) => new((byte)(bgr & 0xff), (byte)((bgr >> 8) & 0xff), (byte)((bgr >> 16) & 0xff));

    /// <summary>Converts an RGB colour to a cMUD BGR integer.</summary>
    public static long ToBgr(RgbColor c) => c.R | (c.G << 8) | (c.B << 16);

    private static RgbColor Hex(string hex) => RgbColor.FromHex(hex);
}
