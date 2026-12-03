using System.Text;
using AzMud.ZScript.Commands;
using AzMud.ZScript.Functions;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Syntax;

/// <summary>The result of parsing a script: the syntax tree and any diagnostics.</summary>
public sealed class ParsedScript
{
    internal ParsedScript(string text, ScriptBlock root, IReadOnlyList<ScriptDiagnostic> diagnostics)
    {
        Text = text;
        Root = root;
        Diagnostics = diagnostics;
    }

    public string Text { get; }

    public ScriptBlock Root { get; }

    /// <summary>Errors and warnings. Nested blocks are parsed eagerly, so this covers the whole script.</summary>
    public IReadOnlyList<ScriptDiagnostic> Diagnostics { get; }

    public IEnumerable<ScriptDiagnostic> Errors => Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);

    public bool HasErrors => Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
}

/// <summary>
/// Parses zScript (cMUD dialect) text into a <see cref="ScriptBlock"/>. One parser instance owns one source
/// text; positions in the tree and diagnostics are offsets into that text.
/// </summary>
/// <remarks>
/// Statement forms, in the order they are recognised (docs/reference/zscript-language.md §3.2):
/// <c>#command</c> (and <c>#nnn</c> repeat), speedwalk (<c>.path</c>), assignment (<c>name = value</c>), and
/// everything else as a <see cref="TextStatement"/> (alias call, direction or MUD text). Command arguments are
/// parsed according to the parameter kinds of the command's signature.
/// </remarks>
public sealed class ScriptParser
{
    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase) { "and", "or", "xor", "not", "like" };

    private readonly string _s;
    private readonly SyntaxChars _c;
    private readonly DiagnosticBag _diags;

    /// <summary>Creates a parser for <paramref name="text"/> using <paramref name="chars"/> (default characters if null).</summary>
    public ScriptParser(string text, SyntaxChars? chars = null)
    {
        _s = text;
        _c = chars ?? SyntaxChars.Default;
        _diags = new DiagnosticBag(text);
    }

    /// <summary>
    /// Allow zMUD's single <c>&amp;</c> and <c>|</c> as logical AND/OR in expressions (cMUD does not; they are text there).
    /// </summary>
    public bool ZMudLogicalOperators { get; init; }

    internal static ScriptParser Standalone { get; } = new("");

    /// <summary>Parses a whole script.</summary>
    /// <summary>The deepest nesting of braces, parentheses and brackets a script may have (far beyond any real script).</summary>
    internal const int MaxNesting = 1000;

    /// <summary>The deepest nesting of {}, () and [] in <paramref name="text"/> (escaped characters are skipped).</summary>
    internal static int NestingDepth(string text, char escape)
    {
        int depth = 0, max = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == escape) i++;
            else if (c is '{' or '(' or '[') max = Math.Max(max, ++depth);
            else if (c is '}' or ')' or ']' && depth > 0) depth--;
        }
        return max;
    }

    public static ParsedScript Parse(string text, SyntaxChars? chars = null, bool zmudLogicalOperators = false)
    {
        var p = new ScriptParser(text, chars) { ZMudLogicalOperators = zmudLogicalOperators };
        ScriptBlock root;
        try
        {
            // The same limit on every platform: how much stack a thread has differs (Linux gives far more than macOS),
            // so the stack guard alone would let a script parse on one and not on another.
            if (NestingDepth(text, (chars ?? SyntaxChars.Default).Escape) > MaxNesting) throw new ZScriptRuntimeException(StackGuard.Message);
            root = p.ParseBlock(0, text.Length);
        }
        catch (ZScriptRuntimeException ex) when (ex.Message == StackGuard.Message)
        {
            // Nested so deeply that parsing it would overflow the stack: reported like any other syntax error.
            p._diags.Error(0, text.Length, StackGuard.Message);
            root = new ScriptBlock([]) { Offset = 0, Length = text.Length };
        }
        return new ParsedScript(text, root, p._diags.Items.ToList());
    }

    /// <summary>Parses an expression on its own (as <c>%eval</c> / <see cref="Core.Scripting.IScriptEngine.Evaluate"/> do).</summary>
    public static (Expr? Expression, IReadOnlyList<ScriptDiagnostic> Diagnostics) ParseExpressionText(string text, SyntaxChars? chars = null, bool zmudLogicalOperators = false)
    {
        var p = new ScriptParser(text, chars) { ZMudLogicalOperators = zmudLogicalOperators };
        Expr? e;
        try
        {
            e = p.TryParseExpression(0, text.Length, report: true);
        }
        catch (ZScriptRuntimeException ex) when (ex.Message == StackGuard.Message)
        {
            p._diags.Error(0, text.Length, StackGuard.Message);
            e = null;
        }
        return (e, p._diags.Items.ToList());
    }

    internal ScriptBlock ParseBlockText(string text) => new ScriptParser(text, _c) { ZMudLogicalOperators = ZMudLogicalOperators }.ParseBlock(0, text.Length);

    internal Expr? TryParseExpressionText(string text, bool condition = false) =>
        new ScriptParser(text, _c) { ZMudLogicalOperators = ZMudLogicalOperators }.TryParseExpression(0, text.Length, report: false, condition);

    internal TextTemplate ParseTemplateText(string text) => new ScriptParser(text, _c).ParseTemplate(0, text.Length);

    // ================================================================== blocks and statements

    internal ScriptBlock ParseBlock(int start, int end)
    {
        StackGuard.Ensure();
        var statements = new List<Statement>();
        foreach (var (s, e) in Lexer.SplitStatements(_s, start, end, _c, _diags))
        {
            var stmt = ParseStatement(s, e);
            if (stmt is CommandStatement { Command.Name: "ELSE" or "ELSEIF" } clause)
            {
                if (statements.Count > 0 && statements[^1] is CommandStatement { Command.Name: "IF" } ifStmt &&
                    (ifStmt.ElseClauses.Count == 0 || ifStmt.ElseClauses[^1].Condition is not null) && ifStmt.Args.Count < 3)
                {
                    var isElse = clause.Command.Name == "ELSE";
                    if (isElse && clause.Args.Count >= 1) ifStmt.ElseClauses.Add(new ElseClause(null, clause.Args[0]));
                    else if (!isElse && clause.Args.Count >= 2) ifStmt.ElseClauses.Add(new ElseClause(clause.Args[0], clause.Args[1]));
                    else _diags.Error(s, e - s, $"#{clause.Command.Name} is missing its arguments");
                    continue;
                }
                _diags.Error(s, e - s, $"#{clause.Command.Name} without a matching #IF");
            }
            statements.Add(stmt);
        }
        return new ScriptBlock(statements) { Offset = start, Length = end - start };
    }

    private Statement ParseStatement(int start, int end)
    {
        var c = _s[start];
        if (c == _c.Command && start + 1 < end)
        {
            var cmd = ParseCommand(start, end);
            if (cmd is not null) return cmd;
        }
        if (c == _c.Speedwalk && start + 1 < end && (char.IsLetterOrDigit(_s[start + 1]) || _s[start + 1] is '(' or '.'))
        {
            var reverse = _s[start + 1] == _c.Speedwalk;
            var from = start + (reverse ? 2 : 1);
            if (from < end)
                return new SpeedwalkStatement { Path = _s[from..end].Trim(), Reverse = reverse, Offset = start, Length = end - start };
        }
        if (c == '<' && TryParseKeyDefinition(start, end) is { } key) return key;
        if (TryParseAssignment(start, end) is { } assign) return assign;
        return ParseText(start, end);
    }

    /// <summary>
    /// cMUD's other #KEY syntax, <c>&lt;key&gt;=commands</c> (<c>&lt;ALT-D&gt;={drink water}</c>): the same as
    /// <c>#KEY key commands</c>. The key name is letters, digits, <c>-</c> and <c>_</c> (at least one letter), and the
    /// <c>=</c> follows the <c>&gt;</c> directly.
    /// </summary>
    /// <summary>A variable path with the class character (#DEFAULT position 11, <c>iClassChar</c>) as <c>/</c>, which the variables use.</summary>
    private string ClassPath(string path) => _c.Class == '/' ? path : path.Replace(_c.Class, '/');

    private CommandStatement? TryParseKeyDefinition(int start, int end)
    {
        var gt = start + 1;
        var letter = false;
        for (; gt < end && (char.IsAsciiLetterOrDigit(_s[gt]) || _s[gt] is '-' or '_'); gt++) letter |= char.IsAsciiLetter(_s[gt]);
        if (!letter || gt + 1 >= end || _s[gt] != '>' || _s[gt + 1] != '=') return null;
        if (CommandTable.Resolve("KEY") is not { } info) return null;
        List<ArgToken> tokens = [Lexer.MakeToken(_s, start + 1, gt, _c.Escape), .. Lexer.TokenizeArgs(_s, gt + 2, end, _c, _diags)];
        return BuildCommand(info, "KEY", tokens, _s[(start + 1)..end], start, end);
    }

    private Statement? ParseCommand(int start, int end)
    {
        var i = start + 1;
        if (char.IsAsciiDigit(_s[i]))
        {
            // #nnn command
            var ds = i;
            while (i < end && char.IsAsciiDigit(_s[i])) i++;
            if (!long.TryParse(_s.AsSpan(ds, i - ds), out var count)) return null;
            var (bs, be) = Scan.Trim(_s, i, end);
            ScriptBlock body;
            if (be > bs && _s[bs] == '{' && Scan.BraceClose(_s, bs, be, _c.Escape) == be - 1) body = ParseBlock(bs + 1, be - 1);
            else body = be > bs ? new ScriptBlock([ParseStatement(bs, be)]) { Offset = bs, Length = be - bs } : ScriptBlock.Empty;
            return new RepeatStatement { Count = count, Body = body, Offset = start, Length = end - start };
        }
        if (!char.IsAsciiLetter(_s[i])) return null;
        while (i < end && (char.IsAsciiLetterOrDigit(_s[i]) || _s[i] == '_')) i++; // underscores are allowed in command names (e.g. #PKU_FULLME)
        if (i == start + 2 && i < end && _s[i] is '+' or '-' or '?') i++; // #T+ #T- #T? #C+ #C- #H+ #H-
        var name = _s[(start + 1)..i];
        var rawArgs = _s[i..end].TrimStart();
        var info = CommandTable.Resolve(name);
        if (info is null)
        {
            _diags.Error(start, i - start, $"Unknown command #{name.ToUpperInvariant()}"); // cMUD 3.34: the line does not compile
            return new UnknownCommandStatement { Name = name, RawArgs = rawArgs, Offset = start, Length = end - start };
        }

        return BuildCommand(info, name, Lexer.TokenizeArgs(_s, i, end, _c, _diags), rawArgs, start, end);
    }

    private CommandStatement BuildCommand(CommandInfo info, string name, List<ArgToken> tokens, string rawArgs, int start, int end)
    {
        var kinds = info.KindsFor(tokens, _s);
        var args = new List<Arg>(tokens.Count);
        for (var t = 0; t < tokens.Count; t++)
        {
            if (info.RestFrom >= 0 && t == info.RestFrom && tokens.Count > t + 1)
            {
                var joined = Lexer.MakeToken(_s, tokens[t].Start, tokens[^1].End, _c.Escape);
                args.Add(MakeArg(joined, kinds[t]));
                break;
            }
            args.Add(MakeArg(tokens[t], kinds[t]));
        }
        foreach (var a in args) Validate(a);
        return new CommandStatement
        {
            Command = info,
            TypedName = name,
            Args = args,
            RawArgs = rawArgs,
            Offset = start,
            Length = end - start,
        };
    }

    private Arg MakeArg(ArgToken t, ParamKind kind) =>
        new(this, t.Form, _s[t.Start..t.End], _s[t.ContentStart..t.ContentEnd], t.Start, t.ContentStart) { Kind = kind };

    /// <summary>Parses an argument eagerly according to its kind so that syntax errors are reported.</summary>
    private void Validate(Arg a)
    {
        switch (a.Kind)
        {
            case ParamKind.Command:
            case ParamKind.CommandStore:
                _ = a.Block;
                break;
            case ParamKind.Expression or ParamKind.Boolean or ParamKind.FileNumber or ParamKind.ExpressionStore:
                if (a.Form == ArgForm.Paren)
                {
                    // A condition that starts with the speedwalk character does not compile in cMUD 3.34 (#IF (.5)).
                    if (a.Kind == ParamKind.Boolean && a.Content.TrimStart() is [var first, ..] && first == _c.Speedwalk)
                        _diags.Error(a.ContentOffset, a.Content.Length, $"Invalid expression \"{a.Content}\"");
                    else if (TryParseExpression(a.ContentOffset, a.ContentOffset + a.Content.Length, report: true, condition: a.Kind == ParamKind.Boolean) is { } e)
                        _ = a.Expression ?? e;
                }
                // An argument that is only an operator cMUD 3.34 cannot read as a value does not compile (#VAR zr 1 = yes,
                // #VAR zr not 1, #VAR zr 0 || 3), where #VAR zr 1 > 9 and #VAR zr 1 && 2 do.
                else if (a.Form == ArgForm.Bare && a.Raw.Trim().ToLowerInvariant() is var word
                         && (word.StartsWith('=') || word.StartsWith("||", StringComparison.Ordinal) || word is "not" or "!"))
                    _diags.Error(a.Offset, a.Raw.Length, $"Invalid expression \"{a.Raw}\"");
                else if (a.Form == ArgForm.Bare && a.Expression is null) _ = a.Template;
                else if (a.Form == ArgForm.Brace) _ = a.ContentTemplate;
                break;
            case var k when k.IsText() || k == ParamKind.StringStore && a.Form != ArgForm.Brace:
                if (a.Form == ArgForm.Brace) _ = a.ContentTemplate;
                else if (a.Form == ArgForm.Bare) _ = a.Template;
                break;
        }
    }

    private AssignmentStatement? TryParseAssignment(int start, int end)
    {
        var i = start;
        // %mxp.name = value: an argument of the MXP tag an MXP trigger fired on (cMUD's #MXPTRIG example %mxp.fore=Blue).
        var mxp = _s[i] == _c.Param && end - i > 5 && string.Compare(_s, i + 1, "mxp.", 0, 4, StringComparison.OrdinalIgnoreCase) == 0;
        if (_s[i] == '$' || _s[i] == _c.Variable || mxp) i++;
        var nameStart = i;
        while (i < end)
        {
            if (Scan.IsNameChar(_s[i]) || _s[i] == _c.Class || _s[i] is '.' or '$') i++;
            // An object property with arguments: row.Item("field") = value.
            else if (_s[i] == '(' && i > nameStart && _s.AsSpan(nameStart, i - nameStart).Contains('.') &&
                     Scan.ParenClose(_s, i, end, _c.Escape) is var close and > 0) i = close + 1;
            else break;
        }
        if (i == nameStart) return null;
        var target = ClassPath(_s[nameStart..i]);
        if (!target.Any(Scan.IsNameChar)) return null;
        var j = i;
        while (j < end && _s[j] is ' ' or '\t') j++;
        if (j >= end) return null;
        int valueStart;
        if (_s[j] == ':' && j + 1 < end && _s[j + 1] == '=') valueStart = j + 2;
        else if (_s[j] == '=' && (j + 1 >= end || _s[j + 1] is not ('=' or '~'))) valueStart = j + 1;
        else return null;
        if (_s[start] == '$') target = "$" + target;
        else if (mxp) target = "%" + target;
        else if (_s[start] == _c.Variable)
            _diags.Warning(start, 1, "'@name = value' is not valid in cMUD (write 'name = value'); accepted for zMUD compatibility");

        var (vs, ve) = Scan.Trim(_s, valueStart, end);
        var token = ve > vs ? Lexer.MakeToken(_s, vs, ve, _c.Escape) : new ArgToken(vs, vs, ArgForm.Bare, vs, vs);
        var value = MakeArg(token, ParamKind.Expression);
        // (text) that is not an expression is that text (cMUD 3.34: zr = (1 & 0) stores "1 & 0"), so it is not an error.
        if (value.Form != ArgForm.Paren) Validate(value);
        if (value.Form == ArgForm.Bare && value.Expression is null && MisplacedNot(_s, vs, ve) is var not and >= 0)
            _diags.Error(not, 1, "Missing operator before '!'");
        return new AssignmentStatement { Target = target, Value = value, Offset = start, Length = end - start };
    }

    /// <summary>
    /// The position of a <c>!</c> (not <c>!=</c>) that follows an operand at the top level of <c>s[start..end)</c>, or -1.
    /// cMUD 3.34 does not compile such a value: <c>zr = abc !x</c> and <c>zr = "abc" !~ "z"</c> stop the line, where
    /// <c>zr = abc x</c> is the text "abc x".
    /// </summary>
    private int MisplacedNot(string s, int start, int end)
    {
        var depth = 0;
        for (var i = start; i < end; i++)
        {
            var c = s[i];
            if (c == _c.Escape)
            {
                i++;
                continue;
            }
            if (c == '"' && Scan.QuoteClose(s, i, end) is var q and > 0)
            {
                i = q;
                continue;
            }
            if (c is '(' or '{') depth++;
            else if (c is ')' or '}') depth = Math.Max(0, depth - 1);
            else if (c == '!' && depth == 0 && (i + 1 >= end || s[i + 1] != '='))
            {
                var p = i - 1;
                while (p >= start && Scan.IsSpace(s[p])) p--;
                if (p >= start && @"+-*/\=<>&|(!,".IndexOf(s[p]) < 0) return i;
            }
        }
        return -1;
    }

    private TextStatement ParseText(int start, int end)
    {
        var wordEnd = start;
        while (wordEnd < end && !Scan.IsSpace(_s[wordEnd])) wordEnd++;
        var first = _s[start..wordEnd];
        var plain = first.Length > 0 && first[0] != _c.Escape && first.IndexOfAny([_c.Variable, _c.Param, '$', '{', '"', '(', _c.Escape]) < 0;
        var tokens = Lexer.TokenizeArgs(_s, wordEnd, end, _c, _diags);
        var args = tokens.Select(t => MakeArg(t, ParamKind.String)).ToList();
        var (rs, re) = Scan.Trim(_s, wordEnd, end);
        return new TextStatement
        {
            Raw = _s[start..end],
            Template = ParseTemplate(start, end),
            FirstWord = plain ? first : null,
            Args = args,
            Rest = _s[rs..re],
            RestOffset = rs,
            Offset = start,
            Length = end - start,
        };
    }

    // ================================================================== templates

    /// <summary>Parses <c>s[start..end)</c> as expandable text.</summary>
    internal TextTemplate ParseTemplate(int start, int end)
    {
        StackGuard.Ensure();
        var parts = new List<TextPart>();
        var sb = new StringBuilder();
        var litStart = start;
        void Flush(int at)
        {
            if (sb.Length == 0) return;
            parts.Add(new LiteralPart(sb.ToString()) { Offset = litStart, Length = at - litStart });
            sb.Clear();
        }

        var i = start;
        while (i < end)
        {
            var c = _s[i];
            if (sb.Length == 0) litStart = i;
            if (c == _c.Escape)
            {
                if (i + 1 < end) sb.Append(_s[i + 1]);
                else sb.Append(c);
                i += 2;
                continue;
            }
            if (c == '"')
            {
                var q = Scan.QuoteClose(_s, i, end);
                if (q > 0)
                {
                    Flush(i);
                    parts.Add(new QuotedPart(DecodeQuoted(i + 1, q)) { Offset = i, Length = q + 1 - i });
                    i = q + 1;
                    continue;
                }
            }
            else if (c == '{')
            {
                var b = Scan.BraceClose(_s, i, end, _c.Escape);
                if (b > 0)
                {
                    Flush(i);
                    parts.Add(new BracedPart(ParseTemplate(i + 1, b)) { Offset = i, Length = b + 1 - i });
                    i = b + 1;
                    continue;
                }
            }
            else if (c == _c.Database && ParseDbField(i, end) is { } field)
            {
                Flush(i);
                parts.Add(new ExprPart(field.Expr) { Offset = i, Length = field.Next - i });
                i = field.Next;
                continue;
            }
            else if (c == _c.Variable || c == _c.Param || c == '$')
            {
                var (expr, next, literal) = ParseReference(i, end);
                if (expr is not null)
                {
                    Flush(i);
                    parts.Add(new ExprPart(expr) { Offset = i, Length = next - i });
                    i = next;
                    continue;
                }
                if (literal is not null)
                {
                    sb.Append(literal);
                    i = next;
                    continue;
                }
            }
            sb.Append(c);
            i++;
        }
        Flush(end);
        return new TextTemplate(parts) { Offset = start, Length = end - start };
    }

    /// <summary>
    /// Decodes the text between quotes: <c>""</c> → <c>"</c>. Nothing else is special inside quotes, the escape character
    /// included (cMUD 3.34: <c>"a~b"</c> is <c>a~b</c>), and quoted trigger patterns keep their escapes.
    /// </summary>
    internal string DecodeQuoted(int start, int end) => DecodeQuoted(_s, start, end);

    internal static string DecodeQuoted(string s, int start, int end)
    {
        var sb = new StringBuilder(end - start);
        for (var i = start; i < end; i++)
        {
            var c = s[i];
            if (c == '"' && i + 1 < end && s[i + 1] == '"') i++;
            sb.Append(c);
        }
        return sb.ToString();
    }

    // ================================================================== references

    /// <summary>
    /// Parses a reference starting at <paramref name="i"/> (<c>@..</c>, <c>%..</c> or <c>$..</c>). Returns the
    /// expression and the position after it; or, when the text is not a reference, literal replacement text
    /// (e.g. <c>%%</c> → <c>%</c>) or null to treat the character literally.
    /// </summary>
    private (Expr? Expr, int Next, string? Literal) ParseReference(int i, int end)
    {
        var c = _s[i];
        if (c == '$') return ParseLocal(i, end);
        if (c == _c.Variable) return ParseVariable(i, end);
        return ParsePercent(i, end);
    }

    /// <summary>
    /// <c>&amp;Field</c> (the database character followed by a field name), or null. <c>&amp;&amp;</c> is never a field.
    /// </summary>
    private (Expr Expr, int Next)? ParseDbField(int i, int end)
    {
        // Even inside a word or after another & (cMUD 3.34: R&D is "R" and a&&b is "a&" with no database open).
        if (i + 1 >= end || !Scan.IsNameStart(_s[i + 1])) return null;
        var j = i + 1;
        while (j < end && Scan.IsNameChar(_s[j])) j++;
        var name = _s[(i + 1)..j];
        var keys = ParseKeys(ref j, end);
        var midWord = i > 0 && (Scan.IsNameChar(_s[i - 1]) || _s[i - 1] == _c.Database);
        return (new DbFieldExpr(name, keys) { Offset = i, Length = j - i, MidWord = midWord }, j);
    }

    private (Expr?, int, string?) ParseLocal(int i, int end)
    {
        if (i + 1 >= end || !Scan.IsNameStart(_s[i + 1])) return (null, i + 1, null);
        var j = i + 1;
        while (j < end && Scan.IsNameChar(_s[j])) j++;
        var name = _s[(i + 1)..j];
        var keys = ParseKeys(ref j, end);
        return (new LocalExpr(name, keys) { Offset = i, Length = j - i }, j, null);
    }

    private (Expr?, int, string?) ParseVariable(int i, int end)
    {
        var j = i + 1;
        if (j >= end) return (null, j, null);
        if (_s[j] == '{')
        {
            var close = Scan.BraceClose(_s, j, end, _c.Escape);
            if (close < 0) return (null, j, null);
            var name = ParseTemplate(j + 1, close);
            j = close + 1;
            var keys = ParseKeys(ref j, end);
            return (new IndirectVariableExpr(name, keys) { Offset = i, Length = j - i }, j, null);
        }

        var pathStart = j;
        // Class path prefixes: //pkg/..., /name, ./name, ../name (none with the class character switched off).
        var cls = _c.Class;
        if (_s[j] == cls && j + 1 < end && _s[j + 1] == cls) j += 2;
        else if (_s[j] == cls) j++;
        else
        {
            while (j + 1 < end && _s[j] == '.' && _s[j + 1] == cls) j += 2;
            while (j + 2 < end && _s[j] == '.' && _s[j + 1] == '.' && _s[j + 2] == cls) j += 3;
        }
        if (j < end && j == pathStart && char.IsAsciiDigit(_s[j]))
        {
            // A database record number (@20.Hit, @19eq): the evaluator keeps the text when no database is open.
            while (j < end && Scan.IsNameChar(_s[j])) j++;
            var recPath = _s[pathStart..j];
            var recKeys = ParseKeys(ref j, end);
            return (new VariableExpr(recPath, recKeys) { Offset = i, Length = j - i }, j, null);
        }
        if (j >= end || !Scan.IsNameStart(_s[j]))
            return (null, i + 1, null);
        while (true)
        {
            while (j < end && Scan.IsNameChar(_s[j])) j++;
            // Continue a class path (Class/Sub/name) only when a name follows the slash.
            if (j + 1 < end && _s[j] == cls && Scan.IsNameStart(_s[j + 1]))
            {
                j++;
                continue;
            }
            break;
        }
        var path = ClassPath(_s[pathStart..j]);
        if (j < end && _s[j] == '(')
        {
            var close = Scan.ParenClose(_s, j, end, _c.Escape);
            if (close > 0)
            {
                var args = ParseFuncArgs(j, close, null);
                j = close + 1;
                var keys = ParseKeys(ref j, end);
                return (new UserFunctionCallExpr(path, args, keys) { Offset = i, Length = j - i }, j, null);
            }
        }
        var k = ParseKeys(ref j, end);
        return (new VariableExpr(path, k) { Offset = i, Length = j - i }, j, null);
    }

    private (Expr?, int, string?) ParsePercent(int i, int end)
    {
        var j = i + 1;
        if (j >= end) return (null, j, null);
        var c = _s[j];
        if (char.IsAsciiDigit(c))
        {
            var ds = j;
            while (j < end && j - ds < 2 && char.IsAsciiDigit(_s[j])) j++;
            return (new ParamExpr(int.Parse(_s.AsSpan(ds, j - ds)), false) { Offset = i, Length = j - i }, j, null);
        }
        if (c == '-' && j + 1 < end && char.IsAsciiDigit(_s[j + 1]))
        {
            j++;
            var ds = j;
            while (j < end && j - ds < 2 && char.IsAsciiDigit(_s[j])) j++;
            return (new ParamExpr(int.Parse(_s.AsSpan(ds, j - ds)), true) { Offset = i, Length = j - i }, j, null);
        }
        if (c == _c.Param) return (null, j + 1, new string(_c.Param, 2)); // %% stays as written (cMUD 3.34: %%v1 is "%%v1")
        if (c == '{')
        {
            var close = _s.IndexOf('}', j);
            if (close > j + 1 && close < end && _s[(j + 1)..close].All(Scan.IsNameChar))
            {
                var name = _s[(j + 1)..close].ToLowerInvariant();
                j = close + 1;
                // %{i}.corpse: the braces end the reference, so .corpse is text.
                if (Predefined.IsVariable(name)) return (new PredefinedExpr(name, []) { Offset = i, Length = j - i }, j, null);
                if (FunctionTable.Find(name) is { } f)
                    return (new FunctionCallExpr(f, name, [], false, []) { Offset = i, Length = j - i }, j, null);
                if (IsParamName(name, out var n))
                    return (new ParamExpr(n, false) { Offset = i, Length = j - i }, j, null);
            }
            return (null, i + 1, null);
        }
        if (!Scan.IsNameStart(c)) return (null, i + 1, null);
        var ns = j;
        while (j < end && Scan.IsNameChar(_s[j])) j++;
        var fname = _s[ns..j].ToLowerInvariant();
        if (j < end && _s[j] == '(')
        {
            var close = Scan.ParenClose(_s, j, end, _c.Escape);
            if (close > 0)
            {
                var func = FunctionTable.Find(fname);
                if (func is null) _diags.Error(i, close + 1 - i, $"Unknown function %{fname}"); // cMUD 3.34: the line does not compile
                var args = ParseFuncArgs(j, close, func);
                j = close + 1;
                var keys = ParseKeys(ref j, end);
                return (new FunctionCallExpr(func, fname, args, true, keys) { Offset = i, Length = j - i }, j, null);
            }
        }
        if (Predefined.IsVariable(fname))
        {
            var keys = Predefined.HasFields(fname) ? ParseKeys(ref j, end) : [];
            return (new PredefinedExpr(fname, keys) { Offset = i, Length = j - i }, j, null);
        }
        if (FunctionTable.Find(fname) is { } zero)
            return (new FunctionCallExpr(zero, fname, [], false, []) { Offset = i, Length = j - i }, j, null);
        // "%crHello": the longest predefined variable (two letters or more) that prefixes the name.
        for (var len = fname.Length - 1; len >= 2; len--)
        {
            var prefix = fname[..len];
            if (Predefined.IsVariable(prefix) && !Predefined.HasFields(prefix))
                return (new PredefinedExpr(prefix, []) { Offset = i, Length = len + 1 }, ns + len, null);
        }
        return (null, i + 1, null);
    }

    private static bool IsParamName(string name, out int n)
    {
        n = 0;
        return name.Length <= 2 && int.TryParse(name, out n);
    }

    /// <summary>Parses <c>.key</c> segments (<c>.name</c>, <c>.2</c>, <c>.$local</c>).</summary>
    private List<KeySegment> ParseKeys(ref int j, int end)
    {
        List<KeySegment>? keys = null;
        while (j + 1 < end && _s[j] == '.')
        {
            var k = j + 1;
            if (Scan.IsNameChar(_s[k]))
            {
                var ks = k;
                while (k < end && Scan.IsNameChar(_s[k])) k++;
                var name = _s[ks..k];
                // Object method call: @row.Item("Title"), @u.Download(file,1).
                if (k < end && _s[k] == '(' && Scan.ParenClose(_s, k, end, _c.Escape) is var close and > 0)
                {
                    (keys ??= new()).Add(new KeySegment(name, null, ParseFuncArgs(k, close, null), _s[(k + 1)..close]));
                    j = close + 1;
                    continue;
                }
                (keys ??= new()).Add(new KeySegment(name, null));
                j = k;
                continue;
            }
            if (_s[k] == '$' && k + 1 < end && Scan.IsNameStart(_s[k + 1]))
            {
                var (local, next, _) = ParseLocal(k, end);
                (keys ??= new()).Add(new KeySegment(null, local));
                j = next;
                continue;
            }
            break;
        }
        return keys ?? (List<KeySegment>)[];
    }

    /// <summary>Splits function arguments between the parentheses at <paramref name="open"/> and <paramref name="close"/>.</summary>
    private List<FuncArg> ParseFuncArgs(int open, int close, FunctionInfo? func)
    {
        var args = new List<FuncArg>();
        var (cs, ce) = Scan.Trim(_s, open + 1, close);
        if (ce <= cs) return args;
        var index = 0;
        foreach (var (ps, pe) in Scan.SplitTopLevel(_s, open + 1, close, ',', _c.Escape))
        {
            var (ts, te) = Scan.Trim(_s, ps, pe);
            var arg = new FuncArg(this, _s[ts..te], ts);
            args.Add(arg);
            // Parse eagerly for diagnostics.
            var kind = func?.KindAt(index) ?? ParamKind.String;
            if (kind.IsExpression())
            {
                if (arg.Expression is null && te > ts) _ = arg.Template;
            }
            else if (!kind.IsRaw() && te > ts) _ = arg.Template;
            index++;
        }
        return args;
    }

    // ================================================================== expressions

    /// <summary>Parses <c>s[start..end)</c> as an expression. Returns null on a syntax error (reported if <paramref name="report"/>).</summary>
    /// <param name="start">Start of the expression in the source.</param>
    /// <param name="end">End of the expression in the source (exclusive).</param>
    /// <param name="report">Report a syntax error as a diagnostic.</param>
    /// <param name="condition">
    /// A condition (#IF, #WHILE, #UNTIL): a single <c>&amp;</c> or <c>|</c> is AND or OR there, as in zMUD (cMUD 3.34:
    /// <c>#IF (1 &amp; 0)</c> is false), while in other expressions they are text.
    /// </param>
    internal Expr? TryParseExpression(int start, int end, bool report, bool condition = false)
    {
        StackGuard.Ensure();
        var (s, e) = Scan.Trim(_s, start, end);
        if (e <= s)
        {
            if (report) _diags.Error(start, 0, "Empty expression");
            return null;
        }
        var ep = new ExprParser(this, s, e) { ZMudLogical = ZMudLogicalOperators || condition };
        var expr = ep.ParseOr();
        if (expr is not null)
        {
            ep.SkipSpace();
            if (ep.Pos < e) expr = null;
        }
        if (expr is not null && ep.Subs[0] > 0) expr = new RecordedExpr(expr, ep.Subs[0]) { Offset = expr.Offset, Length = expr.Length };
        if (expr is null && report)
            _diags.Error(ep.ErrorPos, Math.Max(1, e - ep.ErrorPos), ep.ErrorMessage ?? $"Invalid expression \"{_s[s..e]}\"");
        return expr;
    }

    /// <summary>Recursive-descent expression parser over a range of the source text.</summary>
    private sealed class ExprParser(ScriptParser p, int start, int end)
    {
        private readonly string _s = p._s;
        public int Pos = start;

        /// <summary>The number of parenthesised sub-expressions parsed so far (shared with nested parsers, for %exp).</summary>
        public int[] Subs = [0];
        public bool ZMudLogical;
        public int ErrorPos = start;
        public string? ErrorMessage;

        private Expr? Fail(string message)
        {
            if (ErrorMessage is null)
            {
                ErrorMessage = message;
                ErrorPos = Math.Min(Pos, end);
            }
            return null;
        }

        public void SkipSpace()
        {
            while (Pos < end && Scan.IsSpace(_s[Pos])) Pos++;
        }

        private bool AtWord(string word)
        {
            if (Pos + word.Length > end) return false;
            if (!_s.AsSpan(Pos, word.Length).Equals(word, StringComparison.OrdinalIgnoreCase)) return false;
            var after = Pos + word.Length;
            return after >= end || !Scan.IsNameChar(_s[after]);
        }

        private bool Take(string op)
        {
            if (Pos + op.Length > end || string.CompareOrdinal(_s, Pos, op, 0, op.Length) != 0) return false;
            Pos += op.Length;
            return true;
        }

        public Expr? ParseOr()
        {
            var left = ParseAnd();
            if (left is null) return null;
            while (true)
            {
                SkipSpace();
                BinaryOp op;
                if (Take("||")) op = BinaryOp.Or;
                else if (AtWord("or")) { Pos += 2; op = BinaryOp.Or; }
                else if (ZMudLogical && Pos < end && _s[Pos] == '|' && (Pos + 1 >= end || _s[Pos + 1] != '|')) { Pos++; op = BinaryOp.Or; }
                else return left;
                var right = ParseAnd();
                if (right is null) return Fail("Missing operand after logical operator");
                left = new BinaryExpr(op, left, right);
            }
        }

        private Expr? ParseAnd()
        {
            var left = ParseXor();
            if (left is null) return null;
            while (true)
            {
                SkipSpace();
                if (Take("&&")) { }
                else if (AtWord("and")) Pos += 3;
                else if (ZMudLogical && Pos < end && _s[Pos] == '&' && (Pos + 1 >= end || _s[Pos + 1] != '&')) Pos++;
                else return left;
                var right = ParseXor();
                if (right is null) return Fail("Missing operand after AND");
                left = new BinaryExpr(BinaryOp.And, left, right);
            }
        }

        /// <summary>XOR binds tighter than AND and OR (cMUD 3.34: <c>1 xor 0 and 0</c> is 0, <c>1 or 1 xor 1</c> is 1).</summary>
        private Expr? ParseXor()
        {
            var left = ParseComparison();
            if (left is null) return null;
            while (true)
            {
                SkipSpace();
                if (!AtWord("xor")) return left;
                Pos += 3;
                var right = ParseComparison();
                if (right is null) return Fail("Missing operand after XOR");
                left = new BinaryExpr(BinaryOp.Xor, left, right);
            }
        }

        private Expr? ParseComparison()
        {
            var left = ParseAdditive();
            if (left is null) return null;
            while (true)
            {
                SkipSpace();
                BinaryOp op;
                if (Take("==")) op = BinaryOp.Equal;
                else if (Take("=~")) op = BinaryOp.Match; // (cMUD 3.34 has no !~)
                else if (Take("!=") || Take("<>")) op = BinaryOp.NotEqual;
                else if (Take("<=")) op = BinaryOp.LessOrEqual;
                else if (Take(">=")) op = BinaryOp.GreaterOrEqual;
                else if (Take("=")) op = BinaryOp.Equal;
                else if (Take("<")) op = BinaryOp.Less;
                else if (Take(">")) op = BinaryOp.Greater;
                else if (AtWord("like")) { Pos += 4; op = BinaryOp.Match; }
                else return left;
                var right = ParseAdditive();
                if (right is null) return Fail("Missing operand after comparison");
                left = new BinaryExpr(op, left, right);
            }
        }

        private Expr? ParseAdditive()
        {
            var left = ParseMultiplicative();
            if (left is null) return null;
            while (true)
            {
                SkipSpace();
                BinaryOp op;
                if (Take("+")) op = BinaryOp.Add;
                else if (Pos < end && _s[Pos] == '-') { Pos++; op = BinaryOp.Subtract; }
                else return left;
                var right = ParseMultiplicative();
                if (right is null) return Fail("Missing operand after arithmetic operator");
                left = Fold(op, left, right);
            }
        }

        private static bool IsNumberLiteral(Expr e) => e is LiteralExpr { IsQuoted: false, Value.Kind: ZValueKind.Integer or ZValueKind.Float };

        private static bool BeyondDoublePrecision(BinaryOp op, ZValue l, ZValue r)
        {
            if (l.Kind != ZValueKind.Integer || r.Kind != ZValueKind.Integer) return false;
            Int128 i = l.AsInteger(), j = r.AsInteger();
            var exact = op switch { BinaryOp.Add => i + j, BinaryOp.Subtract => i - j, _ => i * j };
            return Int128.Abs(exact) > 1L << 53;
        }

        /// <summary>
        /// cMUD 3.34 folds constants when it compiles an expression: numbers are worked out at once (<c>2*3</c>), and a number
        /// added to a sum that ends in a number joins it, so <c>abc+1+2</c> is <c>abc+3</c> ("abc3") and <c>1+2+abc+3+4</c>
        /// is "3abc7". <c>abc+@n+1</c> is not folded ("abc51" for n=5), nor is anything across <c>-</c>.
        /// </summary>
        private static Expr Fold(BinaryOp op, Expr left, Expr right)
        {
            // A whole-number result beyond 2^53 is left to run time, where cMUD's big-number switch can see it.
            if (op is BinaryOp.Add or BinaryOp.Subtract or BinaryOp.Multiply && IsNumberLiteral(left) && IsNumberLiteral(right)
                && !BeyondDoublePrecision(op, ((LiteralExpr)left).Value, ((LiteralExpr)right).Value))
                return new LiteralExpr(Evaluator.Apply(op, ((LiteralExpr)left).Value, ((LiteralExpr)right).Value)) { Offset = left.Offset, Length = right.Offset + right.Length - left.Offset };
            if (op == BinaryOp.Add && IsNumberLiteral(right) && left is BinaryExpr { Op: BinaryOp.Add, Right: LiteralExpr inner } sum && IsNumberLiteral(inner))
                return new BinaryExpr(BinaryOp.Add, sum.Left, Fold(BinaryOp.Add, inner, right))
                {
                    Offset = sum.Offset, Length = right.Offset + right.Length - sum.Offset,
                    Unfolded = new BinaryExpr(BinaryOp.Add, left, right) { Offset = sum.Offset, Length = right.Offset + right.Length - sum.Offset },
                };
            return new BinaryExpr(op, left, right);
        }

        private Expr? ParseMultiplicative()
        {
            var left = ParseUnary();
            if (left is null) return null;
            while (true)
            {
                SkipSpace();
                BinaryOp op;
                if (Take("*")) op = BinaryOp.Multiply;
                else if (Take("/")) op = BinaryOp.Divide;
                else if (Take("\\")) op = BinaryOp.Modulo;
                else return left;
                var right = ParseUnary();
                if (right is null) return Fail("Missing operand after arithmetic operator");
                left = Fold(op, left, right);
            }
        }

        private Expr? ParseUnary()
        {
            StackGuard.Ensure();
            SkipSpace();
            if (Pos < end && _s[Pos] == '!' && (Pos + 1 >= end || _s[Pos + 1] is not ('=' or '~')))
            {
                Pos++;
                var operand = ParseUnary();
                return operand is null ? null : new UnaryExpr(UnaryOp.Not, operand);
            }
            if (AtWord("not"))
            {
                Pos += 3;
                var operand = ParseUnary();
                return operand is null ? null : new UnaryExpr(UnaryOp.Not, operand);
            }
            if (Pos < end && _s[Pos] == '-')
            {
                Pos++;
                var operand = ParseUnary();
                if (operand is null) return null;
                if (operand is LiteralExpr { Value.Kind: ZValueKind.Integer } li) return new LiteralExpr(ZValue.FromInteger(-li.Value.AsInteger()));
                if (operand is LiteralExpr { Value.Kind: ZValueKind.Float } lf) return new LiteralExpr(ZValue.FromFloat(-lf.Value.AsDouble()));
                return new UnaryExpr(UnaryOp.Negate, operand);
            }
            return ParseConcat();
        }

        private Expr? ParseConcat()
        {
            var first = ParsePrimary();
            if (first is null) return null;
            List<Expr>? parts = null;
            while (Pos < end && StartsAdjacentPrimary())
            {
                var next = ParsePrimary();
                if (next is null) return null;
                (parts ??= [first]).Add(next);
            }
            return parts is null ? first : new ConcatExpr(parts);
        }

        private bool StartsAdjacentPrimary()
        {
            if (AtWord("and") || AtWord("or") || AtWord("xor") || AtWord("like") || AtWord("not")) return false;
            var c = _s[Pos];
            if (c == '"' || c == '{' || c == '$' || c == p._c.Variable || c == p._c.Param || c == p._c.Escape) return true;
            if (c == p._c.Database && Pos + 1 < end && Scan.IsNameStart(_s[Pos + 1])) return true;
            return IsWordChar(c);
        }

        private bool IsWordChar(char c)
        {
            if (Scan.IsSpace(c)) return false;
            if (c is '(' or ')' or '+' or '-' or '*' or '/' or '\\' or '=' or '<' or '>' or '!' or '"' or '{' or '}' or ',') return false;
            if (c == p._c.Variable || c == p._c.Param || c == '$') return false;
            if (c == '&' && Pos + 1 < end && _s[Pos + 1] == '&') return false;
            if (c == p._c.Database && Pos + 1 < end && Scan.IsNameStart(_s[Pos + 1])) return false; // R&D: a word, then &D
            if (c == '|' && Pos + 1 < end && _s[Pos + 1] == '|') return false;
            if (ZMudLogical && c is '&' or '|') return false;
            return true;
        }

        private Expr? ParsePrimary()
        {
            StackGuard.Ensure();
            SkipSpace();
            if (Pos >= end) return Fail("Missing operand");
            var c = _s[Pos];
            var at = Pos;
            if (c == '(')
            {
                var close = Scan.ParenClose(_s, Pos, end, p._c.Escape);
                if (close < 0) return Fail("Missing closing parenthesis ')'");
                var index = ++Subs[0];
                var inner = new ExprParser(p, Pos + 1, close) { Subs = Subs, ZMudLogical = ZMudLogical };
                var e = inner.ParseOr();
                inner.SkipSpace();
                if (e is null || inner.Pos < close)
                {
                    ErrorMessage ??= inner.ErrorMessage ?? "Invalid expression in parentheses";
                    ErrorPos = inner.ErrorPos;
                    return null;
                }
                Pos = close + 1;
                return new SubExpressionExpr(e, index) { Offset = at, Length = close + 1 - at };
            }
            if (c == '"')
            {
                var q = Scan.QuoteClose(_s, Pos, end);
                if (q < 0) return Fail("Missing closing quote");
                var text = p.DecodeQuoted(Pos + 1, q);
                Pos = q + 1;
                return new LiteralExpr(ZValue.FromString(text)) { IsQuoted = true, Offset = at, Length = Pos - at };
            }
            if (c == '{')
            {
                var b = Scan.BraceClose(_s, Pos, end, p._c.Escape);
                if (b < 0) return Fail("Missing closing brace '}'");
                var t = p.ParseTemplate(Pos + 1, b);
                Pos = b + 1;
                return new TemplateExpr(t) { Offset = at, Length = Pos - at };
            }
            if (c == p._c.Database && p.ParseDbField(Pos, end) is { } field)
            {
                Pos = field.Next;
                return field.Expr;
            }
            if (c == '$' || c == p._c.Variable || c == p._c.Param)
            {
                var (expr, next, literal) = p.ParseReference(Pos, end);
                if (expr is not null)
                {
                    Pos = next;
                    return expr;
                }
                if (literal is not null)
                {
                    Pos = next;
                    return new WordExpr(literal);
                }
                return ParseWord(allowSpecialStart: true);
            }
            if (char.IsAsciiDigit(c) || c == '.' && Pos + 1 < end && char.IsAsciiDigit(_s[Pos + 1]))
            {
                var ns = Pos;
                while (Pos < end && char.IsAsciiDigit(_s[Pos])) Pos++;
                if (Pos + 1 < end && _s[Pos] == '.' && char.IsAsciiDigit(_s[Pos + 1]))
                {
                    Pos++;
                    while (Pos < end && char.IsAsciiDigit(_s[Pos])) Pos++;
                }
                if (Pos < end && IsWordChar(_s[Pos]) && _s[Pos] is not ('|' or '&'))
                {
                    Pos = ns;
                    return ParseWord(allowSpecialStart: false);
                }
                var text = _s[ns..Pos];
                return ZNumber.TryParse(text, out var n)
                    ? new LiteralExpr(n.ToValue()) { SourceText = text, Offset = ns, Length = Pos - ns }
                    : new WordExpr(text);
            }
            if (IsWordChar(c) || c == p._c.Escape) return ParseWord(allowSpecialStart: false);
            return Fail($"Unexpected '{c}'");
        }

        private Expr ParseWord(bool allowSpecialStart)
        {
            var sb = new StringBuilder();
            var ws = Pos;
            if (allowSpecialStart)
            {
                sb.Append(_s[Pos]);
                Pos++;
            }
            while (Pos < end)
            {
                var c = _s[Pos];
                if (c == p._c.Escape && Pos + 1 < end)
                {
                    sb.Append(_s[Pos + 1]);
                    Pos += 2;
                    continue;
                }
                // A word that starts with a letter goes on through a hyphen (cMUD 3.34: abc-def and a-1 are text).
                if (c == '-' && sb.Length > 0 && char.IsLetter(sb[0]) && Pos + 1 < end && char.IsLetterOrDigit(_s[Pos + 1]))
                {
                    sb.Append(c);
                    Pos++;
                    continue;
                }
                if (!IsWordChar(c)) break;
                sb.Append(c);
                Pos++;
            }
            var word = sb.ToString();
            if (!Keywords.Contains(word))
            {
                // cMUD 3.34: true and false (any case) are 1 and 0; yes, no, on and off are plain words.
                switch (word.ToLowerInvariant())
                {
                    case "true":
                        return new ConstantWordExpr(word, true) { Offset = ws, Length = Pos - ws };
                    case "false":
                        return new ConstantWordExpr(word, false) { Offset = ws, Length = Pos - ws };
                }
            }
            return new WordExpr(word) { Offset = ws, Length = Pos - ws };
        }
    }
}
