using System.Text;
using AzMud.App.Mapping;
using AzMud.Core.Model;
using AzMud.Import.Native;

namespace AzMud.App.Services;

/// <summary>What <see cref="AppDataMigration.Run"/> did.</summary>
public enum MigrationStatus
{
    /// <summary>There is no data of an older version.</summary>
    NothingToMigrate,

    /// <summary>An earlier run moved it (the old folder has <see cref="AppDataMigration.MovedMarkerFileName"/>).</summary>
    AlreadyMigrated,

    /// <summary>Everything was copied and verified; the old folder now has <see cref="AppDataMigration.MovedMarkerFileName"/>.</summary>
    Migrated,

    /// <summary>Something could not be copied (see <see cref="MigrationReport.Problems"/>); the next launch tries again.</summary>
    Incomplete,
}

/// <summary>The outcome of a migration: what was copied where, and what went wrong.</summary>
public sealed record MigrationReport(MigrationStatus Status, IReadOnlyList<string> Copied, IReadOnlyList<string> Problems);

/// <summary>
/// Moves the data of azMUD versions before the <c>~/.azMUD</c> layout, kept in <see cref="AppPaths.LegacyDataDirectory"/>
/// (<c>~/Library/Application Support/azMUD</c> on macOS), into <see cref="AppPaths.Home"/>:
/// <list type="bullet">
/// <item><c>preferences.json</c> → <c>azMUD.json</c>;</item>
/// <item><c>profiles/&lt;name&gt;.azmud.json</c> → <c>sessions/&lt;name&gt;/session.azmud.json</c>, with the old
/// <c>sessions/&lt;name&gt;/</c> data folder: zScript files into <c>data/</c>, <c>scripts/</c>, <c>logs/</c>,
/// <c>sounds/</c> and <c>images/</c> as they are;</item>
/// <item>maps a profile uses that were in the old folder (the <c>--loopback</c> map) are copied into its session folder
/// and the profile points at the copy; maps elsewhere keep their path;</item>
/// <item><c>crashes/*.log</c> → <c>crash/</c>; anything else → <c>legacy/</c>.</item>
/// </list>
/// </summary>
/// <remarks>
/// Safe and idempotent: files are copied (never moved) and each copy is verified (length and SHA-256); existing files in
/// the new layout are never overwritten, and a profile already in its session folder is skipped. Only when everything
/// verified is <c>README-MOVED.txt</c> written into the old folder (which is otherwise left alone); a later run then does
/// nothing. A password found in an old profile file goes to the credential store, never into the new file. Skipped
/// when <c>AZMUD_HOME</c> is set (<see cref="RunDefault"/>), so tests and portable installs never touch the old folder.
/// </remarks>
public sealed class AppDataMigration(string legacyDirectory, string home, ICredentialStore? credentials = null)
{
    /// <summary>The file left in the old folder once its data has been moved.</summary>
    public const string MovedMarkerFileName = "README-MOVED.txt";

    private static readonly HashSet<string> SessionSubfolders = new(StringComparer.OrdinalIgnoreCase)
    {
        SessionPaths.ScriptsFolderName, SessionPaths.LogsFolderName, SessionPaths.SoundsFolderName, SessionPaths.DataFolderName, "images",
    };

    private readonly string _legacy = Path.GetFullPath(legacyDirectory);
    private readonly string _home = Path.GetFullPath(home);
    private readonly Dictionary<string, string> _copied = new(AppPaths.PathComparer);
    private readonly List<string> _log = new();
    private readonly List<string> _problems = new();

    /// <summary>Migrates <see cref="AppPaths.LegacyDataDirectory"/> into <see cref="AppPaths.Home"/>, unless <c>AZMUD_HOME</c> is set. Never throws.</summary>
    public static MigrationReport? RunDefault(ICredentialStore? credentials)
    {
        if (AppPaths.IsHomeOverridden) return null;
        try
        {
            var report = new AppDataMigration(AppPaths.LegacyDataDirectory, AppPaths.Home, credentials).Run();
            if (report.Status is MigrationStatus.Migrated or MigrationStatus.Incomplete)
                System.Diagnostics.Trace.WriteLine($"azMUD: data migration {report.Status}: {report.Copied.Count} items, {report.Problems.Count} problems" +
                                                   string.Concat(report.Problems.Select(p => "\n  " + p)));
            return report;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.WriteLine($"azMUD: data migration failed: {ex}");
            return null;
        }
    }

