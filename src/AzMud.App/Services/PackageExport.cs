using System.Runtime.CompilerServices;
using AzMud.Core.Model;
using AzMud.Import.Cmud;
using AzMud.Import.Native;
using AzMud.Import.Package;
using AzMud.Import.Xml;

namespace AzMud.App.Services;

/// <summary>
/// Writing settings out: a loaded package's module back to where it came from (the shared <see cref="PackageLibrary"/>,
/// or its file), exports of a package or class from the package editor, and File › Export Settings (the session and
/// its packages as a cMUD <c>.pkg</c> or cMUD XML).
/// </summary>
/// <remarks>
/// A package read from a file keeps the cMUD data of that file (its original rows, the <c>desc</c> row with its name and
/// version, <c>config</c>, <c>views</c> and rows of unknown kinds; <see cref="CmudProfileData"/>): <see cref="PackageLoader"/>
/// remembers it for the module (<see cref="RememberSource"/>), and every export of the module attaches it again, so a
/// package that is loaded and exported unchanged is written back row for row.
/// </remarks>
public static class PackageExport
{
    private static readonly ConditionalWeakTable<ClassFolder, Profile> Sources = new();

    /// <summary>Remembers the profile a package module was read from (its settings moved into the module).</summary>
    public static void RememberSource(ClassFolder module, Profile source) => Sources.AddOrUpdate(module, source);

    /// <summary>The profile <paramref name="module"/> was read from (its metadata and cMUD data), or null.</summary>
    public static Profile? SourceOf(ClassFolder module) => Sources.TryGetValue(module, out var p) ? p : null;

    /// <summary>A profile holding copies of <paramref name="items"/> at its root.</summary>
    public static Profile ProfileOf(string name, IEnumerable<SettingItem> items)
    {
        var profile = new Profile { Name = name };
        foreach (var item in items)
        {
            var copy = item.Clone(newIds: false);
            copy.Transient = false; // a loaded package's module is transient; its copy is what is written
            profile.Root.Add(copy);
        }
        return profile;
    }

    /// <summary>
    /// A package module as a stand-alone package: its settings at the root and, when it was read from a cMUD file,
    /// that file's name, version, description, window row and other cMUD data.
    /// </summary>
    public static Profile PackageProfile(ClassFolder module)
    {
        var source = SourceOf(module);
        var name = source?.Name is { Length: > 0 } n ? n : module.Name;
        // A package that is its file's own module is written back as that module (see PackageLoader.OwnModuleExtension).
        var profile = IsOwnModule(module) ? ProfileOf(name, [AsModule(module)]) : ProfileOf(name, module.Children);
        PackageCompat.WriteInto(module, profile); // azMUD writes it: an azMUD package from now on (PackageCompat)
        if (source is null) return profile;
        CopyHeader(source, profile);
        profile.Root.Id = source.Root.Id;
        if (source.TryGetCmudData() is { } data)
        {
            var copy = data.Clone();
            copy.Prune(profile);
            profile.SetCmudData(copy);
        }
        return profile;
    }

