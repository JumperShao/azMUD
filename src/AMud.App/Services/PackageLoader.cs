using AMud.Core.Model;
using AMud.Import;

namespace AMud.App.Services;

/// <summary>
/// Extra cMUD packages a profile uses (cMUD's package list, #LOAD/#UNLOAD, %packages): each <c>.pkg</c> (or XML/text
/// export) is read with AMud.Import and added to the session as a module class named after the package. The list
/// of files is kept in the profile (<see cref="OptionKey"/>), so the packages are loaded whenever the session opens.
/// </summary>
/// <remarks>
/// A loaded package is not part of the profile: its module is <see cref="SettingItem.Transient"/>, so it is not written
/// to the profile file, and edits made to it in the session are not saved back to the package file.
/// </remarks>
public static class PackageLoader
{
    /// <summary><see cref="Profile.Options"/> key: the package files, separated by <c>|</c>.</summary>
    public const string OptionKey = "amud.packages";

    /// <summary>The extension that marks a module loaded from a package (its value is the file).</summary>
    public const string PackageExtension = "amud.package";

    /// <summary>The package files the profile loads.</summary>
    public static IReadOnlyList<string> GetPaths(Profile profile) =>
        profile.Options.TryGetValue(OptionKey, out var v) ? v.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];

    public static void SetPaths(Profile profile, IEnumerable<string> paths)
    {
        var list = paths.Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count == 0) profile.Options.Remove(OptionKey);
        else profile.Options[OptionKey] = string.Join('|', list);
    }

    /// <summary>The package modules loaded in the profile.</summary>
    public static IEnumerable<ClassFolder> Loaded(Profile profile) =>
        profile.Root.Children.OfType<ClassFolder>().Where(c => c.GetExtension(PackageExtension) is not null);

    /// <summary>The name a package file is loaded under (its file name without the extension).</summary>
    public static string NameOf(string path) => Path.GetFileNameWithoutExtension(path);

    /// <summary>
    /// Loads a package file into <paramref name="profile"/> as a module (replacing the module of the same file). Returns
    /// the module.
    /// </summary>
    /// <exception cref="SettingsImportException">The file is not a readable package.</exception>
    public static ClassFolder Load(Profile profile, string path)
    {
        var full = Path.GetFullPath(path);
        SettingsImportResult result;
        try
        {
            result = SettingsImporter.Import(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SettingsImportException(ex.Message, full);
        }
        foreach (var old in Loaded(profile).Where(c => string.Equals(c.GetExtension(PackageExtension), full, StringComparison.OrdinalIgnoreCase)).ToList())
            profile.Root.Remove(old);
        var module = new ClassFolder
        {
            Name = NameOf(full),
            ObjectType = ClassObjectType.Module,
            Transient = true,
        };
        module.SetExtension(PackageExtension, full);
        foreach (var item in result.Profile.Root.Children.ToList()) module.Add(item);
        profile.Root.Add(module);
        return module;
    }

    /// <summary>Removes the loaded package called <paramref name="name"/> (or loaded from that file). False if none is.</summary>
    public static bool Unload(Profile profile, string name)
    {
        var match = Loaded(profile).FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)
                                                        || string.Equals(c.GetExtension(PackageExtension), name, StringComparison.OrdinalIgnoreCase)
                                                        || string.Equals(NameOf(c.GetExtension(PackageExtension)!), NameOf(name), StringComparison.OrdinalIgnoreCase));
        if (match is null) return false;
        profile.Root.Remove(match);
        return true;
    }

    /// <summary>Loads every package of the profile's list; returns the problems (one line per file that failed).</summary>
    public static IReadOnlyList<string> LoadAll(Profile profile)
    {
        var problems = new List<string>();
        foreach (var path in GetPaths(profile))
        {
            try { Load(profile, path); }
            catch (SettingsImportException ex) { problems.Add($"Package {Path.GetFileName(path)} not loaded: {ex.Message}"); }
        }
        return problems;
    }
}
