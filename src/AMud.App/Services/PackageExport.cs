using AMud.Core.Model;
using AMud.Import.Native;
using AMud.Import.Package;
using AMud.Import.Xml;

namespace AMud.App.Services;

/// <summary>
/// Writing settings out of the package editor: a loaded package's module back to where it came from (the shared
/// <see cref="PackageLibrary"/>, or its file), and exports of a package or class as a cMUD <c>.pkg</c>, cMUD XML or a
/// native <c>.amud.json</c>.
/// </summary>
public static class PackageExport
{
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
    /// Saves a loaded package's module: a library package (its file is in <paramref name="library"/>) is saved with
    /// <see cref="PackageLibrary.Save"/>; a package loaded from a file is written back to that file in its format.
    /// Returns where it went.
    /// </summary>
    public static string SaveModule(ClassFolder module, PackageLibrary library)
    {
        var file = module.GetExtension(PackageLoader.PackageExtension) ?? throw new IOException($"{module.Name} is not a loaded package.");
        var profile = ProfileOf(module.Name, module.Children);
        if (AppPaths.IsInside(file, library.Directory))
        {
            var name = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(file))!);
            var saved = library.Save(name, profile);
            module.SetExtension(PackageLoader.PackageExtension, saved.File); // now the native file
            return saved.File;
        }
        Write(profile, file);
        return file;
    }

    /// <summary>Exports <paramref name="items"/> by the file's extension: <c>.xml</c>, <c>.json</c> (native) or a cMUD package.</summary>
    public static void Export(IEnumerable<SettingItem> items, string path, string name) => Write(ProfileOf(name, items), path);

    private static void Write(Profile profile, string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".xml") CmudXmlWriter.WriteFile(profile, path);
        else if (ext == ".json") NativeProfileStore.WriteAtomic(path, NativeProfileSerializer.Serialize(profile));
        else CmudPackageWriter.Write(profile, path);
    }
}
