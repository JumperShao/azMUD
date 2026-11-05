namespace AzMud.Import;

/// <summary>How serious an <see cref="ImportWarning"/> is.</summary>
public enum ImportWarningSeverity
{
    /// <summary>Informational: the data was imported, but part of it relies on an inferred or unverified encoding.</summary>
    Info,

    /// <summary>Something could not be represented exactly. The raw data is preserved, but behaviour may differ.</summary>
    Warning,

    /// <summary>Something was skipped or could not be read.</summary>
    Error,
}

/// <summary>Stable machine-readable codes for <see cref="ImportWarning"/>.</summary>
public static class ImportWarningCodes
{
    /// <summary>A <c>settings.kind</c> value that the importer does not know. The row is preserved verbatim.</summary>
    public const string UnknownKind = "unknown-kind";

    /// <summary>A known kind with no Core model equivalent (menu item, tab word, function...). The row is preserved verbatim.</summary>
    public const string UnsupportedKind = "unsupported-kind";

    /// <summary>An option bit whose meaning is not verified. The raw value is preserved.</summary>
    public const string UnverifiedBits = "unverified-bits";

    /// <summary>A sub-type code (trigger type, variable type, ...) that is outside the known enum.</summary>
    public const string UnknownSubkind = "unknown-subkind";

    /// <summary>The <c>valkind</c> (probably script language) column holds an unknown value.</summary>
    public const string UnknownLanguage = "unknown-language";

    /// <summary>The <c>options</c> XML fragment could not be parsed. It is preserved verbatim.</summary>
    public const string InvalidOptionsXml = "invalid-options-xml";

    /// <summary>A row references a parent that does not exist or cannot contain settings.</summary>
    public const string OrphanRow = "orphan-row";

    /// <summary>A multi-state trigger was read or written. The pkg encoding of trigger states is unverified.</summary>
    public const string UnverifiedMultiState = "unverified-multistate";

    /// <summary>A property that cannot be encoded in the target format.</summary>
    public const string NotRepresentable = "not-representable";

    /// <summary>A command or element in a text/XML script that is not a setting definition and was skipped.</summary>
    public const string Skipped = "skipped";

    /// <summary>Malformed input (unbalanced braces, bad XML, ...).</summary>
    public const string Syntax = "syntax";

    /// <summary>Session connection details (host/port) could not be found.</summary>
    public const string MissingConnection = "missing-connection";

    /// <summary>zMUD-source import: a zMUD construct was converted to cMUD syntax (see <see cref="CompatibilityReport"/>).</summary>
    public const string ZMudConverted = "zmud-converted";

    /// <summary>zMUD-source import: a construct that may behave differently in cMUD (see <see cref="CompatibilityReport"/>).</summary>
    public const string ZMudCompatibility = "zmud-compat";

    /// <summary>zMUD-source import: a note about a zMUD feature that cMUD handles differently (see <see cref="CompatibilityReport"/>).</summary>
    public const string ZMudNote = "zmud-note";
}

/// <summary>A non-fatal problem found while importing or exporting settings.</summary>
/// <param name="Severity">How serious the problem is.</param>
/// <param name="Code">A stable code from <see cref="ImportWarningCodes"/>.</param>
/// <param name="Message">Human-readable description.</param>
/// <param name="Location">Where the problem is, e.g. <c>settings.id=12</c>, <c>line 40</c> or an XML path. May be null.</param>
public sealed record ImportWarning(ImportWarningSeverity Severity, string Code, string Message, string? Location = null)
{
    /// <inheritdoc />
    public override string ToString() =>
        Location is null ? $"{Severity} [{Code}] {Message}" : $"{Severity} [{Code}] {Location}: {Message}";
}

/// <summary>Collects <see cref="ImportWarning"/>s.</summary>
public sealed class ImportWarningList : List<ImportWarning>
{
    internal void Info(string code, string message, string? location = null) =>
        Add(new ImportWarning(ImportWarningSeverity.Info, code, message, location));

    internal void Warn(string code, string message, string? location = null) =>
        Add(new ImportWarning(ImportWarningSeverity.Warning, code, message, location));

    internal void Error(string code, string message, string? location = null) =>
        Add(new ImportWarning(ImportWarningSeverity.Error, code, message, location));
}

/// <summary>A fatal import error: the file cannot be imported at all.</summary>
public class SettingsImportException : Exception
{
    /// <summary>Creates the exception.</summary>
    public SettingsImportException(string message, string? path = null, Exception? inner = null)
        : base(message, inner) => SourcePath = path;

    /// <summary>The file or directory that failed to import, if known.</summary>
    public string? SourcePath { get; }
}

/// <summary>
/// The file is a cMUD package written by cMUD 1.x/2.x (before v3.09) in the SQLite 2.x format, which azMUD does not read.
/// </summary>
public sealed class UnsupportedLegacyPackageException : SettingsImportException
{
    /// <summary>The user-facing explanation used for every instance.</summary>
    public const string Explanation =
        "This package was created by an early cMUD beta (SQLite 2 format); open and re-save it in cMUD 3.x, then import it again.";

    /// <summary>Creates the exception.</summary>
    public UnsupportedLegacyPackageException(string path, string header)
        : base($"{Path.GetFileName(path)}: {Explanation}", path) => Header = header;

    /// <summary>The file header that identified the legacy format, e.g. <c>** This file contains an SQLite 2.1 database **</c>.</summary>
    public string Header { get; }
}

/// <summary>The file format could not be recognised, or is recognised but not importable (e.g. a zMUD binary .MUD file).</summary>
public sealed class UnsupportedFormatException : SettingsImportException
{
    /// <summary>Creates the exception.</summary>
    public UnsupportedFormatException(string message, string? path = null) : base(message, path) { }
}
