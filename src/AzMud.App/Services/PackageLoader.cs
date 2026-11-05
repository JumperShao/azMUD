using AzMud.Core.Model;
using AzMud.Import;

namespace AzMud.App.Services;

/// <summary>
/// Extra cMUD packages a profile uses (cMUD's package list, #LOAD/#UNLOAD, %packages): each <c>.pkg</c> (or XML/text
/// export) is read with AzMud.Import and added to the session as a module class named after the package. The list
/// is kept in the profile (<see cref="OptionKey"/>), so the packages are loaded whenever the session opens.
/// </summary>
/// <remarks>
/// <para>An entry of the list is either a <b>library package name</b> (<c>combat</c>: the package in
/// <c>~/.azMUD/packages/combat/</c>, see <see cref="PackageLibrary"/> and <see cref="IsLibraryReference"/>) or a
/// <b>file</b>: absolute, or relative to the session folder (the profile store keeps files inside the session folder
/// relative, so the folder can be moved).</para>
/// <para>A loaded package is not part of the profile: its module is <see cref="SettingItem.Transient"/>, so it is not
/// written to the profile file. The package editor's Save writes an edited package back to its file
/// (<see cref="PackageExport.SaveModule"/>, which backs the file up first); changes made by scripts are not saved to it.</para>
/// </remarks>
public static class PackageLoader
{
    /// <summary><see cref="Profile.Options"/> key: the package entries, separated by <c>|</c>.</summary>
    public const string OptionKey = "azmud.packages";

    /// <summary>The extension that marks a module loaded from a package (its value is the file).</summary>
    public const string PackageExtension = AzMud.ZScript.ZScriptEngine.CmudBugs.PackageFileExtension;

    /// <summary>
    /// Set on a loaded package's module when that module is the file's own single module or window (a cMUD export is
    /// <c>&lt;cmud&gt;&lt;module name="Spellup"&gt;…</c>): the module is the package, not wrapped in another one, so its
    /// class paths (<c>Spellup|Triggers</c>) stay what the package's scripts use. Exports write it back as that module.
    /// </summary>
    public const string OwnModuleExtension = "azmud.package.ownmodule";

    private static readonly string[] FileExtensions = [".pkg", ".xml", ".txt", ".json", ".zsc", ".cmd", ".set", ".mud", ".cmud", ".zmud"];

