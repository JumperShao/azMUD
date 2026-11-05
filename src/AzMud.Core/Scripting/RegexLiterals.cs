using System.Text;
using System.Text.RegularExpressions;

namespace AzMud.Core.Scripting;

/// <summary>
/// Finds text that every match of a .NET regular expression must contain, so that a caller can rule out most inputs
/// with a plain text search before running the regex (see <see cref="CompiledPattern.MayMatch"/>).
/// </summary>
/// <remarks>
/// <para>The scan is deliberately conservative: it only collects runs of literal characters at the top level of the
/// pattern (outside every group and character class), drops a character that a quantifier makes optional or repeats,
/// and gives up (no required text) on a top-level alternation <c>|</c>, inline options such as <c>(?i)</c> or
/// <c>(?x)</c>, a <c>{</c> that is not a quantifier, and anything it does not recognise. Getting it wrong would make a
/// trigger miss lines, getting nothing only costs speed.</para>
/// <para>The longest run is returned, or the run right after a leading <c>^</c> (the input must then start with it,
/// unless <see cref="RegexOptions.Multiline"/> lets <c>^</c> match after a newline).</para>
/// </remarks>
public static class RegexLiterals
{
    /// <summary>The required text of <paramref name="pattern"/> and whether the input must start with it; (null, false) when none is known.</summary>
    public static (string? Text, bool AtStart) Find(string pattern, RegexOptions options)
    {
        if ((options & (RegexOptions.IgnorePatternWhitespace | RegexOptions.RightToLeft)) != 0) return (null, false);
        var run = new StringBuilder();
        var runAtStart = false;
        string? prefix = null, longest = null;
        var lastWasLiteral = false; // the previous token was the last character of the run (a quantifier would apply to it)
        var i = 0;
        if (pattern.StartsWith('^'))
        {
            runAtStart = (options & RegexOptions.Multiline) == 0;
            i = 1;
        }

        void EndRun()
        {
            if (run.Length > 0)
            {
                var text = run.ToString();
                if (runAtStart) prefix = text;
                if (text.Length > (longest?.Length ?? 0)) longest = text;
                run.Clear();
            }
            runAtStart = false;
            lastWasLiteral = false;
        }

        void Literal(char c)
        {
            run.Append(c);
            lastWasLiteral = true;
        }

        // A quantifier: the character before it may be absent or repeated, so it leaves the run.
        void Quantifier()
        {
            if (lastWasLiteral && run.Length > 0) run.Length--;
            EndRun();
        }

        while (i < pattern.Length)
        {
            var c = pattern[i];
            switch (c)
            {
                case '\\':
                {
                    if (i + 1 >= pattern.Length) return (null, false);
                    var e = pattern[i + 1];
                    if (!char.IsAsciiLetterOrDigit(e))
                    {
                        Literal(e); // \. \  \[ ...
                        i += 2;
                        continue;
                    }
                    EndRun(); // a class (\d \w \s...), an anchor (\b \A...), a reference or a character code
                    var skip = EscapeLength(pattern, i);
                    if (skip < 0) return (null, false);
                    i += skip;
                    continue;
                }
                case '[':
                {
                    EndRun();
                    var close = ClassEnd(pattern, i);
                    if (close < 0) return (null, false);
                    i = close + 1;
                    continue;
                }
                case '(':
                {
                    if (i + 1 < pattern.Length && pattern[i + 1] == '?' && IsInlineOptions(pattern, i + 2)) return (null, false);
                    EndRun();
                    var close = GroupEnd(pattern, i);
                    if (close < 0) return (null, false);
                    i = close + 1;
                    continue;
                }
                case '|' or ')':
                    return (null, false); // a top-level alternative: nothing is required
                case '*' or '+' or '?':
                    Quantifier();
                    i++;
                    continue;
                case '{':
                {
                    var end = QuantifierEnd(pattern, i);
                    if (end < 0) return (null, false); // a literal brace: unusual enough to give up
                    Quantifier();
                    i = end + 1;
                    continue;
                }
                case '.' or '^' or '$':
                    EndRun();
                    i++;
                    continue;
                default:
                    Literal(c);
                    i++;
                    continue;
            }
        }
        EndRun();
        return prefix is { Length: > 0 } ? (prefix, true) : (longest, false);
    }

