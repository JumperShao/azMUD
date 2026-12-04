using System.Runtime.CompilerServices;
using AzMud.Core.Model;
using AzMud.Import.Native;

namespace AzMud.App.Services;

/// <summary>
/// Where azMUD keeps the user's data: the single source of truth for every path. Everything lives under
/// <see cref="Home"/>, <c>~/.azMUD</c> (<c>%USERPROFILE%\.azMUD</c> on Windows), or the folder named by the
/// <c>AZMUD_HOME</c> environment variable (tests, portable installs):
/// <code>
/// ~/.azMUD/
///   azMUD.json                    app preferences
///   sessions/&lt;session&gt;/        one folder per session (see <see cref="SessionPaths"/>)
///     session.azmud.json          the profile: connection and settings (native format)
///     map.dbm                    the session's map (New Map), or an imported copy under its own name
///     scripts/ logs/ sounds/ data/
///     layout.json                reserved: the docking layout
///     history.txt                the command history, when saved
///   packages/&lt;package&gt;/        the shared package library (see <see cref="PackageLibrary"/>)
///     package.pkg | package.azmud.json, plus any assets
///   common/                      Lua modules shared by every session (require, dofile)
///   crash/                       crash and error logs
/// </code>
/// On Linux the same tree follows the XDG Base Directory specification (<see cref="Xdg"/>): the data in
/// <c>~/.local/share/azmud</c>, <c>azMUD.json</c> and <c>layouts/</c> in <c>~/.config/azmud</c>, <c>crash/</c> in
/// <c>~/.local/state/azmud</c> (or where the <c>XDG_*_HOME</c> variables say), unless <c>~/.azMUD</c> already exists.
/// Passwords are never in these files: they go to the macOS Keychain, the Windows Credential Manager or the Secret
/// Service (<see cref="CredentialProfileStore"/>).
/// </summary>
public static class AppPaths
{
    /// <summary>Environment variable that moves <see cref="Home"/> (tests, portable installs).</summary>
    public const string HomeVariable = "AZMUD_HOME";

    /// <summary>Name of the data folder in the user's home directory.</summary>
    public const string HomeFolderName = ".azMUD";

    public const string PreferencesFileName = "azMUD.json";
    public const string SessionsFolderName = "sessions";
    public const string PackagesFolderName = "packages";
    public const string CommonFolderName = "common";
    public const string CrashFolderName = "crash";

    private static string? _home;

    /// <summary>
    /// The root of azMUD's data: <c>$AZMUD_HOME</c>; else on Linux the XDG data folder (<see cref="Xdg"/>); else
    /// <c>~/.azMUD</c>. Read once per process.
    /// </summary>
    public static string Home => _home ??= Layout.Data;

    private static XdgLayout? _layout;

    /// <summary>Where the data, the preferences and the crash logs go (one folder, or the XDG folders on Linux).</summary>
    private static XdgLayout Layout => _layout ??= OperatingSystem.IsLinux() && !IsHomeOverridden
        ? Xdg(Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Directory.Exists)
        : XdgLayout.Single(ResolveHome(Environment.GetEnvironmentVariable(HomeVariable), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));

    /// <summary>The data, preferences and state (crash logs) folders.</summary>
    public sealed record XdgLayout(string Data, string Config, string State)
    {
        /// <summary>Everything in one folder (<c>~/.azMUD</c>, <c>$AZMUD_HOME</c>).</summary>
        public static XdgLayout Single(string home) => new(home, home, home);
    }

    /// <summary>
    /// Linux, the XDG Base Directory specification: sessions and packages in <c>$XDG_DATA_HOME/azmud</c>
    /// (<c>~/.local/share/azmud</c>), the preferences in <c>$XDG_CONFIG_HOME/azmud</c> (<c>~/.config/azmud</c>), crash logs in
    /// <c>$XDG_STATE_HOME/azmud</c> (<c>~/.local/state/azmud</c>); a relative XDG value is ignored, as the spec says. An
    /// existing <c>~/.azMUD</c> (a build before October 2026) keeps being used, all in one folder.
    /// </summary>
    public static XdgLayout Xdg(Func<string, string?> env, string userProfile, Func<string, bool> directoryExists)
    {
        if (string.IsNullOrEmpty(userProfile)) userProfile = Path.GetTempPath();
        var legacy = Path.Combine(userProfile, HomeFolderName);
        if (directoryExists(legacy)) return XdgLayout.Single(legacy);
        string Base(string variable, string fallback) =>
            env(variable) is { Length: > 0 } v && Path.IsPathRooted(v) ? v : Path.Combine(userProfile, fallback);
        return new XdgLayout(
            Path.Combine(Base("XDG_DATA_HOME", Path.Combine(".local", "share")), XdgFolderName),
            Path.Combine(Base("XDG_CONFIG_HOME", ".config"), XdgFolderName),
            Path.Combine(Base("XDG_STATE_HOME", Path.Combine(".local", "state")), XdgFolderName));
    }

