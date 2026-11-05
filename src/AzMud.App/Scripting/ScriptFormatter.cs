using System.Text;
using System.Text.RegularExpressions;
using AzMud.ZScript.Syntax;
using ZBlock = AzMud.ZScript.Syntax.ScriptBlock;

namespace AzMud.App.Scripting;

/// <summary>
/// cMUD's pretty-printing options (the <c>pp…</c> preferences, Preferences › Styles › Syntax Editor), which Reformat
/// script applies. The defaults are the layout azMUD's Reformat had before the options, with zMUD's documented default of a
/// space before function arguments.
/// </summary>
public sealed record ScriptFormatOptions
{
    public static ScriptFormatOptions Default { get; } = new();

    /// <summary><c>ppSpaceBefore</c>: <c>%function( arg1, arg2)</c>, else <c>%function(arg1,arg2)</c>.</summary>
    public bool SpaceBeforeArguments { get; init; } = true;

    /// <summary><c>ppCapCom</c>: <c>#coMMand</c> becomes <c>#COMMAND</c>.</summary>
    public bool CapitalizeCommands { get; init; }

    /// <summary><c>ppExpandCom</c>: an abbreviated command gets its full name (<c>#tr</c> becomes <c>#trigger</c>).</summary>
    public bool ExpandCommands { get; init; }

    /// <summary><c>ppLowerFunc</c>: <c>%FunCtion</c> becomes <c>%function</c>.</summary>
    public bool LowercaseFunctions { get; init; }

    /// <summary>
    /// <c>ppAlignBlock</c>: the <c>}</c> that closes a block lines up with the line that opened it; off, it is indented
    /// with the block's statements (<c>  } {</c>). UNVERIFIED: cMUD does not document the option; this is the reading of
    /// its name that matches the two layouts zMUD and cMUD scripts are found in.
    /// </summary>
    public bool AlignBlocks { get; init; } = true;

    /// <summary>
    /// <c>ppSingleBlock</c>: a block of one statement that has no block of its own stays on the line (<c>#IF (@a) {#SAY hi}</c>).
    /// UNVERIFIED, as <see cref="AlignBlocks"/>.
    /// </summary>
    public bool SingleLineBlocks { get; init; }

    /// <summary><c>ppIndent</c>: the spaces a nested block is indented by.</summary>
    public int Indent { get; init; } = 2;

    /// <summary>The options as the preferences set them (application-wide, as cMUD's syntax editor options).</summary>
    public static ScriptFormatOptions From(AzMud.App.Preferences.PreferenceService prefs) => new()
    {
        SpaceBeforeArguments = prefs.GetBool("ppSpaceBefore", null),
        CapitalizeCommands = prefs.GetBool("ppCapCom", null),
        ExpandCommands = prefs.GetBool("ppExpandCom", null),
        LowercaseFunctions = prefs.GetBool("ppLowerFunc", null),
        AlignBlocks = prefs.GetBool("ppAlignBlock", null),
        SingleLineBlocks = prefs.GetBool("ppSingleBlock", null),
        Indent = prefs.GetInt("ppIndent", null),
    };
}

/// <summary>
/// cMUD's Reformat script (the package editor's Editor menu, Ctrl-M in cMUD): lays a zScript script out as indented
/// multi-line code. Statements go on lines of their own, and the <c>{}</c> blocks of commands that run scripts
/// (<c>#IF</c>, <c>#LOOP</c>, <c>#FORALL</c>, the script of <c>#TRIGGER</c> or <c>#ALIAS</c>...) are opened at the end of
/// the line, their statements indented, and closed on a line of their own. With the <see cref="ScriptFormatOptions"/>
/// (cMUD's <c>pp…</c> preferences) command names are capitalised or expanded, function names put in lower case and
/// function arguments spaced. Everything else (patterns, strings, string lists, expressions, alias arguments) is kept
/// exactly as written, and comments stay where they were.
/// </summary>
/// <remarks>
/// The script is parsed with AzMud.ZScript's parser (the syntax tree says which braces hold script and which arguments are
/// patterns), and the result is parsed again and compared with the original: a script with syntax errors, or one whose
/// meaning the new layout would change, is left alone.
/// </remarks>
public static partial class ScriptFormatter
{
    /// <summary>The reformatted script, or null when it cannot be reformatted (syntax errors).</summary>
    public static string? Format(string script, ScriptFormatOptions? options = null)
    {
        var o = options ?? ScriptFormatOptions.Default;
        var parsed = ScriptParser.Parse(script);
        if (parsed.HasErrors) return null;
        var sb = new StringBuilder();
        new Writer(script, o).WriteBlock(sb, parsed.Root.Statements, 0, script.Length, 0);
        var result = sb.ToString().TrimEnd('\n', ' ');
        var again = ScriptParser.Parse(result);
        if (again.HasErrors || Shape(result, again.Root) != Shape(script, parsed.Root)) return null;
        return result;
    }

