using AMud.Core.Model;
using AMud.Import.Cmud;

namespace AMud.Import;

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
    /// <summary>aMUD native JSON profile.</summary>
    NativeJson,
    /// <summary>A cMUD session directory (<c>&lt;mud&gt;.pkg</c>, <c>.ini</c>, <c>.dbm</c>...).</summary>
    CmudSessionFolder,
    /// <summary>A cMUD mapper preferences file (<c>.ini</c>).</summary>
    CmudIni,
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

    /// <summary>cMUD data that Core cannot represent: per-setting extras, config, directions, unsupported items...</summary>
    public CmudProfileData Data { get; }

    /// <summary>Non-fatal problems, in the order found.</summary>
    public IReadOnlyList<ImportWarning> Warnings { get; }

    /// <summary>Speedwalk/mapper directions (kind 8 / #DIR).</summary>
    public IReadOnlyList<DirectionDefinition> Directions => Data.Directions;

    /// <summary>Map location objects (kind 14).</summary>
    public IReadOnlyList<LocationObject> Locations => Data.Locations;

    /// <summary>Settings with no Core equivalent, preserved verbatim.</summary>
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
