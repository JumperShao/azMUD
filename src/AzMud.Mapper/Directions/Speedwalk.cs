using System.Globalization;
using System.Text;

namespace AzMud.Mapper.Directions;

/// <summary>
/// cMUD speedwalk strings: an optional leading movement char (<c>.</c>), runs of direction characters with optional counts
/// (<c>3n2e</c>, max 999), and arbitrary commands in parentheses (<c>(open door)</c>, <c>(unlock door;open door)</c>).
/// This is the format <c>%walk</c> / <c>%pathfrom</c> return: <c>.3n2e(enter portal)w</c>.
/// </summary>
public static class Speedwalk
{
    /// <summary>Largest repeat count cMUD accepts per step.</summary>
    public const int MaxCount = 999;

    /// <summary>A parsed token: either a direction character with a count, or a literal command group.</summary>
    public readonly record struct Token(char Direction, int Count, string? Command)
    {
        public bool IsCommand => Command is not null;
    }

    /// <summary>
    /// Tokenises a speedwalk. Returns false if <paramref name="path"/> contains characters that are neither known direction
    /// characters, digits nor parenthesised commands (such text is a literal command, not a speedwalk).
    /// </summary>
    public static bool TryTokenize(string path, DirectionTable dirs, out List<Token> tokens, char movementChar = '.', bool allowUnknownChars = false)
    {
        tokens = new List<Token>();
        var s = path.Trim();
        if (s.Length > 0 && s[0] == movementChar) s = s[1..];
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }
            var count = 0;
            var hasCount = false;
            while (i < s.Length && char.IsAsciiDigit(s[i]))
            {
                count = Math.Min(count * 10 + (s[i] - '0'), 100_000);
                hasCount = true;
                i++;
            }
            if (!hasCount) count = 1;
            if (i >= s.Length) return false; // trailing number
            c = s[i];
            if (c == '(' || c == '{')
            {
                var close = c == '(' ? ')' : '}';
                var depth = 0;
                var start = i + 1;
                var j = i;
                for (; j < s.Length; j++)
                {
                    if (s[j] == c) depth++;
                    else if (s[j] == close && --depth == 0) break;
                }
                if (j >= s.Length) return false;
                var body = s[start..j];
                for (var k = 0; k < Math.Max(1, count); k++) tokens.Add(new Token('\0', 1, body));
                i = j + 1;
                continue;
            }
            if (dirs.ForChar(c) is null && !allowUnknownChars) return false;
            tokens.Add(new Token(c, count, null));
            i++;
        }
        return true;
    }

    /// <summary>
    /// Expands a speedwalk into the commands to send. Direction characters become their first command; unknown characters
    /// are sent as-is (zMUD behaviour); parenthesised groups are split on <c>;</c>.
    /// </summary>
    public static IReadOnlyList<string> Parse(string path, DirectionTable dirs, char movementChar = '.')
    {
        // Several speedwalks separated by ;. (what Format writes when a command follows directions: .2n;.(enter portal)w).
        var segments = SplitTopLevel(path).ToList();
        if (segments.Count > 1 && segments.Skip(1).All(s => s.TrimStart().StartsWith(movementChar)))
            return segments.SelectMany(s => Parse(s, dirs, movementChar)).ToList();
        var result = new List<string>();
        if (!TryTokenize(path, dirs, out var tokens, movementChar, allowUnknownChars: true)) return [path.Trim()];
        foreach (var t in tokens)
        {
            if (t.IsCommand)
            {
                foreach (var cmd in SplitCommands(t.Command!)) result.Add(cmd);
                continue;
            }
            var command = dirs.ForChar(t.Direction)?.Command ?? t.Direction.ToString();
            for (var k = 0; k < t.Count; k++) result.Add(command);
        }
        return result;
    }

    /// <summary>
    /// <c>%pathexpand</c>: splits on top-level <c>;</c>; segments that are valid speedwalks are expanded, other segments are
    /// kept as literal commands. <c>"3nwe;open door;n"</c> → <c>n,n,n,w,e,open door,n</c>.
    /// </summary>
    public static IReadOnlyList<string> Expand(string path, DirectionTable dirs, char movementChar = '.')
    {
        var result = new List<string>();
        foreach (var segment in SplitTopLevel(path))
        {
            var seg = segment.Trim();
            if (seg.Length == 0) continue;
            if (TryTokenize(seg, dirs, out _, movementChar)) result.AddRange(Parse(seg, dirs, movementChar));
            else result.Add(seg);
        }
        return result;
    }

    /// <summary>
    /// Builds a speedwalk from commands (<c>%pathcompress</c> / <c>%walk</c> output). Commands that belong to a direction
    /// become its speedwalk char, repeats are counted (<c>3n</c>), anything else is wrapped in parentheses. A command
    /// containing <c>;</c> is kept as one group: <c>(unlock door;open door)</c>.
    /// </summary>
    /// <param name="commands">Commands in order.</param>
    /// <param name="dirs">Direction settings.</param>
    /// <param name="leadingChar">Movement char to prefix (cMUD's <c>%walk</c> uses <c>.</c>), or null for none.</param>
    public static string Format(IEnumerable<string> commands, DirectionTable dirs, char? leadingChar = '.')
    {
        var sb = new StringBuilder();
        if (leadingChar is { } lc) sb.Append(lc);
        var runChar = '\0';
        var runCount = 0;
        var afterDirection = false;

        void Flush()
        {
            while (runCount > 0)
            {
                var n = Math.Min(runCount, MaxCount);
                if (n > 1) sb.Append(n.ToString(CultureInfo.InvariantCulture));
                sb.Append(runChar);
                runCount -= n;
            }
            runCount = 0;
        }

        foreach (var raw in commands)
        {
            var cmd = raw.Trim();
            if (cmd.Length == 0) continue;
            var def = cmd.Contains(';') ? null : dirs.ForCommand(cmd);
            if (def is not null && def.SpeedwalkChar != '\0' && !char.IsAsciiDigit(def.SpeedwalkChar))
            {
                afterDirection = true;
                if (def.SpeedwalkChar == runChar) runCount++;
                else
                {
                    Flush();
                    runChar = def.SpeedwalkChar;
                    runCount = 1;
                }
                continue;
            }
            Flush();
            runChar = '\0';
            // A command after directions starts a new speedwalk, as cMUD 3.34 does: .4n4w;.(escape storm)es.
            if (afterDirection && leadingChar is { } lead) sb.Append(';').Append(lead);
            afterDirection = false;
            sb.Append('(').Append(cmd).Append(')');
        }
        Flush();
        return sb.ToString();
    }

    /// <summary><c>%pathcompress</c>: a '|' string list of commands to a speedwalk without leading char.</summary>
    public static string Compress(string stringList, DirectionTable dirs) =>
        Format(stringList.Split('|', StringSplitOptions.RemoveEmptyEntries), dirs, leadingChar: null);

    /// <summary>
    /// <c>%pathreverse</c>: reverses order and replaces each direction by its reverse (<c>3ens</c> → <c>ns3w</c>).
    /// Commands in parentheses and characters without a reverse are kept unchanged.
    /// </summary>
    public static string Reverse(string path, DirectionTable dirs, char movementChar = '.')
    {
        var trimmed = path.Trim();
        var hadLeading = trimmed.Length > 0 && trimmed[0] == movementChar;
        if (!TryTokenize(trimmed, dirs, out var tokens, movementChar, allowUnknownChars: true)) return path;
        var sb = new StringBuilder();
        if (hadLeading) sb.Append(movementChar);
        for (var i = tokens.Count - 1; i >= 0; i--)
        {
            var t = tokens[i];
            if (t.IsCommand)
            {
                sb.Append('(').Append(t.Command).Append(')');
                continue;
            }
            var def = dirs.ForChar(t.Direction);
            var rev = def is null ? null : dirs.Reverse(def);
            var ch = rev?.SpeedwalkChar ?? t.Direction;
            if (t.Count > 1) sb.Append(t.Count.ToString(CultureInfo.InvariantCulture));
            sb.Append(ch);
        }
        return sb.ToString();
    }

    /// <summary>Splits a command group on <c>;</c> (ignoring separators inside nested parentheses/braces/quotes).</summary>
    public static IReadOnlyList<string> SplitCommands(string text) =>
        SplitTopLevel(text).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();

    private static IEnumerable<string> SplitTopLevel(string text)
    {
        var depth = 0;
        var inQuote = false;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"') inQuote = !inQuote;
            else if (inQuote) continue;
            else if (c is '(' or '{') depth++;
            else if (c is ')' or '}') depth = Math.Max(0, depth - 1);
            else if (c == ';' && depth == 0)
            {
                yield return text[start..i];
                start = i + 1;
            }
        }
        yield return text[start..];
    }
}
