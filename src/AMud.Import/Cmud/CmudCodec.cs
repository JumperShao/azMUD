using AMud.Core.Model;

namespace AMud.Import.Cmud;

/// <summary>
/// Mappings between cMUD encodings (pkg codes, XML names, #TRIGGER keywords) and the Core model, shared by every importer
/// and exporter. See docs/formats/cmud-package-pkg.md §4 for the evidence behind each value.
/// </summary>
public static class CmudCodec
{
    /// <summary>Trigger <c>opt</c> bit: Trigger on Newline (INFERRED).</summary>
    public const int TriggerOptNewline = 1;
    /// <summary>Trigger <c>opt</c> bit: Trigger on Prompt (INFERRED).</summary>
    public const int TriggerOptPrompt = 2;
    /// <summary>Trigger <c>opt</c> bit: ANSI trigger / <c>color</c> option (VERIFIED).</summary>
    public const int TriggerOptAnsi = 32;
    /// <summary>Trigger <c>opt</c> bit: regular expression (VERIFIED).</summary>
    public const int TriggerOptRegex = 64;
    /// <summary>Trigger <c>opt</c> bits the importer decodes.</summary>
    public const int TriggerOptKnownMask = TriggerOptNewline | TriggerOptPrompt | TriggerOptAnsi | TriggerOptRegex;
    /// <summary>Bits cMUD sets on every ordinary trigger (128 and 8; meaning unverified). Used for newly created triggers.</summary>
    public const int TriggerOptDefaultBase = 128 | 8;
    /// <summary>Bits seen in samples whose meaning is inferred or unknown but harmless (see §4.5).</summary>
    public const int TriggerOptSeenMask = 1 | 2 | 4 | 8 | 16 | 32 | 64 | 128;

    /// <summary>Kind-0 <c>opt</c> bit that is set on every module (and the map object) but never on a window. INFERRED.</summary>
    public const int ObjectOptModule = 256;

    /// <summary>Maximum length cMUD keeps in <c>idname</c>.</summary>
    public const int IdNameMaxLength = 64;

    /// <summary>Converts a pkg <c>valkind</c> to a language. 0 = zScript, 1 = Lua (UNVERIFIED).</summary>
    public static ScriptLanguage? LanguageFromValkind(long valkind) => valkind switch
    {
        0 => ScriptLanguage.ZScript,
        1 => ScriptLanguage.Lua,
        _ => null,
    };

    /// <summary>Converts a language to a pkg <c>valkind</c>.</summary>
    public static long ValkindFromLanguage(ScriptLanguage language) => language == ScriptLanguage.Lua ? 1 : 0;

    /// <summary>Parses an XML <c>language</c> attribute.</summary>
    public static ScriptLanguage LanguageFromName(string? name) =>
        string.Equals(name?.Trim(), "Lua", StringComparison.OrdinalIgnoreCase) ? ScriptLanguage.Lua : ScriptLanguage.ZScript;

    // ---------------------------------------------------------------- trigger state types

