namespace AzMud.Import.Package;

/// <summary>Options for <see cref="CmudPackageReader"/>.</summary>
public sealed class CmudImportOptions
{
    /// <summary>Default options.</summary>
    public static CmudImportOptions Default { get; } = new();

    /// <summary>
    /// When true (default), the settings of the package's primary window (the first top-level window, normally the session
    /// window) are placed directly in <c>Profile.Root</c>. Other top-level objects (modules, child windows, the map object)
    /// always become class folders with their <c>ClassFolder.ObjectType</c> (window, module or map). When false, every top-level object becomes a folder.
    /// </summary>
    public bool FlattenPrimaryWindow { get; init; } = true;

    /// <summary>When true (default), CRLF in scripts is converted to LF. The writer converts back to CRLF.</summary>
    public bool NormalizeLineEndings { get; init; } = true;

    /// <summary>
    /// Text script exports only (<see cref="SettingsFormat.ZScriptText"/>): the file was written by zMUD, so zMUD syntax
    /// is converted to cMUD's (Auto Append on aliases, <c>atconnect</c> aliases to <c>onConnect</c> events, <c>|</c>/<c>&amp;</c>
    /// operators, class specifiers, <c>[expr]</c>/<c>&lt;@var&gt;</c>, <c>#FUNC</c>...) and a
    /// <see cref="SettingsImportResult.CompatibilityReport"/> lists the conversions and what may behave differently.
    /// Off by default: plain cMUD text is read unchanged.
    /// </summary>
    public bool ZMudSource { get; init; }
}

/// <summary>Options for <see cref="CmudPackageWriter"/>.</summary>
public sealed class CmudExportOptions
{
    /// <summary>Default options.</summary>
    public static CmudExportOptions Default { get; } = new();

    /// <summary>When true (default), LF in scripts is written as CRLF, as cMUD does.</summary>
    public bool CrLfScripts { get; init; } = true;

    /// <summary>When true (default), a non-empty <c>Profile.Host</c> is written into the primary window's <c>&lt;host&gt;/&lt;Port&gt;</c> options.</summary>
    public bool WriteHostToWindow { get; init; } = true;

    /// <summary><c>minvers</c>/<c>maxvers</c> written for packages that have no metadata (cMUD 3.x: 300..399).</summary>
    public (int Min, int Max) DefaultVersionRange { get; init; } = (300, 399);
}
