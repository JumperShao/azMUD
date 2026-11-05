using AzMud.ZScript.Syntax;

namespace AzMud.ZScript;

/// <summary>
/// cMUD's special-character switches (<c>ComCharEn</c>, <c>SepCharEn</c>... on the Special Characters page): each
/// special character of the command line can be switched off, so a MUD that uses it for its own purposes gets it as
/// plain text. As cMUD says, they only affect what is typed on the command line; stored scripts always use the default
/// characters. The switches are the profile's <c>pref.&lt;id&gt;</c> options (<c>0</c> is off; missing is on).
/// <c>LineQuoteCharEn</c> is azMUD's: cMUD's page has an Enabled box beside the Line Quote Char but no <c>%pref</c> ID for it.
/// </summary>
public sealed partial class ZScriptEngine
{
    /// <summary>A character typed text never contains: a switched-off special character is replaced by it.</summary>
    internal const char DisabledChar = '\uFFFF';

    /// <summary>The ids of the switches, as <c>%pref</c> and the Preferences window know them.</summary>
    public static IReadOnlyList<string> SpecialCharSwitches { get; } =
        [
            "ComCharEn", "SepCharEn", "VarCharEn", "ParamCharEn", "FocusCharEn", "ClassCharEn", "MoveCharEn", "HistCharEn", "QuoteCharEn", "MapDirCharEn",
            "DBCharEn", "LineQuoteCharEn",
        ];

    /// <summary>True unless the profile switched the special character <paramref name="id"/> (<c>ComCharEn</c>...) off.</summary>
    public bool SpecialCharEnabled(string id) =>
        !Profile.Options.TryGetValue("pref." + id, out var value)
        || value.Trim().ToLowerInvariant() is not ("0" or "false" or "no" or "off");

    /// <summary>The command line's special characters: the profile's, with the switched-off ones never matching.</summary>
    internal SyntaxChars CommandLineChars()
    {
        var chars = SyntaxChars.From(Profile.Syntax);
        if (ClassChar != chars.Class) chars = chars with { Class = ClassChar };
        if (Profile.Options.Count == 0) return chars;
        char Pick(string id, char c) => SpecialCharEnabled(id) ? c : DisabledChar;
        var result = chars with
        {
            Command = Pick("ComCharEn", chars.Command),
            Separator = Pick("SepCharEn", chars.Separator),
            Variable = Pick("VarCharEn", chars.Variable),
            Param = Pick("ParamCharEn", chars.Param),
            Speedwalk = Pick("MoveCharEn", chars.Speedwalk),
            Escape = Pick("QuoteCharEn", chars.Escape),
            Direct = Pick("LineQuoteCharEn", chars.Direct),
            Class = Pick("ClassCharEn", chars.Class),
            Database = Pick("DBCharEn", chars.Database),
        };
        return result == chars ? chars : result;
    }
}