    /// <summary>Canonical help names (used by the XML <c>type</c> attribute).</summary>
    public static string StateTypeName(CmudTriggerStateType t) => t switch
    {
        CmudTriggerStateType.Pattern => "Pattern",
        CmudTriggerStateType.Expression => "Expression",
        CmudTriggerStateType.Alarm => "Alarm",
        CmudTriggerStateType.CommandInput => "Command Input",
        CmudTriggerStateType.SkipLines => "Skip Lines",
        CmudTriggerStateType.Wait => "Wait",
        CmudTriggerStateType.LoopPattern => "Loop Pattern",
        CmudTriggerStateType.LoopLines => "Loop Lines",
        CmudTriggerStateType.LoopExpression => "Loop Expression",
        CmudTriggerStateType.Duration => "Duration",
        CmudTriggerStateType.Manual => "Manual",
        CmudTriggerStateType.WithinLines => "Within Lines",
        CmudTriggerStateType.Mxp => "MXP",
        CmudTriggerStateType.Regex => "RegEx",
        CmudTriggerStateType.Reparse => "ReParse",
        _ => ((int)t).ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    /// <summary>#TRIGGER/#COND option keyword for a type.</summary>
    public static string StateTypeKeyword(CmudTriggerStateType t) => t switch
    {
        CmudTriggerStateType.Expression => "Exp",
        CmudTriggerStateType.Alarm => "Alarm",
        CmudTriggerStateType.CommandInput => "Command Input",
        CmudTriggerStateType.SkipLines => "Skip",
        CmudTriggerStateType.Wait => "Wait",
        CmudTriggerStateType.LoopPattern => "LoopPat",
        CmudTriggerStateType.LoopLines => "LoopLines",
        CmudTriggerStateType.LoopExpression => "LoopExp",
        CmudTriggerStateType.Duration => "Dur",
        CmudTriggerStateType.Manual => "Manual",
        CmudTriggerStateType.WithinLines => "Within",
        CmudTriggerStateType.Mxp => "MXP",
        CmudTriggerStateType.Regex => "RegEx",
        CmudTriggerStateType.Reparse => "reparse",
        _ => "Pattern",
    };

    private static readonly Dictionary<string, CmudTriggerStateType> StateTypeAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pattern"] = CmudTriggerStateType.Pattern, ["pat"] = CmudTriggerStateType.Pattern,
        ["expression"] = CmudTriggerStateType.Expression, ["exp"] = CmudTriggerStateType.Expression, ["expr"] = CmudTriggerStateType.Expression,
        ["alarm"] = CmudTriggerStateType.Alarm,
        ["commandinput"] = CmudTriggerStateType.CommandInput, ["command"] = CmudTriggerStateType.CommandInput,
        ["input"] = CmudTriggerStateType.CommandInput, ["oninput"] = CmudTriggerStateType.CommandInput,
        ["skiplines"] = CmudTriggerStateType.SkipLines, ["skip"] = CmudTriggerStateType.SkipLines,
        ["wait"] = CmudTriggerStateType.Wait,
        ["looppattern"] = CmudTriggerStateType.LoopPattern, ["looppat"] = CmudTriggerStateType.LoopPattern,
        ["looplines"] = CmudTriggerStateType.LoopLines, ["loopline"] = CmudTriggerStateType.LoopLines,
        ["loopexpression"] = CmudTriggerStateType.LoopExpression, ["loopexp"] = CmudTriggerStateType.LoopExpression,
        ["duration"] = CmudTriggerStateType.Duration, ["dur"] = CmudTriggerStateType.Duration,
        ["manual"] = CmudTriggerStateType.Manual,
        ["withinlines"] = CmudTriggerStateType.WithinLines, ["within"] = CmudTriggerStateType.WithinLines,
        ["mxp"] = CmudTriggerStateType.Mxp,
        ["regex"] = CmudTriggerStateType.Regex,
        ["reparse"] = CmudTriggerStateType.Reparse,
    };

    /// <summary>Parses a trigger type from an XML <c>type</c> attribute or a #TRIGGER/#COND keyword (lenient).</summary>
    public static CmudTriggerStateType? ParseStateType(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var key = new string(name.Where(c => !char.IsWhiteSpace(c) && c != '_' && c != '-').ToArray());
        return StateTypeAliases.TryGetValue(key, out var t) ? t : null;
    }

    /// <summary>Trigger-type names that are valid cMUD types but have no known numeric code.</summary>
    public static bool IsKnownUncodedStateType(string? name) =>
        name?.Trim().ToLowerInvariant() is "telnet" or "gsl" or "mcp" or "gmcp" or "atcp" or "msdp";

