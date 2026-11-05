using System.Globalization;
using System.Runtime.Versioning;
using AzMud.Core.Model;

namespace AzMud.App.Services;

/// <summary>One saved PuTTY session: its name, host, port and protocol (<c>telnet</c>, <c>raw</c>, <c>ssh</c>...).</summary>
public sealed record PuttySession(string Name, string Host, int Port, string Protocol, string? User)
{
    /// <summary>A MUD can be reached this way: telnet or a raw socket (not SSH, serial or rlogin).</summary>
    public bool IsMudProtocol => Protocol is "telnet" or "raw";
}

/// <summary>
/// cMUD's File › Import from Putty: PuTTY's saved sessions become azMUD sessions. PuTTY keeps them in the registry
/// (<c>HKCU\Software\SimonTatham\PuTTY\Sessions</c>) on Windows and as <c>key=value</c> files in
/// <c>~/.putty/sessions</c> elsewhere; the session names are URL-encoded (<c>My%20MUD</c>) in both.
/// </summary>
public static class PuttySessions
{
    /// <summary>PuTTY's session folder on macOS and Linux.</summary>
    public static string SessionsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".putty", "sessions");

    /// <summary>This machine's PuTTY sessions (none when PuTTY has saved none).</summary>
    public static IReadOnlyList<PuttySession> ReadInstalled() =>
        OperatingSystem.IsWindows() ? ReadRegistry() : ReadDirectory(SessionsDirectory);

    /// <summary>The sessions saved as files in <paramref name="directory"/> (PuTTY's Unix store).</summary>
    public static IReadOnlyList<PuttySession> ReadDirectory(string directory)
    {
        if (!Directory.Exists(directory)) return [];
        var result = new List<PuttySession>();
        foreach (var file in Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal))
        {
            Dictionary<string, string> values;
            try
            {
                values = ParseFile(File.ReadAllLines(file));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            if (FromValues(Path.GetFileName(file), values) is { } session) result.Add(session);
        }
        return result;
    }

    /// <summary>A PuTTY session file's <c>key=value</c> lines.</summary>
    public static Dictionary<string, string> ParseFile(IEnumerable<string> lines)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var eq = line.IndexOf('=');
            if (eq > 0) values[line[..eq].Trim()] = line[(eq + 1)..];
        }
        return values;
    }

    /// <summary>
    /// The session stored under <paramref name="storedName"/> (URL-encoded) with these values; null when it has no host
    /// (PuTTY's "Default Settings" usually has none).
    /// </summary>
    public static PuttySession? FromValues(string storedName, IReadOnlyDictionary<string, string> values)
    {
        var host = values.GetValueOrDefault("HostName")?.Trim() ?? "";
        if (host.Length == 0) return null;
        var user = values.GetValueOrDefault("UserName")?.Trim();
        // "user@host" in the host field is PuTTY's other way to give the login name.
        var at = host.LastIndexOf('@');
        if (at > 0)
        {
            user ??= host[..at];
            host = host[(at + 1)..];
        }
        var protocol = (values.GetValueOrDefault("Protocol") ?? "ssh").Trim().ToLowerInvariant();
        var port = int.TryParse(values.GetValueOrDefault("PortNumber"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) && p is > 0 and < 65536
            ? p
            : protocol == "telnet" ? 23 : 22;
        return new PuttySession(DecodeName(storedName), host, port, protocol, string.IsNullOrEmpty(user) ? null : user);
    }

    /// <summary>PuTTY's session-name encoding: <c>%XX</c> escapes (a space is <c>%20</c>).</summary>
    public static string DecodeName(string stored)
    {
        try
        {
            return Uri.UnescapeDataString(stored);
        }
        catch (UriFormatException)
        {
            return stored;
        }
    }

    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<PuttySession> ReadRegistry()
    {
        using var sessions = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\SimonTatham\PuTTY\Sessions");
        if (sessions is null) return [];
        var result = new List<PuttySession>();
        foreach (var name in sessions.GetSubKeyNames().Order(StringComparer.Ordinal))
        {
            using var key = sessions.OpenSubKey(name);
            if (key is null) continue;
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var valueName in key.GetValueNames())
                if (key.GetValue(valueName) is { } v)
                    values[valueName] = Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
            if (FromValues(name, values) is { } session) result.Add(session);
        }
        return result;
    }

    /// <summary>
    /// Adds an azMUD session for every telnet or raw PuTTY session whose name is not in <paramref name="library"/> yet
    /// (the login name becomes the character). Returns the profiles added.
    /// </summary>
    public static IReadOnlyList<Profile> Import(IEnumerable<PuttySession> sessions, ProfileLibrary library)
    {
        var added = new List<Profile>();
        foreach (var s in sessions)
        {
            if (!s.IsMudProtocol || library.Find(s.Name) is not null) continue;
            added.Add(library.Add(new Profile { Name = s.Name, Host = s.Host, Port = s.Port, Character = s.User }));
        }
        return added;
    }
}