    private sealed class Writer(string text, ScriptFormatOptions o)
    {
        /// <summary>Writes the statements of a block, one per line at <paramref name="depth"/>, with the comments between them.</summary>
        public void WriteBlock(StringBuilder sb, IReadOnlyList<Statement> statements, int start, int end, int depth)
        {
            var pos = start;
            foreach (var statement in statements)
            {
                WriteComments(sb, text[pos..Math.Max(pos, statement.Offset)], depth);
                sb.Append(Pad(depth));
                WriteStatement(sb, statement, depth);
                sb.Append('\n');
                pos = Math.Max(pos, End(statement));
            }
            WriteComments(sb, text[Math.Min(pos, end)..end], depth);
        }

        /// <summary>What lies between statements: separators and white space are dropped, comments kept on lines of their own.</summary>
        private void WriteComments(StringBuilder sb, string gap, int depth)
        {
            foreach (var line in gap.Split('\n'))
            {
                var kept = line.Trim().Trim(';').Trim();
                if (kept.Length > 0) sb.Append(Pad(depth)).Append(kept).Append('\n');
            }
        }

        private void WriteStatement(StringBuilder sb, Statement statement, int depth)
        {
            var end = End(statement);
            if (statement is not CommandStatement command)
            {
                // Text, assignments and #n repeats: only the functions' spelling changes. Speedwalks and unknown #words stay.
                var raw = text[statement.Offset..end];
                sb.Append(Between(statement is TextStatement or AssignmentStatement or RepeatStatement ? Functions(raw) : raw, depth).TrimEnd());
                return;
            }
            var blocks = ScriptArgs(command).Where(a => a.Offset >= statement.Offset && a.Offset + a.Raw.Length <= end).OrderBy(a => a.Offset).ToList();
            var clauses = command.ElseClauses.Select(c => c.Block).ToHashSet();
            var kept = command.Args.Where(a => IsKeptAsWritten(a.Kind)).Select(a => (a.Offset, End: a.Offset + a.Raw.Length)).ToList();
            // The command character and the name, respelled; then the arguments.
            sb.Append(text[statement.Offset]).Append(ScriptStyle.CommandName(command, o.ExpandCommands, o.CapitalizeCommands));
            var pos = Math.Min(end, statement.Offset + 1 + command.TypedName.Length);
            foreach (var arg in blocks)
            {
                var piece = Code(pos, arg.Offset, kept);
                if (clauses.Contains(arg)) piece = CommandWords(piece); // #ELSE, #ELSEIF
                sb.Append(Between(piece, depth));
                var inner = arg.Block.Statements;
                if (inner.Count == 0 && arg.Content.Trim().Length == 0) sb.Append(arg.Raw);
                else if (o.SingleLineBlocks && IsSingleLine(arg))
                {
                    sb.Append('{');
                    WriteStatement(sb, inner[0], depth);
                    sb.Append('}');
                }
                else
                {
                    sb.Append("{\n");
                    WriteBlock(sb, inner, arg.ContentOffset, arg.ContentOffset + arg.Content.Length, depth + 1);
                    sb.Append(Pad(o.AlignBlocks ? depth : depth + 1)).Append('}');
                }
                pos = arg.Offset + arg.Raw.Length;
            }
            sb.Append(Between(Code(pos, end, kept), depth).TrimEnd());
        }