    /// <summary>
    /// Maps a cMUD state type onto the Core condition model. <paramref name="exact"/> is false when Core cannot express the
    /// type; callers then keep <see cref="SettingExtras.StateType"/>.
    /// </summary>
    public static TriggerConditionType ToCoreConditionType(CmudTriggerStateType t, out bool exact)
    {
        exact = true;
        switch (t)
        {
            case CmudTriggerStateType.Pattern: return TriggerConditionType.Pattern;
            case CmudTriggerStateType.Expression: return TriggerConditionType.Expression;
            case CmudTriggerStateType.SkipLines: return TriggerConditionType.Skip;
            case CmudTriggerStateType.Wait: return TriggerConditionType.Wait;
            case CmudTriggerStateType.LoopPattern: return TriggerConditionType.LoopPattern;
            case CmudTriggerStateType.Duration: return TriggerConditionType.Duration;
            case CmudTriggerStateType.Manual: return TriggerConditionType.Manual;
            case CmudTriggerStateType.WithinLines: return TriggerConditionType.WithinLines;
            case CmudTriggerStateType.Reparse: return TriggerConditionType.Reparse;
            case CmudTriggerStateType.Regex: return TriggerConditionType.Pattern; // PatternType carries it
            case CmudTriggerStateType.CommandInput: return TriggerConditionType.Pattern; // OnInput flag carries it
            case CmudTriggerStateType.LoopExpression:
                exact = false;
                return TriggerConditionType.Expression;
            default: // Alarm, LoopLines, MXP, unknown codes
                exact = false;
                return TriggerConditionType.Pattern;
        }
    }

    /// <summary>Maps a Core condition back to a cMUD state type.</summary>
    public static CmudTriggerStateType FromCoreConditionType(TriggerConditionType t) => t switch
    {
        TriggerConditionType.Expression => CmudTriggerStateType.Expression,
        TriggerConditionType.WithinLines or TriggerConditionType.NextLine => CmudTriggerStateType.WithinLines,
        TriggerConditionType.Wait => CmudTriggerStateType.Wait,
        TriggerConditionType.Duration => CmudTriggerStateType.Duration,
        TriggerConditionType.Skip => CmudTriggerStateType.SkipLines,
        TriggerConditionType.Reparse => CmudTriggerStateType.Reparse,
        TriggerConditionType.LoopPattern => CmudTriggerStateType.LoopPattern,
        TriggerConditionType.Manual => CmudTriggerStateType.Manual,
        _ => CmudTriggerStateType.Pattern,
    };

    /// <summary>
    /// Chooses the cMUD state type to export: the preserved type if it is still consistent with the Core values,
    /// otherwise the type derived from Core.
    /// </summary>
    public static CmudTriggerStateType ResolveStateType(CmudTriggerStateType? preserved, TriggerConditionType core,
        TriggerPatternType patternType, TriggerFlags flags)
    {
        if (preserved is { } p && p != CmudTriggerStateType.Regex && p != CmudTriggerStateType.CommandInput)
        {
            var mapped = ToCoreConditionType(p, out _);
            if (mapped == core) return p;
        }
        if (preserved == CmudTriggerStateType.Regex && core == TriggerConditionType.Pattern && patternType == TriggerPatternType.Regex)
            return CmudTriggerStateType.Regex;
        if (core == TriggerConditionType.Pattern && (flags & TriggerFlags.OnInput) != 0) return CmudTriggerStateType.CommandInput;
        return FromCoreConditionType(core);
    }

    // ---------------------------------------------------------------- variables

    /// <summary>Maps a cMUD variable type to Core. Array and COM have no Core equivalent (Auto is used; keep the extra).</summary>
    public static VariableType ToCoreVariableType(CmudVariableType t) => t switch
    {
        CmudVariableType.Integer => VariableType.Integer,
        CmudVariableType.ExpandedString => VariableType.Expression,
        CmudVariableType.LiteralString => VariableType.String,
        CmudVariableType.StringList => VariableType.StringList,
        CmudVariableType.Record => VariableType.Record,
        CmudVariableType.Float => VariableType.Float,
        _ => VariableType.Auto,
    };

