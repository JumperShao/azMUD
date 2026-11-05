using System.Runtime.CompilerServices;
using AzMud.Core.Model;

namespace AzMud.Import.Cmud;

/// <summary>
/// A setting row of a kind azMUD does not know (an unknown package <c>kind</c> code, or an unknown XML element). Its pkg
/// row is kept verbatim so it can be written back to cMUD.
/// </summary>
public sealed class PreservedSetting
{
    /// <summary>The setting kind code (may be outside <see cref="CmudKind"/>; -1 for unknown XML elements).</summary>
    public CmudKind Kind { get; set; }

    /// <summary>The raw pkg row (for XML imports a row is synthesized with the fields that are known).</summary>
    public CmudRow Row { get; set; } = new();

    /// <summary><see cref="SettingItem.Id"/> of the containing class folder, or null for the profile root.</summary>
    public string? ParentId { get; set; }

    /// <summary>For XML imports: the original element, so it can be exported to XML again.</summary>
    public string? SourceXml { get; set; }

    /// <summary>For text imports: the original command line.</summary>
    public string? SourceText { get; set; }

    /// <summary>Creates a deep copy.</summary>
    public PreservedSetting Clone()
    {
        var c = (PreservedSetting)MemberwiseClone();
        c.Row = Row.Clone();
        return c;
    }

    /// <inheritdoc />
    public override string ToString() => $"{Kind} '{Row.Name}'";
}

/// <summary>
/// cMUD data kept alongside a <see cref="Profile"/> for lossless export: the original package rows of its settings,
/// package metadata, the <c>config</c> and <c>views</c> tables and rows of unknown kinds. Every setting azMUD understands
/// is part of the profile itself. Attach it with <see cref="CmudProfileDataExtensions.GetCmudData"/>; the native
/// <c>ProfileStore</c> persists it and <c>CmudPackageWriter</c> uses it.
/// </summary>
public sealed class CmudProfileData
{
    /// <summary>Original rows keyed by <see cref="SettingItem.Id"/> (the profile root's id holds the primary window).</summary>
    public Dictionary<string, SettingExtras> Items { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Package metadata (<c>desc</c> table), if the source was a package.</summary>
    public CmudPackageInfo? Package { get; set; }

    /// <summary>The <c>config</c> table (per-window preferences), verbatim. Known entries are also mapped to the profile.</summary>
    public List<CmudConfigEntry> Config { get; set; } = new();

    /// <summary>The <c>views</c> table, verbatim.</summary>
    public List<CmudViewRow> Views { get; set; } = new();

    /// <summary>Rows of unknown setting kinds, preserved verbatim.</summary>
    public List<PreservedSetting> Unsupported { get; set; } = new();

    /// <summary>True when nothing is stored.</summary>
    public bool IsEmpty =>
        Items.Values.All(e => e.IsEmpty) && Package is null && Config.Count == 0 && Views.Count == 0 && Unsupported.Count == 0;

    /// <summary>Gets the extras for a setting, or null.</summary>
    public SettingExtras? Get(SettingItem item) => Items.TryGetValue(item.Id, out var e) ? e : null;

    /// <summary>Gets or creates the extras for a setting.</summary>
    public SettingExtras For(SettingItem item)
    {
        if (!Items.TryGetValue(item.Id, out var e)) Items[item.Id] = e = new SettingExtras();
        return e;
    }

    /// <summary>Looks up a <c>config</c> value for the session (parent 0) or a given window id.</summary>
    public CmudConfigEntry? FindConfig(long preferenceId, long parent = 0) =>
        Config.FirstOrDefault(c => c.PreferenceId.Value == preferenceId && c.Parent.Or(0) == parent);

    /// <summary>Removes extras whose setting no longer exists in <paramref name="profile"/>.</summary>
    public void Prune(Profile profile)
    {
        var ids = profile.Root.Descendants().Select(d => d.Id).Append(profile.Root.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var key in Items.Keys.Where(k => !ids.Contains(k)).ToList()) Items.Remove(key);
    }

    /// <summary>Creates a deep copy.</summary>
    public CmudProfileData Clone() => new()
    {
        Items = Items.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal),
        Package = Package?.Clone(),
        Config = Config.Select(c => c.Clone()).ToList(),
        Views = Views.Select(v => v.Clone()).ToList(),
        Unsupported = Unsupported.Select(u => u.Clone()).ToList(),
    };
}

/// <summary>Attaches <see cref="CmudProfileData"/> to a <see cref="Profile"/> instance.</summary>
public static class CmudProfileDataExtensions
{
    private static readonly ConditionalWeakTable<Profile, CmudProfileData> Table = new();

    /// <summary>Gets the cMUD data attached to <paramref name="profile"/>, creating an empty one if needed.</summary>
    public static CmudProfileData GetCmudData(this Profile profile) => Table.GetValue(profile, _ => new CmudProfileData());

    /// <summary>Gets the cMUD data attached to <paramref name="profile"/>, or null if none was attached.</summary>
    public static CmudProfileData? TryGetCmudData(this Profile profile) => Table.TryGetValue(profile, out var d) ? d : null;

    /// <summary>Attaches (or replaces) the cMUD data of <paramref name="profile"/>.</summary>
    public static void SetCmudData(this Profile profile, CmudProfileData data) => Table.AddOrUpdate(profile, data);

    /// <summary>Gets the extras of <paramref name="item"/> in <paramref name="profile"/>, or null.</summary>
    public static SettingExtras? GetCmudExtras(this Profile profile, SettingItem item) => profile.TryGetCmudData()?.Get(item);
}
