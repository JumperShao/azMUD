using System.Text;

namespace AzMud.App.Services;

/// <summary>Where azMUD keeps its data, as chosen in Preferences › Application › Data directory.</summary>
public enum DataLocationMode
{
    /// <summary>The user's existing data: <c>~/.azMUD</c> (or the XDG folders on Linux). Kept for upgrades.</summary>
    UserHome,

    /// <summary>A <c>data</c> folder next to the application (a portable install).</summary>
    AppDirectory,

    /// <summary>A folder the user picked.</summary>
    Custom,
}

/// <summary>The saved data-directory choice. <paramref name="CustomPath"/> is only used for <see cref="DataLocationMode.Custom"/>.</summary>
public sealed record DataLocationSetting(DataLocationMode Mode, string? CustomPath = null)
{
    public static DataLocationSetting UserHome { get; } = new(DataLocationMode.UserHome);
    public static DataLocationSetting AppDirectory { get; } = new(DataLocationMode.AppDirectory);
    public static DataLocationSetting Custom(string path) => new(DataLocationMode.Custom, path);
}

/// <summary>What copying the data into the new folder did.</summary>
public sealed record DataCopyReport(int Copied, int Skipped, IReadOnlyList<string> Problems)
{
    public bool Ok => Problems.Count == 0;
}

/// <summary>
/// The data-directory setting and the bootstrap that applies it before anything caches a path.
/// <para>
/// The choice cannot live in <c>azMUD.json</c>: that file is <em>inside</em> the data directory it selects, and
/// <see cref="AppPaths"/> fixes every path early in startup. So the choice is saved in a small file in the user's home
/// directory (outside any data directory), and <see cref="ApplyAtStartup"/> turns it into <c>AZMUD_HOME</c> before the
/// crash reporter — the first consumer of <see cref="AppPaths"/> — runs. A user-supplied <c>AZMUD_HOME</c> still wins
/// (portable installs and tests rely on that).
/// </para>
/// </summary>
public static class DataLocation
{
    /// <summary>Name of the bootstrap file in the user's home directory.</summary>
    public const string LocationFileName = ".azmud-data-location";

    /// <summary>Name of the data folder inside the application's install directory.</summary>
    public const string AppDataFolderName = "data";

    /// <summary>A fresh install keeps its data with the application; an existing user directory is never abandoned.</summary>
    public static DataLocationSetting Default => DataLocationSetting.AppDirectory;

    /// <summary>
    /// Test hook: redirects <see cref="LocationFile"/> into the temporary test home. Production code never sets it.
    /// The tests must not read the real user's saved choice (they do not start through Program.Main,
    /// so nothing else isolates it).
    /// </summary>
    public static string? LocationFileOverride { get; set; }

    /// <summary>
    /// Test hook: redirects the user profile used for the default-data check. Production code never sets it.
    /// </summary>
    public static string? UserProfileOverride { get; set; }

    /// <summary>The bootstrap file: always in the user profile, never inside a data directory.</summary>
    public static string LocationFile => LocationFileOverride ?? Path.Combine(UserProfile, LocationFileName);

    private static string UserProfile => UserProfileOverride ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The install directory the app runs from (single-file publish: the folder holding azMUD.exe).</summary>
    public static string InstallDirectory => Path.GetFullPath(AppContext.BaseDirectory);

    /// <summary>
    /// True when the user already has an azMUD data directory (an empty folder is a fresh install). Linux may use the
    /// XDG folders, so all three are checked; an unreadable existing folder counts as data rather than silently moving on.
    /// </summary>
    public static bool HasExistingUserData(string? userProfile = null)
    {
        userProfile ??= UserProfile;
        var layout = OperatingSystem.IsLinux()
            ? AppPaths.Xdg(Environment.GetEnvironmentVariable, userProfile, Directory.Exists)
            : AppPaths.XdgLayout.Single(AppPaths.ResolveHome(null, userProfile));
        return ContainsData(layout.Data) || ContainsData(layout.Config) || ContainsData(layout.State);
    }

    private static bool ContainsData(string path)
    {
        try
        {
            return Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true; // better to keep the old folder than to treat an unreadable one as empty
        }
    }

    private static DataLocationSetting DefaultFor(string userProfile) =>
        HasExistingUserData(userProfile) ? DataLocationSetting.UserHome : Default;

    /// <summary>
    /// Applies the saved choice before <see cref="AppPaths"/> is first touched. Call at the very start of
    /// <c>Program.Main</c>. An explicit <c>AZMUD_HOME</c> wins, so portable installs and the test suite are unaffected.
    /// </summary>
    public static void ApplyAtStartup()
    {
        if (Environment.GetEnvironmentVariable(AppPaths.HomeVariable) is { Length: > 0 }) return;
        if (ResolveHome(Read()) is { } home)
            Environment.SetEnvironmentVariable(AppPaths.HomeVariable, home);
    }

    /// <summary>The data directory a choice resolves to; null means the platform default (no <c>AZMUD_HOME</c>).</summary>
    public static string? ResolveHome(DataLocationSetting setting) =>
        ResolveHome(setting, UserProfile, InstallDirectory);

