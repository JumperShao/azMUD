using System.Text;

namespace AzMud.Client.Mxp;

/// <summary>One attribute token of an MXP tag: <c>name=value</c>, a quoted value, or a bare word.</summary>
internal readonly record struct MxpAttribute(string? Name, string Value, bool Quoted);

/// <summary>A tokenized MXP tag (the text between <c>&lt;</c> and <c>&gt;</c>).</summary>
internal sealed class MxpTag
{
    private MxpTag(string name, bool isClosing, List<MxpAttribute> attributes)
    {
        Name = name;
        IsClosing = isClosing;
        Attributes = attributes;
    }

    /// <summary>Tag name in upper case (e.g. "SEND", "!ELEMENT").</summary>
    public string Name { get; }

    public bool IsClosing { get; }

    public IReadOnlyList<MxpAttribute> Attributes { get; }

    /// <summary>Tokenizes <paramref name="raw"/>; returns null if it is not a well-formed tag.</summary>
    public static MxpTag? Parse(string raw)
    {
        var s = raw.AsSpan().Trim();
        var closing = false;
        if (s.Length > 0 && s[0] == '/')
        {
            closing = true;
            s = s[1..].TrimStart();
        }
        // XML-style empty tag: <br/> or <img src=x /> (but not a value ending in '/', e.g. U=http://x/)
        if (s.Length > 1 && s[^1] == '/' && (char.IsWhiteSpace(s[^2]) || s[..^1].IndexOfAny(' ', '\t', '=') < 0))
            s = s[..^1].TrimEnd();

        var nameEnd = 0;
        while (nameEnd < s.Length && IsNameChar(s[nameEnd], nameEnd == 0)) nameEnd++;
        if (nameEnd == 0 || (nameEnd < s.Length && !char.IsWhiteSpace(s[nameEnd]))) return null;
        var name = s[..nameEnd].ToString().ToUpperInvariant();

        var attributes = Tokenize(s[nameEnd..]);
        if (attributes is null || (closing && attributes.Count > 0)) return null;
        return new MxpTag(name, closing, attributes);
    }

    /// <summary>Splits an attribute list (<c>a=1 b='x y' "positional" flag</c>); null if a quote is unterminated.</summary>
    public static List<MxpAttribute>? Tokenize(ReadOnlySpan<char> s)
    {
        var list = new List<MxpAttribute>();
        var i = 0;
        while (true)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            if (i >= s.Length) return list;

            if (s[i] is '"' or '\'')
            {
                if (!ReadQuoted(s, ref i, out var q)) return null;
                list.Add(new MxpAttribute(null, q, true));
                continue;
            }

            var start = i;
            while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] != '=') i++;
            var word = s[start..i].ToString();
            var j = i;
            while (j < s.Length && char.IsWhiteSpace(s[j])) j++;
            if (j < s.Length && s[j] == '=' && word.Length > 0)
            {
                i = j + 1;
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                if (i < s.Length && s[i] is '"' or '\'')
                {
                    if (!ReadQuoted(s, ref i, out var q)) return null;
                    list.Add(new MxpAttribute(word, q, true));
                }
                else
                {
                    var vs = i;
                    while (i < s.Length && !char.IsWhiteSpace(s[i])) i++;
                    list.Add(new MxpAttribute(word, s[vs..i].ToString(), false));
                }
            }
            else
            {
                if (word.Length == 0) i++; // stray '='
                else list.Add(new MxpAttribute(null, word, false));
            }
        }
    }

    private static bool ReadQuoted(ReadOnlySpan<char> s, ref int i, out string value)
    {
        var quote = s[i++];
        var sb = new StringBuilder();
        while (i < s.Length && s[i] != quote) sb.Append(s[i++]);
        value = sb.ToString();
        if (i >= s.Length) return false;
        i++; // closing quote
        return true;
    }

    private static bool IsNameChar(char c, bool first) =>
        first ? char.IsAsciiLetter(c) || c == '!' : char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' or '!';

    /// <summary>
    /// Maps the tokens onto named attributes. Named tokens go to their name; bare words that match one of
    /// <paramref name="flags"/> become flags (value ""); other positional tokens fill <paramref name="order"/> in turn.
    /// </summary>
    public Dictionary<string, string> Resolve(IReadOnlyList<string> order, IReadOnlyCollection<string>? flags = null)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var next = 0;
        foreach (var a in Attributes)
        {
            if (a.Name is not null)
            {
                result[a.Name] = a.Value;
                continue;
            }
            if (!a.Quoted && flags is not null && flags.Contains(a.Value, StringComparer.OrdinalIgnoreCase))
            {
                result[a.Value] = "";
                continue;
            }
            while (next < order.Count && result.ContainsKey(order[next])) next++;
            if (next < order.Count) result[order[next++]] = a.Value;
        }
        return result;
    }
}
