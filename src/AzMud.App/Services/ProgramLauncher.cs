namespace AzMud.App.Services;

/// <summary>
/// #LAUNCH for a cross-platform client that never runs programs from scripts: the command line is read for something
/// the system can open with its default handler instead: a web or mail URL, a folder, or a document (<c>#LAUNCH
/// "notepad.exe notes.txt"</c> opens notes.txt in the default editor). Executables and scripts are refused.
/// </summary>
public static class ProgramLauncher
{
    /// <summary>File types that run code when opened; #LAUNCH never opens them.</summary>
    private static readonly HashSet<string> Executable = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".msi", ".msp",
        ".scr", ".pif", ".lnk", ".url", ".reg", ".hta", ".cpl", ".jar", ".app", ".command", ".sh", ".bash", ".zsh", ".csh",
        ".py", ".pl", ".rb", ".php", ".tcl", ".applescript", ".scpt", ".workflow", ".action", ".pkg", ".dmg", ".run",
        ".bin", ".desktop", ".appimage", ".deb", ".rpm", ".so", ".dylib", ".dll", ".elf", ".out", ".terminal", ".tool",
    };

    /// <summary>
    /// What to open for <paramref name="commandLine"/>: a URL, or a document or folder (an absolute path, or relative to
    /// <paramref name="baseDirectory"/>) that exists and is not executable. Null when there is nothing safe to open.
    /// </summary>
    public static Uri? Resolve(string commandLine, string? baseDirectory)
    {
        foreach (var token in Tokens(commandLine))
        {
            if (Uri.TryCreate(token, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto")
                return uri;
            if (token.Contains("://", StringComparison.Ordinal)) continue;
            string full;
            try
            {
                full = Path.IsPathRooted(token) ? Path.GetFullPath(token)
                    : baseDirectory is null ? "" : Path.GetFullPath(Path.Combine(baseDirectory, token));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }
            if (full.Length == 0) continue;
            if (Directory.Exists(full))
            {
                if (Path.GetExtension(full) is { Length: > 0 } ext && Executable.Contains(ext)) continue; // an .app bundle
                return new Uri(full);
            }
            if (File.Exists(full) && IsDocument(full)) return new Uri(full);
        }
        return null;
    }

    /// <summary>A file that the default handler opens as data: not an executable type and (on Unix) not executable.</summary>
    public static bool IsDocument(string path)
    {
        if (Executable.Contains(Path.GetExtension(path))) return false;
        if (OperatingSystem.IsWindows()) return true;
        try
        {
            var mode = File.GetUnixFileMode(path);
            return (mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The words of a command line; "double quotes" group words (and the whole line is tried too).</summary>
    internal static IEnumerable<string> Tokens(string commandLine)
    {
        var line = commandLine.Trim();
        if (line.Length == 0) yield break;
        var unquoted = line.Length >= 2 && line[0] == '"' && line[^1] == '"' ? line[1..^1].Trim() : line;
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        foreach (var c in unquoted)
        {
            if (c == '"') quoted = !quoted;
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (current.Length > 0) tokens.Add(current.ToString());
                current.Clear();
            }
            else current.Append(c);
        }
        if (current.Length > 0) tokens.Add(current.ToString());
        // The last argument is usually the document ("editor file"), then the others, then the whole line (a path with spaces).
        for (var i = tokens.Count - 1; i >= 0; i--) yield return tokens[i];
        if (tokens.Count > 1) yield return unquoted;
    }
}

/// <summary>The clipboard as scripts see it (%clip): synchronous text access, provided by the main window.</summary>
public interface IClipboardService
{
    /// <summary>The clipboard's text, or null.</summary>
    string? GetText();

    void SetText(string text);
}
