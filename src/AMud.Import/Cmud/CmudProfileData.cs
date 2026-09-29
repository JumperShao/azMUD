using System.Runtime.CompilerServices;
using AMud.Core.Model;

namespace AMud.Import.Cmud;

/// <summary>
/// A speedwalk / mapper direction (cMUD <c>#DIR</c>, pkg <c>kind=8</c>). The Core model has no direction setting, so
/// directions are kept here in a structured form that the mapper can use directly.
/// </summary>
public sealed class DirectionDefinition
{
    /// <summary>The single speedwalk character, e.g. <c>n</c> or <c>h</c> (stock diagonal for north-west).</summary>
    public string Character { get; set; } = "";

    /// <summary>The reverse direction's speedwalk character, if any (e.g. <c>s</c> for <c>n</c>).</summary>
    public string? ReverseCharacter { get; set; }

    /// <summary>The mapper direction this movement corresponds to.</summary>
    public MapDirection MapDirection { get; set; } = MapDirection.None;

    /// <summary>MUD commands for the direction. The first is what speedwalking sends; all are recognised as movement.</summary>
    public List<string> Commands { get; set; } = new();

    /// <summary>Whether the direction setting is enabled (the containing class may still be disabled).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Sort/priority value.</summary>
    public int Priority { get; set; }

    /// <summary>Notes.</summary>
    public string? Comment { get; set; }

    /// <summary><see cref="SettingItem.Id"/> of the containing class folder, or null for the profile root.</summary>
    public string? ParentId { get; set; }

    /// <summary>The original pkg row, if imported from a package.</summary>
    public CmudRow? PackageRow { get; set; }

    /// <summary>Creates a deep copy.</summary>
    public DirectionDefinition Clone()
    {
        var c = (DirectionDefinition)MemberwiseClone();
        c.Commands = new List<string>(Commands);
        c.PackageRow = PackageRow?.Clone();
        return c;
    }

    /// <inheritdoc />
    public override string ToString() => $"#DIR {Character}{ReverseCharacter} {string.Join('|', Commands)} {MapDirection}";
}

/// <summary>A map location object (pkg <c>kind=14</c>): a named, coloured position marker on a map, e.g. a character.</summary>
public sealed class LocationObject
{
    /// <summary>Location name, referenced from scripts as <c>:name</c>.</summary>
    public string Name { get; set; } = "";

    /// <summary>Marker colour as a Delphi <c>TColor</c> (BGR). 16711680 (0xFF0000) is the default blue.</summary>
    public long Color { get; set; } = 0xFF0000;

    /// <summary>Current room: <c>ObjectTbl.ObjId</c> in the map database (kept as text, as stored).</summary>
    public string? RoomId { get; set; }

    /// <summary>GUID of the map object (the kind-0 row with <c>&lt;mapdb&gt;</c>).</summary>
    public string? MapGuid { get; set; }

    /// <summary>Enabled flag.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Sort/priority value.</summary>
    public int Priority { get; set; }

    /// <summary>Notes.</summary>
    public string? Comment { get; set; }

    /// <summary><see cref="SettingItem.Id"/> of the containing class folder, or null for the profile root.</summary>
    public string? ParentId { get; set; }

    /// <summary>The original pkg row, if imported from a package.</summary>
    public CmudRow? PackageRow { get; set; }

    /// <summary>Creates a deep copy.</summary>
    public LocationObject Clone()
    {
        var c = (LocationObject)MemberwiseClone();
        c.PackageRow = PackageRow?.Clone();
        return c;
    }
}

/// <summary>
/// A setting that the Core model cannot represent (menu item, tab-completion word, function, unknown kind...).
/// Its pkg row is kept verbatim so it can be written back to cMUD.
/// </summary>
public sealed class PreservedSetting
{
    /// <summary>The setting kind.</summary>
    public CmudKind Kind { get; set; }

    /// <summary>The raw pkg row (for text/XML imports a row is synthesized with the fields that are known).</summary>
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
/// Everything imported from cMUD that the Core <see cref="Profile"/> cannot hold: per-setting extras, package metadata,
/// the <c>config</c> and <c>views</c> tables, directions, map locations and unsupported settings.
/// Attach it to a profile with <see cref="CmudProfileDataExtensions.GetCmudData"/>; the native <c>ProfileStore</c>
/// persists it and <c>CmudPackageWriter</c> uses it for lossless export.
/// </summary>
public sealed class CmudProfileData
{
    /// <summary>Per-setting extras keyed by <see cref="SettingItem.Id"/> (the profile root's id holds the primary window).</summary>
    public Dictionary<string, SettingExtras> Items { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Package metadata (<c>desc</c> table), if the source was a package.</summary>
    public CmudPackageInfo? Package { get; set; }

    /// <summary>The <c>config</c> table (per-window preferences), verbatim.</summary>
    public List<CmudConfigEntry> Config { get; set; } = new();

    /// <summary>The <c>views</c> table, verbatim.</summary>
    public List<CmudViewRow> Views { get; set; } = new();

    /// <summary>Speedwalk/mapper directions.</summary>
    public List<DirectionDefinition> Directions { get; set; } = new();

    /// <summary>Map location objects.</summary>
    public List<LocationObject> Locations { get; set; } = new();

    /// <summary>Settings with no Core equivalent, preserved verbatim.</summary>
    public List<PreservedSetting> Unsupported { get; set; } = new();

    /// <summary>True when nothing is stored.</summary>
    public bool IsEmpty =>
        Items.Values.All(e => e.IsEmpty) && Package is null && Config.Count == 0 && Views.Count == 0 &&
        Directions.Count == 0 && Locations.Count == 0 && Unsupported.Count == 0;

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

    /// <summary>
    /// Directions whose own flag and containing classes are enabled, in priority order: what the mapper and speedwalker
    /// should use.
    /// </summary>
    public IEnumerable<DirectionDefinition> ActiveDirections(Profile profile)
    {
        var folders = profile.Root.Descendants().OfType<ClassFolder>().ToDictionary(f => f.Id, StringComparer.Ordinal);
        return Directions
            .Where(d => d.Enabled && (d.ParentId is null || d.ParentId == profile.Root.Id ||
                                      (folders.TryGetValue(d.ParentId, out var f) && f.IsEffectivelyEnabled)))
            .OrderBy(d => d.Priority);
    }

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
        Directions = Directions.Select(d => d.Clone()).ToList(),
        Locations = Locations.Select(l => l.Clone()).ToList(),
        Unsupported = Unsupported.Select(u => u.Clone()).ToList(),
    };
}

/// <summary>Attaches <see cref="CmudProfileData"/> to a <see cref="Profile"/> instance without changing the Core model.</summary>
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
