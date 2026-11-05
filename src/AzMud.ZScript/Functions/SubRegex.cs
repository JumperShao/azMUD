using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AzMud.ZScript.Functions;

/// <summary>
/// The replacement language of <c>%subregex</c> (cMUD help "Advanced substitutions"): group references
/// (<c>\1</c>, <c>\name</c>, <c>\'1'</c>, <c>\{1}</c>, <c>\&lt;1&gt;</c>, <c>\g{1}</c>, <c>\k'name'</c>, <c>(?P=name)</c>),
/// octal and hex escapes, and the special substitutions <c>(?MEMBER:ref)</c>, <c>(?LIST:ref)</c>, <c>(?INSTANCE)</c>,
/// <c>(?ERROR)</c>, <c>(?DEBUG)</c> and conditionals <c>(?(ref)true|false)</c>, <c>(?(&gt;7)...)</c>, <c>(?(^)...)</c>,
/// <c>(?($)...)</c>. Every reference accepts an instance suffix: <c>:7</c> (the 7th match), <c>:-1</c>/<c>:+1</c>
/// (relative) or <c>:$</c> (the final match).
/// </summary>
internal static class SubRegex
{
    private abstract record Node;
    private sealed record Literal(string Text) : Node;
    private sealed record GroupRef(string Group, string? Instance, bool Bare = false) : Node;
    private sealed record Member(string Group, string? Instance) : Node;
    private sealed record ListOf(string Group, string? Instance) : Node;
    private sealed record InstanceNode : Node;
    private sealed record ErrorNode : Node;
    private sealed record DebugNode : Node;
    private sealed record Conditional(string Condition, List<Node> True, List<Node> False) : Node;

    /// <summary>
    /// Replaces every match of <paramref name="regex"/> in <paramref name="input"/> with the expanded
    /// <paramref name="replacement"/>; <paramref name="finish"/> post-processes each substituted text (zScript expansion).
    /// </summary>
    public static string Replace(string input, Regex regex, string replacement, Func<string, string> finish)
    {
        var nodes = Parse(replacement, 0, replacement.Length, out _);
        var matches = regex.Matches(input).Cast<Match>().Where(m => m.Success).ToList();
        var ctx = new Context(regex, matches, input);
        var sb = new StringBuilder();

        // (?(^)...) conditionals at the top level are placed at the start of the string, (?($)...) at the end.
        var atStart = nodes.OfType<Conditional>().Where(n => n.Condition == "^").ToList();
        var atEnd = nodes.OfType<Conditional>().Where(n => n.Condition == "$").ToList();
        var perMatch = nodes.Where(n => !atStart.Contains(n) && !atEnd.Contains(n)).ToList();
        foreach (var cond in atStart) sb.Append(Evaluate(cond.True, ctx, 0));

        var last = 0;
        for (var i = 0; i < matches.Count; i++)
        {
            var m = matches[i];
            sb.Append(input, last, m.Index - last);
            sb.Append(finish(Evaluate(perMatch, ctx, i + 1)));
            last = m.Index + m.Length;
        }
        sb.Append(input, last, input.Length - last);
        foreach (var cond in atEnd) sb.Append(Evaluate(cond.True, ctx, matches.Count));
        if (ctx.Debug) sb.Insert(0, ctx.DebugText());
        return sb.ToString();
    }

    private sealed class Context(Regex regex, List<Match> matches, string input)
    {
        public Regex Regex { get; } = regex;
        public List<Match> Matches { get; } = matches;
        public string Input { get; } = input;
        public bool Debug { get; set; }

        /// <summary>The match at a 1-based instance, or null.</summary>
        public Match? At(int instance) => instance >= 1 && instance <= Matches.Count ? Matches[instance - 1] : null;

        public int Resolve(string? spec, int current)
        {
            if (string.IsNullOrEmpty(spec)) return current;
            if (spec == "$") return Matches.Count;
            if (spec[0] is '+' or '-' && int.TryParse(spec, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var rel)) return current + rel;
            return int.TryParse(spec, out var abs) ? abs : current;
        }