    /// <summary>Maps a Core variable type to cMUD, preferring a preserved exact type when consistent.</summary>
    public static CmudVariableType FromCoreVariableType(VariableType t, CmudVariableType? preserved = null)
    {
        if (preserved is { } p && ToCoreVariableType(p) == t) return p;
        return t switch
        {
            VariableType.Integer => CmudVariableType.Integer,
            VariableType.Expression => CmudVariableType.ExpandedString,
            VariableType.String => CmudVariableType.LiteralString,
            VariableType.StringList => CmudVariableType.StringList,
            VariableType.Record => CmudVariableType.Record,
            VariableType.Float => CmudVariableType.Float,
            _ => CmudVariableType.Auto, // Auto, Json
        };
    }

    /// <summary>XML <c>type</c> attribute value for a variable type (null for Auto, which cMUD omits).</summary>
    public static string? VariableTypeName(CmudVariableType t) => t switch
    {
        CmudVariableType.Auto => null,
        CmudVariableType.Integer => "Integer",
        CmudVariableType.ExpandedString => "String",
        CmudVariableType.LiteralString => "Literal",
        CmudVariableType.StringList => "StringList",
        CmudVariableType.Record => "Record",
        CmudVariableType.Array => "Array",
        CmudVariableType.Float => "Float",
        CmudVariableType.ComObject => "COM",
        _ => null,
    };

    /// <summary>Parses an XML variable <c>type</c> attribute (lenient).</summary>
    public static CmudVariableType? ParseVariableType(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return CmudVariableType.Auto;
        return new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant() switch
        {
            "auto" or "autotype" => CmudVariableType.Auto,
            "integer" or "int" or "number" => CmudVariableType.Integer,
            "string" or "expanded" or "expandedstring" or "stringexpanded" => CmudVariableType.ExpandedString,
            "literal" or "literalstring" or "stringliteral" => CmudVariableType.LiteralString,
            "stringlist" or "list" => CmudVariableType.StringList,
            "record" or "database" or "dbrecord" or "databaserecord" or "table" => CmudVariableType.Record,
            "array" => CmudVariableType.Array,
            "float" or "floatingpoint" or "real" => CmudVariableType.Float,
            "com" or "comobject" => CmudVariableType.ComObject,
            _ => null,
        };
    }

    // ---------------------------------------------------------------- buttons

    /// <summary>XML <c>type</c> attribute for a button type (null for Push).</summary>
    public static string? ButtonTypeName(CmudButtonType t) => t switch
    {
        CmudButtonType.Toggle => "Toggle",
        CmudButtonType.MultiState => "Multi",
        CmudButtonType.Gauge => "Gauge",
        CmudButtonType.Separator => "Separator",
        CmudButtonType.Menu => "Menu",
        _ => null,
    };

    /// <summary>Parses a button type name (XML attribute or #BUTTON kind argument).</summary>
    public static CmudButtonType? ParseButtonType(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return CmudButtonType.Push;
        var n = name.Trim().ToLowerInvariant();
        if (n.StartsWith("gauge", StringComparison.Ordinal)) return CmudButtonType.Gauge;
        if (n.StartsWith("separ", StringComparison.Ordinal) || n == "sep") return CmudButtonType.Separator;
        if (n.StartsWith("multi", StringComparison.Ordinal)) return CmudButtonType.MultiState;
        return n switch
        {
            "push" or "button" or "normal" => CmudButtonType.Push,
            "toggle" => CmudButtonType.Toggle,
            "menu" => CmudButtonType.Menu,
            _ => null,
        };
    }

    // ---------------------------------------------------------------- classes

    /// <summary>Splits class options into the Core flags and the remaining cMUD-only options.</summary>
    public static ClassFlags ToCoreClassFlags(CmudClassOptions o)
    {
        var f = ClassFlags.None;
        if (o.HasFlag(CmudClassOptions.Enable)) f |= ClassFlags.EnableOnConnect;
        if (o.HasFlag(CmudClassOptions.Disable)) f |= ClassFlags.DisableOnConnect;
        return f;
    }