    public MigrationReport Run()
    {
        if (!Directory.Exists(_legacy)) return Report(MigrationStatus.NothingToMigrate);
        if (File.Exists(Path.Combine(_legacy, MovedMarkerFileName))) return Report(MigrationStatus.AlreadyMigrated);
        if (string.Equals(_legacy, _home, AppPaths.PathComparison)) return Report(MigrationStatus.NothingToMigrate);
        AppPaths.EnsureHome(_home);
        var sessions = Path.Combine(_home, AppPaths.SessionsFolderName);

        // Preferences and crash logs.
        var prefs = Path.Combine(_legacy, "preferences.json");
        var own = string.Equals(_home, Path.GetFullPath(AppPaths.Home), AppPaths.PathComparison);
        if (File.Exists(prefs)) CopyFile(prefs, own ? AppPaths.PreferencesFile : Path.Combine(_home, AppPaths.PreferencesFileName));
        var crashes = Path.Combine(_legacy, "crashes");
        if (Directory.Exists(crashes))
            foreach (var file in Directory.EnumerateFiles(crashes).Where(f => !Path.GetFileName(f).StartsWith("running-", StringComparison.OrdinalIgnoreCase)))
                CopyFile(file, Path.Combine(own ? AppPaths.CrashDirectory : Path.Combine(_home, AppPaths.CrashFolderName), Path.GetFileName(file)));

        // The --loopback world's map went to loopback/; it now lives in its session folder.
        var loopback = Path.Combine(_legacy, "loopback");
        if (Directory.Exists(loopback))
            CopyTree(loopback, Path.Combine(sessions, AppPaths.SafeName(Session.LoopbackMud.CreateProfile().Name)), rel => rel);

        // Profiles, each with its old data folder.
        var claimed = new HashSet<string>(AppPaths.PathComparer);
        var profiles = Path.Combine(_legacy, "profiles");
        if (Directory.Exists(profiles))
            foreach (var file in Directory.EnumerateFiles(profiles, "*" + ProfileStore.Extension).Order(StringComparer.OrdinalIgnoreCase))
                MigrateProfile(file, sessions, claimed);

        // Data folders of sessions without a profile (the loopback world, deleted profiles).
        var oldSessions = Path.Combine(_legacy, "sessions");
        if (Directory.Exists(oldSessions))
            foreach (var dir in Directory.EnumerateDirectories(oldSessions).Where(d => !claimed.Contains(d)))
                CopyTree(dir, Path.Combine(sessions, AppPaths.SafeName(Path.GetFileName(dir))), SessionLayout);

        // Anything else is kept under legacy/.
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "preferences.json", "crashes", "loopback", "profiles", "sessions", MovedMarkerFileName, ".DS_Store" };
        foreach (var entry in Directory.EnumerateFileSystemEntries(_legacy).Where(e => !known.Contains(Path.GetFileName(e))))
        {
            var target = Path.Combine(_home, "legacy", Path.GetFileName(entry));
            if (Directory.Exists(entry)) CopyTree(entry, target, rel => rel);
            else CopyFile(entry, target);
        }

