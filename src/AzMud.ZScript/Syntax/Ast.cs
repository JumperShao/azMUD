using AzMud.ZScript.Commands;
using AzMud.ZScript.Functions;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Syntax;

/// <summary>Base class of all syntax tree nodes. <see cref="Offset"/> is relative to the parsed script text.</summary>
public abstract class Node
{
    public int Offset { get; init; }
    public int Length { get; init; }
}

// ====================================================================== statements

/// <summary>A sequence of statements: a whole script or the contents of a <c>{...}</c> block.</summary>
public sealed class ScriptBlock : Node
{
    public ScriptBlock(IReadOnlyList<Statement> statements) => Statements = statements;

    public IReadOnlyList<Statement> Statements { get; }

    public static ScriptBlock Empty { get; } = new([]);
}

public abstract class Statement : Node;

/// <summary>A <c>#command</c> with its arguments.</summary>
public sealed class CommandStatement : Statement
{
    public required CommandInfo Command { get; init; }

    /// <summary>The command name as written (e.g. <c>tr</c> for <c>#TRIGGER</c>).</summary>
    public required string TypedName { get; init; }

    public required IReadOnlyList<Arg> Args { get; init; }

    /// <summary>Everything after the command name, unparsed.</summary>
    public required string RawArgs { get; init; }

    /// <summary><c>#ELSEIF</c>/<c>#ELSE</c> clauses attached to an <c>#IF</c> (azMUD extension).</summary>
    public List<ElseClause> ElseClauses { get; } = new();
}

/// <summary>An <c>#ELSEIF (cond) {block}</c> (Condition set) or <c>#ELSE {block}</c> clause.</summary>
public sealed record ElseClause(Arg? Condition, Arg Block);

/// <summary>A <c>#word</c> that is not a known command.</summary>
public sealed class UnknownCommandStatement : Statement
{
    public required string Name { get; init; }
    public required string RawArgs { get; init; }
}

/// <summary><c>#nnn command</c>: repeat a command a constant number of times.</summary>
public sealed class RepeatStatement : Statement
{
    public required long Count { get; init; }
    public required ScriptBlock Body { get; init; }
}

/// <summary><c>name = value</c>, <c>name := value</c>, <c>$local = value</c>, <c>rec.key = value</c>.</summary>
public sealed class AssignmentStatement : Statement
{
    /// <summary>The target as written (without a leading <c>@</c>).</summary>
    public required string Target { get; init; }

    public required Arg Value { get; init; }
}

/// <summary>A speedwalk (<c>.3n2e</c>) or path (<c>.name</c>, <c>..name</c> reversed).</summary>
public sealed class SpeedwalkStatement : Statement
{
    public required string Path { get; init; }
    public bool Reverse { get; init; }
}

/// <summary>
/// Any other statement: an alias call if the first word is an alias, a direction, or text sent to the MUD.
/// </summary>
public sealed class TextStatement : Statement
{
    /// <summary>The raw statement text.</summary>
    public required string Raw { get; init; }

    /// <summary>The whole statement as a template (MUD-bound text keeps quotes and braces).</summary>
    public required TextTemplate Template { get; init; }

    /// <summary>The first word as written, used for alias lookup (null if it starts with an expansion or <c>~</c>).</summary>
    public string? FirstWord { get; init; }

    /// <summary>The arguments after the first word (alias parameters).</summary>
    public required IReadOnlyList<Arg> Args { get; init; }

    /// <summary>Raw text after the first word.</summary>
    public required string Rest { get; init; }

    public required int RestOffset { get; init; }
}

// ====================================================================== arguments

/// <summary>How an argument was written.</summary>
public enum ArgForm
{
    /// <summary>A bare word (may contain quoted/braced pieces): <c>@hp</c>, <c>%ansi(red)"text"</c>.</summary>
    Bare,
    /// <summary><c>{...}</c></summary>
    Brace,
    /// <summary><c>"..."</c></summary>
    Quoted,
    /// <summary><c>(...)</c></summary>
    Paren,
    /// <summary>A value supplied from outside (Lua <c>zs.cmd.x(...)</c>), used verbatim.</summary>
    Value,
}

/// <summary>A raw argument token produced by the lexer.</summary>
public readonly record struct ArgToken(int Start, int End, ArgForm Form, int ContentStart, int ContentEnd);

/// <summary>
/// A command/alias argument. The raw text is kept; its parsed forms (script block, expression, template) are
/// created on first use according to the parameter kind and cached.
/// </summary>
public sealed class Arg
{
    private ScriptBlock? _block;
    private Expr? _expr;
    private bool _exprFailed;
    private TextTemplate? _template;
    private TextTemplate? _contentTemplate;