        public string DebugText()
        {
            var sb = new StringBuilder("<subregex pattern=\"").Append(Escape(Regex.ToString())).Append("\" matches=\"").Append(Matches.Count).Append("\">");
            for (var i = 0; i < Matches.Count; i++)
                sb.Append("<match n=\"").Append(i + 1).Append("\" pos=\"").Append(Matches[i].Index + 1).Append("\">")
                  .Append(Escape(Matches[i].Value)).Append("</match>");
            return sb.Append("</subregex>").ToString();
        }

        private static string Escape(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    }

    // ================================================================== evaluation

    private static string Evaluate(List<Node> nodes, Context ctx, int instance)
    {
        var sb = new StringBuilder();
        foreach (var node in nodes)
        {
            switch (node)
            {
                case Literal l:
                    sb.Append(l.Text);
                    break;
                case GroupRef { Bare: true } g:
                {
                    // \name: the longest prefix that names a group; otherwise the text is kept (\z stays \z).
                    var names = ctx.Regex.GetGroupNames();
                    var length = g.Group.Length;
                    while (length > 0 && !names.Contains(g.Group[..length], StringComparer.Ordinal)) length--;
                    if (length == 0) sb.Append('\\').Append(g.Group);
                    else sb.Append(Group(ctx, g.Group[..length], instance)?.Value ?? "").Append(g.Group[length..]);
                    break;
                }
                case GroupRef g:
                    sb.Append(Group(ctx, g.Group, ctx.Resolve(g.Instance, instance))?.Value ?? "");
                    break;
                case Member mem:
                    sb.Append(MemberIndex(ctx, mem.Group, ctx.Resolve(mem.Instance, instance)));
                    break;
                case ListOf list:
                {
                    var upTo = ctx.Resolve(list.Instance, instance);
                    var items = new List<string>();
                    for (var i = 1; i <= Math.Min(upTo, ctx.Matches.Count); i++)
                        if (Group(ctx, list.Group, i) is { Success: true } grp) items.Add(grp.Value);
                    sb.Append(string.Join('|', items));
                    break;
                }
                case InstanceNode:
                    sb.Append(instance.ToString(CultureInfo.InvariantCulture));
                    break;
                case ErrorNode:
                    break;
                case DebugNode:
                    ctx.Debug = true;
                    break;
                case Conditional cond:
                    sb.Append(Evaluate(Test(cond.Condition, ctx, instance) ? cond.True : cond.False, ctx, instance));
                    break;
            }
        }
        return sb.ToString();
    }

    private static Group? Group(Context ctx, string name, int instance)
    {
        if (ctx.At(instance) is not { } m) return null;
        var group = m.Groups[name];
        return group.Success ? group : null;
    }

    /// <summary>(?MEMBER): the 1-based position of the alternative of the group's pattern that matched.</summary>
    private static string MemberIndex(Context ctx, string name, int instance)
    {
        if (Group(ctx, name, instance) is not { } group) return "";
        var alternatives = Alternatives(ctx.Regex, name);
        for (var i = 0; i < alternatives.Count; i++)
        {
            try
            {
                if (Regex.IsMatch(group.Value, "^(?:" + alternatives[i] + ")$", ctx.Regex.Options)) return (i + 1).ToString(CultureInfo.InvariantCulture);
            }
            catch (ArgumentException)
            {
                // An alternative that is not a regex on its own: compare literally.
                if (string.Equals(alternatives[i], group.Value, StringComparison.OrdinalIgnoreCase)) return (i + 1).ToString(CultureInfo.InvariantCulture);
            }
        }
        return "0";
    }

    /// <summary>The top-level alternatives of a capture group's pattern text.</summary>
    private static List<string> Alternatives(Regex regex, string name)
    {
        var pattern = regex.ToString();
        var groups = FindGroups(pattern);
        var number = int.TryParse(name, out var n) ? n : -1;
        (int Start, int End)? span = null;
        var index = 0;
        foreach (var (start, end, groupName) in groups)
        {
            if (groupName is null) index++;
            if (groupName is not null ? string.Equals(groupName, name, StringComparison.Ordinal) : index == number)
            {
                span = (start, end);
                break;
            }
        }
        if (span is not { } s) return [];
        var body = pattern[s.Start..s.End];
        var result = new List<string>();
        var depth = 0;
        var from = 0;
        for (var i = 0; i < body.Length; i++)
        {
            var ch = body[i];
            if (ch == '\\') { i++; continue; }
            if (ch == '[')
            {
                while (i < body.Length && body[i] != ']') i++;
                continue;
            }
            if (ch == '(') depth++;
            else if (ch == ')') depth--;
            else if (ch == '|' && depth == 0)
            {
                result.Add(body[from..i]);
                from = i + 1;
            }
        }
        result.Add(body[from..]);
        return result;
    }

