using System.Globalization;
using AzMud.Core.Text;

namespace AzMud.Client;

/// <summary>
/// Renders a user-defined command-echo template into a multi-colour <see cref="StyledLine"/>.
/// The template is plain text with inline tags and two placeholders (<c>%command</c> and <c>%time</c>), e.g.
/// <c>&lt;cyan&gt;&gt;&lt;/&gt; %command &lt;gray&gt;[%time]&lt;/&gt;</c>. Tags are deliberately tiny and self-contained:
/// this lives in the Client layer, which cannot reference the ZScript colour parser (Client is more low-level).
/// </summary>
/// <remarks>
/// Tags: <c>&lt;red&gt;</c>, <c>&lt;high,red&gt;</c> and any <c>#RRGGBB</c>/<c>$RRGGBB</c> value set the foreground;
/// <c>&lt;on blue&gt;</c> / <c>&lt;back #RRGGBB&gt;</c> set the background; <c>&lt;b&gt;</c>, <c>&lt;i&gt;</c>,
/// <c>&lt;u&gt;</c>, <c>&lt;s&gt;</c> add attributes; <c>&lt;/&gt;</c> (or <c>&lt;reset&gt;</c>) restores the base style.
/// Unknown tags and unclosed brackets are kept as literal text, so a command that merely contains '&lt;' is safe.
/// </remarks>
public static class EchoFormat
{
    /// <summary>The colour names understood in a tag (the 16 ANSI/DOS colours plus the usual aliases).</summary>
    private static readonly Dictionary<string, RgbColor> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = RgbColor.FromHex("#000000"),
        ["blue"] = RgbColor.FromHex("#000080"),
        ["green"] = RgbColor.FromHex("#008000"),
        ["cyan"] = RgbColor.FromHex("#008080"),
        ["red"] = RgbColor.FromHex("#800000"),
        ["magenta"] = RgbColor.FromHex("#800080"),
        ["brown"] = RgbColor.FromHex("#808000"),
        ["yellow"] = RgbColor.FromHex("#808000"),
        ["gray"] = RgbColor.FromHex("#C0C0C0"),
        ["grey"] = RgbColor.FromHex("#C0C0C0"),
        ["white"] = RgbColor.FromHex("#C0C0C0"),
        ["brightblack"] = RgbColor.FromHex("#808080"),
        ["brightblue"] = RgbColor.FromHex("#0000FF"),
        ["brightgreen"] = RgbColor.FromHex("#00FF00"),
        ["brightcyan"] = RgbColor.FromHex("#00FFFF"),
        ["brightred"] = RgbColor.FromHex("#FF0000"),
        ["brightmagenta"] = RgbColor.FromHex("#FF00FF"),
        ["brightyellow"] = RgbColor.FromHex("#FFFF00"),
        ["brightwhite"] = RgbColor.FromHex("#FFFFFF"),
    };

    /// <summary>Bold 16-colour variants, so <c>&lt;high,red&gt;</c> is bright red.</summary>
    private static readonly Dictionary<string, RgbColor> BrightNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = RgbColor.FromHex("#808080"), ["blue"] = RgbColor.FromHex("#0000FF"),
        ["green"] = RgbColor.FromHex("#00FF00"), ["cyan"] = RgbColor.FromHex("#00FFFF"),
        ["red"] = RgbColor.FromHex("#FF0000"), ["magenta"] = RgbColor.FromHex("#FF00FF"),
        ["brown"] = RgbColor.FromHex("#FFFF00"), ["yellow"] = RgbColor.FromHex("#FFFF00"),
        ["gray"] = RgbColor.FromHex("#FFFFFF"), ["grey"] = RgbColor.FromHex("#FFFFFF"),
        ["white"] = RgbColor.FromHex("#FFFFFF"),
    };

    /// <summary>
    /// Renders <paramref name="template"/> using <paramref name="command"/> and the string returned by
    /// <paramref name="formatTime"/> for <c>%time</c>. <paramref name="baseStyle"/> is the style that <c>&lt;/&gt;</c>
    /// restores and that unstyled text uses. Returns null when the template is blank (callers keep the legacy echo).
    /// <paramref name="resolveVariable"/> is asked for each <c>%name</c> / <c>@name</c> token (supplied by the app,
    /// which owns the script engine); null or an empty result becomes an empty string.
    /// </summary>
    public static StyledLine? Render(string? template, string command, DateTime time,
        TextStyle baseStyle, Func<DateTime, string> formatTime, Func<string, string?>? resolveVariable = null)
    {
        if (string.IsNullOrWhiteSpace(template)) return null;

        var line = new StyledLine { IsLocal = true, Timestamp = time };
        var style = baseStyle;
        var sb = new System.Text.StringBuilder(template.Length + command.Length + 16);

        void Flush()
        {
            if (sb.Length == 0) return;
            line.Append(sb.ToString(), style);
            sb.Clear();
        }

        for (var i = 0; i < template.Length; i++)
        {
            if (template[i] == '%' && i + 1 < template.Length)
            {
                var next = template[i + 1];
                if (next is 'c' or 'C' && template.AsSpan(i).StartsWith("%command", StringComparison.OrdinalIgnoreCase))
                {
                    sb.Append(command);
                    i += "%command".Length - 1;
                    continue;
                }
                if (next is 't' or 'T' && template.AsSpan(i).StartsWith("%time", StringComparison.OrdinalIgnoreCase))
                {
                    sb.Append(formatTime(time));
                    i += "%time".Length - 1;
                    continue;
                }
                if (next == '%')
                {
                    sb.Append('%');
                    i++;
                    continue;
                }
            }

            // %name (cMUD predefined) and @name (user variable): let the app resolve them on every echo.
            // Recognised names are letters/digits/underscore/dot, e.g. %char, %host, @hp, @rec.key.
            if (resolveVariable is not null && (template[i] == '%' || template[i] == '@') && i + 1 < template.Length &&
                IsVariableStart(template[i + 1]))
            {
                var start = i;
                var j = i + 2;
                while (j < template.Length && IsVariablePart(template[j])) j++;
                var token = template[start..j];
                sb.Append(resolveVariable(token) ?? "");
                i = j - 1;
                continue;
            }

            if (template[i] == '<')
            {
                var end = template.IndexOf('>', i + 1);
                if (end > i)
                {
                    var tag = template[(i + 1)..end].Trim();
                    if (IsRecognisedTag(tag))
                    {
                        Flush(); // emit the text before the tag with the style it had
                        TryTag(tag, baseStyle, ref style);
                        i = end;
                        continue;
                    }
                }
            }
            sb.Append(template[i]);
        }
        Flush();
        return line;
    }

    private static bool IsVariableStart(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_';

    private static bool IsVariablePart(char c) => IsVariableStart(c) || c is >= '0' and <= '9' || c == '.';

    /// <summary>True if <paramref name="tag"/> is a supported tag (checked without changing any style).</summary>
    private static bool IsRecognisedTag(string tag)
    {
        if (tag.Length == 0) return false;
        if (tag is "/" or "reset" or "norm" or "normal" or "default") return true;
        var probe = TextStyle.Default;
        return TryTag(tag, TextStyle.Default, ref probe);
    }

    /// <summary>Applies a tag to <paramref name="style"/>. False: the tag is not recognised (keep it as text).</summary>
    private static bool TryTag(string tag, TextStyle baseStyle, ref TextStyle style)
    {
        if (tag.Length == 0) return false;
        if (tag is "/" or "reset" or "norm" or "normal" or "default")
        {
            style = baseStyle;
            return true;
        }

        var fore = style.Foreground;
        var back = style.Background;
        var attrs = style.Attributes;
        var bright = false;
        var any = false;

        var words = tag.Split(',', ' ', '|');
        for (var i = 0; i < words.Length; i++)
        {
            var word = words[i].Trim();
            if (word.Length == 0) continue;
            switch (word.ToLowerInvariant())
            {
                case "b" or "bold": attrs |= TextAttributes.Bold; any = true; continue;
                case "i" or "italic": attrs |= TextAttributes.Italic; any = true; continue;
                case "u" or "under" or "underline": attrs |= TextAttributes.Underline; any = true; continue;
                case "s" or "strike": attrs |= TextAttributes.Strikethrough; any = true; continue;
                case "high" or "hi" or "bright": bright = true; any = true; continue;
                case "on" or "back":
                    if (i + 1 < words.Length && TryColor(words[i + 1].Trim(), bright, out var bg))
                    {
                        back = bg; any = true; i++;
                    }
                    continue;
            }
            if (TryColor(word, bright, out var color)) { fore = color; any = true; }
        }
        if (!any) return false;
        style = new TextStyle(fore, back, attrs) { Link = style.Link, Image = style.Image };
        return true;
    }

    private static bool TryColor(string spec, bool bright, out RgbColor color)
    {
        spec = spec.Trim();
        if (bright && BrightNames.TryGetValue(spec, out color)) return true;
        if (Names.TryGetValue(spec, out color)) return true;
        if (spec.Length is 6 or 7 && (spec[0] == '#' || spec[0] == '$'))
        {
            if (int.TryParse(spec[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
            {
                color = new RgbColor((byte)(v >> 16), (byte)(v >> 8), (byte)v);
                return true;
            }
        }
        color = default;
        return false;
    }
}