    /// <summary>
    /// What File › Export Settings writes: the session's own settings (<paramref name="includeSession"/>: every saved
    /// setting that is not a loaded package, with the session's cMUD data) and the chosen <paramref name="packages"/>.
    /// A single package on its own is written as that package (<see cref="PackageProfile"/>); together with the session
    /// or other packages each package becomes a module of the export, in the order given, with its own rows.
    /// </summary>
    public static Profile BuildExport(Profile session, bool includeSession, IReadOnlyList<ClassFolder> packages)
    {
        if (!includeSession && packages.Count == 1) return PackageProfile(packages[0]);

        var profile = new Profile { Name = session.Name };
        CmudProfileData? data = null;
        if (includeSession)
        {
            CopyHeader(session, profile);
            profile.Root.Id = session.Root.Id;
            foreach (var item in session.Root.Children.Where(i => !i.Transient && !IsLoadedPackage(i)))
                profile.Root.Add(item.Clone(newIds: false));
            data = session.TryGetCmudData()?.Clone();
        }
        else if (packages.Count > 0) profile.Name = string.Join(", ", packages.Select(p => p.Name));

        foreach (var module in packages)
        {
            var source = SourceOf(module);
            if (IsOwnModule(module))
            {
                profile.Root.Add(AsModule(module));
                AddPackageData(source, null);
                continue;
            }
            var folder = new ClassFolder();
            if (source is not null)
            {
                // The package's own window row describes the module when the package came from a cMUD file.
                folder.CopyFrom(source.Root);
                folder.Id = source.Root.Id;
            }
            folder.Name = module.Name;
            if (folder.ObjectType == ClassObjectType.Class) folder.ObjectType = ClassObjectType.Module;
            folder.Enabled = module.Enabled;
            folder.Transient = false;
            folder.SetExtension(PackageLoader.PackageExtension, null);
            foreach (var item in module.Children)
            {
                var copy = item.Clone(newIds: false);
                copy.Transient = false;
                folder.Add(copy);
            }
            profile.Root.Add(folder);
            AddPackageData(source, folder.Id);
        }

        void AddPackageData(Profile? source, string? moduleId)
        {
            if (source?.TryGetCmudData() is not { } packageData) return;
            data ??= new CmudProfileData();
            foreach (var (id, extras) in packageData.Items)
                data.Items.TryAdd(id, extras.Clone());
            foreach (var row in packageData.Unsupported)
            {
                var copy = row.Clone();
                copy.ParentId ??= moduleId; // at the top of the package = inside its module
                data.Unsupported.Add(copy);
            }
        }
        if (data is not null)
        {
            data.Prune(profile);
            profile.SetCmudData(data);
        }
        return profile;
    }

    /// <summary>The loaded package is its file's own module (<see cref="PackageLoader.OwnModuleExtension"/>).</summary>
    public static bool IsOwnModule(ClassFolder module) => module.GetExtension(PackageLoader.OwnModuleExtension) is not null;

    /// <summary>A copy of a loaded package's own module as it goes into a file: not transient, without azMUD's package marks.</summary>
    private static ClassFolder AsModule(ClassFolder module)
    {
        var copy = (ClassFolder)module.Clone(newIds: false);
        copy.Transient = false;
        copy.SetExtension(PackageLoader.PackageExtension, null);
        copy.SetExtension(PackageLoader.OwnModuleExtension, null);
        copy.SetExtension(AzMud.ZScript.ZScriptEngine.CmudBugs.SavedExtension, "1");
        return copy;
    }

    /// <summary>A loaded package's module (not part of the session's own settings).</summary>
    public static bool IsLoadedPackage(SettingItem item) =>
        item is ClassFolder f && f.GetExtension(PackageLoader.PackageExtension) is not null;

