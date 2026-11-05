using System.Text;
using AzMud.Core.Model;

namespace AzMud.Import.Native;

/// <summary>
/// Saves and loads native profiles in a directory, one <c>&lt;name&gt;.azmud.json</c> file per profile.
/// Writes are atomic: the JSON is written to a temporary file in the same directory, flushed, then renamed over the target.
/// </summary>
public sealed class ProfileStore
{
    /// <summary>File extension of native profile files.</summary>
    public const string Extension = ".azmud.json";

    /// <summary>Creates a store rooted at <paramref name="directory"/> (created on first save).</summary>
    public ProfileStore(string directory) => Directory = Path.GetFullPath(directory);

    /// <summary>The directory holding the profile files.</summary>
    public string Directory { get; }

    /// <summary>File-name stem used for a profile name: invalid file-name characters are replaced with <c>_</c>.</summary>
    public static string ToFileStem(string profileName)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var sb = new StringBuilder();
        foreach (var c in profileName.Trim()) sb.Append(invalid.Contains(c) || char.IsControl(c) ? '_' : c);
        var s = sb.ToString().TrimEnd('.', ' ');
        return s.Length == 0 ? "profile" : s;
    }

    /// <summary>Full path of the file for a profile name (or an existing path, returned unchanged).</summary>
    public string PathFor(string nameOrPath)
    {
        if (nameOrPath.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) && Path.IsPathRooted(nameOrPath)) return nameOrPath;
        return Path.Combine(Directory, ToFileStem(nameOrPath) + Extension);
    }

    /// <summary>Profile file stems present in the store, sorted.</summary>
    public IReadOnlyList<string> List()
    {
        if (!System.IO.Directory.Exists(Directory)) return Array.Empty<string>();
        return System.IO.Directory.EnumerateFiles(Directory, "*" + Extension)
            .Select(f => Path.GetFileName(f)[..^Extension.Length])
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>True when a profile file exists for the name.</summary>
    public bool Exists(string name) => File.Exists(PathFor(name));

    /// <summary>
    /// Saves the profile (with its attached cMUD data) atomically. The file name is derived from
    /// <paramref name="fileStem"/>, or from <see cref="Profile.Name"/>. Returns the path written.
    /// </summary>
    public string Save(Profile profile, string? fileStem = null)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var path = PathFor(fileStem ?? profile.Name);
        var json = NativeProfileSerializer.Serialize(profile);
        WriteAtomic(path, json);
        return path;
    }

    /// <summary>Loads a profile by name or full path. The cMUD data is attached to the returned profile.</summary>
    /// <exception cref="FileNotFoundException">No such profile.</exception>
    public Profile Load(string nameOrPath)
    {
        var path = File.Exists(nameOrPath) ? nameOrPath : PathFor(nameOrPath);
        if (!File.Exists(path)) throw new FileNotFoundException($"Profile not found: {nameOrPath}", path);
        return NativeProfileSerializer.Deserialize(File.ReadAllText(path, Encoding.UTF8));
    }

    /// <summary>Deletes a profile file. Returns false if it did not exist.</summary>
    public bool Delete(string name)
    {
        var path = PathFor(name);
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    /// <summary>Writes text to <paramref name="path"/> via a temporary file and an atomic rename.</summary>
    internal static void WriteAtomic(string path, string text)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var temp = Path.Combine(dir, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text);
                fs.Write(bytes);
                fs.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
