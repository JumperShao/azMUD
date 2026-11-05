using AzMud.Core.Model;
using AzMud.Import;
using AzMud.Import.Cmud;

namespace AzMud.App.Services;

/// <summary>
/// Imports cMUD packages, XML/text exports and session folders into an existing profile, maps into its session folder,
/// and packages into the shared <see cref="PackageLibrary"/>.
/// </summary>
/// <remarks>
/// A map that comes with an import (a session folder's <c>.dbm</c>, or Import Map) is copied into the session folder
/// by default, and the profile points at the copy, so azMUD never writes to the original cMUD file. Import Map can use
/// the original in place instead (<see cref="ImportMapAsync(string, Profile, bool)"/>). The session picture
/// (<c>cmud.icon</c>) is copied too; cMUD's session and map <c>.ini</c> preferences are kept in the profile's options
/// (and the map's <c>.ini</c> is copied beside the map copy).
/// </remarks>
public sealed class CmudImportService(Func<Profile, string>? sessionFolder = null, PackageLibrary? library = null) : IImportService
{
    private readonly Func<Profile, string> _sessionFolder = sessionFolder ?? (p => SessionFolders.For(p));

    /// <summary>The package library that <see cref="ImportLibraryPackageAsync"/> imports into.</summary>
    public PackageLibrary Library { get; } = library ?? PackageLibrary.Default;

    public bool CanImportSettings => true;

    public bool CanImportMaps => true;

    public async Task<string> ImportSettingsAsync(string path, Profile target) => (await ImportSettingsAsync(path, target, zmudSource: false)).Summary;

    /// <summary>A zScript text export that looks like zMUD's (see <see cref="AzMud.Import.Text.ZMudSourceDetector"/>).</summary>
    public AzMud.Import.Text.ZMudSourceDetection? DetectZMudSource(string path) => AzMud.Import.Text.ZMudSourceDetector.DetectFile(path);

    public Task<SettingsImportOutcome> ImportSettingsAsync(string path, Profile target, bool zmudSource) => Task.Run(() =>
    {
        SettingsImportResult result;
        try
        {
            result = SettingsImporter.Import(path, zmudSource ? new AzMud.Import.Package.CmudImportOptions { ZMudSource = true } : null);
        }
        catch (Exception ex) when (ex is SettingsImportException or IOException or UnauthorizedAccessException)
        {
            return new SettingsImportOutcome($"Import failed: {ex.Message}", null);
        }

        var hadMap = target.MapFile is { Length: > 0 };
        var count = Merge(result, target);
        var warnings = result.WarningsAtLeast(ImportWarningSeverity.Warning).Count();
        var summary = $"Imported {count} settings from {Path.GetFileName(path)}" + (warnings > 0 ? $" ({warnings} warnings)" : "");
        var folder = _sessionFolder(target);
        if (!hadMap && target.MapFile is { Length: > 0 } map && Path.IsPathRooted(map) && File.Exists(map) && !AppPaths.IsInside(map, folder))
        {
            try
            {
                target.MapFile = AzMud.App.Mapping.SessionMaps.CopyIntoSession(map, folder);
                summary += $"; the map {Path.GetFileName(map)} was copied into the session folder (the original is not changed; " +
                           "use Tools › Map › Open Map to use the original instead)";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                summary += $"; the map {Path.GetFileName(map)} could not be copied ({ex.Message}) and is used in place";
            }
        }
        CopyIcon(target, folder);
        if (result.CompatibilityReport is { IsEmpty: false } report)
            summary += $"; converted from zMUD ({report.Converted.Count()} conversions, {report.Warnings.Count()} to check)";
        return new SettingsImportOutcome(summary + ".", result.CompatibilityReport);
    });

    /// <summary>Import Map: copies the map into the session folder (the default) and points the profile at the copy.</summary>
    public Task<string> ImportMapAsync(string path, Profile target) => ImportMapAsync(path, target, inPlace: false);

