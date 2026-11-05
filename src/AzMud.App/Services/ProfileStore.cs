using System.Runtime.CompilerServices;
using System.Text;
using AzMud.Core.Model;
using AzMud.Import.Native;

namespace AzMud.App.Services;

/// <summary>Persistence for session profiles.</summary>
public interface IProfileStore
{
    IReadOnlyList<Profile> LoadAll();

    void Save(Profile profile);

    void Delete(Profile profile);

    /// <summary>
    /// Background saving: takes a snapshot of <paramref name="profile"/> now (on the thread that owns the profile) and
    /// returns the write, which may run on any thread. Snapshots of one store must be written in the order they were
    /// taken. The default saves at once and returns nothing to do.
    /// </summary>
    Action PrepareSave(Profile profile)
    {
        Save(profile);
        return static () => { };
    }
}

/// <summary>
/// Stores each profile in its session folder, <c>&lt;sessions&gt;/&lt;name&gt;/session.azmud.json</c> (the native
/// AzMud.Import format, which also carries imported cMUD data), under <see cref="AppPaths.SessionsDirectory"/>.
/// </summary>
/// <remarks>
/// <para><b>Folder names</b> come from the profile name (<see cref="AppPaths.SafeName"/>). When another profile already
/// has that folder, the new one gets <c>Name (2)</c>, <c>Name (3)</c>… Renaming a profile moves its folder on the next
/// save, unless an open session uses it (<see cref="SessionFolders.InUse"/>): then the profile is saved in the old
/// folder and the folder moves on a later save, after the session closes.</para>
/// <para><b>Relative paths.</b> In memory, <see cref="Profile.MapFile"/> and the package files are absolute. In the file,
/// those inside the session folder are relative to it (with <c>/</c>), so a session folder can be moved or copied as a
/// unit; relative paths are resolved against the folder when the profile loads. Paths outside the folder (a map
/// shared by several sessions) stay absolute.</para>
/// <para><b>Delete</b> removes the profile file, <c>layout.json</c> and <c>history.txt</c>, and the folder if nothing
/// else is left; maps, logs, scripts and data files the user may still want are kept.</para>
/// </remarks>
public sealed class NativeProfileStore(string sessionsDirectory) : IProfileStore
{
    private readonly ConditionalWeakTable<Profile, string> _folders = new();
    private readonly object _gate = new();

    public NativeProfileStore() : this(AppPaths.SessionsDirectory) { }

    /// <summary>The folder holding the session folders.</summary>
    public string Directory { get; } = Path.GetFullPath(sessionsDirectory);

    /// <summary>The session folder of <paramref name="profile"/> (where it is, or will be, saved).</summary>
    public string FolderOf(Profile profile)
    {
        lock (_gate) return CurrentFolder(profile) ?? PickFolder(AppPaths.SafeName(profile.Name), profile, null);
    }

    public IReadOnlyList<Profile> LoadAll()
    {
        var result = new List<Profile>();
        if (!System.IO.Directory.Exists(Directory)) return result;
        foreach (var folder in System.IO.Directory.EnumerateDirectories(Directory).Order(StringComparer.OrdinalIgnoreCase))
        {
            var file = Path.Combine(folder, SessionPaths.ProfileFileName);
            if (!File.Exists(file)) continue;
            try
            {
                var profile = Read(folder);
                lock (_gate) _folders.AddOrUpdate(profile, folder);
                SessionFolders.Register(profile, folder);
                result.Add(profile);
            }
            catch (Exception ex) when (ex is IOException or FormatException or InvalidOperationException or UnauthorizedAccessException
                                           or System.Text.Json.JsonException or AzMud.Import.SettingsImportException)
            {
                System.Diagnostics.Trace.WriteLine($"azMUD: skipping unreadable profile {file}: {ex.Message}");
            }
        }
        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return result;
    }

    public void Save(Profile profile) => PrepareSave(profile)();