        /// <summary>A block of one statement on one line, with no block of its own and no comment (<c>ppSingleBlock</c>).</summary>
        private bool IsSingleLine(Arg block)
        {
            if (block.Block.Statements is not [var only] || block.Content.Contains('\n')) return false;
            if (only is CommandStatement c && ScriptArgs(c).Any()) return false;
            var before = text[block.ContentOffset..Math.Max(block.ContentOffset, only.Offset)];
            var after = text[Math.Min(End(only), block.ContentOffset + block.Content.Length)..(block.ContentOffset + block.Content.Length)];
            return before.Trim().Trim(';').Trim().Length == 0 && after.Trim().Trim(';').Trim().Length == 0;
        }

        /// <summary>
        /// <c>text[from..to)</c> with the functions respelled, except in the arguments that are <paramref name="kept"/> as
        /// written (patterns, alarm times, literal text).
        /// </summary>
        private string Code(int from, int to, List<(int Offset, int End)> kept)
        {
            if (to <= from) return "";
            var sb = new StringBuilder();
            var pos = from;
            foreach (var (start, stop) in kept.Where(k => k.End > from && k.Offset < to).OrderBy(k => k.Offset))
            {
                var s = Math.Max(start, from);
                if (s > pos) sb.Append(Functions(text[pos..s]));
                var e = Math.Min(stop, to);
                if (e > Math.Max(pos, s)) sb.Append(text, Math.Max(pos, s), e - Math.Max(pos, s));
                pos = Math.Max(pos, e);
            }
            if (pos < to) sb.Append(Functions(text[pos..to]));
            return sb.ToString();
        }

        private string Functions(string code) =>
            code.Contains('%') ? ScriptStyle.RewriteFunctions(code, o.LowercaseFunctions, o.SpaceBeforeArguments) : code;

        /// <summary>The <c>#ELSE</c> and <c>#ELSEIF</c> of an <c>#IF</c>'s clauses, respelled as the command names are.</summary>
        private string CommandWords(string piece) => o.CapitalizeCommands || o.ExpandCommands
            ? CommandWordPattern().Replace(piece, m => "#" + ScriptStyle.CommandWord(m.Groups[1].Value, o.ExpandCommands, o.CapitalizeCommands))
            : piece;

        private string Pad(int depth) => new(' ', depth * Math.Clamp(o.Indent, 0, 16));

        /// <summary>The text between a statement's pieces: a line break (with the statement's indent) where there was one.</summary>
        private string Between(string piece, int depth)
        {
            if (piece.Length == 0 || !piece.Contains('\n')) return piece;
            var sb = new StringBuilder();
            var i = 0;
            while (i < piece.Length)
            {
                if (!char.IsWhiteSpace(piece[i]))
                {
                    sb.Append(piece[i++]);
                    continue;
                }
                var s = i;
                while (i < piece.Length && char.IsWhiteSpace(piece[i])) i++;
                var run = piece[s..i];
                sb.Append(run.Contains('\n') ? "\n" + Pad(depth) : run);
            }
            return sb.ToString();
        }
    }

    [GeneratedRegex(@"(?<=^|[\s;}])#([A-Za-z]+)")]
    private static partial Regex CommandWordPattern();

    /// <summary>Arguments whose text is passed on as it is (a pattern, an alarm time, literal text): never respelled.</summary>
    private static bool IsKeptAsWritten(ParamKind kind) =>
        kind is ParamKind.Pattern or ParamKind.Alarm or ParamKind.Literal or ParamKind.Range or ParamKind.VarName or ParamKind.None;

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

    /// <summary>Text compared with the functions' spelling taken out (the options change it, never what it does).</summary>
    private static string Canonical(string code) => ScriptStyle.RewriteFunctions(code, lowercase: true, spaceBefore: false);

    /// <summary>
    /// What must not change: the statements, their kinds and commands, every argument that is not a script block (as
    /// written, but for the functions' spelling) and, recursively, the script blocks' statements.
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
                        else sb.Append(IsKeptAsWritten(arg.Kind) ? arg.Raw.Trim() : Canonical(arg.Raw.Trim())).Append('\u0001');
                    }
                    foreach (var clause in c.ElseClauses) sb.Append(clause.Condition is { } cond ? Canonical(cond.Raw.Trim()) : null).Append('\u0002');
                    sb.Append(')');
                }
                else sb.Append(Canonical(text.Substring(s.Offset, s.Length).Trim()));
                sb.Append(';');
            }
            sb.Append(']');
        }
        Walk(block.Statements);
        return sb.ToString();
    }
}
