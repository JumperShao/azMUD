using AzMud.Core.Model;
using AzMud.Import.Cmud;

namespace AzMud.Import;

/// <summary>Formats that <see cref="SettingsImporter"/> recognises.</summary>
public enum SettingsFormat
{
    /// <summary>Not recognised.</summary>
    Unknown,
    /// <summary>cMUD 3.x package (<c>.pkg</c>, SQLite 3).</summary>
    CmudPackage,
    /// <summary>cMUD 1.x/2.x package (SQLite 2): recognised but not importable.</summary>
    LegacyCmudPackage,
    /// <summary>cMUD XML export / clipboard format (<c>&lt;cmud&gt;</c>).</summary>
    CmudXml,
    /// <summary>zMUD/cMUD text script export (<c>#ALIAS</c>, <c>#TRIGGER</c>... lines).</summary>
    ZScriptText,
    /// <summary>azMUD native JSON profile.</summary>
    NativeJson,
    /// <summary>A cMUD session directory (<c>&lt;mud&gt;.pkg</c>, <c>.ini</c>, <c>.dbm</c>...).</summary>
    CmudSessionFolder,
    /// <summary>A cMUD mapper preferences file (<c>.ini</c>).</summary>
    CmudIni,
    /// <summary>A zMUD binary settings file (<c>*.MUD</c>), converted as cMUD converts one (docs/formats/zmud-mud-file.md).</summary>
    ZMudSettings,
}

/// <summary>The outcome of an import: the profile, the cMUD data Core cannot hold, and any warnings.</summary>
public class SettingsImportResult
{
    /// <summary>Creates a result.</summary>
    public SettingsImportResult(SettingsFormat format, string? sourcePath, Profile profile, CmudProfileData data,
        IReadOnlyList<ImportWarning> warnings)
    {
        Format = format;
        SourcePath = sourcePath;
        Profile = profile;
        Data = data;
        Warnings = warnings;
        profile.SetCmudData(data);
    }

    /// <summary>The detected source format.</summary>
    public SettingsFormat Format { get; }

    /// <summary>The imported file or directory.</summary>
    public string? SourcePath { get; }

    /// <summary>The imported profile. <see cref="Data"/> is attached to it (see <see cref="CmudProfileDataExtensions.GetCmudData"/>).</summary>
    public Profile Profile { get; }

    /// <summary>The settings tree (same as <c>Profile.Root</c>).</summary>
    public ClassFolder Root => Profile.Root;

    /// <summary>cMUD data kept for lossless export: original package rows, config, views, unknown kinds.</summary>
    public CmudProfileData Data { get; }

    /// <summary>Non-fatal problems, in the order found.</summary>
    public IReadOnlyList<ImportWarning> Warnings { get; }

    /// <summary>
    /// The Compatibility Report of a zMUD-source import (<see cref="Package.CmudImportOptions.ZMudSource"/>): what was
    /// converted and what may behave differently (also in <see cref="Warnings"/>). Null for other imports.
    /// </summary>
    public CompatibilityReport? CompatibilityReport { get; init; }

    /// <summary>Speedwalk/mapper directions (kind 8 / #DIR): the <see cref="DirectionSetting"/>s of the profile, in tree order.</summary>
    public IReadOnlyList<DirectionSetting> Directions => Profile.All<DirectionSetting>().ToList();

    /// <summary>Map location markers (kind 14): the <see cref="LocationSetting"/>s of the profile, in tree order.</summary>
    public IReadOnlyList<LocationSetting> Locations => Profile.All<LocationSetting>().ToList();

    /// <summary>Settings of unknown kinds, preserved verbatim.</summary>
    public IReadOnlyList<PreservedSetting> Unsupported => Data.Unsupported;

    /// <summary>Package metadata, if the source had any.</summary>
    public CmudPackageInfo? Metadata => Data.Package;

    /// <summary>Warnings at or above <paramref name="severity"/>.</summary>
    public IEnumerable<ImportWarning> WarningsAtLeast(ImportWarningSeverity severity) => Warnings.Where(w => w.Severity >= severity);
}

/// <summary>Result of reading a cMUD <c>.pkg</c> file.</summary>
public sealed class PackageImportResult : SettingsImportResult
{
    /// <summary>Creates a result.</summary>
    public PackageImportResult(string? sourcePath, Profile profile, CmudProfileData data, IReadOnlyList<ImportWarning> warnings,
        IReadOnlyDictionary<int, int> rowCountsByKind)
        : base(SettingsFormat.CmudPackage, sourcePath, profile, data, warnings) => RowCountsByKind = rowCountsByKind;

    /// <summary>Number of <c>settings</c> rows per <c>kind</c> code in the source file.</summary>
    public IReadOnlyDictionary<int, int> RowCountsByKind { get; }

    /// <summary>Total number of <c>settings</c> rows.</summary>
    public int RowCount => RowCountsByKind.Values.Sum();
}
