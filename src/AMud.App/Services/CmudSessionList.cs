using System.Globalization;
using System.Text;
using AMud.Core.Model;
using Microsoft.Data.Sqlite;

namespace AMud.App.Services;

/// <summary>One entry of cMUD's global session list.</summary>
public sealed record CmudSessionEntry(string Name, string Host, int Port, string? Character, string? Password, string? Folder);

/// <summary>
/// Reads cMUD's global session list (<c>sessions.db</c>, in cMUD's data folder) so the sessions dialog can bring the
/// host, port and character of every session over. The schema is not documented, so this is the same heuristic as
/// AMud.Import's session-folder importer: every table with a host column is a session list; the name, port,
/// character, password and folder come from the columns whose names contain <c>name</c>/<c>title</c>, <c>port</c>,
/// <c>char</c>/<c>user</c>/<c>login</c>, <c>pass</c>/<c>pwd</c> and <c>dir</c>/<c>folder</c>/<c>file</c>.
/// </summary>
public static class CmudSessionList
{
    private static readonly byte[] Sqlite3Magic = Encoding.ASCII.GetBytes("SQLite format 3\0");

    /// <summary>The sessions in the file.</summary>
    /// <exception cref="InvalidDataException">The file is not an SQLite 3 database or has no session table.</exception>
    public static IReadOnlyList<CmudSessionEntry> Read(string path)
    {
        if (!IsSqlite3(path)) throw new InvalidDataException($"{Path.GetFileName(path)} is not an SQLite 3 database (cMUD's sessions.db).");
        var result = new List<CmudSessionEntry>();
        var builder = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
        using (var connection = new SqliteConnection(builder.ToString()))
        {
            connection.Open();
            var tables = new List<string>();
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table'";
                using var r = cmd.ExecuteReader();
                while (r.Read()) tables.Add(r.GetString(0));
            }
            foreach (var table in tables)
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = $"SELECT * FROM \"{table.Replace("\"", "\"\"")}\"";
                using var r = cmd.ExecuteReader();
                var columns = Enumerable.Range(0, r.FieldCount).Select(r.GetName).ToList();
                var host = Find(columns, c => c.Contains("host", StringComparison.OrdinalIgnoreCase));
                if (host < 0) continue;
                var port = Find(columns, c => c.Contains("port", StringComparison.OrdinalIgnoreCase));
                var name = Find(columns, c => c.Equals("name", StringComparison.OrdinalIgnoreCase) || c.Equals("title", StringComparison.OrdinalIgnoreCase));
                if (name < 0) name = Find(columns, c => c.Contains("title", StringComparison.OrdinalIgnoreCase) || c.Contains("session", StringComparison.OrdinalIgnoreCase)
                                                        || (c.Contains("name", StringComparison.OrdinalIgnoreCase) && !c.Contains("host", StringComparison.OrdinalIgnoreCase)
                                                            && !c.Contains("char", StringComparison.OrdinalIgnoreCase) && !c.Contains("user", StringComparison.OrdinalIgnoreCase)));
                var character = Find(columns, c => (c.Contains("char", StringComparison.OrdinalIgnoreCase) || c.Contains("user", StringComparison.OrdinalIgnoreCase)
                                                    || c.Contains("login", StringComparison.OrdinalIgnoreCase)) && !c.Contains("host", StringComparison.OrdinalIgnoreCase));
                var password = Find(columns, c => c.Contains("pass", StringComparison.OrdinalIgnoreCase) || c.Contains("pwd", StringComparison.OrdinalIgnoreCase));
                var folder = Find(columns, c => c.Contains("dir", StringComparison.OrdinalIgnoreCase) || c.Contains("folder", StringComparison.OrdinalIgnoreCase)
                                                 || c.Contains("file", StringComparison.OrdinalIgnoreCase));
                while (r.Read())
                {
                    var h = Text(r, host)?.Trim();
                    if (string.IsNullOrEmpty(h)) continue;
                    var p = port >= 0 && int.TryParse(Text(r, port), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 65536 ? n : 23;
                    var title = Text(r, name)?.Trim();
                    result.Add(new CmudSessionEntry(string.IsNullOrEmpty(title) ? h : title, h, p, Blank(Text(r, character)), Blank(Text(r, password)),
                        Blank(Text(r, folder))));
                }
            }
        }
        SqliteConnection.ClearAllPools();
        if (result.Count == 0) throw new InvalidDataException($"No sessions found in {Path.GetFileName(path)}.");
        return result;
    }

    /// <summary>
    /// Adds a profile for every entry whose name is not in <paramref name="library"/> yet (a saved password goes to the
    /// credential store with the profile, through the library's store). Returns the profiles added.
    /// </summary>
    public static IReadOnlyList<Profile> Import(IEnumerable<CmudSessionEntry> entries, ProfileLibrary library)
    {
        var added = new List<Profile>();
        foreach (var e in entries)
        {
            if (library.Find(e.Name) is not null) continue;
            var profile = new Profile { Name = e.Name, Host = e.Host, Port = e.Port, Character = e.Character };
            if (e.Password is { Length: > 0 } pw)
            {
                profile.Password = pw;
                profile.SavePassword = true;
            }
            if (e.Folder is { Length: > 0 } folder) profile.Options["cmud.sessionFolder"] = folder;
            added.Add(library.Add(profile));
        }
        return added;
    }

    private static int Find(List<string> columns, Func<string, bool> match) => columns.FindIndex(c => match(c));

    private static string? Text(SqliteDataReader r, int column) =>
        column < 0 || r.IsDBNull(column) ? null : Convert.ToString(r.GetValue(column), CultureInfo.InvariantCulture);

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static bool IsSqlite3(string path)
    {
        try
        {
            using var f = File.OpenRead(path);
            var header = new byte[Sqlite3Magic.Length];
            return f.Read(header, 0, header.Length) == header.Length && header.AsSpan().SequenceEqual(Sqlite3Magic);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