    /// <summary>The package entries of the profile's list (library names and files).</summary>
    public static IReadOnlyList<string> GetPaths(Profile profile) =>
        profile.Options.TryGetValue(OptionKey, out var v) ? v.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];

    public static void SetPaths(Profile profile, IEnumerable<string> paths)
    {
        var list = paths.Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count == 0) profile.Options.Remove(OptionKey);
        else profile.Options[OptionKey] = string.Join('|', list);
    }

    /// <summary>
    /// True when a package entry names a library package rather than a file: no folder separators and no package
    /// file extension (<c>combat</c>, not <c>combat.pkg</c> or <c>packages/combat</c>).
    /// </summary>
    public static bool IsLibraryReference(string entry) =>
        entry.Length > 0 && !Path.IsPathRooted(entry) && entry.IndexOfAny(['/', '\\']) < 0 &&
        !FileExtensions.Contains(Path.GetExtension(entry), StringComparer.OrdinalIgnoreCase);

    /// <summary>The library packages the profile uses (by name).</summary>
    public static IReadOnlyList<string> GetLibraryPackages(Profile profile) => GetPaths(profile).Where(IsLibraryReference).ToList();

    /// <summary>Adds library package <paramref name="name"/> to the profile's list (loaded when the session opens).</summary>
    public static void AddLibraryPackage(Profile profile, string name) => SetPaths(profile, [.. GetPaths(profile), name.Trim()]);

    /// <summary>Takes library package <paramref name="name"/> off the profile's list. False if it was not on it.</summary>
    public static bool RemoveLibraryPackage(Profile profile, string name)
    {
        var paths = GetPaths(profile);
        var kept = paths.Where(p => !(IsLibraryReference(p) && string.Equals(p, name.Trim(), StringComparison.OrdinalIgnoreCase))).ToList();
        SetPaths(profile, kept);
        return kept.Count != paths.Count;
    }

    /// <summary>The package modules loaded in the profile.</summary>
    public static IEnumerable<ClassFolder> Loaded(Profile profile) =>
        profile.Root.Children.OfType<ClassFolder>().Where(c => c.GetExtension(PackageExtension) is not null);

    /// <summary>The name a package entry is loaded under (a library package's name, else the file name without the extension).</summary>
    public static string NameOf(string path) =>
        IsLibraryReference(path) ? path.Trim()
        : path.EndsWith(AzMud.Import.Native.ProfileStore.Extension, StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileName(path)[..^AzMud.Import.Native.ProfileStore.Extension.Length]
            : Path.GetFileNameWithoutExtension(path);

    /// <summary>
    /// The file a package entry refers to: a library package's file (null if the library has no such package), an
    /// absolute path, or a path relative to <paramref name="sessionDirectory"/> (the current directory without one).
    /// </summary>
    public static string? Resolve(string entry, string? sessionDirectory = null, PackageLibrary? library = null)
    {
        if (IsLibraryReference(entry)) return (library ?? PackageLibrary.Default).Find(entry)?.File;
        return Path.IsPathRooted(entry) ? Path.GetFullPath(entry)
            : Path.GetFullPath(Path.Combine(sessionDirectory ?? Environment.CurrentDirectory, entry));
    }

    /// <summary>
    /// Loads a package into <paramref name="profile"/> as a module (replacing the module of the same file). The entry is
    /// a library package name or a file (see <see cref="Resolve"/>). Returns the module.
    /// </summary>
    /// <exception cref="SettingsImportException">The file is not a readable package, or the library has no such package.</exception>
    public static ClassFolder Load(Profile profile, string path, string? sessionDirectory = null, PackageLibrary? library = null)
    {
        var full = Resolve(path, sessionDirectory, library)
                   ?? throw new SettingsImportException($"There is no package called \"{path}\" in the package library.", path);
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
        ClassFolder module;
        if (result.Profile.Root.Children is [ClassFolder { ObjectType: ClassObjectType.Module or ClassObjectType.Window } own])
        {
            // The file is one module (or window): that is the package. Wrapping it again would nest it twice.
            result.Profile.Root.Remove(own);
            module = own;
            module.Transient = true;
            module.SetExtension(OwnModuleExtension, "1");
        }
        else
        {
            module = new ClassFolder
            {
                Name = IsLibraryReference(path) ? path.Trim() : NameOf(full),
                ObjectType = ClassObjectType.Module,
                Transient = true,
            };
            foreach (var item in result.Profile.Root.Children.ToList()) module.Add(item);
        }
        module.SetExtension(PackageExtension, full);
        PackageCompat.OnLoad(module, result.Profile, profile, full);
        PackageExport.RememberSource(module, result.Profile); // its cMUD rows and metadata, for exports
        profile.Root.Add(module);
        return module;
    }

    /// <summary>
    /// The profile's package list in the order its packages are loaded in the session now (after they were reordered):
    /// each loaded module's entry in module order, then the entries that are not loaded (a missing file), where they were.
    /// </summary>
    public static IReadOnlyList<string> OrderPaths(Profile profile, string? sessionDirectory = null, PackageLibrary? library = null)
    {
        var paths = GetPaths(profile).ToList();
        var ordered = new List<string>();
        sessionDirectory ??= AppPaths.SessionDirectory(profile);
        foreach (var module in Loaded(profile))
        {
            var file = module.GetExtension(PackageExtension);
            var entry = paths.FirstOrDefault(p => IsLibraryReference(p)
                ? string.Equals(p, module.Name, StringComparison.OrdinalIgnoreCase)
                : string.Equals(SafeResolve(p, sessionDirectory, library), file, StringComparison.OrdinalIgnoreCase)
                  || string.Equals(NameOf(p), module.Name, StringComparison.OrdinalIgnoreCase));
            if (entry is null) continue;
            paths.Remove(entry);
            ordered.Add(entry);
        }
        ordered.AddRange(paths);
        return ordered;
    }

    private static string? SafeResolve(string entry, string? sessionDirectory, PackageLibrary? library)
    {
        try { return Resolve(entry, sessionDirectory, library); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    /// <summary>
    /// After Save Package As: the profile's package list names <paramref name="newFile"/> where it named the package
    /// (its library name, or <paramref name="oldFile"/>), relative to the session folder when it is inside it. Added when
    /// the package was not on the list.
    /// </summary>
    public static void ReplaceEntry(Profile profile, ClassFolder module, string? oldFile, string newFile, string? sessionDirectory = null, PackageLibrary? library = null)
    {
        var entry = sessionDirectory is not null && AppPaths.IsInside(newFile, sessionDirectory)
            ? Path.GetRelativePath(sessionDirectory, newFile)
            : newFile;
        var paths = GetPaths(profile).ToList();
        var at = paths.FindIndex(p => IsLibraryReference(p)
            ? string.Equals(p, module.Name, StringComparison.OrdinalIgnoreCase) && (oldFile is null || AppPaths.IsInside(oldFile, (library ?? PackageLibrary.Default).Directory))
            : string.Equals(SafeResolve(p, sessionDirectory, library), oldFile, AppPaths.PathComparison));
        if (at >= 0) paths[at] = entry;
        else paths.Add(entry);
        SetPaths(profile, paths);
    }

    /// <summary>Removes the loaded package called <paramref name="name"/> (or loaded from that file). False if none is.</summary>
    public static bool Unload(Profile profile, string name)
    {
        var match = Loaded(profile).FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)
                                                        || string.Equals(c.GetExtension(PackageExtension), name, StringComparison.OrdinalIgnoreCase)
                                                        || string.Equals(Path.GetFileNameWithoutExtension(c.GetExtension(PackageExtension)!), NameOf(name), StringComparison.OrdinalIgnoreCase));
        if (match is null) return false;
        profile.Root.Remove(match);
        return true;
    }

    /// <summary>Loads every package of the profile's list; returns the problems (one line per entry that failed).</summary>
    public static IReadOnlyList<string> LoadAll(Profile profile, string? sessionDirectory = null, PackageLibrary? library = null)
    {
        var problems = new List<string>();
        foreach (var path in GetPaths(profile))
        {
            try { Load(profile, path, sessionDirectory, library); }
            catch (SettingsImportException ex) { problems.Add($"Package {Path.GetFileName(path)} not loaded: {ex.Message}"); }
        }
        return problems;
    }
}