        if (_problems.Count > 0) return Report(MigrationStatus.Incomplete);
        WriteMarker();
        return Report(_problems.Count == 0 ? MigrationStatus.Migrated : MigrationStatus.Incomplete);
    }

    private MigrationReport Report(MigrationStatus status) => new(status, _log.ToList(), _problems.ToList());

    private void MigrateProfile(string file, string sessions, HashSet<string> claimed)
    {
        Profile profile;
        try
        {
            profile = NativeProfileSerializer.Deserialize(File.ReadAllText(file, Encoding.UTF8));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException
                                       or System.Text.Json.JsonException or AzMud.Import.SettingsImportException)
        {
            // Unreadable before too: keep a copy with the others, where the store skips it as it did.
            var stem = Path.GetFileName(file)[..^ProfileStore.Extension.Length];
            CopyFile(file, Path.Combine(sessions, AppPaths.SafeName(stem), SessionPaths.ProfileFileName));
            return;
        }

        // The folder: the name's, unless a different session already has it.
        var wanted = AppPaths.SafeName(profile.Name);
        string folder;
        for (var n = 1; ; n++)
        {
            folder = Path.Combine(sessions, n == 1 ? wanted : $"{wanted} ({n})");
            var existing = Path.Combine(folder, SessionPaths.ProfileFileName);
            if (!File.Exists(existing)) break;
            if (ReadName(existing) is { } name && string.Equals(name, profile.Name, StringComparison.Ordinal))
            {
                _log.Add($"{profile.Name}: already in {folder}");
                MarkClaimed(profile, claimed);
                return; // an earlier, interrupted run migrated it
            }
        }

        // The old data folder (zScript files, Lua scripts, logs, sounds).
        var oldData = Path.Combine(_legacy, "sessions", ProfileStore.ToFileStem(profile.Name.Length > 0 ? profile.Name : "session"));
        if (Directory.Exists(oldData)) CopyTree(oldData, folder, SessionLayout);
        MarkClaimed(profile, claimed);

        // Maps and package files that were inside the old folder: into the session folder. Others keep their path.
        if (profile.MapFile is { Length: > 0 } map && Path.IsPathRooted(map) && AppPaths.IsInside(map, _legacy))
            profile.MapFile = Relocated(map, folder, "");
        if (PackageLoader.GetPaths(profile) is { Count: > 0 } packages)
            PackageLoader.SetPaths(profile, packages.Select(p =>
                Path.IsPathRooted(p) && AppPaths.IsInside(p, _legacy) ? Relocated(p, folder, SessionPaths.DataFolderName) : p));

        // Passwords never go into the new files.
        if (profile.Password is { Length: > 0 } password)
        {
            if (profile.SavePassword && credentials is { IsAvailable: true } store)
            {
                if (!profile.Options.TryGetValue(CredentialProfileStore.CredentialIdKey, out var id))
                    profile.Options[CredentialProfileStore.CredentialIdKey] = id = Guid.NewGuid().ToString("N");
                if (!store.Set(id, password)) _log.Add($"{profile.Name}: the saved password could not be moved to {store.Name}");
            }
            profile.Password = null;
        }

        var target = Path.Combine(folder, SessionPaths.ProfileFileName);
        try
        {
            NativeProfileStore.WriteAtomic(target, NativeProfileStore.Serialize(profile, folder));
            if (!string.Equals(NativeProfileStore.Read(folder).Name, profile.Name, StringComparison.Ordinal))
                throw new IOException("the written profile reads back differently");
            _log.Add($"{file} → {target}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or FormatException)
        {
            _problems.Add($"{file}: {ex.Message}");
        }
    }

    private void MarkClaimed(Profile profile, HashSet<string> claimed) =>
        claimed.Add(Path.Combine(_legacy, "sessions", ProfileStore.ToFileStem(profile.Name.Length > 0 ? profile.Name : "session")));

    /// <summary>The new path of a file from the old folder: where it was copied, else a copy into <paramref name="folder"/>.</summary>
    private string Relocated(string oldPath, string folder, string subfolder)
    {
        var full = Path.GetFullPath(oldPath);
        if (_copied.TryGetValue(full, out var copy)) return copy;
        if (!File.Exists(full)) return oldPath; // missing already: leave it as it was
        var target = Path.Combine(folder, subfolder, Path.GetFileName(full));
        CopyFile(full, target);
        return _copied.GetValueOrDefault(full, oldPath);
    }

    /// <summary>Old session data folder → new session folder: loose files into <c>data/</c>, known subfolders as they are.</summary>
    private static string SessionLayout(string relative)
    {
        var parts = relative.Split(Path.DirectorySeparatorChar, 2);
        return parts.Length == 2 && SessionSubfolders.Contains(parts[0]) ? relative : Path.Combine(SessionPaths.DataFolderName, relative);
    }

    private void CopyTree(string from, string to, Func<string, string> layout)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file) == ".DS_Store") continue;
            CopyFile(file, Path.Combine(to, layout(Path.GetRelativePath(from, file))));
        }
    }

    /// <summary>Copies and verifies one file; an existing target is kept (it may be newer).</summary>
    private void CopyFile(string from, string to)
    {
        var source = Path.GetFullPath(from);
        var target = Path.GetFullPath(to);
        try
        {
            if (File.Exists(target))
            {
                _copied[source] = target;
                _log.Add(SessionMaps.SameContents(source, target) ? $"{source}: already copied" : $"{source}: kept the existing {target}");
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temp = Path.Combine(Path.GetDirectoryName(target)!, $".{Path.GetFileName(target)}.{Guid.NewGuid():N}.tmp");
            try
            {
                File.Copy(source, temp);
                if (!SessionMaps.SameContents(source, temp)) throw new IOException("the copy differs from the original");
                File.Move(temp, target);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(source));
            _copied[source] = target;
            _log.Add($"{source} → {target}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _problems.Add($"{source}: {ex.Message}");
        }
    }

    private static string? ReadName(string profileFile)
    {
        try { return NativeProfileSerializer.Deserialize(File.ReadAllText(profileFile, Encoding.UTF8)).Name; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException
                                       or System.Text.Json.JsonException or AzMud.Import.SettingsImportException) { return null; }
    }

    private void WriteMarker()
    {
        var sb = new StringBuilder();
        sb.AppendLine("azMUD has moved its data.");
        sb.AppendLine();
        sb.AppendLine($"Your sessions, maps, preferences and logs are now in {_home}");
        sb.AppendLine("(one folder per session under sessions/, shared packages under packages/, crash logs under crash/).");
        sb.AppendLine();
        sb.AppendLine("Everything here was copied, not moved, and each copy was checked. This folder is no longer used:");
        sb.AppendLine("once you have checked that your sessions work, you can delete it. Saved passwords stay in the");
        sb.AppendLine("system's password store (Keychain, Credential Manager or Secret Service).");
        sb.AppendLine();
        sb.AppendLine($"Moved on {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} by azMUD {AppInfo.DisplayVersion}:");
        foreach (var line in _log) sb.AppendLine("  " + line);
        try
        {
            AppPaths.WriteAllTextAtomic(Path.Combine(_legacy, MovedMarkerFileName), sb.ToString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _problems.Add($"{MovedMarkerFileName}: {ex.Message}");
        }
    }
}
