using AzMud.Core.Model;

namespace AzMud.ZScript.Syntax;

/// <summary>
/// The special characters used when parsing a script. Stored scripts always use <see cref="Default"/>
/// (cMUD help: "Stored scripts should always use the default values"); command-line input uses the
/// profile's <see cref="ScriptSyntaxOptions"/>. <see cref="Class"/> (<c>/</c> in <c>@Class/name</c>) and
/// <see cref="Database"/> (<c>&amp;Field</c>) are fixed; the command line replaces them with a character text never
/// contains when cMUD's <c>ClassCharEn</c> or <c>DBCharEn</c> switches them off.
/// </summary>
public sealed record SyntaxChars(
    char Command = '#',
    char Separator = ';',
    char Variable = '@',
    char Param = '%',
    char Speedwalk = '.',
    char Escape = '~',
    char Direct = '`',
    char Quote = '"',
    char Class = '/',
    char Database = '&')
{
    /// <summary>cMUD's default special characters.</summary>
    public static SyntaxChars Default { get; } = new();

    /// <summary>Builds the character set from profile options.</summary>
    public static SyntaxChars From(ScriptSyntaxOptions? o)
    {
        if (o is null) return Default;
        var chars = new SyntaxChars(o.CommandChar, o.SeparatorChar, o.VariableChar, o.ParamChar, o.SpeedwalkChar,
            o.EscapeChar, o.DirectChar, o.QuoteChar);
        return chars == Default ? Default : chars;
    }
}