    /// <summary>
    /// Chooses (and if the name changed, moves) the session folder and serializes the profile now; the returned
    /// action writes the file atomically and may run on another thread.
    /// </summary>
    public Action PrepareSave(Profile profile)
    {
        string folder;
        lock (_gate) folder = PrepareFolder(profile);
        var json = Serialize(profile, folder);
        var file = Path.Combine(folder, SessionPaths.ProfileFileName);
        return () => WriteAtomic(file, json);
    }

    public void Delete(Profile profile)
    {
        string? folder;
        lock (_gate)
        {
            folder = CurrentFolder(profile);
            _folders.Remove(profile);
        }
        if (folder is null || !System.IO.Directory.Exists(folder)) return;
        foreach (var name in new[] { SessionPaths.ProfileFileName, SessionPaths.LayoutFileName, SessionPaths.HistoryFileName })
        {
            var f = Path.Combine(folder, name);
            if (File.Exists(f)) File.Delete(f);
        }
        DeleteIfEmpty(folder);
    }

    // ------------------------------------------------------------------ folders

    private string? CurrentFolder(Profile profile)
    {
        if (_folders.TryGetValue(profile, out var f)) return f;
        // A session opened before the profile was first saved registered the folder it used.
        return SessionFolders.Registered(profile) is { } r && AppPaths.IsInside(r, Directory) && !string.Equals(r, Directory, AppPaths.PathComparison) ? r : null;
    }

    private string PrepareFolder(Profile profile)
    {
        var wanted = AppPaths.SafeName(profile.Name);
        var current = CurrentFolder(profile);
        string folder;
        if (current is null)
            folder = PickFolder(wanted, profile, null);
        else if (string.Equals(Path.GetFileName(current), wanted, StringComparison.Ordinal) || SessionFolders.InUse(current))
            folder = current;
        else if (IsNumberedVariant(Path.GetFileName(current), wanted) && FolderTakenByOther(Path.Combine(Directory, wanted), profile))
            folder = current; // already "Name (2)" because "Name" belongs to another profile
        else
        {
            folder = PickFolder(wanted, profile, current);
            if (!string.Equals(folder, current, StringComparison.Ordinal) && System.IO.Directory.Exists(current))
            {
                try
                {
                    MoveFolder(current, folder);
                    Rebase(profile, current, folder);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Trace.WriteLine($"azMUD: could not rename {current} to {folder}: {ex.Message}");
                    folder = current;
                }
            }
        }
        System.IO.Directory.CreateDirectory(folder);
        _folders.AddOrUpdate(profile, folder);
        SessionFolders.Register(profile, folder);
        return folder;
    }

    /// <summary>The first of <c>wanted</c>, <c>wanted (2)</c>… that no other profile owns.</summary>
    private string PickFolder(string wanted, Profile profile, string? current)
    {
        for (var n = 1; ; n++)
        {
            var candidate = Path.Combine(Directory, n == 1 ? wanted : $"{wanted} ({n})");
            // The profile's own folder is fine, including a case-only rename on a case-insensitive file system.
            if (current is not null && string.Equals(candidate, current, AppPaths.PathComparison)) return candidate;
            if (!FolderTakenByOther(candidate, profile)) return candidate;
        }
    }

    private bool FolderTakenByOther(string candidate, Profile profile)
    {
        foreach (var (other, folder) in _folders)
            if (!ReferenceEquals(other, profile) && string.Equals(folder, candidate, AppPaths.PathComparison)) return true;
        // A folder without a profile file (scripts or logs of a session never saved, a deleted session's maps) can be adopted.
        return File.Exists(Path.Combine(candidate, SessionPaths.ProfileFileName)) &&
               !(_folders.TryGetValue(profile, out var own) && string.Equals(own, candidate, AppPaths.PathComparison));
    }

