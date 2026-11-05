using AzMud.Core.Model;
using AzMud.Import;
using AzMud.Import.Native;

namespace AzMud.App.Services;

/// <summary>A package in the <see cref="PackageLibrary"/>.</summary>
/// <param name="Name">The package name (its folder name); sessions refer to it by this name.</param>
/// <param name="Directory">The package folder, <c>~/.azMUD/packages/&lt;name&gt;/</c>.</param>
/// <param name="File">The package file: <c>package.azmud.json</c> (native, wins when both exist) or <c>package.pkg</c> (cMUD).</param>
public sealed record LibraryPackage(string Name, string Directory, string File)
{
    /// <summary>The package is in azMUD's native format (edited in azMUD, or imported from XML/text).</summary>
    public bool IsNative => File.EndsWith(PackageLibrary.NativeFileName, StringComparison.OrdinalIgnoreCase);

    /// <summary>When the package file last changed (UTC).</summary>
    public DateTime Modified => System.IO.File.GetLastWriteTimeUtc(File);

    /// <summary>Size of the package file in bytes.</summary>
    public long Size => new FileInfo(File).Length;

    /// <summary>The other files in the package folder (sounds, images, scripts...), relative to it.</summary>
    public IReadOnlyList<string> Assets =>
        System.IO.Directory.EnumerateFiles(Directory, "*", SearchOption.AllDirectories)
            .Where(f => !string.Equals(f, File, StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(Directory, f))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
}

/// <summary>
/// The shared package library, <c>~/.azMUD/packages/&lt;name&gt;/</c> (<see cref="AppPaths.PackagesDirectory"/>): one folder
/// per package with the package file (<c>package.pkg</c> or <c>package.azmud.json</c>) and any assets. Several sessions can
/// use one library package: a session lists it by name in its package list (<see cref="PackageLoader.AddLibraryPackage"/>),
/// and the package is loaded into the session as a module when it opens.
/// </summary>
/// <remarks>
/// For the package editor: <see cref="List"/>, <see cref="Find"/>, <see cref="Import"/>, <see cref="Load"/>,
/// <see cref="Save"/>, <see cref="Rename"/> and <see cref="Delete"/>. The methods are synchronous file operations and
/// throw <see cref="IOException"/> (or <see cref="SettingsImportException"/> for a package that cannot be read).
/// Saving writes the native format; an imported <c>package.pkg</c> is kept beside it as the original.
/// </remarks>
public sealed class PackageLibrary(string directory)
{
    /// <summary>File name of a cMUD package in the library.</summary>
    public const string CmudFileName = "package.pkg";

    /// <summary>File name of a native package in the library.</summary>
    public const string NativeFileName = "package" + ProfileStore.Extension;

    public PackageLibrary() : this(AppPaths.PackagesDirectory) { }

    /// <summary>The library at <see cref="AppPaths.PackagesDirectory"/>.</summary>
    public static PackageLibrary Default => new();

    /// <summary>The library folder.</summary>
    public string Directory { get; } = Path.GetFullPath(directory);

    /// <summary>The folder a package called <paramref name="name"/> has (or would have).</summary>
    public string DirectoryFor(string name) => AppPaths.ExistingEntry(Directory, AppPaths.SafeName(name));

    /// <summary>The packages in the library, by name.</summary>
    public IReadOnlyList<LibraryPackage> List()
    {
        if (!System.IO.Directory.Exists(Directory)) return [];
        return System.IO.Directory.EnumerateDirectories(Directory)
            .Select(From)
            .OfType<LibraryPackage>()
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>The package called <paramref name="name"/>, or null.</summary>
    public LibraryPackage? Find(string name) =>
        name.Trim().Length == 0 ? null : From(DirectoryFor(name.Trim()));

    public bool Contains(string name) => Find(name) is not null;

    /// <summary>
    /// Copies a package into the library and returns it. <paramref name="source"/> is a cMUD <c>.pkg</c> (copied as
    /// <c>package.pkg</c>), a native <c>.azmud.json</c> (copied), an XML or text export (converted to the native format;
    /// the original is kept as an asset), or a folder holding a package and its assets (copied as a whole). The name is
    /// <paramref name="name"/>, else the file or folder name. An existing package of that name is updated: its package
    /// file is replaced and its other files are kept.
    /// </summary>
    /// <exception cref="SettingsImportException">The source is not a package azMUD can read.</exception>
    public LibraryPackage Import(string source, string? name = null)
    {
        var full = Path.GetFullPath(source);
        var isFolder = System.IO.Directory.Exists(full);
        name = name?.Trim() is { Length: > 0 } n ? n
            : isFolder ? Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar))
            : StripExtensions(Path.GetFileName(full));
        var target = DirectoryFor(name);
        if (AppPaths.IsInside(full, target)) return Find(name) ?? throw new SettingsImportException("Not a package.", full);

