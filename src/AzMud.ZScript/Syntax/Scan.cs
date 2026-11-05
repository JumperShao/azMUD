namespace AzMud.ZScript.Syntax;

/// <summary>
/// Low-level delimiter matching shared by the lexer and parsers. Outside quotes the escape character (<c>~</c>) makes
/// the next character plain, so it never opens or closes a group; inside quotes it is plain text itself.
/// </summary>
internal static class Scan
{
    /// <summary>
    /// Index of the <c>"</c> closing the quote at <paramref name="open"/>, or -1. Quotes do not span lines.
    /// A doubled <c>""</c> inside is a literal quote. The escape character is plain text inside quotes: cMUD 3.34 reads
    /// <c>"a~"b"</c> as <c>"a~"</c> followed by <c>b"</c>.
    /// </summary>
    public static int QuoteClose(string s, int open, int end)
    {
        for (var i = open + 1; i < end; i++)
        {
            var c = s[i];
            if (c == '\n') return -1;
            if (c != '"') continue;
            if (i + 1 < end && s[i + 1] == '"' && i != open + 1)
            {
                i++;
                continue;
            }
            return i;
        }
        return -1;
    }

    /// <summary>Index of the <c>}</c> matching the <c>{</c> at <paramref name="open"/>, or -1. Braces span lines.</summary>
    public static int BraceClose(string s, int open, int end, char esc)
    {
        var depth = 0;
        for (var i = open; i < end; i++)
        {
            var c = s[i];
            if (c == esc)
            {
                i++;
                continue;
            }
            if (c == '"')
            {
                var q = QuoteClose(s, i, end);
                if (q > 0)
                {
                    i = q;
                    continue;
                }
            }
            else if (c == '{') depth++;
            else if (c == '}' && --depth == 0) return i;
        }
        return -1;
    }

    /// <summary>Index of the <c>)</c> matching the <c>(</c> at <paramref name="open"/>, or -1. Parentheses do not span lines.</summary>
    public static int ParenClose(string s, int open, int end, char esc)
    {
        var depth = 0;
        for (var i = open; i < end; i++)
        {
            var c = s[i];
            switch (c)
            {
                case '\n':
                    return -1;
                case '"':
                    var q = QuoteClose(s, i, end);
                    if (q > 0) i = q;
                    continue;
                case '{':
                    var b = BraceClose(s, i, end, esc);
                    if (b > 0 && !s.AsSpan(i, b - i).Contains('\n')) i = b;
                    continue;
                case '(':
                    depth++;
                    continue;
                case ')':
                    if (--depth == 0) return i;
                    continue;
            }
            if (c == esc) i++;
        }
        return -1;
    }

    public static bool IsSpace(char c) => c is ' ' or '\t' or '\r' or '\n';

    public static bool IsNameStart(char c) => char.IsAsciiLetter(c) || c == '_' || c > 127 && char.IsLetter(c);

    public static bool IsNameChar(char c) => char.IsAsciiLetterOrDigit(c) || c == '_' || c > 127 && char.IsLetterOrDigit(c);

    /// <summary>Number of leading spaces/tabs of the line containing <paramref name="pos"/>.</summary>
    public static int LineIndent(string s, int pos)
    {
        var lineStart = pos;
        while (lineStart > 0 && s[lineStart - 1] != '\n') lineStart--;
        var i = lineStart;
        while (i < s.Length && s[i] is ' ' or '\t') i++;
        return i - lineStart;
    }

    /// <summary>Splits <c>s[start..end)</c> at top-level commas (outside quotes, braces and parentheses).</summary>
    public static List<(int Start, int End)> SplitTopLevel(string s, int start, int end, char separator, char esc)
    {
        var parts = new List<(int, int)>();
        var partStart = start;
        for (var i = start; i < end; i++)
        {
            var c = s[i];
            if (c == esc)
            {
                i++;
                continue;
            }
            switch (c)
            {
                case '"':
                    var q = QuoteClose(s, i, end);
                    if (q > 0) i = q;
                    break;
                case '{':
                    var b = BraceClose(s, i, end, esc);
                    if (b > 0) i = b;
                    break;
                case '(':
                    var p = ParenClose(s, i, end, esc);
                    if (p > 0) i = p;
                    break;
                default:
                    if (c == separator)
                    {
                        parts.Add((partStart, i));
                        partStart = i + 1;
                    }
                    break;
            }
        }
        parts.Add((partStart, end));
        return parts;
    }

    /// <summary>Trims whitespace from a range.</summary>
    public static (int Start, int End) Trim(string s, int start, int end)
    {
        while (start < end && IsSpace(s[start])) start++;
        while (end > start && IsSpace(s[end - 1])) end--;
        return (start, end);
    }
}