    /// <summary>Capture groups of a pattern in order: body span and name (null for numbered groups).</summary>
    private static List<(int Start, int End, string? Name)> FindGroups(string pattern)
    {
        var result = new List<(int, int, string?)>();
        var stack = new Stack<(int Index, int BodyStart, string? Name, bool Capturing)>();
        for (var i = 0; i < pattern.Length; i++)
        {
            var ch = pattern[i];
            if (ch == '\\') { i++; continue; }
            if (ch == '[')
            {
                while (i < pattern.Length && pattern[i] != ']') { if (pattern[i] == '\\') i++; i++; }
                continue;
            }
            if (ch == '(')
            {
                if (i + 1 < pattern.Length && pattern[i + 1] == '?')
                {
                    if (i + 2 < pattern.Length && pattern[i + 2] is '<' or '\'' or 'P' && !(pattern.Length > i + 3 && pattern[i + 3] is '=' or '!'))
                    {
                        var nameStart = pattern[i + 2] == 'P' ? i + 4 : i + 3;
                        var close = pattern.IndexOfAny(['>', '\''], nameStart);
                        if (close > 0)
                        {
                            stack.Push((result.Count, close + 1, pattern[nameStart..close], true));
                            result.Add((0, 0, null));
                            i = close;
                            continue;
                        }
                    }
                    stack.Push((-1, i, null, false));
                    continue;
                }
                stack.Push((result.Count, i + 1, null, true));
                result.Add((0, 0, null));
            }
            else if (ch == ')' && stack.Count > 0)
            {
                var open = stack.Pop();
                if (open.Capturing) result[open.Index] = (open.BodyStart, i, open.Name);
            }
        }
        return result;
    }

    /// <summary>Evaluates a conditional's test: a group reference (captured?) or a comparison with the instance counter.</summary>
    private static bool Test(string condition, Context ctx, int instance)
    {
        var c = condition.Trim();
        foreach (var op in new[] { ">=", "<=", "!=", "<>", ">", "<", "=" })
        {
            if (!c.StartsWith(op, StringComparison.Ordinal)) continue;
            if (!int.TryParse(c[op.Length..].Trim(), out var n)) return false;
            return op switch
            {
                ">=" => instance >= n,
                "<=" => instance <= n,
                "!=" or "<>" => instance != n,
                ">" => instance > n,
                "<" => instance < n,
                _ => instance == n,
            };
        }
        var (group, inst) = SplitInstance(c);
        return Group(ctx, group, ctx.Resolve(inst, instance)) is { Success: true };
    }

    private static (string Group, string? Instance) SplitInstance(string reference)
    {
        var colon = reference.IndexOf(':');
        return colon < 0 ? (reference, null) : (reference[..colon], reference[(colon + 1)..]);
    }

    // ================================================================== parsing

    /// <summary>Parses [start, end) into nodes; inside a conditional it stops at the top-level '|' or ')'.</summary>
    private static List<Node> Parse(string s, int start, int end, out int stoppedAt, bool inConditional = false)
    {
        var nodes = new List<Node>();
        var text = new StringBuilder();
        void Flush()
        {
            if (text.Length == 0) return;
            nodes.Add(new Literal(text.ToString()));
            text.Clear();
        }
        var i = start;
        for (; i < end; i++)
        {
            var ch = s[i];
            if (inConditional && ch is '|' or ')')
            {
                Flush();
                stoppedAt = i;
                return nodes;
            }
            if (ch == '(' && i + 1 < end && s[i + 1] == '?')
            {
                if (TryParseSpecial(s, i, end, out var node, out var next))
                {
                    Flush();
                    nodes.Add(node);
                    i = next - 1;
                    continue;
                }
            }
            if (ch == '\\' && i + 1 < end && TryParseEscape(s, i, end, out var escaped, out var after))
            {
                if (escaped is Literal lit) text.Append(lit.Text);
                else
                {
                    Flush();
                    nodes.Add(escaped);
                }
                i = after - 1;
                continue;
            }
            text.Append(ch);
        }
        Flush();
        stoppedAt = i;
        return nodes;
    }

