using AMud.Core.Model;

namespace AMud.Import.Cmud;

/// <summary>
/// cMUD properties of one setting (or one trigger state) that the frozen Core model cannot represent.
/// Stored in <see cref="CmudProfileData.Items"/> keyed by <see cref="SettingItem.Id"/>, so they survive native
/// persistence and allow lossless export back to cMUD. Every property is optional: null means "not present / default".
/// </summary>
public sealed class SettingExtras
{
    /// <summary>
    /// The original pkg row, exactly as stored. The writer starts from it and overlays the Core model, so columns that
    /// aMUD does not understand (flag, state, unknown opt bits, userval, options XML...) are written back unchanged.
    /// </summary>
    public CmudRow? PackageRow { get; set; }

    /// <summary>Named-argument list exactly as typed (<c>&lt;arglist&gt;</c>), e.g. <c>$target, $amount</c>. Aliases, events, functions.</summary>
    public string? ArgList { get; set; }

    /// <summary>cMUD trigger (state) type when it is not fully expressed by the Core model (Alarm conditions, Loop Lines, MXP...).</summary>
    public CmudTriggerStateType? StateType { get; set; }

    /// <summary>Trigger type name that has no known numeric code (e.g. <c>Telnet</c>, <c>GMCP</c> from XML/text).</summary>
    public string? StateTypeName { get; set; }

    /// <summary>The state's numeric parameter for the first trigger state (lines, milliseconds...). Conditions use <see cref="TriggerCondition.Param"/>.</summary>
    public int? Param { get; set; }

    /// <summary>For kind-0 folders: whether the object was a window, module or map object.</summary>
    public CmudObjectType? ObjectType { get; set; }

    /// <summary>For kind-0 folders (and the primary window): the object GUID, <c>{...}</c>.</summary>
    public string? Guid { get; set; }

    /// <summary>Alias "Auto append" (zMUD-compatible argument appending).</summary>
    public bool? AutoAppend { get; set; }

    /// <summary>The exact cMUD variable type, when the Core <see cref="VariableType"/> cannot express it (Array, COM, literal vs expanded).</summary>
    public CmudVariableType? VariableType { get; set; }

    /// <summary>JSON form of a list/table variable (XML <c>&lt;json&gt;</c>).</summary>
    public string? Json { get; set; }

    /// <summary>String list kept sorted (XML <c>sorted="1"</c>).</summary>
    public bool? Sorted { get; set; }

    /// <summary>Trigger "Line Color" option (<c>&lt;TrigColor&gt;</c>, <c>line=color</c>).</summary>
    public string? LineColor { get; set; }

    /// <summary>Trigger/setting "Not saved" (XML <c>saved="false"</c>).</summary>
    public bool? NotSaved { get; set; }

    /// <summary>Trigger "Verbatim" option (literal pattern).</summary>
    public bool? Verbatim { get; set; }

    /// <summary>Trigger "Trigger on Trigger" option (cMUD default on; <c>notrig</c> clears it).</summary>
    public bool? TriggerOnTrigger { get; set; }

    /// <summary>Macro options (send / append / daisy chain).</summary>
    public CmudMacroOptions? MacroOptions { get; set; }

    /// <summary>Class options beyond Core's enable/disable-on-connect (remove, hidden, menu, setdef).</summary>
    public CmudClassOptions? ClassOptions { get; set; }

    /// <summary>Button type (push, toggle, multi-state, gauge, separator, menu).</summary>
    public CmudButtonType? ButtonType { get; set; }

    /// <summary>
    /// Any other named properties from the source format that are not modelled: unknown XML attributes and child elements,
    /// extra #BUTTON positional arguments, etc. Keys are the source names (XML attribute names are prefixed with <c>@</c>,
    /// child elements are not). Written back by the XML exporter.
    /// </summary>
    public Dictionary<string, string>? Properties { get; set; }

    /// <summary>Extras for each additional trigger state, aligned with <see cref="Trigger.Conditions"/> by index (entries may be null).</summary>
    public List<SettingExtras?>? Conditions { get; set; }

    /// <summary>True when no property is set.</summary>
    public bool IsEmpty =>
        PackageRow is null && ArgList is null && StateType is null && StateTypeName is null && Param is null &&
        ObjectType is null && Guid is null && AutoAppend is null && VariableType is null && Json is null && Sorted is null &&
        LineColor is null && NotSaved is null && Verbatim is null && TriggerOnTrigger is null && MacroOptions is null &&
        ClassOptions is null && ButtonType is null && (Properties is null || Properties.Count == 0) &&
        (Conditions is null || Conditions.All(c => c is null || c.IsEmpty));

    /// <summary>Sets a property in <see cref="Properties"/>, creating the dictionary on demand.</summary>
    public void SetProperty(string name, string value) =>
        (Properties ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))[name] = value;

    /// <summary>Gets a property from <see cref="Properties"/>.</summary>
    public string? GetProperty(string name) => Properties is not null && Properties.TryGetValue(name, out var v) ? v : null;

    /// <summary>Gets (or creates) the extras for trigger state <paramref name="index"/> (0-based index into Conditions).</summary>
    public SettingExtras ForCondition(int index)
    {
        Conditions ??= new List<SettingExtras?>();
        while (Conditions.Count <= index) Conditions.Add(null);
        return Conditions[index] ??= new SettingExtras();
    }

    /// <summary>Gets the extras for a trigger state if present.</summary>
    public SettingExtras? GetCondition(int index) =>
        Conditions is not null && index < Conditions.Count ? Conditions[index] : null;

    /// <summary>Creates a deep copy.</summary>
    public SettingExtras Clone()
    {
        var c = (SettingExtras)MemberwiseClone();
        c.PackageRow = PackageRow?.Clone();
        c.Properties = Properties is null ? null : new Dictionary<string, string>(Properties, StringComparer.OrdinalIgnoreCase);
        c.Conditions = Conditions?.Select(x => x?.Clone()).ToList();
        return c;
    }
}