    /// <summary>
    /// Import Map: copies the map into the session folder and points the profile at the copy, or with
    /// <paramref name="inPlace"/> uses the original file (the profile keeps its absolute path).
    /// </summary>
    public Task<string> ImportMapAsync(string path, Profile target, bool inPlace) => Task.Run(() =>
    {
        var full = Path.GetFullPath(path);
        var folder = _sessionFolder(target);
        if (inPlace || AppPaths.IsInside(full, folder))
        {
            target.MapFile = full;
            return $"Map {Path.GetFileName(full)} attached to {target.Name} (the original file is used in place).";
        }
        try
        {
            target.MapFile = AzMud.App.Mapping.SessionMaps.CopyIntoSession(full, folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Map import failed: could not copy {Path.GetFileName(full)} into the session folder: {ex.Message}";
        }
        return $"Map {Path.GetFileName(full)} copied into {target.Name}'s session folder ({target.MapFile}); the original is not changed.";
    });

    /// <summary>
    /// Copies a package into the shared library (<c>~/.azMUD/packages/&lt;name&gt;/</c>) and adds it to
    /// <paramref name="target"/>'s package list by name, so it is loaded when the session opens.
    /// </summary>
    public Task<string> ImportLibraryPackageAsync(string path, Profile target) => Task.Run(() =>
    {
        try
        {
            var package = Library.Import(path);
            PackageLoader.AddLibraryPackage(target, package.Name);
            return $"Package {package.Name} added to the package library ({package.Directory}) and to {target.Name}.";
        }
        catch (Exception ex) when (ex is SettingsImportException or IOException or UnauthorizedAccessException)
        {
            return $"Package import failed: {ex.Message}";
        }
    });

    /// <summary>The session picture from a cMUD session folder, copied into the session folder.</summary>
    private static void CopyIcon(Profile target, string folder)
    {
        if (!target.Options.TryGetValue("cmud.icon", out var icon) || !Path.IsPathRooted(icon) || !File.Exists(icon) || AppPaths.IsInside(icon, folder)) return;
        try
        {
            Directory.CreateDirectory(folder);
            var copy = Path.Combine(folder, Path.GetFileName(icon));
            if (!File.Exists(copy)) File.Copy(icon, copy);
            target.Options["cmud.icon"] = copy;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"azMUD: could not copy the session picture {icon}: {ex.Message}");
        }
    }

    /// <summary>Moves the imported settings and cMUD data into <paramref name="target"/>; returns the number of settings added.</summary>
    internal static int Merge(SettingsImportResult result, Profile target)
    {
        var source = result.Profile;
        var added = source.Root.Descendants().Count();
        foreach (var item in source.Root.Children.ToList()) target.Root.Add(item);

        // Connection details from session folders / .ini files fill in blanks only.
        if (string.IsNullOrEmpty(target.Host) && !string.IsNullOrEmpty(source.Host))
        {
            target.Host = source.Host;
            target.Port = source.Port;
        }
        target.MapFile ??= source.MapFile;
        target.Character ??= source.Character;
        target.Password ??= source.Password;
        target.SessionIcon ??= source.SessionIcon;
        if (target.ColorCodes.IsDefault) target.ColorCodes = source.ColorCodes;
        foreach (var (key, value) in source.Options) target.Options.TryAdd(key, value);

        // The imported package's primary window (the source root) describes the target's root.
        if (target.Root.ObjectType == ClassObjectType.Class && source.Root.ObjectType != ClassObjectType.Class)
        {
            target.Root.ObjectType = source.Root.ObjectType;
            target.Root.Guid ??= source.Root.Guid;
            if (target.Root.OnEnableScript.Length == 0) target.Root.OnEnableScript = source.Root.OnEnableScript;
        }

        var data = result.Data;
        if (target.TryGetCmudData() is not { } existing)
        {
            if (data.Items.Remove(source.Root.Id, out var rootExtras)) data.Items[target.Root.Id] = rootExtras;
            target.SetCmudData(data);
            return added;
        }

        foreach (var (id, extras) in data.Items)
            existing.Items.TryAdd(id == source.Root.Id ? target.Root.Id : id, extras);
        existing.Package ??= data.Package;
        if (existing.Config.Count == 0) existing.Config.AddRange(data.Config);
        if (existing.Views.Count == 0) existing.Views.AddRange(data.Views);
        existing.Unsupported.AddRange(data.Unsupported);
        return added;
    }
}