    internal Arg(ScriptParser? parser, ArgForm form, string raw, string content, int offset, int contentOffset)
    {
        Parser = parser;
        Form = form;
        Raw = raw;
        Content = content;
        Offset = offset;
        ContentOffset = contentOffset;
    }

    /// <summary>An argument holding a literal value (not parsed or expanded).</summary>
    public static Arg FromValue(string value) => new(null, ArgForm.Value, value, value, 0, 0);

    internal ScriptParser? Parser { get; }

    public ArgForm Form { get; }

    /// <summary>The argument exactly as written.</summary>
    public string Raw { get; }

    /// <summary>The text inside the delimiters (braces, quotes or parentheses); <see cref="Raw"/> for bare words.</summary>
    public string Content { get; }

    public int Offset { get; }
    public int ContentOffset { get; }

    /// <summary>The kind assigned by the command's signature.</summary>
    public ParamKind Kind { get; internal set; } = ParamKind.String;

    /// <summary>The content parsed as a script block.</summary>
    public ScriptBlock Block
    {
        get
        {
            if (_block is not null) return _block;
            if (Parser is null) return _block = ScriptParser.Standalone.ParseBlockText(Form == ArgForm.Brace ? Content : Raw);
            return _block = Form == ArgForm.Brace
                ? Parser.ParseBlock(ContentOffset, ContentOffset + Content.Length)
                : Parser.ParseBlock(Offset, Offset + Raw.Length);
        }
    }

    /// <summary>The argument parsed as an expression (parenthesised content, or a bare word), or null if it is not a valid expression.</summary>
    public Expr? Expression
    {
        get
        {
            if (_expr is not null || _exprFailed) return _expr;
            var p = Parser ?? ScriptParser.Standalone;
            var (text, off) = Form == ArgForm.Paren ? (Content, ContentOffset) : (Raw, Offset);
            _expr = Parser is null ? p.TryParseExpressionText(text, Kind == ParamKind.Boolean)
                : p.TryParseExpression(off, off + text.Length, report: false, condition: Kind == ParamKind.Boolean);
            _exprFailed = _expr is null;
            return _expr;
        }
    }

    /// <summary>The raw text as a template (bare words; quotes and braces inside are pieces).</summary>
    public TextTemplate Template
    {
        get
        {
            if (_template is not null) return _template;
            if (Form == ArgForm.Value) return _template = TextTemplate.Literal(Raw);
            var p = Parser ?? ScriptParser.Standalone;
            return _template = Parser is null ? p.ParseTemplateText(Raw) : p.ParseTemplate(Offset, Offset + Raw.Length);
        }
    }

    /// <summary>The content (inside braces) as a template.</summary>
    public TextTemplate ContentTemplate
    {
        get
        {
            if (_contentTemplate is not null) return _contentTemplate;
            if (Form != ArgForm.Brace) return _contentTemplate = Template;
            var p = Parser ?? ScriptParser.Standalone;
            return _contentTemplate = Parser is null ? p.ParseTemplateText(Content) : p.ParseTemplate(ContentOffset, ContentOffset + Content.Length);
        }
    }

    public override string ToString() => Raw;
}

// ====================================================================== text templates

/// <summary>Text with embedded references (<c>@var</c>, <c>%func()</c>, <c>$local</c>, <c>%1</c>), quoted and braced pieces.</summary>
public sealed class TextTemplate : Node
{
    public TextTemplate(IReadOnlyList<TextPart> parts) => Parts = parts;

    public IReadOnlyList<TextPart> Parts { get; }

    public static TextTemplate Literal(string text) => new(text.Length == 0 ? [] : [new LiteralPart(text)]);

    /// <summary>True if the template contains no references (it always renders to the same text).</summary>
    public bool IsConstant => Parts.All(p => p is LiteralPart or QuotedPart || p is BracedPart b && b.Inner.IsConstant);

    /// <summary>If the template is exactly one reference, that reference (its value keeps its type).</summary>
    public Expr? SingleExpression => Parts is [ExprPart e] ? e.Expression : null;
}

public abstract class TextPart : Node;

/// <summary>Literal text (escapes already removed).</summary>
public sealed class LiteralPart(string text) : TextPart
{
    public string Text { get; } = text;
}

/// <summary>A <c>"..."</c> piece. Rendered without quotes in argument context and with them in MUD text.</summary>
public sealed class QuotedPart(string content) : TextPart
{
    /// <summary>The text between the quotes (doubled quotes and escapes decoded).</summary>
    public string Content { get; } = content;
}