    /// <summary>azMUD's folder name inside the XDG folders (lower case, as Linux programs name theirs).</summary>
    public const string XdgFolderName = "azmud";

    /// <summary>True when <c>AZMUD_HOME</c> chose <see cref="Home"/> (the legacy-data migration is then skipped).</summary>
    public static bool IsHomeOverridden => Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 };

    /// <summary>
    /// The data root for an <c>AZMUD_HOME</c> value (<paramref name="overrideValue"/>, may be null) and the user's home
    /// directory: the override when set (<c>~</c> expanded, made absolute), else <c>&lt;home&gt;/.azMUD</c>.
    /// </summary>
    public static string ResolveHome(string? overrideValue, string userProfile)
    {
        if (overrideValue?.Trim() is { Length: > 0 } value)
        {
            if (value == "~" || value.StartsWith("~/", StringComparison.Ordinal) || value.StartsWith("~\\", StringComparison.Ordinal))
                value = Path.Combine(userProfile, value.Length > 2 ? value[2..] : "");
            return Path.GetFullPath(value);
        }
        if (string.IsNullOrEmpty(userProfile)) userProfile = Path.GetTempPath(); // no home directory (a service account)
        return Path.Combine(userProfile, HomeFolderName);
    }

    /// <summary>Same as <see cref="Home"/> (kept for callers written before the <c>~/.azMUD</c> layout).</summary>
    public static string DataDirectory => Home;

    /// <summary>App preferences (<see cref="JsonPreferencesStore"/>).</summary>
    public static string PreferencesFile => Path.Combine(Layout.Config, PreferencesFileName);

    /// <summary>The preferences' folder: <see cref="Home"/>, or <c>$XDG_CONFIG_HOME/azmud</c> on Linux.</summary>
    public static string ConfigDirectory => Layout.Config;

    /// <summary>The session folders (<see cref="NativeProfileStore"/>).</summary>
    public static string SessionsDirectory => Path.Combine(Home, SessionsFolderName);

    /// <summary>The shared package library (<see cref="PackageLibrary"/>).</summary>
    public static string PackagesDirectory => Path.Combine(Home, PackagesFolderName);

    /// <summary>Lua modules available to every session (<c>require</c>/<c>dofile</c> after its own scripts/).</summary>
    public static string CommonDirectory => Path.Combine(Home, CommonFolderName);

    /// <summary>Crash and error logs (<see cref="CrashReporter"/>).</summary>
    public static string CrashDirectory => Path.Combine(Layout.State, CrashFolderName);

    /// <summary>
    /// Where azMUD kept its data before the <c>~/.azMUD</c> layout: <c>ApplicationData/azMUD</c>
    /// (<c>~/Library/Application Support/azMUD</c> on macOS). <see cref="AppDataMigration"/> moves it.
    /// </summary>
    public static string LegacyDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "azMUD");

    /// <summary>The folder a session called <paramref name="sessionName"/> gets by default (no collision handling).</summary>
    public static string SessionDirectory(string sessionName) => Path.Combine(SessionsDirectory, SafeName(sessionName));

    /// <summary>The folder of <paramref name="profile"/>'s session (see <see cref="SessionFolders.For"/>).</summary>
    public static string SessionDirectory(Profile profile) => SessionFolders.For(profile);

    /// <summary>
    /// The docking layout file of <paramref name="profile"/>'s session, <c>sessions/&lt;session&gt;/layout.json</c>. The
    /// folder may not exist yet: create it (<see cref="Directory.CreateDirectory"/>) before writing.
    /// </summary>
    public static string SessionLayoutFile(Profile profile) => SessionFolders.PathsFor(profile).LayoutFile;

    /// <summary>The command history file of <paramref name="profile"/>'s session, <c>sessions/&lt;session&gt;/history.txt</c>.</summary>
    public static string SessionHistoryFile(Profile profile) => SessionFolders.PathsFor(profile).HistoryFile;

    /// <summary>Creates <see cref="Home"/> and its top-level folders. Never throws.</summary>
    public static void EnsureHome(string? home = null)
    {
        home ??= Home;
        var own = string.Equals(Path.GetFullPath(home), Path.GetFullPath(Home), PathComparison);
        try
        {
            // The real data folder: the preferences and crash folders are where the layout puts them (XDG on Linux).
            foreach (var dir in new[] { home, Path.Combine(home, SessionsFolderName), Path.Combine(home, PackagesFolderName),
                         own ? Path.GetDirectoryName(PreferencesFile)! : home, own ? CrashDirectory : Path.Combine(home, CrashFolderName) })
                Directory.CreateDirectory(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"azMUD: could not create {home}: {ex.Message}");
        }
    }

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// A file-system-safe folder name for a session or package name on every platform: invalid characters become
    /// <c>_</c> (<see cref="ProfileStore.ToFileStem"/>), Windows device names get a <c>_</c> suffix, and it is at most
    /// 80 characters. An empty name gives <c>session</c>.
    /// </summary>
    public static string SafeName(string? name)
    {
        var stem = ProfileStore.ToFileStem(string.IsNullOrWhiteSpace(name) ? "session" : name);
        if (stem.Length > 80) stem = stem[..80].TrimEnd('.', ' ');
        if (ReservedNames.Contains(stem.Split('.')[0])) stem += "_";
        return stem;
    }

    /// <summary>
    /// <paramref name="name"/> in <paramref name="folder"/>, matched without regard to case as cMUD's names are: the entry
    /// that exists (a file or a folder, however its case), else the path as given. On a case-sensitive file system (Linux)
    /// "COMBAT" then finds the "combat" package, and saving "Combat" replaces it instead of making a second.
    /// </summary>
    public static string ExistingEntry(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        if (!OperatingSystem.IsLinux() || File.Exists(path) || System.IO.Directory.Exists(path)) return path;
        try
        {
            if (!System.IO.Directory.Exists(folder)) return path;
            return System.IO.Directory.EnumerateFileSystemEntries(folder)
                .FirstOrDefault(e => string.Equals(Path.GetFileName(e), name, StringComparison.OrdinalIgnoreCase)) ?? path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return path;
        }
    }

    /// <summary>File-name comparison of this platform's usual file systems (case-insensitive on macOS and Windows).</summary>
    public static StringComparison PathComparison { get; } =
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>A comparer for full paths (see <see cref="PathComparison"/>).</summary>
    public static StringComparer PathComparer { get; } =
        OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    /// <summary>True when <paramref name="path"/> is <paramref name="directory"/> or inside it.</summary>
    public static bool IsInside(string path, string directory)
    {
        var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var dir = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(full, dir, PathComparison) || full.StartsWith(dir + Path.DirectorySeparatorChar, PathComparison);
    }

    /// <summary>Writes a file atomically (temp file + move) so a crash never leaves a half-written file.</summary>
    public static void WriteAllTextAtomic(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = Path.Combine(Path.GetDirectoryName(path)!, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tmp, contents);
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }
}

