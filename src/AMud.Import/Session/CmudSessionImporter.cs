using AMud.Core.Model;
using AMud.Import.Cmud;
using AMud.Import.Package;
using Microsoft.Data.Sqlite;

namespace AMud.Import.Session;

/// <summary>
/// Imports a cMUD session directory (e.g. <c>My Games/CMUD/aardwolf/</c>) as one <see cref="Profile"/>: the session package
/// (<c>&lt;mud&gt;.pkg</c>), the map database path, mapper preferences (<c>.ini</c>), and connection details where they can be
/// found (see docs/formats/cmud-other-files.md).
/// </summary>
/// <remarks>
/// cMUD keeps a session's host and port in its global session list, not in the session folder. They are taken from the
/// primary window's <c>&lt;host&gt;/&lt;Port&gt;</c> options when set, otherwise from a <c>sessions.db</c> found in the folder or
/// up to two parent folders (heuristic, UNVERIFIED schema: any table with host and port columns); otherwise a
/// <see cref="ImportWarningCodes.MissingConnection"/> warning is reported.
/// </remarks>
public static class CmudSessionImporter
{
    /// <summary><see cref="Profile.Options"/> key prefix for the per-session mapper preferences (<c>&lt;mud&gt;.ini</c>).</summary>
    public const string SessionIniPrefix = "cmud.sessionIni.";

    /// <summary><see cref="Profile.Options"/> key prefix for the per-map preferences (<c>&lt;map&gt;.ini</c>).</summary>
    public const string MapIniPrefix = "cmud.mapIni.";

    /// <summary>True when the directory contains a cMUD session package.</summary>
    public static bool IsSessionFolder(string directory) =>
        Directory.Exists(directory) && FindPackage(directory, out _) is not null;

    /// <summary>Imports a session directory.</summary>
    /// <exception cref="SettingsImportException">No usable package in the folder.</exception>
    public static SettingsImportResult ImportFolder(string directory, CmudImportOptions? options = null)
    {
        var dir = Path.GetFullPath(directory);
        var pkg = FindPackage(dir, out var legacyOnly)
                  ?? throw (legacyOnly is not null
                      ? new UnsupportedLegacyPackageException(legacyOnly, "** This file contains an SQLite 2 database **")
                      : new SettingsImportException($"No cMUD package (.pkg) found in {dir}.", dir));

        var pkgResult = CmudPackageReader.Read(pkg, options);
        var profile = pkgResult.Profile;
        var warnings = new ImportWarningList();
        warnings.AddRange(pkgResult.Warnings);
        var stem = Path.GetFileNameWithoutExtension(pkg);
        var files = Directory.GetFiles(dir);
        string? Find(string name) => files.FirstOrDefault(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));

        // Session mapper preferences.
        if (Find(stem + ".ini") is { } sessionIni) AddIni(profile, IniFile.Load(sessionIni), SessionIniPrefix);

        // Map database.
        string? mapPath = null;
        if (profile.MapFile is { Length: > 0 } mf)
        {
            mapPath = Find(Path.GetFileName(mf)) ?? (Path.IsPathRooted(mf) && File.Exists(mf) ? mf : null);
            if (mapPath is null)
                warnings.Warn(ImportWarningCodes.MissingConnection, $"map database '{mf}' referenced by the package was not found in {dir}.");
        }
        else
        {
            var maps = files.Where(f => f.EndsWith(".dbm", StringComparison.OrdinalIgnoreCase)).ToList();
            if (maps.Count == 1)
            {
                mapPath = maps[0];
                warnings.Info(ImportWarningCodes.MissingConnection, $"package names no map; using the only map in the folder, {Path.GetFileName(mapPath)}.");
            }
        }
        if (mapPath is not null)
        {
            profile.MapFile = mapPath;
            if (Find(Path.GetFileNameWithoutExtension(mapPath) + ".ini") is { } mapIni &&
                !string.Equals(mapIni, Find(stem + ".ini"), StringComparison.OrdinalIgnoreCase))
                AddIni(profile, IniFile.Load(mapIni), MapIniPrefix);
        }

        // Descriptive files.
        if (Find(stem + ".txt") is { } txt) profile.Options["cmud.description"] = File.ReadAllText(txt).Trim();
        if (Find(stem + ".gif") is { } gif) profile.Options["cmud.icon"] = gif; // the session's picture (SessionIcon is config 51)
        if (Find(stem + ".xly") is { } xly) profile.Options["cmud.layoutFile"] = xly;
        if (Find(stem + ".tbz") is { } tbz) profile.Options["cmud.toolbarFile"] = tbz;
        profile.Options["cmud.sessionFolder"] = dir;
        profile.Options["cmud.package"] = pkg;

