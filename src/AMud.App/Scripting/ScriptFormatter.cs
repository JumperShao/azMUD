using System.Text;
using AMud.ZScript.Syntax;
using ZBlock = AMud.ZScript.Syntax.ScriptBlock;

namespace AMud.App.Scripting;

/// <summary>
/// cMUD's Reformat script (the package editor's Editor menu, Ctrl-M in cMUD): lays a zScript script out as indented
/// multi-line code. Statements go on lines of their own, and the <c>{}</c> blocks of commands that run scripts
/// (<c>#IF</c>, <c>#LOOP</c>, <c>#FORALL</c>, the script of <c>#TRIGGER</c> or <c>#ALIAS</c>...) are opened at the end of
/// the line, their statements indented by two spaces, and closed on a line of their own. Everything else (patterns,
/// strings, string lists, expressions, alias arguments) is kept exactly as written, and comments stay where they were.
/// </summary>
/// <remarks>
/// Only the layout changes: cMUD's pretty-printing options (capitalised or expanded command names, spaces before
/// arguments, <c>ppIndent</c>...) are not applied. The script is parsed with AMud.ZScript's parser (the syntax tree says
/// which braces hold script), and the result is parsed again and compared with the original: a script with syntax
/// errors, or one whose meaning the new layout would change, is left alone.
/// </remarks>
public static class ScriptFormatter
{
    private const string Indent = "  ";

    /// <summary>The reformatted script, or null when it cannot be reformatted (syntax errors).</summary>
    public static string? Format(string script)
    {
        var parsed = ScriptParser.Parse(script);
        if (parsed.HasErrors) return null;
        var sb = new StringBuilder();
        WriteBlock(sb, script, parsed.Root.Statements, 0, script.Length, 0);
        var result = sb.ToString().TrimEnd('\n', ' ');
        var again = ScriptParser.Parse(result);
        if (again.HasErrors || Shape(result, again.Root) != Shape(script, parsed.Root)) return null;
        return result;
    }

    /// <summary>Writes the statements of a block, one per line at <paramref name="depth"/>, with the comments between them.</summary>
    private static void WriteBlock(StringBuilder sb, string text, IReadOnlyList<Statement> statements, int start, int end, int depth)
    {
        var pos = start;
        foreach (var statement in statements)
        {
            WriteComments(sb, text[pos..Math.Max(pos, statement.Offset)], depth);
            sb.Append(Pad(depth));
            WriteStatement(sb, text, statement, depth);
            sb.Append('\n');
            pos = Math.Max(pos, End(statement));
        }
        WriteComments(sb, text[Math.Min(pos, end)..end], depth);
    }

    /// <summary>What lies between statements: separators and white space are dropped, comments kept on lines of their own.</summary>
    private static void WriteComments(StringBuilder sb, string gap, int depth)
    {
        foreach (var line in gap.Split('\n'))
        {
            var kept = line.Trim().Trim(';').Trim();
            if (kept.Length > 0) sb.Append(Pad(depth)).Append(kept).Append('\n');
        }
    }

    private static void WriteStatement(StringBuilder sb, string text, Statement statement, int depth)
    {
        var end = End(statement);
        var blocks = statement is CommandStatement command ? ScriptArgs(command).Where(a => a.Offset >= statement.Offset && a.Offset + a.Raw.Length <= end).OrderBy(a => a.Offset).ToList() : [];
        var pos = statement.Offset;
        foreach (var arg in blocks)
        {
            sb.Append(Between(text[pos..arg.Offset], depth));
            var inner = arg.Block.Statements;
            if (inner.Count == 0 && arg.Content.Trim().Length == 0) sb.Append(arg.Raw);
            else
            {
                sb.Append("{\n");
                WriteBlock(sb, text, inner, arg.ContentOffset, arg.ContentOffset + arg.Content.Length, depth + 1);
                sb.Append(Pad(depth)).Append('}');
            }
            pos = arg.Offset + arg.Raw.Length;
        }
        sb.Append(Between(text[pos..end], depth).TrimEnd());
    }

    /// <summary>
    /// Where a statement ends in the text: an <c>#IF</c> with <c>#ELSE</c>/<c>#ELSEIF</c> clauses (separate statements
    /// in the text that the parser attaches to it) ends after its last clause.
    /// </summary>
    private static int End(Statement statement)
    {
        var end = statement.Offset + statement.Length;
        if (statement is CommandStatement { ElseClauses: [.., var last] }) end = Math.Max(end, last.Block.Offset + last.Block.Raw.Length);
        return end;
    }

    /// <summary>The <c>{}</c> arguments of a command that hold script (its blocks and its else clauses).</summary>
    private static IEnumerable<Arg> ScriptArgs(CommandStatement command)
    {
        foreach (var arg in command.Args)
            if (IsScript(arg)) yield return arg;
        foreach (var clause in command.ElseClauses)
            if (clause.Block.Form == ArgForm.Brace) yield return clause.Block;
    }

    private static bool IsScript(Arg arg) => arg.Form == ArgForm.Brace && arg.Kind is ParamKind.Command or ParamKind.CommandStore;

    /// <summary>The text between a statement's pieces: a line break (with the statement's indent) where there was one.</summary>
    private static string Between(string text, int depth)
    {
        if (text.Length == 0 || !text.Contains('\n')) return text;
        var sb = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            if (!char.IsWhiteSpace(text[i]))
            {
                sb.Append(text[i++]);
                continue;
            }
            var s = i;
            while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
            var run = text[s..i];
            sb.Append(run.Contains('\n') ? "\n" + Pad(depth) : run);
        }
        return sb.ToString();
    }

    private static string Pad(int depth) => string.Concat(Enumerable.Repeat(Indent, depth));

    /// <summary>
    /// What must not change: the statements, their kinds and commands, every argument that is not a script block (as
    /// written) and, recursively, the script blocks' statements.
    /// </summary>
    private static string Shape(string text, ZBlock block)
    {
        var sb = new StringBuilder();
        void Walk(IReadOnlyList<Statement> statements)
        {
            sb.Append('[');
            foreach (var s in statements)
            {
                sb.Append(s.GetType().Name).Append(':');
                if (s is CommandStatement c)
                {
                    sb.Append(c.Command.Name).Append('(');
                    var scripts = ScriptArgs(c).ToHashSet();
                    foreach (var arg in c.Args.Concat(c.ElseClauses.Select(e => e.Block)))
                    {
                        if (scripts.Contains(arg)) Walk(arg.Block.Statements);
                        else sb.Append(arg.Raw.Trim()).Append('\u0001');
                    }
                    foreach (var clause in c.ElseClauses) sb.Append(clause.Condition?.Raw.Trim()).Append('\u0002');
                    sb.Append(')');
                }
                else sb.Append(text.Substring(s.Offset, s.Length).Trim());
                sb.Append(';');
            }
            sb.Append(']');
        }
        Walk(block.Statements);
        return sb.ToString();
    }
}
