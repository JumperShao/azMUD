using System.Text;
using AzMud.Core.Text;

namespace AzMud.ZScript.Runtime;

/// <summary>
/// Converts script output text (with ANSI SGR escapes from <c>%ansi</c> and simple MXP tags such as
/// <c>&lt;color red&gt;</c>, <c>&lt;b&gt;</c>, <c>&lt;send&gt;</c>, <c>&lt;a&gt;</c>) into styled lines for display.
/// Unrecognised tags are shown literally.
/// </summary>
public static class DisplayText
{
    /// <summary>Splits text into lines (at CR, LF or CRLF) and converts each.</summary>
    public static List<StyledLine> ToLines(string text, TextStyle? baseStyle = null)
    {
        var lines = new List<StyledLine>();
        var style = baseStyle ?? TextStyle.Default;
        var parser = new Parser(style);
        var start = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] is not ('\n' or '\r')) continue;
            lines.Add(parser.ParseLine(text[start..i]));
            if (i < text.Length && text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            start = i + 1;
        }
        return lines;
    }

    /// <summary>Converts one line of text.</summary>
    public static StyledLine ToLine(string text, TextStyle? baseStyle = null) => new Parser(baseStyle ?? TextStyle.Default).ParseLine(text);

    /// <summary>Removes ANSI escape sequences.</summary>
    public static string StripAnsi(string text)
    {
        if (text.IndexOf('\u001b') < 0) return text;
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\u001b' && i + 1 < text.Length && text[i + 1] == '[')
            {
                var j = i + 2;
                while (j < text.Length && (char.IsAsciiDigit(text[j]) || text[j] is ';' or '?')) j++;
                i = j;
                continue;
            }
            if (text[i] == '\u001b') continue;
            sb.Append(text[i]);
        }
        return sb.ToString();
    }

    private sealed class Parser(TextStyle baseStyle)
    {
        private readonly TextStyle _base = baseStyle;
        private TextStyle _style = baseStyle;
        private readonly Stack<TextStyle> _tagStack = new();

        public StyledLine ParseLine(string text)
        {
            // Local script output: expand $TOKEN$ colour aliases into ANSI SGR before the normal SGR/MXP parse.
            // Server lines use AnsiParser instead and are deliberately left alone.
            text = MudColorAliases.Parse(text);
            var line = new StyledLine { IsLocal = true };
            var sb = new StringBuilder();
            void Flush()
            {
                if (sb.Length == 0) return;
                line.Append(sb.ToString(), _style);
                sb.Clear();
            }

            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '\u001b' && i + 1 < text.Length && text[i + 1] == '[')
                {
                    var j = i + 2;
                    while (j < text.Length && (char.IsAsciiDigit(text[j]) || text[j] == ';')) j++;
                    if (j < text.Length)
                    {
                        Flush();
                        if (text[j] == 'm') ApplySgr(text[(i + 2)..j]);
                        i = j;
                        continue;
                    }
                }
                if (c == '<')
                {
                    Flush();
                    if (TryTag(text, i, out var end))
                    {
                        i = end;
                        continue;
                    }
                }
                if (c == '\u001b') continue;
                sb.Append(c);
            }
            Flush();
            return line;
        }

        private void ApplySgr(string parameters)
        {
            var codes = parameters.Length == 0 ? [0] : parameters.Split(';').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
            for (var k = 0; k < codes.Length; k++)
            {
                var code = codes[k];
                switch (code)
                {
                    case 0:
                        _style = _base;
                        break;
                    case 1:
                        _style = _style with { Attributes = _style.Attributes | TextAttributes.Bold, Foreground = Brighten(_style.Foreground) };
                        break;
                    case 2: _style = _style with { Attributes = _style.Attributes | TextAttributes.Faint }; break;
                    case 3: _style = _style with { Attributes = _style.Attributes | TextAttributes.Italic }; break;
                    case 4: _style = _style with { Attributes = _style.Attributes | TextAttributes.Underline }; break;
                    case 5: _style = _style with { Attributes = _style.Attributes | TextAttributes.Blink }; break;
                    case 7: _style = _style with { Attributes = _style.Attributes | TextAttributes.Reverse }; break;
                    case 9: _style = _style with { Attributes = _style.Attributes | TextAttributes.Strikethrough }; break;
                    case 22: _style = _style with { Attributes = _style.Attributes & ~(TextAttributes.Bold | TextAttributes.Faint) }; break;
                    case 23: _style = _style with { Attributes = _style.Attributes & ~TextAttributes.Italic }; break;
                    case 24: _style = _style with { Attributes = _style.Attributes & ~TextAttributes.Underline }; break;
                    case 25: _style = _style with { Attributes = _style.Attributes & ~TextAttributes.Blink }; break;
                    case 27: _style = _style with { Attributes = _style.Attributes & ~TextAttributes.Reverse }; break;
                    case >= 30 and <= 37:
                        var dos = Colors.AnsiToDos[code - 30];
                        _style = _style with { Foreground = Colors.Dos[_style.Has(TextAttributes.Bold) ? dos + 8 : dos] };
                        break;
                    case 39: _style = _style with { Foreground = _base.Foreground }; break;
                    case >= 40 and <= 47: _style = _style with { Background = Colors.Dos[Colors.AnsiToDos[code - 40]] }; break;
                    case 49: _style = _style with { Background = _base.Background }; break;
                    case >= 90 and <= 97: _style = _style with { Foreground = Colors.Dos[Colors.AnsiToDos[code - 90] + 8] }; break;
                    case >= 100 and <= 107: _style = _style with { Background = Colors.Dos[Colors.AnsiToDos[code - 100] + 8] }; break;
                    case 38 or 48:
                        RgbColor? color = null;
                        if (k + 2 < codes.Length && codes[k + 1] == 5)
                        {
                            color = Xterm256(codes[k + 2]);
                            k += 2;
                        }
                        else if (k + 4 < codes.Length && codes[k + 1] == 2)
                        {
                            color = new RgbColor((byte)codes[k + 2], (byte)codes[k + 3], (byte)codes[k + 4]);
                            k += 4;
                        }
                        if (color is { } col)
                            _style = code == 38 ? _style with { Foreground = col } : _style with { Background = col };
                        break;
                }
            }
        }

        private static RgbColor Brighten(RgbColor c)
        {
            var i = Array.IndexOf(Colors.Dos, c);
            return i is >= 0 and < 8 ? Colors.Dos[i + 8] : c;
        }

        private static RgbColor Xterm256(int n)
        {
            if (n < 16) return Colors.Dos[n < 8 ? Colors.AnsiToDos[n] : Colors.AnsiToDos[n - 8] + 8];
            if (n < 232)
            {
                n -= 16;
                static byte Level(int v) => (byte)(v == 0 ? 0 : 55 + v * 40);
                return new RgbColor(Level(n / 36), Level(n / 6 % 6), Level(n % 6));
            }
            var g = (byte)(8 + (n - 232) * 10);
            return new RgbColor(g, g, g);
        }

        /// <summary>Interprets a supported MXP tag at <paramref name="start"/>; returns false to show it literally.</summary>
        private bool TryTag(string text, int start, out int end)
        {
            end = text.IndexOf('>', start + 1);
            if (end < 0) return false;
            var inner = text[(start + 1)..end].Trim();
            if (inner.Length == 0) return false;
            var closing = inner[0] == '/';
            if (closing) inner = inner[1..].Trim();
            var nameEnd = 0;
            while (nameEnd < inner.Length && char.IsAsciiLetter(inner[nameEnd])) nameEnd++;
            var name = inner[..nameEnd].ToLowerInvariant();
            var attrs = inner[nameEnd..].Trim();
            if (name is not ("color" or "c" or "b" or "bold" or "strong" or "i" or "italic" or "em" or "u" or "underline" or "s" or "strikeout" or "a" or "send" or "high" or "h"))
                return false;
            if (closing)
            {
                if (_tagStack.Count > 0) _style = _tagStack.Pop();
                return true;
            }
            _tagStack.Push(_style);
            switch (name)
            {
                case "b" or "bold" or "strong":
                    _style = _style with { Attributes = _style.Attributes | TextAttributes.Bold };
                    break;
                case "high" or "h":
                    _style = _style with { Foreground = Brighten(_style.Foreground) };
                    break;
                case "i" or "italic" or "em":
                    _style = _style with { Attributes = _style.Attributes | TextAttributes.Italic };
                    break;
                case "u" or "underline":
                    _style = _style with { Attributes = _style.Attributes | TextAttributes.Underline };
                    break;
                case "s" or "strikeout":
                    _style = _style with { Attributes = _style.Attributes | TextAttributes.Strikethrough };
                    break;
                case "color" or "c":
                    var values = TagValues(attrs);
                    var fore = Named(values, "fore") ?? Positional(values, 0);
                    var back = Named(values, "back") ?? Positional(values, 1);
                    if (fore is not null && ResolveColor(fore) is { } f) _style = _style with { Foreground = f };
                    if (back is not null && ResolveColor(back) is { } b) _style = _style with { Background = b };
                    break;
                case "a":
                    var av = TagValues(attrs);
                    var href = Named(av, "href") ?? Positional(av, 0);
                    if (href is not null) _style = _style with { Link = "mxp:url?href=" + Uri.EscapeDataString(href) };
                    _style = _style with { Attributes = _style.Attributes | TextAttributes.Underline };
                    break;
                case "send":
                    var sv = TagValues(attrs);
                    var cmd = Named(sv, "href") ?? Positional(sv, 0);
                    _style = _style with { Link = "mxp:send?cmd=" + Uri.EscapeDataString(cmd ?? ""), Attributes = _style.Attributes | TextAttributes.Underline };
                    break;
            }
            return true;
        }

        private static RgbColor? ResolveColor(string name)
        {
            if (Colors.TryParseHex(name, out var hex)) return hex;
            if (Colors.TryGetHtml(name, out var html)) return html;
            if (Colors.TryGetDosIndex(name, out var dos)) return Colors.Dos[dos];
            return null;
        }

        private static List<(string? Key, string Value)> TagValues(string attrs)
        {
            var result = new List<(string?, string)>();
            var i = 0;
            while (i < attrs.Length)
            {
                while (i < attrs.Length && char.IsWhiteSpace(attrs[i])) i++;
                if (i >= attrs.Length) break;
                string? key = null;
                var ks = i;
                while (i < attrs.Length && (char.IsLetterOrDigit(attrs[i]) || attrs[i] is '#' or '$' or '_' or '-')) i++;
                if (i < attrs.Length && attrs[i] == '=')
                {
                    key = attrs[ks..i].ToLowerInvariant();
                    i++;
                }
                else i = ks;
                string value;
                if (i < attrs.Length && attrs[i] is '\'' or '"')
                {
                    var q = attrs[i];
                    var close = attrs.IndexOf(q, i + 1);
                    if (close < 0) close = attrs.Length;
                    value = attrs[(i + 1)..close];
                    i = Math.Min(attrs.Length, close + 1);
                }
                else
                {
                    var vs = i;
                    while (i < attrs.Length && !char.IsWhiteSpace(attrs[i])) i++;
                    value = attrs[vs..i];
                }
                result.Add((key, value));
            }
            return result;
        }

        private static string? Named(List<(string? Key, string Value)> values, string key) =>
            values.FirstOrDefault(v => v.Key == key).Value;

        private static string? Positional(List<(string? Key, string Value)> values, int index)
        {
            var positional = values.Where(v => v.Key is null).ToList();
            return index < positional.Count ? positional[index].Value : null;
        }
    }
}