        if (string.IsNullOrEmpty(profile.Host) && !TryReadSessionsDb(dir, stem, profile, warnings))
            warnings.Warn(ImportWarningCodes.MissingConnection,
                "host/port not found: cMUD stores them in its global session list (sessions.db), which is not in this folder. Set them in the profile.");

        return new SettingsImportResult(SettingsFormat.CmudSessionFolder, dir, profile, pkgResult.Data, warnings);
    }

    private static void AddIni(Profile profile, IniFile ini, string prefix)
    {
        foreach (var (section, key, value) in ini.All()) profile.Options[$"{prefix}{section}.{key}"] = value;
    }

    /// <summary>The session package: <c>&lt;folder&gt;.pkg</c>, else the only / largest non-backup SQLite 3 package.</summary>
    internal static string? FindPackage(string dir, out string? legacyOnly)
    {
        legacyOnly = null;
        if (!Directory.Exists(dir)) return null;
        var pkgs = Directory.GetFiles(dir, "*.pkg")
            .Where(p => !Path.GetFileNameWithoutExtension(p).EndsWith("_bak", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var sqlite3 = pkgs.Where(p => SafeDetect(p) == SqliteFiles.Kind.Sqlite3).ToList();
        if (sqlite3.Count == 0)
        {
            legacyOnly = pkgs.FirstOrDefault(p => SafeDetect(p) == SqliteFiles.Kind.Sqlite2);
            return null;
        }
        var folderName = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return sqlite3.FirstOrDefault(p => string.Equals(Path.GetFileNameWithoutExtension(p), folderName, StringComparison.OrdinalIgnoreCase))
               ?? sqlite3.OrderByDescending(p => new FileInfo(p).Length).First();
    }

    private static SqliteFiles.Kind SafeDetect(string path)
    {
        try { return SqliteFiles.Detect(path, out _); }
        catch (IOException) { return SqliteFiles.Kind.NotSqlite; } // locked or vanished: not a usable package
        catch (UnauthorizedAccessException) { return SqliteFiles.Kind.NotSqlite; }
    }

    private static bool TryReadSessionsDb(string dir, string stem, Profile profile, ImportWarningList w)
    {
        var d = new DirectoryInfo(dir);
        for (var depth = 0; d is not null && depth < 3; depth++, d = d.Parent)
        {
            var db = d.GetFiles().FirstOrDefault(f => string.Equals(f.Name, "sessions.db", StringComparison.OrdinalIgnoreCase));
            if (db is null || SqliteFiles.Detect(db.FullName, out _) != SqliteFiles.Kind.Sqlite3) continue;
            try
            {
                using var conn = SqliteFiles.OpenReadOnly(db.FullName);
                using var tables = conn.CreateCommand();
                tables.CommandText = "SELECT name FROM sqlite_master WHERE type='table'";
                var names = new List<string>();
                using (var r = tables.ExecuteReader()) while (r.Read()) names.Add(r.GetString(0));
                foreach (var t in names)
                {
                    var rows = SqliteFiles.ReadAll(conn, t);
                    if (rows.Count == 0 || !rows[0].Keys.Any(k => k.Contains("host", StringComparison.OrdinalIgnoreCase))) continue;
                    var match = rows.FirstOrDefault(row => row.Values.OfType<string>().Any(v =>
                        v.Contains(stem, StringComparison.OrdinalIgnoreCase) || v.Contains(profile.Name, StringComparison.OrdinalIgnoreCase)));
                    if (match is null) continue;
                    var host = match.FirstOrDefault(kv => kv.Key.Contains("host", StringComparison.OrdinalIgnoreCase)).Value as string;
                    var portObj = match.FirstOrDefault(kv => kv.Key.Contains("port", StringComparison.OrdinalIgnoreCase)).Value;
                    if (string.IsNullOrWhiteSpace(host)) continue;
                    profile.Host = host.Trim();
                    if (CmudInt.FromDb(portObj).Or(0) is > 0 and < 65536 and var port) profile.Port = (int)port;
                    // Auto-login details, if the list has them (column names are a heuristic too).
                    string? Column(params string[] parts) => match.FirstOrDefault(kv =>
                        parts.Any(p => kv.Key.Contains(p, StringComparison.OrdinalIgnoreCase)) && kv.Value is string { Length: > 0 }).Value as string;
                    if (profile.Character is null && Column("char", "user", "login") is { } character) profile.Character = character;
                    if (profile.Password is null && Column("pass", "pwd") is { } password) profile.Password = password;
                    w.Info(ImportWarningCodes.MissingConnection, $"host/port read from {db.FullName} table '{t}' (heuristic; schema unverified).");
                    return true;
                }
            }
            catch (SqliteException ex)
            {
                w.Info(ImportWarningCodes.MissingConnection, $"could not read {db.FullName}: {ex.Message}");
            }
        }
        return false;
    }
}
