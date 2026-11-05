using System.Diagnostics;

namespace AzMud.App.Claude;

/// <summary>What <see cref="ClaudeLocator"/> needs from the system: the environment, the file system and a shell.</summary>
public interface IClaudeEnvironment
{
    bool IsWindows { get; }

    string? GetVariable(string name);

    /// <summary>The user's home folder.</summary>
    string HomeDirectory { get; }

    /// <summary>The file exists (and on macOS and Linux is executable).</summary>
    bool IsExecutable(string path);

    /// <summary>
    /// Runs <paramref name="file"/> with <paramref name="arguments"/> and returns what it printed on stdout, or null when
    /// it failed, exited with an error or took longer than <paramref name="timeout"/> (it is killed then).
    /// </summary>
    string? Run(string file, IReadOnlyList<string> arguments, TimeSpan timeout);
}

/// <summary>
/// Finds the Claude Code CLI (<c>claude</c>). A GUI app started from the Dock or Finder does not get the user's shell
/// PATH (macOS gives it <c>/usr/bin:/bin:/usr/sbin:/sbin</c>), so the PATH alone misses most installs. In order:
/// <list type="number">
/// <item>the process's PATH (and on Windows its PATHEXT);</item>
/// <item>the user's login shell, <c>$SHELL -l -c 'command -v claude'</c> (macOS and Linux), with a short timeout, so a
/// PATH set in <c>.zprofile</c> or <c>.bash_profile</c> counts;</item>
/// <item><c>where claude</c> on Windows;</item>
/// <item>the places the installers use: <c>~/.local/bin</c>, <c>~/.claude/local</c> (the old npm-local install),
/// <c>/opt/homebrew/bin</c>, <c>/usr/local/bin</c>, and on Windows <c>%USERPROFILE%\.local\bin\claude.exe</c> and npm's
/// <c>%APPDATA%\npm\claude.cmd</c>;</item>
/// <item>last, the same shell interactive (<c>-i</c>), for a PATH set only in <c>.zshrc</c> or <c>.bashrc</c>.</item>
/// </list>
/// </summary>
public static class ClaudeLocator
{
    /// <summary>How long the login shell may take (a slow <c>.zshrc</c> must not hold anything up).</summary>
    public static readonly TimeSpan ShellTimeout = TimeSpan.FromSeconds(3);

    /// <summary>The full path of <c>claude</c>, or null when it is not installed (or not found).</summary>
    public static string? Locate(IClaudeEnvironment env)
    {
        if (FromPath(env) is { } onPath) return onPath;
        if (!env.IsWindows && FromShell(env, "-lc") is { } fromShell) return fromShell;
        if (env.IsWindows && FromWhere(env) is { } fromWhere) return fromWhere;
        if (KnownLocations(env).FirstOrDefault(env.IsExecutable) is { } known) return known;
        // Last: an interactive shell (.zshrc, .bashrc), which runs more of the user's start-up files and prints more noise.
        return env.IsWindows ? null : FromShell(env, "-ilc");
    }

    /// <summary>The names <c>claude</c> has on this system (<c>claude.exe</c>, <c>claude.cmd</c>... on Windows).</summary>
    private static IEnumerable<string> Names(IClaudeEnvironment env)
    {
        if (!env.IsWindows)
        {
            yield return "claude";
            yield break;
        }
        var extensions = (env.GetVariable("PATHEXT") is { Length: > 0 } pathext ? pathext : ".COM;.EXE;.BAT;.CMD")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var ext in extensions) yield return "claude" + ext.ToLowerInvariant();
    }

    private static string? FromPath(IClaudeEnvironment env)
    {
        if (env.GetVariable("PATH") is not { Length: > 0 } path) return null;
        var separator = env.IsWindows ? ';' : ':';
        foreach (var dir in path.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            foreach (var name in Names(env))
            {
                var candidate = Path.Combine(dir.Trim('"'), name);
                if (env.IsExecutable(candidate)) return candidate;
            }
        return null;
    }

    /// <summary><c>$SHELL &lt;flags&gt; 'command -v claude'</c>: <c>-lc</c> a login shell (.zprofile, .bash_profile), <c>-ilc</c> interactive too.</summary>
    private static string? FromShell(IClaudeEnvironment env, string flags)
    {
        var shell = env.GetVariable("SHELL") is { Length: > 0 } s && Path.IsPathRooted(s) ? s : "/bin/sh";
        var output = env.Run(shell, [flags, "command -v claude"], ShellTimeout);
        return LastAbsolutePath(output) is { } found && env.IsExecutable(found) ? found : null;
    }

    private static string? FromWhere(IClaudeEnvironment env)
    {
        var output = env.Run("where", ["claude"], ShellTimeout);
        return output?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(line => Path.IsPathRooted(line) && env.IsExecutable(line));
    }

    /// <summary>
    /// The last line of a shell's output that is an absolute path: an interactive shell may print a banner first, and
    /// <c>command -v</c> prints <c>alias claude=…</c> for an alias (not a file azMUD can run).
    /// </summary>
    internal static string? LastAbsolutePath(string? output) =>
        output?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault(line => line.StartsWith('/'));

    /// <summary>Where the installers put <c>claude</c>.</summary>
    public static IEnumerable<string> KnownLocations(IClaudeEnvironment env)
    {
        var home = env.HomeDirectory;
        if (env.IsWindows)
        {
            yield return Path.Combine(home, ".local", "bin", "claude.exe");
            if (env.GetVariable("APPDATA") is { Length: > 0 } appData) yield return Path.Combine(appData, "npm", "claude.cmd");
            if (env.GetVariable("LOCALAPPDATA") is { Length: > 0 } local) yield return Path.Combine(local, "Programs", "claude", "claude.exe");
            yield break;
        }
        yield return Path.Combine(home, ".local", "bin", "claude");
        yield return Path.Combine(home, ".claude", "local", "claude");
        yield return "/opt/homebrew/bin/claude";
        yield return "/usr/local/bin/claude";
        yield return Path.Combine(home, ".npm-global", "bin", "claude");
        yield return Path.Combine(home, "bin", "claude");
    }
}

/// <summary>The real system for <see cref="ClaudeLocator"/>.</summary>
public sealed class SystemClaudeEnvironment : IClaudeEnvironment
{
    public static SystemClaudeEnvironment Instance { get; } = new();

    public bool IsWindows => OperatingSystem.IsWindows();

    public string? GetVariable(string name) => Environment.GetEnvironmentVariable(name);

    public string HomeDirectory => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public bool IsExecutable(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            if (OperatingSystem.IsWindows()) return true;
            return (File.GetUnixFileMode(path) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    public string? Run(string file, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        try
        {
            var start = new ProcessStartInfo(file)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var a in arguments) start.ArgumentList.Add(a);
            using var process = Process.Start(start);
            if (process is null) return null;
            process.StandardInput.Close(); // an interactive shell must not wait for input
            var output = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(timeout))
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                return null;
            }
            return process.ExitCode == 0 && output.Wait(timeout) ? output.Result : null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return null;
        }
    }
}