/// <summary>The files and folders of one session folder (<c>~/.azMUD/sessions/&lt;session&gt;/</c>).</summary>
public sealed record SessionPaths(string Directory)
{
    public const string ProfileFileName = "session.azmud.json";
    public const string DefaultMapFileName = "map.dbm";
    public const string LayoutFileName = "layout.json";
    public const string HistoryFileName = "history.txt";
    public const string ScriptsFolderName = "scripts";
    public const string LogsFolderName = "logs";
    public const string SoundsFolderName = "sounds";
    public const string DataFolderName = "data";

    /// <summary>The profile (connection and settings), in the native format.</summary>
    public string ProfileFile => Path.Combine(Directory, ProfileFileName);

    /// <summary>Where New Map creates the session's map.</summary>
    public string DefaultMapFile => Path.Combine(Directory, DefaultMapFileName);

    /// <summary>Lua modules (<c>require</c>, <c>dofile</c>).</summary>
    public string Scripts => Path.Combine(Directory, ScriptsFolderName);

    /// <summary>Session logs (#LOG, File › Log).</summary>
    public string Logs => Path.Combine(Directory, LogsFolderName);

    /// <summary>Sounds (#PLAY, MSP).</summary>
    public string Sounds => Path.Combine(Directory, SoundsFolderName);

