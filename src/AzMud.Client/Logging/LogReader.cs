using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AzMud.Client.Ansi;
using AzMud.Client.Mxp;
using AzMud.Core.Text;

namespace AzMud.Client.Logging;

/// <summary>
/// Reads a session log back into coloured lines, for the log viewer (cMUD opens an ANSI log in colour): text and ANSI
/// logs (<c>.log</c>, <c>.txt</c>, <c>.ans</c>: escape codes become colours, plain text stays plain) and HTML logs
/// (<c>.htm</c>, <c>.html</c>, or text that starts like HTML: azMUD's own <c>&lt;span style&gt;</c> logs and cMUD's
/// <c>&lt;font color&gt;</c> ones, with bold, italic, underline, links, <c>&lt;br&gt;</c> and entities).
/// </summary>
public static partial class LogReader
{
    /// <summary>The most lines read (a larger log is cut at the start: its newest lines are kept).</summary>
    public const int MaxLines = 1_000_000;

    /// <summary>The format of <paramref name="path"/>'s log: HTML by its extension or its first characters, else ANSI (which reads plain text too).</summary>
    public static LogFormat Detect(string path, string text)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".htm" or ".html") return LogFormat.Html;
        var start = text.AsSpan(0, Math.Min(text.Length, 512)).TrimStart();
        return start.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) || start.StartsWith("<html", StringComparison.OrdinalIgnoreCase)
            ? LogFormat.Html
            : LogFormat.Ansi;
    }

    /// <summary>Reads a log file (UTF-8, or Latin-1 when it is not valid UTF-8).</summary>
    public static IReadOnlyList<StyledLine> ReadFile(string path, AnsiParserOptions? options = null)
    {
        var bytes = File.ReadAllBytes(path);
        string text;
        try { text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes); }
        catch (DecoderFallbackException) { text = Encoding.Latin1.GetString(bytes); }
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        return Read(text, Detect(path, text), options);
    }

    /// <summary>Reads a log's text in <paramref name="format"/> (plain text is read as ANSI).</summary>
    public static IReadOnlyList<StyledLine> Read(string text, LogFormat format, AnsiParserOptions? options = null)
    {
        var lines = format == LogFormat.Html ? ReadHtml(text) : ReadAnsi(text, options);
        return lines.Count > MaxLines ? lines.GetRange(lines.Count - MaxLines, MaxLines) : lines;
    }

    private static List<StyledLine> ReadAnsi(string text, AnsiParserOptions? options)
    {
        var parser = new AnsiParser(options) { EmulateVt100 = false }; // a log has lines, not a screen
        var lines = new List<StyledLine>();
        parser.LineCompleted += lines.Add;
        parser.Feed(text.Replace("\r\n", "\n", StringComparison.Ordinal));
        if (parser.HasPartialLine) lines.Add(parser.TakePartialLine());
        return lines;
    }

    // ------------------------------------------------------------------ HTML

    [GeneratedRegex(@"<(/?)([a-zA-Z][a-zA-Z0-9]*)([^>]*)>|<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"([a-zA-Z-]+)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.CultureInvariant)]
    private static partial Regex AttributeRegex();

    private static List<StyledLine> ReadHtml(string html)
    {
        var lines = new List<StyledLine>();
        var current = new StyledLine();
        var stack = new List<(string Tag, TextStyle Style)>();
        var style = TextStyle.Default;
        var inBody = !html.Contains("<body", StringComparison.OrdinalIgnoreCase);
        var skip = 0; // inside <head>, <style>, <script>, <title>
        var pre = 0;
        var afterPre = false; // HTML drops a newline right after <pre>
        var pos = 0;
        void Break()
        {
            lines.Add(current);
            current = new StyledLine();
        }
        void Text(string raw)
        {
            if (!inBody || skip > 0 || raw.Length == 0) return;
            var text = WebUtility.HtmlDecode(raw.Replace("\r\n", "\n", StringComparison.Ordinal)).Replace('\u00A0', ' '); // &nbsp;
            if (afterPre && text.StartsWith('\n')) text = text[1..];
            afterPre = false;
            if (pre == 0) text = WhitespaceRegex().Replace(text, " ");
            var parts = text.Split('\n');
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0) Break();
                if (parts[i].Length > 0) current.Append(parts[i], style);
            }
        }
        foreach (Match m in TagRegex().Matches(html))
        {
            Text(html[pos..m.Index]);
            pos = m.Index + m.Length;
            if (!m.Groups[2].Success) continue; // a comment
            var closing = m.Groups[1].Value == "/";
            var tag = m.Groups[2].Value.ToLowerInvariant();
            var attributes = Attributes(m.Groups[3].Value);
            switch (tag)
            {
                case "body":
                    inBody = !closing;
                    continue;
                case "head" or "style" or "script" or "title":
                    skip = Math.Max(0, skip + (closing ? -1 : 1));
                    continue;
                case "br" when !closing:
                    if (inBody && skip == 0) Break();
                    continue;
                case "pre":
                    pre = Math.Max(0, pre + (closing ? -1 : 1));
                    afterPre = !closing;
                    continue;
                case "p" or "div" or "tr" when closing:
                    if (inBody && skip == 0 && current.Length > 0) Break();
                    continue;
                case "hr" when !closing:
                    if (current.Length > 0) Break();
                    current.Append(new string('─', 40), style);
                    Break();
                    continue;
            }
            if (closing)
            {
                var index = stack.FindLastIndex(e => e.Tag == tag);
                if (index < 0) continue;
                style = stack[index].Style;
                stack.RemoveRange(index, stack.Count - index);
                continue;
            }
            var next = tag switch
            {
                "b" or "strong" => style with { Attributes = style.Attributes | TextAttributes.Bold },
                "i" or "em" => style with { Attributes = style.Attributes | TextAttributes.Italic },
                "u" => style with { Attributes = style.Attributes | TextAttributes.Underline },
                "s" or "strike" or "del" => style with { Attributes = style.Attributes | TextAttributes.Strikethrough },
                "font" => Font(style, attributes),
                "span" => Css(style, attributes.GetValueOrDefault("style")),
                "a" => attributes.GetValueOrDefault("href") is { Length: > 0 } href
                    ? Css(style, attributes.GetValueOrDefault("style")) with { Link = href, Attributes = style.Attributes | TextAttributes.Underline }
                    : style,
                _ => (TextStyle?)null,
            };
            if (next is not { } styled) continue;
            stack.Add((tag, style));
            style = styled;
        }
        Text(html[pos..]);
        if (current.Length > 0) lines.Add(current);
        // The HTML writer's closing "</pre></body></html>" leaves an empty last line.
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    [GeneratedRegex(@"[ \t\r\n]+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();

    private static Dictionary<string, string> Attributes(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in AttributeRegex().Matches(text))
            result[m.Groups[1].Value] = WebUtility.HtmlDecode(m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value);
        return result;
    }

    private static TextStyle Font(TextStyle style, Dictionary<string, string> a)
    {
        if (a.GetValueOrDefault("color") is { } fore && Color(fore) is { } f) style = style with { Foreground = f };
        if ((a.GetValueOrDefault("bgcolor") ?? a.GetValueOrDefault("back")) is { } back && Color(back) is { } b) style = style with { Background = b };
        return Css(style, a.GetValueOrDefault("style"));
    }

    /// <summary>The style with the CSS declarations azMUD's HTML logs use (colour, background, weight, style, decoration).</summary>
    private static TextStyle Css(TextStyle style, string? css)
    {
        if (string.IsNullOrWhiteSpace(css)) return style;
        foreach (var declaration in css.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = declaration.IndexOf(':');
            if (colon <= 0) continue;
            var name = declaration[..colon].Trim().ToLowerInvariant();
            var value = declaration[(colon + 1)..].Trim().ToLowerInvariant();
            switch (name)
            {
                case "color" when Color(value) is { } c:
                    style = style with { Foreground = c };
                    break;
                case "background" or "background-color" when Color(value) is { } c:
                    style = style with { Background = c };
                    break;
                case "font-weight" when value is "bold" or "bolder" or "700" or "800" or "900":
                    style = style with { Attributes = style.Attributes | TextAttributes.Bold };
                    break;
                case "font-style" when value is "italic" or "oblique":
                    style = style with { Attributes = style.Attributes | TextAttributes.Italic };
                    break;
                case "text-decoration" or "text-decoration-line":
                    if (value.Contains("underline", StringComparison.Ordinal)) style = style with { Attributes = style.Attributes | TextAttributes.Underline };
                    if (value.Contains("line-through", StringComparison.Ordinal)) style = style with { Attributes = style.Attributes | TextAttributes.Strikethrough };
                    break;
                case "opacity" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var o) && o < 1:
                    style = style with { Attributes = style.Attributes | TextAttributes.Faint };
                    break;
            }
        }
        return style;
    }

    private static RgbColor? Color(string value)
    {
        var v = value.Trim();
        if (v.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) && v.EndsWith(')'))
        {
            var parts = v[4..^1].Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length == 3 && parts.All(p => byte.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)))
                return new RgbColor(byte.Parse(parts[0], CultureInfo.InvariantCulture), byte.Parse(parts[1], CultureInfo.InvariantCulture),
                    byte.Parse(parts[2], CultureInfo.InvariantCulture));
            return null;
        }
        return MxpColors.TryParse(v, out var color) ? color : null;
    }
}
