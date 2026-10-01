using System.Text;
using AMud.ZScript.Commands;
using AMud.ZScript.Functions;

namespace AMud.ZScript.Syntax;

/// <summary>
/// The spelling changes of cMUD's pretty printing (the <c>pp…</c> preferences, used by Reformat script): command names
/// capitalised or expanded, function names in lower case, and a space before each function argument or none. They never
/// change what a script does: command and function names are not case-sensitive, an abbreviated command is only
/// expanded to a name that resolves to the same command, and the space around a function argument is trimmed when the
/// function is called.
/// </summary>
public static class ScriptStyle
{
    /// <summary>
    /// The name to write for <paramref name="command"/> (without the command character): the full name with
    /// <paramref name="expand"/> (<c>ppExpandCom</c>), in capitals with <paramref name="capitalize"/> (<c>ppCapCom</c>).
    /// An expanded name that is not capitalised keeps the case the name was typed in when it was all lower case.
    /// </summary>
    public static string CommandName(CommandStatement command, bool expand, bool capitalize) =>
        CommandWord(command.TypedName, expand, capitalize);

    /// <summary>
    /// <see cref="CommandName(CommandStatement, bool, bool)"/> for a command word as typed (<c>tr</c>, <c>else</c>); a word
    /// that is not a command is returned unchanged.
    /// </summary>
    public static string CommandWord(string typed, bool expand, bool capitalize)
    {
        if (CommandTable.Resolve(typed) is not { } command) return typed;
        var name = typed;
        if (expand && !string.Equals(name, command.Name, StringComparison.OrdinalIgnoreCase)
            && ReferenceEquals(CommandTable.Resolve(command.Name), command))
            name = name.Any(char.IsUpper) ? command.Name : command.Name.ToLowerInvariant();
        return capitalize ? name.ToUpperInvariant() : name;
    }

    /// <summary>
    /// <paramref name="text"/> with its built-in <c>%function(…)</c> calls respelled: the names in lower case with
    /// <paramref name="lowercase"/> (<c>ppLowerFunc</c>), and the arguments written <c>%f( a, b)</c> with
    /// <paramref name="spaceBefore"/> (<c>ppSpaceBefore</c>) or <c>%f(a,b)</c> without. Quoted strings, escaped
    /// characters (<paramref name="escape"/>), <c>%%</c>, unknown names and the arguments a function takes as a pattern
    /// or literal text are left as they are.
    /// </summary>
    public static string RewriteFunctions(string text, bool lowercase, bool spaceBefore, char escape = '~')
    {
        var sb = new StringBuilder(text.Length + 8);
        Rewrite(sb, text, 0, text.Length, lowercase, spaceBefore, escape);
        return sb.ToString();
    }

    private static void Rewrite(StringBuilder sb, string s, int start, int end, bool lowercase, bool spaceBefore, char escape)
    {
        var i = start;
        while (i < end)
        {
            var c = s[i];
            if (c == escape)
            {
                var next = Math.Min(end, i + 2);
                sb.Append(s, i, next - i);
                i = next;
                continue;
            }
            if (c == '"' && Scan.QuoteClose(s, i, end, escape) is var q and > 0)
            {
                sb.Append(s, i, q + 1 - i);
                i = q + 1;
                continue;
            }
            if (c == '%' && i + 1 < end && s[i + 1] == '%')
            {
                sb.Append("%%");
                i += 2;
                continue;
            }
            if (c != '%' || i + 1 >= end || !Scan.IsNameStart(s[i + 1]))
            {
                sb.Append(c);
                i++;
                continue;
            }
            var j = i + 1;
            while (j < end && Scan.IsNameChar(s[j])) j++;
            var name = s[(i + 1)..j];
            var function = FunctionTable.Find(name);
            if (function is null)
            {
                sb.Append(s, i, j - i);
                i = j;
                continue;
            }
            sb.Append('%').Append(lowercase ? name.ToLowerInvariant() : name);
            var close = j < end && s[j] == '(' ? Scan.ParenClose(s, j, end, escape) : -1;
            if (close < 0)
            {
                i = j;
                continue;
            }
            sb.Append('(');
            var (cs, ce) = Scan.Trim(s, j + 1, close);
            if (ce > cs)
            {
                var index = 0;
                foreach (var (ps, pe) in Scan.SplitTopLevel(s, j + 1, close, ',', escape))
                {
                    var (ts, te) = Scan.Trim(s, ps, pe);
                    if (index > 0) sb.Append(',');
                    if (spaceBefore && te > ts) sb.Append(' ');
                    if (function.KindAt(index).IsRaw()) sb.Append(s, ts, te - ts);
                    else Rewrite(sb, s, ts, te, lowercase, spaceBefore, escape);
                    index++;
                }
            }
            sb.Append(')');
            i = close + 1;
        }
    }
}