    /// <summary>
    /// Saves a loaded package's module: a library package (its file is in <paramref name="library"/>) is saved with
    /// <see cref="PackageLibrary.Save"/>; a package loaded from a file is written back to that file in its format. The
    /// file it overwrites is backed up first (<see cref="BackUp"/>). Returns where it went and the backup, if one was made.
    /// </summary>
    public static (string File, string? Backup) SaveModule(ClassFolder module, PackageLibrary library, Profile? session = null)
    {
        var file = module.GetExtension(PackageLoader.PackageExtension) ?? throw new IOException($"{module.Name} is not a loaded package.");
        var profile = PackageProfile(module);
        profile.Name = module.Name;
        if (AppPaths.IsInside(file, library.Directory))
        {
            var name = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(file))!);
            // The library writes its native file; an imported package.pkg stays beside it untouched, as the original.
            var backup = BackUp(Path.Combine(library.DirectoryFor(name), PackageLibrary.NativeFileName));
            var saved = library.Save(name, profile);
            module.SetExtension(PackageLoader.PackageExtension, saved.File); // now the native file
            PackageCompat.MarkSaved(module, session);
            return (saved.File, backup);
        }
        var copy = BackUp(file);
        WriteFile(profile, file);
        PackageCompat.MarkSaved(module, session);
        return (file, copy);
    }

    private static readonly HashSet<string> BackedUp = new(AppPaths.PathComparer);

    /// <summary>
    /// Before azMUD first overwrites a package file in this run, copies the file as it is beside it, under cMUD's backup
    /// name <c>&lt;name&gt;_bak&lt;ext&gt;</c> (<c>Aardwolf_bak.pkg</c>; for azMUD's <c>package.azmud.json</c>,
    /// <c>package_bak.azmud.json</c>). An existing backup is never replaced (cMUD's own, or an earlier run's): the copy is
    /// then dated, <c>&lt;name&gt;-yyyyMMdd-HHmmss_bak&lt;ext&gt;</c>. The <c>_bak</c> ending keeps the importers from taking a
    /// backup for the package. Returns the backup, or null (no file yet, or backed up already in this run).
    /// </summary>
    public static string? BackUp(string file)
    {
        var full = Path.GetFullPath(file);
        lock (BackedUp)
        {
            if (!File.Exists(full) || !BackedUp.Add(full)) return null;
        }
        var folder = Path.GetDirectoryName(full)!;
        var fileName = Path.GetFileName(full);
        var ext = fileName.EndsWith(ProfileStore.Extension, StringComparison.OrdinalIgnoreCase) ? ProfileStore.Extension : Path.GetExtension(fileName);
        var stem = fileName[..^ext.Length];
        var backup = Path.Combine(folder, stem + "_bak" + ext);
        if (File.Exists(backup)) backup = Path.Combine(folder, $"{stem}-{DateTime.Now:yyyyMMdd-HHmmss}_bak{ext}");
        try
        {
            File.Copy(full, backup, overwrite: false);
        }
        catch
        {
            lock (BackedUp) BackedUp.Remove(full); // try again next time; the caller does not write without a backup
            throw;
        }
        return backup;
    }

    /// <summary>Exports <paramref name="items"/> by the file's extension: <c>.xml</c>, <c>.json</c> (native) or a cMUD package.</summary>
    public static void Export(IEnumerable<SettingItem> items, string path, string name)
    {
        var list = items.ToList();
        // A whole loaded package keeps its cMUD rows.
        if (list is [ClassFolder module] && IsLoadedPackage(module))
        {
            WriteFile(PackageProfile(module), path);
            return;
        }
        if (list.Count > 0 && list[0].Parent is ClassFolder parent && list.All(i => i.Parent == parent) && IsLoadedPackage(parent))
        {
            var package = PackageProfile(parent);
            if (list.Count < parent.Children.Count)
                foreach (var extra in package.Root.Children.Where(c => !list.Any(i => i.Id == c.Id)).ToList()) package.Root.Remove(extra);
            package.Name = name;
            WriteFile(package, path);
            return;
        }
        WriteFile(ProfileOf(name, list), path);
    }

    /// <summary>Writes <paramref name="profile"/> by the file's extension: <c>.xml</c> (cMUD XML), <c>.json</c> (native) or a cMUD package.</summary>
    /// <returns>What could not be written exactly (the writers' warnings).</returns>
    public static IReadOnlyList<AzMud.Import.ImportWarning> WriteFile(Profile profile, string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".xml")
        {
            var warnings = new AzMud.Import.ImportWarningList();
            CmudXmlWriter.WriteFile(profile, path, warnings);
            return warnings;
        }
        if (ext == ".json")
        {
            NativeProfileStore.WriteAtomic(path, NativeProfileSerializer.Serialize(profile));
            return [];
        }
        return CmudPackageWriter.Write(profile, path).Warnings;
    }

    private static void CopyHeader(Profile from, Profile to)
    {
        to.Root.CopyFrom(from.Root); // the primary window's own properties (object type, options)
        to.Root.Transient = false;
        to.Name = from.Name;
        to.Host = from.Host;
        to.Port = from.Port;
        to.UseTls = from.UseTls;
        to.Encoding = from.Encoding;
        to.MapFile = from.MapFile;
        to.Character = from.Character;
        to.SessionIcon = from.SessionIcon;
        to.ColorCodes = from.ColorCodes;
        to.Syntax = from.Syntax;
    }
}