/// <summary>A <c>{...}</c> piece. Rendered without braces in argument context and with them in MUD text.</summary>
public sealed class BracedPart(TextTemplate inner) : TextPart
{
    public TextTemplate Inner { get; } = inner;
}

/// <summary>A reference or function call spliced into the text.</summary>
public sealed class ExprPart(Expr expression) : TextPart
{
    public Expr Expression { get; } = expression;
}

// ====================================================================== expressions

public abstract class Expr : Node;

/// <summary>A constant: number, quoted string, <c>true</c>/<c>false</c>...</summary>
public sealed class LiteralExpr(ZValue value) : Expr
{
    public ZValue Value { get; } = value;

    /// <summary>
    /// A <c>"..."</c> string. cMUD 3.34 never reads a quoted literal as a number: <c>"2"*"3"</c> is 0, <c>1+"2"</c> is 12
    /// and <c>"10"&gt;"9"</c> compares text.
    /// </summary>
    public bool IsQuoted { get; init; }

    /// <summary>A number as written (<c>2.0</c>), which is what a comparison with a quoted string compares.</summary>
    public string? SourceText { get; init; }
}

/// <summary>A bare word in an expression (evaluates to itself as a string).</summary>
public sealed class WordExpr(string word) : Expr
{
    public string Word { get; } = word;
}

/// <summary>A braced string or adjacent pieces concatenated (<c>"a"@b</c>).</summary>
public sealed class TemplateExpr(TextTemplate template) : Expr
{
    public TextTemplate Template { get; } = template;
}

/// <summary>Adjacent operands with no whitespace between them, concatenated as strings.</summary>
public sealed class ConcatExpr(IReadOnlyList<Expr> parts) : Expr
{
    public IReadOnlyList<Expr> Parts { get; } = parts;
}

public enum UnaryOp { Not, Negate }

public sealed class UnaryExpr(UnaryOp op, Expr operand) : Expr
{
    public UnaryOp Op { get; } = op;
    public Expr Operand { get; } = operand;
}

public enum BinaryOp
{
    Multiply, Divide, Modulo,
    Add, Subtract,
    Equal, NotEqual, Less, Greater, LessOrEqual, GreaterOrEqual, Match, NotMatch,
    And,
    Or, Xor,
}

/// <summary>
/// One of the constant words <c>true yes on</c> (1) or <c>false no off</c> (0). Compared with a text that is not a number,
/// it equals any word of the same group, so <c>(@autoloot = on)</c> is true when <c>@autoloot</c> holds "on" or "yes".
/// </summary>
public sealed class ConstantWordExpr(string word, bool value) : Expr
{
    public string Word { get; } = word;
    public bool Value { get; } = value;

}

/// <summary>A parenthesised sub-expression; its value is kept for <c>%exp(n)</c> (numbered in order of the parentheses).</summary>
public sealed class SubExpressionExpr(Expr inner, int index) : Expr
{
    public Expr Inner { get; } = inner;
    public int Index { get; } = index;
}

/// <summary>An expression containing <paramref name="count"/> sub-expressions: evaluating it records their values for <c>%exp</c>.</summary>
public sealed class RecordedExpr(Expr inner, int count) : Expr
{
    public Expr Inner { get; } = inner;
    public int Count { get; } = count;
}

public sealed class BinaryExpr(BinaryOp op, Expr left, Expr right) : Expr
{
    public BinaryOp Op { get; } = op;
    public Expr Left { get; } = left;
    public Expr Right { get; } = right;

    /// <summary>
    /// For a sum whose last number was joined to the number before it when the line compiled (<c>abc+1+2</c> as
    /// <c>abc+3</c>, cMUD 3.34's folding), the sum as written, worked out left to right when that switch is off.
    /// </summary>
    public Expr? Unfolded { get; init; }
}

/// <summary>
/// A <c>.key</c> segment after a reference: literal key, or a <c>$local</c> holding the key. <see cref="Args"/> is set
/// for a method call on an object (<c>@row.Item("Title")</c>); <see cref="ArgsText"/> is the text between the
/// parentheses, used when the value is not an object and the text is kept literally.
/// </summary>
public sealed record KeySegment(string? Literal, Expr? Dynamic, IReadOnlyList<FuncArg>? Args = null, string? ArgsText = null);

/// <summary>
/// <c>&amp;Field</c>: a field of the current database record (the "database character"), or of the record being
/// tested by a view query or sort formula.
/// </summary>
public sealed class DbFieldExpr(string field, IReadOnlyList<KeySegment> keys) : Expr
{
    public string Field { get; } = field;
    public IReadOnlyList<KeySegment> Keys { get; } = keys;