        string file;
        if (isFolder)
        {
            file = FindPackageFile(full) ?? throw new SettingsImportException($"No package (.pkg or .azmud.json) in {full}.", full);
            SettingsImporter.DetectFormat(file); // throws for a file that is not a package
            foreach (var f in System.IO.Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories))
            {
                if (string.Equals(f, file, StringComparison.Ordinal)) continue;
                var dest = Path.Combine(target, Path.GetRelativePath(full, f));
                System.IO.Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(f, dest, overwrite: true);
            }
        }
        else file = full;

        System.IO.Directory.CreateDirectory(target);
        var format = SettingsImporter.DetectFormat(file);
        switch (format)
        {
            case SettingsFormat.CmudPackage:
                CopyAtomic(file, Path.Combine(target, CmudFileName));
                DeleteIfExists(Path.Combine(target, NativeFileName)); // the new .pkg replaces an older edited copy
                break;
            case SettingsFormat.NativeJson:
                CopyAtomic(file, Path.Combine(target, NativeFileName));
                break;
            case SettingsFormat.CmudXml or SettingsFormat.ZScriptText or SettingsFormat.ZMudSettings:
                var imported = SettingsImporter.Import(file);
                NativeProfileStore.WriteAtomic(Path.Combine(target, NativeFileName), NativeProfileSerializer.Serialize(imported.Profile));
                File.Copy(file, Path.Combine(target, "original" + Path.GetExtension(file).ToLowerInvariant()), overwrite: true);
                break;
            default:
                throw new SettingsImportException($"{Path.GetFileName(file)} is not a package ({format}).", file);
        }
        return Find(name)!;
    }

    /// <summary>Reads the package called <paramref name="name"/> (its settings and cMUD data).</summary>
    /// <exception cref="SettingsImportException">No such package, or it cannot be read.</exception>
    public SettingsImportResult Load(string name)
    {
        var package = Find(name) ?? throw new SettingsImportException($"There is no package called \"{name}\" in the library.", DirectoryFor(name));
        try
        {
            return SettingsImporter.Import(package.File);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SettingsImportException(ex.Message, package.File);
        }
    }

    /// <summary>
    /// Saves <paramref name="package"/>'s settings as the library package <paramref name="name"/>
    /// (<c>package.azmud.json</c>, written atomically), creating it if needed. Returns it.
    /// </summary>
    public LibraryPackage Save(string name, Profile package)
    {
        var target = DirectoryFor(name);
        NativeProfileStore.WriteAtomic(Path.Combine(target, NativeFileName), NativeProfileSerializer.Serialize(package));
        return Find(name)!;
    }

    /// <summary>Renames a package (its folder). Sessions that list it by the old name must be updated by the caller.</summary>
    public LibraryPackage Rename(string name, string newName)
    {
        var package = Find(name) ?? throw new IOException($"There is no package called \"{name}\".");
        var target = DirectoryFor(newName);
        if (!string.Equals(package.Directory, target, StringComparison.Ordinal))
        {
            if (System.IO.Directory.Exists(target) && !string.Equals(package.Directory, target, AppPaths.PathComparison))
                throw new IOException($"A package called \"{newName}\" already exists.");
            var temp = package.Directory + $".renaming-{Guid.NewGuid():N}";
            System.IO.Directory.Move(package.Directory, temp);
            System.IO.Directory.Move(temp, target);
        }
        return Find(newName)!;
    }

    /// <summary>Deletes the package folder with its assets. False if there is no such package.</summary>
    public bool Delete(string name)
    {
        if (Find(name) is not { } package) return false;
        System.IO.Directory.Delete(package.Directory, recursive: true);
        return true;
    }

    private static LibraryPackage? From(string folder)
    {
        if (!System.IO.Directory.Exists(folder)) return null;
        var native = Path.Combine(folder, NativeFileName);
        var cmud = Path.Combine(folder, CmudFileName);
        var file = File.Exists(native) ? native : File.Exists(cmud) ? cmud : null;
        return file is null ? null : new LibraryPackage(Path.GetFileName(folder), folder, file);
    }

    private static string? FindPackageFile(string folder)
    {
        foreach (var name in new[] { NativeFileName, CmudFileName })
            if (File.Exists(Path.Combine(folder, name))) return Path.Combine(folder, name);
        var pkgs = System.IO.Directory.GetFiles(folder, "*.pkg")
            .Where(p => !Path.GetFileNameWithoutExtension(p).EndsWith("_bak", StringComparison.OrdinalIgnoreCase)).ToList();
        if (pkgs.Count > 0) return pkgs.OrderByDescending(p => new FileInfo(p).Length).First();
        return System.IO.Directory.GetFiles(folder, "*" + ProfileStore.Extension).FirstOrDefault();
    }

    private static string StripExtensions(string fileName) =>
        fileName.EndsWith(ProfileStore.Extension, StringComparison.OrdinalIgnoreCase)
            ? fileName[..^ProfileStore.Extension.Length]
            : Path.GetFileNameWithoutExtension(fileName);

    private static void CopyAtomic(string from, string to)
    {
        var temp = Path.Combine(Path.GetDirectoryName(to)!, $".{Path.GetFileName(to)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.Copy(from, temp);
            File.Move(temp, to, overwrite: true);
        }
        finally
        {
            DeleteIfExists(temp);
        }
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }
}
