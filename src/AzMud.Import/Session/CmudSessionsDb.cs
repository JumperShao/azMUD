using System.Globalization;
using AzMud.Import.Package;
using Microsoft.Data.Sqlite;

namespace AzMud.Import.Session;

/// <summary>One session of cMUD's global session list.</summary>
/// <param name="Name">The session's title.</param>
/// <param name="Host">Host name.</param>
/// <param name="Port">Port (23 when the list has none).</param>
/// <param name="Character">Character name, if stored.</param>
/// <param name="Password">Saved password, if stored in clear (never logged).</param>
/// <param name="PackagePath">The session package as cMUD recorded it (a Windows path), if known.</param>
/// <param name="Folder">The session folder: the package's folder when it exists on this machine, else the folder of the same
/// name next to <c>sessions.db</c> when that exists, else the recorded value.</param>
/// <param name="LastConnected">When the session last connected (<c>chardb.LastTime</c>, cMUD's local time), if recorded.</param>
/// <param name="TotalSeconds">How long it has been connected in all (<c>chardb.Secs</c>, cMUD's Total Time), 0 if not recorded.</param>
/// <param name="PromptPassword">Edit Session's "Prompt for password" (<c>chardb.PromptPass</c>, <c>Y</c>/<c>N</c> in the 2021 file).</param>
public sealed record CmudSessionRecord(string Name, string Host, int Port, string? Character, string? Password, string? PackagePath, string? Folder,
    DateTime? LastConnected = null, long TotalSeconds = 0, bool PromptPassword = false);