    /// <summary>zScript's data directory: #FILE/#READ files, #SQLDB and record databases, %getglobal, #LOAD packages.</summary>
    public string Data => Path.Combine(Directory, DataFolderName);

    /// <summary>Reserved for the docking layout.</summary>
    public string LayoutFile => Path.Combine(Directory, LayoutFileName);

    /// <summary>The command history, when it is saved.</summary>
    public string HistoryFile => Path.Combine(Directory, HistoryFileName);

    /// <summary>Creates the folder and its standard subfolders. Never throws.</summary>
    public SessionPaths Ensure()
    {
        try
        {
            foreach (var dir in new[] { Directory, Scripts, Logs, Sounds, Data }) System.IO.Directory.CreateDirectory(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"azMUD: could not create {Directory}: {ex.Message}");
        }
        return this;
    }
}

/// <summary>
/// Which folder each profile uses, so the profile store, the script engines, the mapper and the importers agree
/// (a name collision can give a profile <c>Name (2)</c>), and which folders are in use by an open session, so a
/// rename never moves a folder whose files are open.
/// </summary>
public static class SessionFolders
{
    private static readonly ConditionalWeakTable<Profile, string> Folders = new();
    private static readonly Dictionary<string, int> InUseCounts = new(AppPaths.PathComparer);

    /// <summary>The folder registered for <paramref name="profile"/> (by the profile store or an open session), or null.</summary>
    public static string? Registered(Profile profile) => Folders.TryGetValue(profile, out var f) ? f : null;

    /// <summary>Records the folder of <paramref name="profile"/>.</summary>
    public static void Register(Profile profile, string folder) => Folders.AddOrUpdate(profile, Path.GetFullPath(folder));

    /// <summary>
    /// The folder of <paramref name="profile"/>: the registered one, else <c>&lt;sessionsRoot&gt;/&lt;safe name&gt;</c>
    /// (<see cref="AppPaths.SessionsDirectory"/> by default).
    /// </summary>
    public static string For(Profile profile, string? sessionsRoot = null) =>
        Registered(profile) ?? Path.GetFullPath(Path.Combine(sessionsRoot ?? AppPaths.SessionsDirectory, AppPaths.SafeName(profile.Name)));

    /// <summary>The paths inside the folder of <paramref name="profile"/>.</summary>
    public static SessionPaths PathsFor(Profile profile, string? sessionsRoot = null) => new(For(profile, sessionsRoot));

    /// <summary>Marks <paramref name="folder"/> as in use until the result is disposed (reference counted).</summary>
    public static IDisposable Use(string folder)
    {
        var key = Path.GetFullPath(folder);
        lock (InUseCounts) InUseCounts[key] = InUseCounts.GetValueOrDefault(key) + 1;
        return new Release(key);
    }

    /// <summary>True while an open session (or map) uses <paramref name="folder"/>.</summary>
    public static bool InUse(string folder)
    {
        var key = Path.GetFullPath(folder);
        lock (InUseCounts) return InUseCounts.GetValueOrDefault(key) > 0;
    }

    private sealed class Release(string key) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) != 0) return;
            lock (InUseCounts)
            {
                if (InUseCounts.GetValueOrDefault(key) <= 1) InUseCounts.Remove(key);
                else InUseCounts[key]--;
            }
        }
    }
}

public static class PlatformInfo
{
    public static bool IsMacOS { get; } = OperatingSystem.IsMacOS();
    public static bool IsWindows { get; } = OperatingSystem.IsWindows();

    /// <summary>Default monospace font list (first installed wins).</summary>
    public static string DefaultMonospaceFont { get; } =
        IsMacOS ? "Menlo, Monaco, Courier New"
        : IsWindows ? "Consolas, Cascadia Mono, Courier New"
        : "DejaVu Sans Mono, Liberation Mono, Noto Sans Mono, monospace";

    public static double DefaultFontSize { get; } = IsMacOS ? 13 : 12;

    /// <summary>Label of the primary shortcut modifier (for tooltips and menus).</summary>
    public static string CommandKeyLabel { get; } = IsMacOS ? "⌘" : "Ctrl+";
}
