using AMud.Core.Model;
using AMud.Import;
using AMud.Import.Cmud;

namespace AMud.App.Services;

/// <summary>Imports cMUD packages, XML/text exports and session folders into an existing profile.</summary>
public sealed class CmudImportService : IImportService
{
    public bool CanImportSettings => true;

    public bool CanImportMaps => true;

    public Task<string> ImportSettingsAsync(string path, Profile target) => Task.Run(() =>
    {
        SettingsImportResult result;
        try
        {
            result = SettingsImporter.Import(path);
        }
        catch (Exception ex) when (ex is SettingsImportException or IOException or UnauthorizedAccessException)
        {
            return $"Import failed: {ex.Message}";
        }

        var count = Merge(result, target);
        var warnings = result.WarningsAtLeast(ImportWarningSeverity.Warning).Count();
        return $"Imported {count} settings from {Path.GetFileName(path)}" + (warnings > 0 ? $" ({warnings} warnings)" : "");
    });

    public Task<string> ImportMapAsync(string path, Profile target)
    {
        target.MapFile = Path.GetFullPath(path);
        return Task.FromResult($"Map {Path.GetFileName(path)} attached to {target.Name}.");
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