    /// <summary>Pure form of <see cref="ResolveHome(DataLocationSetting)"/>, for tests and other profiles.</summary>
    public static string? ResolveHome(DataLocationSetting setting, string userProfile, string installDirectory)
    {
        switch (setting.Mode)
        {
            case DataLocationMode.AppDirectory:
                var app = Path.Combine(installDirectory, AppDataFolderName);
                return string.IsNullOrEmpty(userProfile) ? Path.GetFullPath(app) : Path.GetFullPath(app);
            case DataLocationMode.Custom:
                var path = setting.CustomPath?.Trim();
                if (string.IsNullOrEmpty(path)) return null;
                if (path is "~" or "~/.." || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal))
                    path = Path.Combine(userProfile, path.Length > 2 ? path[2..] : "");
                return Path.GetFullPath(path);
            default:
                return null;
        }
    }

    /// <summary>
    /// The folder a choice uses, including the platform default when it is <see cref="DataLocationMode.UserHome"/>
    /// (for which <see cref="ResolveHome(DataLocationSetting)"/> returns null, meaning "no override").
    /// </summary>
    public static string EffectivePath(DataLocationSetting setting) =>
        ResolveHome(setting) ?? AppPaths.ResolveHome(null, UserProfile);

    /// <summary>
    /// Reads the bootstrap file. A missing or damaged file means "keep existing user data, otherwise use the app folder".
    /// </summary>
    public static DataLocationSetting Read(string? file = null, string? userProfile = null)
    {
        file ??= LocationFile;
        userProfile ??= UserProfile;
        var fallback = DefaultFor(userProfile);
        try
        {
            if (!File.Exists(file)) return fallback;
            var mode = fallback.Mode;
            string? custom = null;
            foreach (var line in File.ReadAllLines(file))
            {
                var eq = line.IndexOf('=');
                if (eq < 0) continue;
                var key = line[..eq].Trim();
                var value = line[(eq + 1)..].Trim();
                if (key.Equals("mode", StringComparison.OrdinalIgnoreCase))
                    mode = value.ToLowerInvariant() switch
                    {
                        "app" or "appdirectory" => DataLocationMode.AppDirectory,
                        "custom" => DataLocationMode.Custom,
                        "user" or "userhome" => DataLocationMode.UserHome,
                        _ => fallback.Mode,
                    };
                else if (key.Equals("path", StringComparison.OrdinalIgnoreCase))
                    custom = value;
            }
            if (mode == DataLocationMode.Custom && string.IsNullOrEmpty(custom)) return fallback;
            return new DataLocationSetting(mode, mode == DataLocationMode.Custom ? custom : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return fallback;
        }
    }

    /// <summary>Writes the bootstrap file (creating or replacing it). Throws on I/O errors so the UI can report them.</summary>
    public static void Write(DataLocationSetting setting, string? file = null)
    {
        file ??= LocationFile;
        var text = new StringBuilder()
            .Append("mode=")
            .Append(setting.Mode switch
            {
                DataLocationMode.AppDirectory => "app",
                DataLocationMode.Custom => "custom",
                _ => "user",
            })
            .Append('\n')
            .Append("path=")
            .Append(setting.Mode == DataLocationMode.Custom ? setting.CustomPath ?? "" : "")
            .Append('\n')
            .ToString();
        File.WriteAllText(file, text, Encoding.UTF8);
    }

    /// <summary>
    /// Copies <paramref name="source"/> into <paramref name="target"/> without overwriting files that are already
    /// there (so switching back never loses newer data). Refuses a target inside the source. Never throws.
    /// </summary>
    public static DataCopyReport CopyData(string source, string target)
    {
        var problems = new List<string>();
        int copied = 0, skipped = 0;
        try
        {
            source = Path.GetFullPath(source);
            target = Path.GetFullPath(target);
            if (string.Equals(source, target, AppPaths.PathComparison))
                return new DataCopyReport(0, 0, problems);
            if (IsInside(target, source))
            {
                problems.Add("The new folder is inside the current data folder; pick a different one.");
                return new DataCopyReport(0, 0, problems);
            }
            if (!Directory.Exists(source)) return new DataCopyReport(0, 0, problems);

            Directory.CreateDirectory(target);
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, file);
                var destination = Path.Combine(target, relative);
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    if (File.Exists(destination)) { skipped++; continue; }
                    File.Copy(file, destination);
                    copied++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    problems.Add($"{relative}: {ex.Message}");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            problems.Add(ex.Message);
        }
        return new DataCopyReport(copied, skipped, problems);
    }

    /// <summary>True when <paramref name="candidate"/> is <paramref name="directory"/> or below it.</summary>
    private static bool IsInside(string candidate, string directory) =>
        string.Equals(candidate, directory, AppPaths.PathComparison) ||
        candidate.StartsWith(directory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, AppPaths.PathComparison);

    /// <summary>A short, human-readable description of a choice and the folder it uses.</summary>
    public static string Describe(DataLocationSetting setting)
    {
        var home = ResolveHome(setting);
        return setting.Mode switch
        {
            DataLocationMode.AppDirectory => $"Application folder: {home}",
            DataLocationMode.Custom => $"Custom folder: {home}",
            _ => "User home directory",
        };
    }
}
