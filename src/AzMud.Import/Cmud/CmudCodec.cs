using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Text;

namespace AzMud.Import.Cmud;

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

    /// <summary>
    /// Variable <c>opt</c> bit: Use Default (INFERRED: set on the three variables of the user's 2021 package that reset on
    /// load, one with a <c>&lt;defval&gt;</c>, and on no other).
    /// </summary>
    public const long VariableOptUseDefault = 1;

    /// <summary>
    /// True when a variable's <c>userval</c> holds the JSON form of its value (cMUD 3.34 stores it there for record and
    /// list variables: <c>{"k":"v"}</c> or <c>[...]</c>).
    /// </summary>
    public static bool LooksLikeJson(string? text)
    {
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t) || !(t[0] == '{' && t[^1] == '}' || t[0] == '[' && t[^1] == ']')) return false;
        try
        {
            using var _ = System.Text.Json.JsonDocument.Parse(t);
            return true;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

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
        CmudTriggerStateType.Gmcp => "GMCP",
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
        CmudTriggerStateType.Gmcp => "gmcp",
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

    /// <summary>Trigger-type names that are valid cMUD types but have neither a known numeric code nor a Core type.</summary>
    public static bool IsKnownUncodedStateType(string? name) =>
        name?.Trim().ToLowerInvariant() is "gsl" or "mcp" or "atcp" or "msdp";

    /// <summary>
    /// Parses a trigger type from an XML <c>type</c> attribute or a #TRIGGER/#COND keyword (lenient) into the Core type.
    /// <paramref name="regex"/> is true for the zMUD-era "RegEx" type (a pattern trigger with a regular expression).
    /// Returns null for names without a Core type.
    /// </summary>
    public static TriggerConditionType? ParseTriggerType(string? name, out bool regex)
    {
        regex = false;
        if (string.IsNullOrWhiteSpace(name)) return null;
        var key = new string(name.Where(c => !char.IsWhiteSpace(c) && c != '_' && c != '-').ToArray()).ToLowerInvariant();
        if (key is "telnet") return TriggerConditionType.Telnet;
        if (key is "gmcp") return TriggerConditionType.Gmcp;
        if (key is "nextline") return TriggerConditionType.NextLine;
        if (ParseStateType(name) is not { } st) return null;
        regex = st == CmudTriggerStateType.Regex;
        return ToCoreTriggerType(st, out _);
    }

    /// <summary>
    /// Maps a cMUD state type to the Core trigger/condition type. The "RegEx" type is a Pattern (the pattern type carries
    /// it). <paramref name="exact"/> is false for codes Core cannot express (they become Pattern).
    /// </summary>
    public static TriggerConditionType ToCoreTriggerType(CmudTriggerStateType t, out bool exact)
    {
        exact = true;
        switch (t)
        {
            case CmudTriggerStateType.Pattern or CmudTriggerStateType.Regex: return TriggerConditionType.Pattern;
            case CmudTriggerStateType.Expression: return TriggerConditionType.Expression;
            case CmudTriggerStateType.Alarm: return TriggerConditionType.Alarm;
            case CmudTriggerStateType.CommandInput: return TriggerConditionType.CommandInput;
            case CmudTriggerStateType.SkipLines: return TriggerConditionType.Skip;
            case CmudTriggerStateType.Wait: return TriggerConditionType.Wait;
            case CmudTriggerStateType.LoopPattern: return TriggerConditionType.LoopPattern;
            case CmudTriggerStateType.LoopLines: return TriggerConditionType.LoopLines;
            case CmudTriggerStateType.LoopExpression: return TriggerConditionType.LoopExpression;
            case CmudTriggerStateType.Duration: return TriggerConditionType.Duration;
            case CmudTriggerStateType.Manual: return TriggerConditionType.Manual;
            case CmudTriggerStateType.WithinLines: return TriggerConditionType.WithinLines;
            case CmudTriggerStateType.Mxp: return TriggerConditionType.Mxp;
            case CmudTriggerStateType.Reparse: return TriggerConditionType.Reparse;
            case CmudTriggerStateType.Gmcp: return TriggerConditionType.Gmcp;
            default:
                exact = false;
                return TriggerConditionType.Pattern;
        }
    }

    /// <summary>
    /// Maps a Core trigger/condition type to the cMUD state type code. <paramref name="exact"/> is false for types without a
    /// known package code (Telnet), which are written as Pattern. GMCP is 17.
    /// </summary>
    public static CmudTriggerStateType FromCoreTriggerType(TriggerConditionType t, out bool exact)
    {
        exact = true;
        switch (t)
        {
            case TriggerConditionType.Expression: return CmudTriggerStateType.Expression;
            case TriggerConditionType.WithinLines or TriggerConditionType.NextLine: return CmudTriggerStateType.WithinLines;
            case TriggerConditionType.Wait: return CmudTriggerStateType.Wait;
            case TriggerConditionType.Duration: return CmudTriggerStateType.Duration;
            case TriggerConditionType.Skip: return CmudTriggerStateType.SkipLines;
            case TriggerConditionType.Reparse: return CmudTriggerStateType.Reparse;
            case TriggerConditionType.LoopPattern: return CmudTriggerStateType.LoopPattern;
            case TriggerConditionType.LoopLines: return CmudTriggerStateType.LoopLines;
            case TriggerConditionType.LoopExpression: return CmudTriggerStateType.LoopExpression;
            case TriggerConditionType.Manual: return CmudTriggerStateType.Manual;
            case TriggerConditionType.Alarm: return CmudTriggerStateType.Alarm;
            case TriggerConditionType.CommandInput: return CmudTriggerStateType.CommandInput;
            case TriggerConditionType.Mxp: return CmudTriggerStateType.Mxp;
            case TriggerConditionType.Pattern: return CmudTriggerStateType.Pattern;
            case TriggerConditionType.Gmcp: return CmudTriggerStateType.Gmcp;
            default:
                exact = false;
                return CmudTriggerStateType.Pattern;
        }
    }

    /// <summary>
    /// The cMUD state type of a trigger or state: the Core type, a command-input trigger for a Pattern with the
    /// <see cref="TriggerFlags.OnInput"/> flag, and the zMUD-era RegEx code when the original row used it and the
    /// pattern is still a regex.
    /// </summary>
    public static CmudTriggerStateType ResolveStateType(TriggerConditionType core, TriggerPatternType patternType, TriggerFlags flags,
        CmudTriggerStateType? original, out bool exact)
    {
        var st = FromCoreTriggerType(core, out exact);
        if (st == CmudTriggerStateType.Pattern && exact)
        {
            if ((flags & TriggerFlags.OnInput) != 0) return CmudTriggerStateType.CommandInput;
            if (original == CmudTriggerStateType.Regex && patternType == TriggerPatternType.Regex) return CmudTriggerStateType.Regex;
        }
        return st;
    }

    /// <summary>The XML <c>type</c> attribute of a Core trigger type (null for Pattern).</summary>
    public static string? TriggerTypeName(TriggerConditionType t) => t switch
    {
        TriggerConditionType.Pattern => null,
        TriggerConditionType.Telnet => "Telnet",
        TriggerConditionType.Gmcp => "GMCP",
        TriggerConditionType.NextLine => "Within Lines",
        _ => StateTypeName(FromCoreTriggerType(t, out _)),
    };

    /// <summary>The #TRIGGER/#COND option keyword of a Core trigger type (null for Pattern).</summary>
    public static string? TriggerTypeKeyword(TriggerConditionType t) => t switch
    {
        TriggerConditionType.Pattern => null,
        TriggerConditionType.Telnet => "telnet",
        TriggerConditionType.Gmcp => "gmcp",
        _ => StateTypeKeyword(FromCoreTriggerType(t, out _)),
    };

    // ---------------------------------------------------------------- variables

    /// <summary>Maps a cMUD variable type code to Core (an exact correspondence).</summary>
    public static VariableType ToCoreVariableType(CmudVariableType t) => t switch
    {
        CmudVariableType.Integer => VariableType.Integer,
        CmudVariableType.ExpandedString => VariableType.ExpandedString,
        CmudVariableType.LiteralString => VariableType.String,
        CmudVariableType.StringList => VariableType.StringList,
        CmudVariableType.Record => VariableType.Record,
        CmudVariableType.Array => VariableType.Array,
        CmudVariableType.Float => VariableType.Float,
        CmudVariableType.ComObject => VariableType.ComObject,
        _ => VariableType.Auto,
    };

    /// <summary>
    /// Maps a Core variable type to the cMUD code. azMUD's <see cref="VariableType.Expression"/> is written as an expanded
    /// string and <see cref="VariableType.Json"/> as AutoType (<paramref name="exact"/> is false for both).
    /// </summary>
    public static CmudVariableType FromCoreVariableType(VariableType t, out bool exact)
    {
        exact = t is not (VariableType.Expression or VariableType.Json);
        return t switch
        {
            VariableType.Integer => CmudVariableType.Integer,
            VariableType.ExpandedString or VariableType.Expression => CmudVariableType.ExpandedString,
            VariableType.String => CmudVariableType.LiteralString,
            VariableType.StringList => CmudVariableType.StringList,
            VariableType.Record => CmudVariableType.Record,
            VariableType.Array => CmudVariableType.Array,
            VariableType.Float => CmudVariableType.Float,
            VariableType.ComObject => CmudVariableType.ComObject,
            _ => CmudVariableType.Auto,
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
    public static string? ButtonTypeName(ButtonType t) => t switch
    {
        ButtonType.Toggle => "Toggle",
        ButtonType.MultiState => "Multi",
        ButtonType.Gauge => "Gauge",
        ButtonType.Separator => "Separator",
        ButtonType.Menu => "Menu",
        _ => null,
    };

    /// <summary>Parses a button type name (XML attribute or #BUTTON kind argument).</summary>
    public static ButtonType? ParseButtonType(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return ButtonType.Push;
        var n = name.Trim().ToLowerInvariant();
        if (n.StartsWith("gauge", StringComparison.Ordinal)) return ButtonType.Gauge;
        if (n.StartsWith("separ", StringComparison.Ordinal) || n == "sep") return ButtonType.Separator;
        if (n.StartsWith("multi", StringComparison.Ordinal)) return ButtonType.MultiState;
        return n switch
        {
            "push" or "button" or "normal" or "0" => ButtonType.Push,
            "toggle" or "1" => ButtonType.Toggle,
            "2" => ButtonType.MultiState,
            "3" => ButtonType.Gauge,
            "4" => ButtonType.Separator,
            "menu" or "5" => ButtonType.Menu,
            _ => null,
        };
    }

    // ---------------------------------------------------------------- classes and macros

    /// <summary>The <c>#CLASS</c> option keywords in bit order.</summary>
    public static IReadOnlyList<(ClassFlags Flag, string Keyword)> ClassOptionKeywords { get; } =
    [
        (ClassFlags.EnableOnConnect, "enable"), (ClassFlags.DisableOnConnect, "disable"), (ClassFlags.Remove, "remove"),
        (ClassFlags.Hidden, "hidden"), (ClassFlags.SubMenu, "menu"), (ClassFlags.SetDefault, "setdef"),
    ];

    /// <summary>Class flag bits stored in the class <c>opt</c> column (the #CLASS keyword order; only bit 0 is inferred).</summary>
    public const int ClassOptMask = 0x3F;

    /// <summary>Parses a #CLASS option keyword.</summary>
    public static ClassFlags ParseClassOption(string keyword) => keyword.Trim().ToLowerInvariant() switch
    {
        "enable" or "enabled" => ClassFlags.EnableOnConnect,
        "disable" or "disabled" => ClassFlags.DisableOnConnect,
        "remove" => ClassFlags.Remove,
        "hidden" => ClassFlags.Hidden,
        "menu" or "submenu" => ClassFlags.SubMenu,
        "setdef" or "setdefault" => ClassFlags.SetDefault,
        _ => ClassFlags.None,
    };

    /// <summary>Macro <c>opt</c> bits the importer decodes (daisy chain 1, send 2, append 4; see docs §8).</summary>
    public const int MacroOptMask = 7;

    // ---------------------------------------------------------------- directions

    /// <summary>Parses a #DIR map direction keyword (<c>n, ne, e, se, s, sw, w, nw, u, d, other, none</c>).</summary>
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
        "other" or "in" or "out" => MapDirection.Other,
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

    /// <summary>cMUD direction code → Core direction: 0..9 are equal, 10 (other) is <see cref="Direction.Other"/>, 11 (none) is null.</summary>
    public static Direction? ToCoreDirection(MapDirection d) => d switch
    {
        >= MapDirection.North and <= MapDirection.Down => (Direction)(int)d,
        MapDirection.Other => Direction.Other,
        _ => null,
    };

    /// <summary>Core direction → cMUD direction code (In, Out and Other are "other"; null is "none").</summary>
    public static MapDirection FromCoreDirection(Direction? d) => d switch
    {
        null => MapDirection.None,
        >= Direction.North and <= Direction.Down => (MapDirection)(int)d.Value,
        _ => MapDirection.Other,
    };

    // ---------------------------------------------------------------- colours

    /// <summary>Delphi <c>TColor</c> (BGR, as stored in packages and maps) → RGB.</summary>
    public static RgbColor FromTColor(long c) => new((byte)(c & 0xFF), (byte)((c >> 8) & 0xFF), (byte)((c >> 16) & 0xFF));

    /// <summary>RGB → Delphi <c>TColor</c> (BGR).</summary>
    public static long ToTColor(RgbColor c) => c.R | (long)c.G << 8 | (long)c.B << 16;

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