    /// <summary>The &amp; follows a letter, digit or &amp; (<c>R&amp;D</c>): a field only by cMUD 3.34's rule, else text.</summary>
    public bool MidWord { get; init; }
}

/// <summary><c>@name</c>, <c>@class/name</c>, <c>@//pkg/cls/name</c>, optionally followed by <c>.key</c> segments.</summary>
public sealed class VariableExpr(string path, IReadOnlyList<KeySegment> keys) : Expr
{
    public string Path { get; } = path;
    public IReadOnlyList<KeySegment> Keys { get; } = keys;
}

/// <summary><c>@{text}</c>: the expanded text is the variable name.</summary>
public sealed class IndirectVariableExpr(TextTemplate name, IReadOnlyList<KeySegment> keys) : Expr
{
    public TextTemplate Name { get; } = name;
    public IReadOnlyList<KeySegment> Keys { get; } = keys;
}

/// <summary><c>$name</c> local variable or named parameter.</summary>
public sealed class LocalExpr(string name, IReadOnlyList<KeySegment> keys) : Expr
{
    public string Name { get; } = name;
    public IReadOnlyList<KeySegment> Keys { get; } = keys;
}

/// <summary><c>%1</c>..<c>%99</c>, <c>%0</c>, or <c>%-1</c>..<c>%-99</c> (rest from n).</summary>
public sealed class ParamExpr(int index, bool rest) : Expr
{
    public int Index { get; } = index;
    public bool Rest { get; } = rest;
}

/// <summary>A predefined variable such as <c>%cr</c>, <c>%i</c>, <c>%line</c>, <c>%gmcp.Room.Info</c>.</summary>
public sealed class PredefinedExpr(string name, IReadOnlyList<KeySegment> keys) : Expr
{
    public string Name { get; } = name;
    public IReadOnlyList<KeySegment> Keys { get; } = keys;
}

/// <summary>A function argument; parsed on demand according to the function's parameter kind.</summary>
public sealed class FuncArg
{
    private readonly ScriptParser? _parser;
    private Expr? _expr;
    private bool _exprDone;
    private TextTemplate? _template;

    internal FuncArg(ScriptParser? parser, string raw, int offset)
    {
        _parser = parser;
        Raw = raw;
        Offset = offset;
    }

    /// <summary>The argument text, trimmed of surrounding whitespace.</summary>
    public string Raw { get; }

    public int Offset { get; }

    /// <summary>True if the whole argument is one <c>"..."</c> string.</summary>
    public bool IsQuoted => Raw.Length >= 2 && Raw[0] == '"' && Raw[^1] == '"' && Scan.QuoteClose(Raw, 0, Raw.Length) == Raw.Length - 1;

    /// <summary>The argument as an expression (null if it is not a valid expression).</summary>
    public Expr? Expression
    {
        get
        {
            if (_exprDone) return _expr;
            _exprDone = true;
            var p = _parser ?? ScriptParser.Standalone;
            _expr = _parser is null ? p.TryParseExpressionText(Raw) : p.TryParseExpression(Offset, Offset + Raw.Length, report: false);
            return _expr;
        }
    }

    /// <summary>The argument as a text template.</summary>
    public TextTemplate Template
    {
        get
        {
            if (_template is not null) return _template;
            var p = _parser ?? ScriptParser.Standalone;
            return _template = _parser is null ? p.ParseTemplateText(Raw) : p.ParseTemplate(Offset, Offset + Raw.Length);
        }
    }

    public override string ToString() => Raw;
}

/// <summary><c>%name(args)</c> built-in function call, or a bare <c>%name</c> that names a function.</summary>
public sealed class FunctionCallExpr(FunctionInfo? function, string name, IReadOnlyList<FuncArg> args, bool hasParens, IReadOnlyList<KeySegment> keys) : Expr
{
    /// <summary>The resolved function, or null if unknown.</summary>
    public FunctionInfo? Function { get; } = function;
    public string Name { get; } = name;
    public IReadOnlyList<FuncArg> Args { get; } = args;
    public bool HasParens { get; } = hasParens;
    public IReadOnlyList<KeySegment> Keys { get; } = keys;
}

/// <summary><c>@name(args)</c> call of a user function (<c>#FUNCTION</c>/<c>#VARFUNC</c>).</summary>
public sealed class UserFunctionCallExpr(string path, IReadOnlyList<FuncArg> args, IReadOnlyList<KeySegment> keys) : Expr
{
    public string Path { get; } = path;
    public IReadOnlyList<FuncArg> Args { get; } = args;
    public IReadOnlyList<KeySegment> Keys { get; } = keys;
}