/// <summary>
/// Reads cMUD's global session list, <c>sessions.db</c> in cMUD's data folder. cMUD 3.x's schema (VERIFIED from the
/// user's 2021 file, docs/formats/cmud-other-files.md §8): table <c>chardb</c> has one row per session (<c>Title</c>,
/// <c>CharName</c>, <c>Host</c>, <c>Port</c>, <c>Password</c>, <c>Filename</c> = the package, <c>hostid</c> → <c>hosts.id</c>),
/// and table <c>hosts</c> the host list (<c>host</c>, <c>port</c>, <c>username</c>, <c>password</c>, <c>title</c>). A session
/// whose own <c>Host</c> is empty uses its <c>hosts</c> row. Files without <c>chardb</c> are read heuristically: every table
/// with a host column is a session list.
/// </summary>
public static class CmudSessionsDb
{
    /// <summary>The sessions in the file.</summary>
    /// <exception cref="InvalidDataException">The file is not an SQLite 3 database or has no session table.</exception>
    public static IReadOnlyList<CmudSessionRecord> Read(string path)
    {
        if (!File.Exists(path) || SqliteFiles.Detect(path, out _) != SqliteFiles.Kind.Sqlite3)
            throw new InvalidDataException($"{Path.GetFileName(path)} is not an SQLite 3 database (cMUD's sessions.db).");
        List<CmudSessionRecord> result;
        try
        {
            using var connection = SqliteFiles.OpenReadOnly(path);
            var tables = new List<string>();
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table'";
                using var r = cmd.ExecuteReader();
                while (r.Read()) tables.Add(r.GetString(0));
            }
            result = tables.Any(t => t.Equals("chardb", StringComparison.OrdinalIgnoreCase))
                ? ReadCmud3(connection, tables, Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".")
                : ReadHeuristic(connection, tables);
        }
        catch (SqliteException ex)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)} could not be read: {ex.Message}", ex);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
        }
        if (result.Count == 0) throw new InvalidDataException($"No sessions found in {Path.GetFileName(path)}.");
        return result;
    }

    private static List<CmudSessionRecord> ReadCmud3(SqliteConnection connection, List<string> tables, string dataFolder)
    {
        var hosts = new Dictionary<long, Dictionary<string, object?>>();
        if (tables.Any(t => t.Equals("hosts", StringComparison.OrdinalIgnoreCase)))
            foreach (var h in SqliteFiles.ReadAll(connection, "hosts"))
                if (Int(Get(h, "id")) is { } id) hosts[id] = h;
        var result = new List<CmudSessionRecord>();
        foreach (var row in SqliteFiles.ReadAll(connection, "chardb"))
        {
            var hostRow = Int(Get(row, "hostid")) is { } hid && hosts.TryGetValue(hid, out var hr) ? hr : null;
            var host = Blank(Text(Get(row, "Host"))) ?? Blank(Text(hostRow is null ? null : Get(hostRow, "host")));
            if (host is null) continue;
            var port = Int(Get(row, "Port")) is > 0 and < 65536 and var p ? (int)p
                : Int(hostRow is null ? null : Get(hostRow, "port")) is > 0 and < 65536 and var hp ? (int)hp : 23;
            var title = Blank(Text(Get(row, "Title"))) ?? Blank(Text(Get(row, "cName"))) ?? host;
            var character = Blank(Text(Get(row, "CharName"))) ?? Blank(Text(hostRow is null ? null : Get(hostRow, "username")));
            var password = Blank(Text(Get(row, "Password"))) ?? Blank(Text(hostRow is null ? null : Get(hostRow, "password")));
            var package = Blank(Text(Get(row, "Filename")));
            var last = Time(Get(row, "LastTime"));
            var seconds = Int(Get(row, "Secs")) is { } secs and > 0 ? secs : 0;
            var prompt = Text(Get(row, "PromptPass"))?.Trim().ToUpperInvariant() is "Y" or "YES" or "T" or "TRUE" or "1" or "-1";
            result.Add(new CmudSessionRecord(title, host, port, character, password, package, SessionFolder(package, dataFolder), last, seconds, prompt));
        }
        return result;
    }

    /// <summary>
    /// The folder of a session package recorded as <paramref name="package"/> (a Windows path such as
    /// <c>C:\Users\…\CMUD\Aardwolf\Aardwolf.pkg</c>): that folder when it exists here, else the folder of the same name in
    /// <paramref name="dataFolder"/> (cMUD's data folder copied to another machine), else the recorded folder.
    /// </summary>
    internal static string? SessionFolder(string? package, string dataFolder)
    {
        if (package is null) return null;
        var parts = package.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return null;
        var recorded = package[..Math.Max(package.LastIndexOfAny(['\\', '/']), 0)];
        if (Directory.Exists(recorded)) return recorded;
        var local = Path.Combine(dataFolder, parts[^2]);
        return Directory.Exists(local) ? local : recorded;
    }

    private static List<CmudSessionRecord> ReadHeuristic(SqliteConnection connection, List<string> tables)
    {
        var result = new List<CmudSessionRecord>();
        foreach (var table in tables)
        {
            var rows = SqliteFiles.ReadAll(connection, table);
            if (rows.Count == 0) continue;
            var columns = rows[0].Keys.ToList();
            var host = Find(columns, c => c.Contains("host", StringComparison.OrdinalIgnoreCase) && !c.EndsWith("id", StringComparison.OrdinalIgnoreCase));
            if (host is null) continue;
            var port = Find(columns, c => c.Contains("port", StringComparison.OrdinalIgnoreCase));
            var name = Find(columns, c => c.Equals("name", StringComparison.OrdinalIgnoreCase) || c.Equals("title", StringComparison.OrdinalIgnoreCase))
                       ?? Find(columns, c => c.Contains("title", StringComparison.OrdinalIgnoreCase) || c.Contains("session", StringComparison.OrdinalIgnoreCase)
                                             || (c.Contains("name", StringComparison.OrdinalIgnoreCase) && !c.Contains("host", StringComparison.OrdinalIgnoreCase)
                                                 && !c.Contains("char", StringComparison.OrdinalIgnoreCase) && !c.Contains("user", StringComparison.OrdinalIgnoreCase)));
            var character = Find(columns, c => (c.Contains("char", StringComparison.OrdinalIgnoreCase) || c.Contains("user", StringComparison.OrdinalIgnoreCase)
                                                || c.Contains("login", StringComparison.OrdinalIgnoreCase)) && !c.Contains("host", StringComparison.OrdinalIgnoreCase));
            var password = Find(columns, c => c.Contains("pass", StringComparison.OrdinalIgnoreCase) || c.Contains("pwd", StringComparison.OrdinalIgnoreCase));
            var folder = Find(columns, c => c.Contains("dir", StringComparison.OrdinalIgnoreCase) || c.Contains("folder", StringComparison.OrdinalIgnoreCase)
                                             || c.Contains("file", StringComparison.OrdinalIgnoreCase));
            foreach (var row in rows)
            {
                var h = Blank(Text(Get(row, host)));
                if (h is null) continue;
                var p = port is not null && Int(Get(row, port)) is > 0 and < 65536 and var n ? (int)n : 23;
                var f = folder is null ? null : Blank(Text(Get(row, folder)));
                result.Add(new CmudSessionRecord(Blank(Text(name is null ? null : Get(row, name))) ?? h, h, p,
                    character is null ? null : Blank(Text(Get(row, character))), password is null ? null : Blank(Text(Get(row, password))),
                    f is not null && f.EndsWith(".pkg", StringComparison.OrdinalIgnoreCase) ? f : null, f));
            }
        }
        return result;
    }

    private static string? Find(List<string> columns, Func<string, bool> match) => columns.FirstOrDefault(match);

    private static object? Get(Dictionary<string, object?> row, string column) =>
        row.FirstOrDefault(kv => kv.Key.Equals(column, StringComparison.OrdinalIgnoreCase)).Value;

    private static string? Text(object? v) => v is null or DBNull ? null : Convert.ToString(v, CultureInfo.InvariantCulture);

    private static long? Int(object? v) =>
        long.TryParse(Text(v), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>A <c>TIMESTAMP</c> column (<c>2021-04-29 02:54:04</c>, the local time of the machine cMUD ran on), or null.</summary>
    private static DateTime? Time(object? v) => v switch
    {
        DateTime d => DateTime.SpecifyKind(d, DateTimeKind.Local),
        _ when Blank(Text(v)) is { } text && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var parsed) => parsed,
        _ => null,
    };
}
