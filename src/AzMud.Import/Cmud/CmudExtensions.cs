using AzMud.Core.Model;

namespace AzMud.Import.Cmud;

/// <summary>
/// The <see cref="SettingItem.Extensions"/> keys used for cMUD properties that have no first-class member, and their
/// mapping to package <c>options</c> tags and XML attributes.
/// </summary>
public static class CmudExtensions
{
    /// <summary>The JSON form of a list/table variable (XML <c>&lt;json&gt;</c>, package <c>&lt;json&gt;</c>).</summary>
    public const string Json = "cmud.json";

    /// <summary>A trigger type name without a Core type or a known code (GSL, MCP, ATCP, MSDP...).</summary>
    public const string StateType = "cmud.stateType";

    /// <summary>Prefix of unknown XML attributes (<c>xml:@name</c>) and child elements (<c>xml:name</c>), written back to XML.</summary>
    public const string XmlPrefix = "xml:";

    /// <summary>Prefix of extra arguments of a text-script command (<c>text:arg4</c>).</summary>
    public const string TextPrefix = "text:";

    /// <summary>Prefix of button properties (<c>button.width</c>...).</summary>
    public const string ButtonPrefix = "button.";

    /// <summary>Prefix of gauge properties (<c>gauge.lowColor</c>, <c>gauge.backColor</c>).</summary>
    public const string GaugePrefix = "gauge.";

    /// <summary>A gauge's click command (cMUD's XML <c>&lt;value&gt;</c> of a gauge button, whose value is <c>&lt;expr&gt;</c>).</summary>
    public const string GaugeCommand = "gauge.command";

    /// <summary>Marks a gauge read from cMUD's XML form (value in <c>&lt;expr&gt;</c>), so it is written back that way.</summary>
    public const string GaugeXmlExpr = "gauge.xmlExpr";

    /// <summary>Button <c>options</c> tags read into first-class members.</summary>
    internal static readonly HashSet<string> ButtonOptionTags = new(StringComparer.OrdinalIgnoreCase) { "offcaption", "offcommand", "variable", "hint" };

    /// <summary>Gauge <c>options</c> tags read into first-class members.</summary>
    internal static readonly HashSet<string> GaugeOptionTags = new(StringComparer.OrdinalIgnoreCase) { "gaugemax", "color", "gaugelow" };

    /// <summary>The extension key of a button/gauge attribute or options tag (<c>width</c> → <c>button.width</c>).</summary>
    public static string ButtonKey(string tag) => tag.ToLowerInvariant() switch
    {
        "gaugelowcol" => "gauge.lowColor",
        "gaugebackcol" => "gauge.backColor",
        _ => ButtonPrefix + tag,
    };

    /// <summary>The attribute / options tag of a button or gauge extension key, or null if the key is not one.</summary>
    public static string? ButtonTag(string key)
    {
        if (key.Equals("gauge.lowColor", StringComparison.OrdinalIgnoreCase)) return "gaugelowcol";
        if (key.Equals("gauge.backColor", StringComparison.OrdinalIgnoreCase)) return "gaugebackcol";
        if (key.StartsWith(ButtonPrefix, StringComparison.OrdinalIgnoreCase) && key.Length > ButtonPrefix.Length)
            return key[ButtonPrefix.Length..].ToLowerInvariant();
        return null;
    }

    /// <summary>True for extension keys that are button/gauge attributes.</summary>
    public static bool IsButtonKey(string key) => ButtonTag(key) is not null;

    /// <summary>Copies the options tags of a button row that are not first-class into <see cref="SettingItem.Extensions"/>.</summary>
    internal static void ReadButtonOptions(SettingItem item, OptionsXml options, HashSet<string> handled)
    {
        foreach (var (name, value) in options.Entries)
            if (!handled.Contains(name)) item.Extensions[ButtonKey(name)] = value;
    }

    /// <summary>
    /// Writes the button/gauge extensions of <paramref name="item"/> as options tags, and removes tags of
    /// <paramref name="original"/> whose extension was removed. Unchanged tags keep their exact text.
    /// </summary>
    internal static void WriteButtonOptions(SettingItem item, OptionsXml options, OptionsXml? original, HashSet<string> handled)
    {
        foreach (var (key, value) in item.Extensions)
            if (ButtonTag(key) is { } tag && !handled.Contains(tag)) options.Set(tag, value);
        if (original is null) return;
        foreach (var (name, _) in original.Entries.ToList())
            if (!handled.Contains(name) && !item.Extensions.ContainsKey(ButtonKey(name))) options.Set(name, null);
    }
}