    private static bool TryParseSpecial(string s, int i, int end, out Node node, out int next)
    {
        node = new Literal("");
        next = i;
        var rest = s.AsSpan(i, end - i);
        if (rest.StartsWith("(?INSTANCE)")) { node = new InstanceNode(); next = i + 11; return true; }
        if (rest.StartsWith("(?ERROR)")) { node = new ErrorNode(); next = i + 8; return true; }
        if (rest.StartsWith("(?DEBUG)")) { node = new DebugNode(); next = i + 8; return true; }
        if (rest.StartsWith("(?MEMBER:") || rest.StartsWith("(?LIST:"))
        {
            var member = rest.StartsWith("(?MEMBER:");
            var from = i + (member ? 9 : 7);
            var close = s.IndexOf(')', from);
            if (close < 0 || close >= end) return false;
            var (group, inst) = SplitInstance(s[from..close]);
            node = member ? new Member(group, inst) : new ListOf(group, inst);
            next = close + 1;
            return true;
        }
        if (rest.StartsWith("(?P="))
        {
            var close = s.IndexOf(')', i);
            if (close < 0 || close >= end) return false;
            var (group, inst) = SplitInstance(s[(i + 4)..close]);
            node = new GroupRef(group, inst);
            next = close + 1;
            return true;
        }
        if (rest.StartsWith("(?("))
        {
            var condClose = s.IndexOf(')', i + 3);
            if (condClose < 0 || condClose >= end) return false;
            var condition = s[(i + 3)..condClose];
            var trueNodes = Parse(s, condClose + 1, end, out var stop, inConditional: true);
            var falseNodes = new List<Node>();
            if (stop < end && s[stop] == '|') falseNodes = Parse(s, stop + 1, end, out stop, inConditional: true);
            if (stop >= end || s[stop] != ')') return false;
            node = new Conditional(condition, trueNodes, falseNodes);
            next = stop + 1;
            return true;
        }
        return false;
    }

    /// <summary>A backslash sequence: a group reference (with optional instance), an octal/hex escape, or an escaped backslash.</summary>
    private static bool TryParseEscape(string s, int i, int end, out Node node, out int next)
    {
        node = new Literal("");
        next = i;
        var c = s[i + 1];
        if (char.IsAsciiDigit(c))
        {
            if (i + 4 <= end && c <= '3' && IsOctal(s[i + 2]) && IsOctal(s[i + 3]))
            {
                node = new Literal(((char)Convert.ToInt32(s.Substring(i + 1, 3), 8)).ToString());
                next = i + 4;
                return true;
            }
            var j = i + 1;
            while (j < end && j - i <= 2 && char.IsAsciiDigit(s[j])) j++;
            node = new GroupRef(s[(i + 1)..j], null);
            next = j;
            return true;
        }
        if (c is '\'' or '{' or '<' || c is 'g' or 'k' && i + 2 < end && s[i + 2] is '{' or '\'' or '<')
        {
            var openAt = c is 'g' or 'k' ? i + 2 : i + 1;
            var closeChar = s[openAt] switch { '{' => '}', '<' => '>', _ => '\'' };
            var close = s.IndexOf(closeChar, openAt + 1);
            if (close < 0 || close >= end) return false;
            var (group, inst) = SplitInstance(s[(openAt + 1)..close]);
            node = new GroupRef(group, inst);
            next = close + 1;
            return true;
        }
        if (c == 'x' && i + 3 < end && int.TryParse(s.AsSpan(i + 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
        {
            node = new Literal(((char)hex).ToString());
            next = i + 4;
            return true;
        }
        if (c == '\\')
        {
            node = new Literal("\\");
            next = i + 2;
            return true;
        }
        if (char.IsLetter(c) || c == '_')
        {
            // \name: a named group (the longest name that follows).
            var j = i + 1;
            while (j < end && (char.IsLetterOrDigit(s[j]) || s[j] == '_')) j++;
            node = new GroupRef(s[(i + 1)..j], null, Bare: true);
            next = j;
            return true;
        }
        return false;
    }

    private static bool IsOctal(char c) => c is >= '0' and <= '7';
}