    private static bool IsNumberedVariant(string name, string wanted) =>
        name.StartsWith(wanted + " (", StringComparison.Ordinal) && name.EndsWith(')');

    private static void MoveFolder(string from, string to)
    {
        if (System.IO.Directory.Exists(to) && !string.Equals(from, to, AppPaths.PathComparison))
        {
            // An adoptable folder (no profile file): merge the old folder's files into it.
            foreach (var file in System.IO.Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(to, Path.GetRelativePath(from, file));
                System.IO.Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (!File.Exists(target)) File.Move(file, target);
            }
            System.IO.Directory.Delete(from, recursive: true);
            return;
        }
        // Through a temporary name, so a case-only rename works on case-insensitive file systems too.
        var temp = from.TrimEnd(Path.DirectorySeparatorChar) + $".renaming-{Guid.NewGuid():N}";
        System.IO.Directory.Move(from, temp);
        System.IO.Directory.Move(temp, to);
    }

    private static void DeleteIfEmpty(string folder)
    {
        try
        {
            foreach (var sub in System.IO.Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories)
                         .OrderByDescending(d => d.Length))
                if (!System.IO.Directory.EnumerateFileSystemEntries(sub).Any()) System.IO.Directory.Delete(sub);
            if (!System.IO.Directory.EnumerateFileSystemEntries(folder).Any()) System.IO.Directory.Delete(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"azMUD: could not clean up {folder}: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ paths inside the profile

    /// <summary>Paths of <paramref name="profile"/> inside <paramref name="from"/> now point into <paramref name="to"/>.</summary>
    internal static void Rebase(Profile profile, string from, string to)
    {
        string Move(string path) => AppPaths.IsInside(path, from) ? Path.Combine(to, Path.GetRelativePath(from, path)) : path;
        if (profile.MapFile is { Length: > 0 } map && Path.IsPathRooted(map)) profile.MapFile = Move(map);
        PackageLoader.SetPaths(profile, PackageLoader.GetPaths(profile).Select(p => Path.IsPathRooted(p) ? Move(p) : p));
    }

    /// <summary>The native JSON of <paramref name="profile"/> as saved in <paramref name="folder"/> (paths inside it relative).</summary>
    public static string Serialize(Profile profile, string folder)
    {
        string Stored(string path) =>
            Path.IsPathRooted(path) && AppPaths.IsInside(path, folder) ? Path.GetRelativePath(folder, path).Replace('\\', '/') : path;

        var map = profile.MapFile;
        var hadPackages = profile.Options.TryGetValue(PackageLoader.OptionKey, out var packages);
        try
        {
            if (map is { Length: > 0 }) profile.MapFile = Stored(map);
            if (hadPackages) PackageLoader.SetPaths(profile, PackageLoader.GetPaths(profile).Select(Stored));
            return NativeProfileSerializer.Serialize(profile);
        }
        finally
        {
            profile.MapFile = map;
            if (hadPackages) profile.Options[PackageLoader.OptionKey] = packages!;
        }
    }

    /// <summary>Reads the profile in <paramref name="folder"/>, resolving its relative paths against the folder.</summary>
    public static Profile Read(string folder)
    {
        var profile = NativeProfileSerializer.Deserialize(File.ReadAllText(Path.Combine(folder, SessionPaths.ProfileFileName), Encoding.UTF8));
        string Resolved(string path) => Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(folder, path));
        if (profile.MapFile is { Length: > 0 } map) profile.MapFile = Resolved(map);
        if (profile.Options.ContainsKey(PackageLoader.OptionKey))
            PackageLoader.SetPaths(profile, PackageLoader.GetPaths(profile).Select(p => PackageLoader.IsLibraryReference(p) ? p : Resolved(p)));
        return profile;
    }

    /// <summary>Writes <paramref name="path"/> via a temporary file in the same folder, flushed, then renamed over it.</summary>
    public static void WriteAtomic(string path, string text)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        System.IO.Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                fs.Write(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text));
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
