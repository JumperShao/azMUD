using AzMud.Core.Model;

namespace AzMud.App.Services;

/// <summary>
/// cMUD's folders in the sessions list ("You can create folders to organize your session icons"): a session's folder is
/// a path of folder names (<c>Aardwolf/Alts</c>; empty: the top of the list), kept in the profile's options under
/// <see cref="Key"/>. Empty folders are kept in the preferences (<see cref="AppPreferences.SessionFolders"/>).
/// </summary>
public static class SessionListFolders
{
    public const string Key = "azmud.listFolder";

    /// <summary>The session's folder ("" at the top).</summary>
    public static string Get(Profile profile) => profile.Options.TryGetValue(Key, out var path) ? Normalize(path) : "";

    /// <summary>Puts the session in <paramref name="path"/> ("" or null: the top).</summary>
    public static void Set(Profile profile, string? path)
    {
        path = Normalize(path);
        if (path.Length == 0) profile.Options.Remove(Key);
        else profile.Options[Key] = path;
    }

    /// <summary>The path with its names trimmed and empty names dropped (<c> A / /B </c> → <c>A/B</c>).</summary>
    public static string Normalize(string? path) =>
        string.Join('/', (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>The folder that holds <paramref name="path"/> ("" for a top folder).</summary>
    public static string Parent(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash < 0 ? "" : path[..slash];
    }

    /// <summary>The folder's own name (the last part of its path).</summary>
    public static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary><paramref name="name"/> inside <paramref name="parent"/>.</summary>
    public static string Combine(string parent, string name) => Normalize(parent.Length == 0 ? name : parent + "/" + name);

    /// <summary>True when <paramref name="path"/> is <paramref name="folder"/> or inside it.</summary>
    public static bool IsWithin(string path, string folder) =>
        folder.Length == 0 || path.Equals(folder, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary><paramref name="path"/> with its <paramref name="from"/> part replaced by <paramref name="to"/> (a folder renamed or moved).</summary>
    public static string Rebase(string path, string from, string to) =>
        path.Equals(from, StringComparison.OrdinalIgnoreCase) ? to : Normalize(to + path[from.Length..]);
}
