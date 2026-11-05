namespace AzMud.ZScript.Syntax;

/// <summary>
/// How an argument of a command or function is pre-processed before the command sees it. These are the
/// parameter kinds of cMUD's internal syntax table (<c>commanddb_params</c>, see
/// <c>docs/reference/zscript-commands.md</c> §1.6).
/// </summary>
public enum ParamKind
{
    /// <summary>Unused slot.</summary>
    None,
    /// <summary>Variables and functions expanded, not evaluated; quoted text is literal.</summary>
    String,
    /// <summary>A script block, compiled and run by the command (#IF, #LOOP...).</summary>
    Command,
    /// <summary>A trigger pattern, passed through untouched.</summary>
    Pattern,
    /// <summary>Evaluated as an expression.</summary>
    Expression,
    /// <summary>An alarm time pattern, passed through untouched.</summary>
    Alarm,
    WindowName,
    Color,
    FileNumber,
    FileName,
    Direction,
    ClassName,
    /// <summary>A <c>min,max</c> range (#LOOP), parsed by the command.</summary>
    Range,
    /// <summary>A name, expanded one level for indirection.</summary>
    Name,
    /// <summary>Completely unparsed.</summary>
    Literal,
    /// <summary>A condition (#IF, #WHILE), evaluated by the command.</summary>
    Boolean,
    Record,
    /// <summary>Script text stored in a setting (alias body, trigger script...).</summary>
    CommandStore,
    /// <summary>Expression text stored in a setting, or evaluated lazily (%if branches).</summary>
    ExpressionStore,
    /// <summary>Display text stored in a setting (#STATUS, #SUB replacement).</summary>
    StringStore,
    /// <summary>A variable name (without <c>@</c>), or a <c>$local</c>.</summary>
    VarName,
    List,
    /// <summary>Like List, but a missing variable is not created.</summary>
    ListRef,
}

internal static class ParamKindExtensions
{
    /// <summary>Kinds whose argument is expanded as text (String and its variants).</summary>
    public static bool IsText(this ParamKind k) => k is ParamKind.String or ParamKind.WindowName or ParamKind.Color
        or ParamKind.FileName or ParamKind.Direction or ParamKind.ClassName or ParamKind.Name or ParamKind.Record
        or ParamKind.List or ParamKind.ListRef;

    /// <summary>Kinds whose argument is evaluated as an expression.</summary>
    public static bool IsExpression(this ParamKind k) => k is ParamKind.Expression or ParamKind.FileNumber
        or ParamKind.Boolean or ParamKind.ExpressionStore;

    /// <summary>Kinds whose argument is passed through raw.</summary>
    public static bool IsRaw(this ParamKind k) => k is ParamKind.Pattern or ParamKind.Alarm or ParamKind.Literal
        or ParamKind.Range or ParamKind.VarName or ParamKind.CommandStore or ParamKind.StringStore or ParamKind.None;
}
