using AMud.Core.Model;
using AMud.Import.Session;

namespace AMud.App.Services;

/// <summary>One entry of cMUD's global session list.</summary>
public sealed record CmudSessionEntry(string Name, string Host, int Port, string? Character, string? Password, string? Folder);

/// <summary>
/// Reads cMUD's global session list (<c>sessions.db</c>, in cMUD's data folder) so the sessions dialog can bring the
/// host, port and character of every session over, with AMud.Import's <see cref="CmudSessionsDb"/> (cMUD 3.x's
/// <c>chardb</c> + <c>hosts</c> tables; other files heuristically).
/// </summary>
public static class CmudSessionList
{
    /// <summary>The sessions in the file.</summary>
    /// <exception cref="InvalidDataException">The file is not an SQLite 3 database or has no session table.</exception>
    public static IReadOnlyList<CmudSessionEntry> Read(string path) =>
        CmudSessionsDb.Read(path).Select(s => new CmudSessionEntry(s.Name, s.Host, s.Port, s.Character, s.Password, s.Folder)).ToList();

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
}