    /// <summary>The length of the escape at <paramref name="i"/> (a backslash and a letter or digit), or -1.</summary>
    private static int EscapeLength(string p, int i)
    {
        var e = p[i + 1];
        switch (e)
        {
            case 'p' or 'P':
            {
                if (i + 2 >= p.Length || p[i + 2] != '{') return -1;
                var close = p.IndexOf('}', i + 3);
                return close < 0 ? -1 : close - i + 1;
            }
            case 'k':
            {
                if (i + 2 >= p.Length) return -1;
                var closer = p[i + 2] switch { '<' => '>', '\'' => '\'', '{' => '}', _ => '\0' };
                if (closer == '\0') return -1;
                var close = p.IndexOf(closer, i + 3);
                return close < 0 ? -1 : close - i + 1;
            }
            case 'x':
                return i + 4 <= p.Length ? 4 : -1;
            case 'u':
                return i + 6 <= p.Length ? 6 : -1;
            case 'c':
                return i + 3 <= p.Length ? 3 : -1;
        }
        if (char.IsAsciiDigit(e))
        {
            var j = i + 1;
            while (j < p.Length && char.IsAsciiDigit(p[j])) j++;
            return j - i;
        }
        return 2;
    }

    /// <summary>The index of the <c>]</c> closing the character class at <paramref name="open"/>, or -1.</summary>
    private static int ClassEnd(string p, int open)
    {
        var i = open + 1;
        if (i < p.Length && p[i] == '^') i++;
        if (i < p.Length && p[i] == ']') return -1; // a leading ']' : leave such classes to the regex
        for (; i < p.Length; i++)
        {
            switch (p[i])
            {
                case '\\':
                    i++;
                    continue;
                case '[':
                    return -1; // class subtraction
                case ']':
                    return i;
            }
        }
        return -1;
    }

    /// <summary>The index of the <c>)</c> closing the group at <paramref name="open"/>, or -1.</summary>
    private static int GroupEnd(string p, int open)
    {
        var depth = 0;
        for (var i = open; i < p.Length; i++)
        {
            switch (p[i])
            {
                case '\\':
                    i++;
                    continue;
                case '[':
                    i = ClassEnd(p, i);
                    if (i < 0) return -1;
                    continue;
                case '(':
                    if (i + 1 < p.Length && p[i + 1] == '?' && IsInlineOptions(p, i + 2)) return -1;
                    depth++;
                    continue;
                case ')':
                    if (--depth == 0) return i;
                    continue;
            }
        }
        return -1;
    }

    /// <summary>True when <c>(?</c> is followed by options (<c>(?i)</c>, <c>(?-x:...)</c>), which change how literals match.</summary>
    private static bool IsInlineOptions(string p, int i) => i < p.Length && p[i] is 'i' or 'm' or 'n' or 's' or 'x' or '-';

    /// <summary>The index of the <c>}</c> of a quantifier <c>{n}</c>, <c>{n,}</c>, <c>{n,m}</c> at <paramref name="open"/>, or -1.</summary>
    private static int QuantifierEnd(string p, int open)
    {
        var i = open + 1;
        var digits = 0;
        while (i < p.Length && char.IsAsciiDigit(p[i])) { i++; digits++; }
        if (digits == 0) return -1;
        if (i < p.Length && p[i] == ',')
        {
            i++;
            while (i < p.Length && char.IsAsciiDigit(p[i])) i++;
        }
        return i < p.Length && p[i] == '}' ? i : -1;
    }
}