    /// <summary>Combines Core class flags with preserved cMUD-only class options.</summary>
    public static CmudClassOptions FromCoreClassFlags(ClassFlags f, CmudClassOptions? preserved)
    {
        var o = (preserved ?? CmudClassOptions.None) & ~(CmudClassOptions.Enable | CmudClassOptions.Disable);
        if (f.HasFlag(ClassFlags.EnableOnConnect)) o |= CmudClassOptions.Enable;
        if (f.HasFlag(ClassFlags.DisableOnConnect)) o |= CmudClassOptions.Disable;
        return o;
    }

    /// <summary>Parses a #CLASS option keyword.</summary>
    public static CmudClassOptions ParseClassOption(string keyword) => keyword.Trim().ToLowerInvariant() switch
    {
        "enable" or "enabled" => CmudClassOptions.Enable,
        "disable" or "disabled" => CmudClassOptions.Disable,
        "remove" => CmudClassOptions.Remove,
        "hidden" => CmudClassOptions.Hidden,
        "menu" => CmudClassOptions.Menu,
        "setdef" => CmudClassOptions.SetDefault,
        _ => CmudClassOptions.None,
    };

    // ---------------------------------------------------------------- directions

    /// <summary>Parses a #DIR map direction keyword (<c>n, ne, e, se, s, sw, w, nw, u, d, other</c>).</summary>
    public static MapDirection? ParseMapDirection(string? s) => s?.Trim().ToLowerInvariant() switch
    {
        "n" or "north" => MapDirection.North,
        "ne" or "northeast" => MapDirection.NorthEast,
        "e" or "east" => MapDirection.East,
        "se" or "southeast" => MapDirection.SouthEast,
        "s" or "south" => MapDirection.South,
        "sw" or "southwest" => MapDirection.SouthWest,
        "w" or "west" => MapDirection.West,
        "nw" or "northwest" => MapDirection.NorthWest,
        "u" or "up" => MapDirection.Up,
        "d" or "down" => MapDirection.Down,
        "other" => MapDirection.Other,
        "none" or "" => MapDirection.None,
        _ => null,
    };

    /// <summary>The #DIR keyword for a map direction.</summary>
    public static string MapDirectionKeyword(MapDirection d) => d switch
    {
        MapDirection.North => "n", MapDirection.NorthEast => "ne", MapDirection.East => "e", MapDirection.SouthEast => "se",
        MapDirection.South => "s", MapDirection.SouthWest => "sw", MapDirection.West => "w", MapDirection.NorthWest => "nw",
        MapDirection.Up => "u", MapDirection.Down => "d", MapDirection.Other => "other", _ => "none",
    };

    // ---------------------------------------------------------------- argument lists

    /// <summary>Splits an <c>&lt;arglist&gt;</c> (<c>$a, $b</c>) into parameter names, keeping them as typed (with or without <c>$</c>).</summary>
    public static List<string> ParseArgList(string? argList) =>
        string.IsNullOrWhiteSpace(argList)
            ? new List<string>()
            : argList.Split(',').Select(a => a.Trim()).Where(a => a.Length > 0).ToList();

    /// <summary>Formats parameter names as cMUD writes them (<c>$a, $b</c>).</summary>
    public static string FormatArgList(IEnumerable<string> parameters) => string.Join(", ", parameters);

    /// <summary>Chooses the arglist text to export: the preserved text if it still denotes <paramref name="parameters"/>.</summary>
    public static string? ResolveArgList(string? preserved, IReadOnlyList<string> parameters)
    {
        if (parameters.Count == 0) return string.IsNullOrWhiteSpace(preserved) ? preserved : null;
        if (preserved is not null && ParseArgList(preserved).SequenceEqual(parameters, StringComparer.Ordinal)) return preserved;
        return FormatArgList(parameters);
    }
}
