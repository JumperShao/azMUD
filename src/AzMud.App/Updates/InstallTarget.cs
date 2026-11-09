using System.Diagnostics;
using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace AzMud.App.Updates;

/// <summary>The operating systems azMUD's releases have packages for.</summary>
public enum UpdatePlatform
{
    MacOS,
    Windows,
    Linux,
}

/// <summary>
/// Where azMUD is installed and how a newer release replaces it, per platform:
/// <list type="bullet">
/// <item>macOS: the <c>azMUD.app</c> bundle, from <c>azMUD-&lt;v&gt;-macos-&lt;universal|arm64|x64&gt;.zip</c> (the same layout as
/// the bundle: the universal one has <c>Contents/MacOS/arm64/</c>), unpacked with <c>ditto</c> so the signature's
/// extended attributes come along;</item>
/// <item>Windows: the folder with <c>azMUD.exe</c>, from <c>azMUD-&lt;v&gt;-win-&lt;arch&gt;.zip</c>;</item>
/// <item>Linux: the folder with <c>azmud</c> (the tarball's <c>app/</c>, or where install.sh copied it), from
/// <c>azMUD-&lt;v&gt;-linux-&lt;arch&gt;.tar.gz</c>.</item>
/// </list>
/// A release is unpacked into <see cref="Staging"/>, a hidden folder beside the install (<c>.azMUD.app.update</c>: same
/// volume, so the swap is two renames; no <c>.app</c> name, so Launch Services does not take it for a second azMUD). The
/// swap happens when azMUD exits: in-process on macOS and Linux (a running program's folder can be renamed there), by a
/// short-lived script on Windows (which cannot rename a running program's folder) that waits for azMUD to exit.
/// </summary>
public sealed class InstallTarget(UpdatePlatform platform, string root, string architecture, string executableName)
{
    /// <summary>Written into <see cref="Staging"/> last: the version unpacked there, complete.</summary>
    public const string ReadyMarker = "ready.txt";

    private const string ReadyFolder = "ready";
    private const string PreviousFolder = "previous";

    public UpdatePlatform Platform { get; } = platform;

    /// <summary>The installed app: the .app bundle (macOS) or the program's folder.</summary>
    public string Root { get; } = root;

    /// <summary>The asset's architecture: universal, arm64 or x64 on macOS; arm64 or x64 elsewhere.</summary>
    public string Architecture { get; } = architecture;

    /// <summary>The program's file name in <see cref="Root"/> (relaunching; Windows and Linux).</summary>
    public string ExecutableName { get; } = executableName;

    /// <summary>The hidden folder beside <see cref="Root"/> a release is downloaded and unpacked into.</summary>
    public string Staging => Path.Combine(Path.GetDirectoryName(Root)!, "." + Path.GetFileName(Root) + ".update");

    /// <summary>The release's package for this install.</summary>
    public string AssetName(ReleaseVersion version) => Platform switch
    {
        UpdatePlatform.MacOS => $"azMUD-{version}-macos-{Architecture}.zip",
        UpdatePlatform.Windows => $"azMUD-{version}-win-{Architecture}.zip",
        _ => $"azMUD-{version}-linux-{Architecture}.tar.gz",
    };

    /// <summary>
    /// The install of the running app, or null when it is not one a release can replace: a development run from bin/,
    /// an unknown platform or architecture.
    /// </summary>
    public static InstallTarget? Detect()
    {
        var baseDir = AppContext.BaseDirectory;
        var exe = Path.GetFileName(Environment.ProcessPath ?? "");
        var arch = RuntimeInformation.ProcessArchitecture switch
        {
            System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
            System.Runtime.InteropServices.Architecture.X64 => "x64",
            _ => null,
        };
        if (arch is null || exe.Length == 0) return null;
        if (OperatingSystem.IsMacOS())
        {
            var dir = new DirectoryInfo(baseDir);
            while (dir is not null && !dir.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) dir = dir.Parent;
            if (dir is null) return null;
            var universal = Directory.Exists(Path.Combine(dir.FullName, "Contents", "MacOS", "arm64"));
            return new InstallTarget(UpdatePlatform.MacOS, dir.FullName, universal ? "universal" : arch, exe);
        }
        var root = Path.TrimEndingDirectorySeparator(baseDir);
        // A development build runs from bin/<config>/<tfm>/: not an install.
        if (root.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) return null;
        if (OperatingSystem.IsWindows()) return new InstallTarget(UpdatePlatform.Windows, root, arch, exe);
        if (OperatingSystem.IsLinux()) return new InstallTarget(UpdatePlatform.Linux, root, arch, exe);
        return null;
    }

    /// <summary>
    /// Whether azMUD can replace its install: it can write the folder the install is in (an admin-owned /Applications,
    /// Program Files or /opt cannot be). Null when it can, else why not.
    /// </summary>
    public string? CannotInstallReason()
    {
        try
        {
            Directory.CreateDirectory(Staging);
            var probe = Path.Combine(Staging, ".write-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"azMUD cannot write to {Path.GetDirectoryName(Root)}, so it cannot update itself there.";
        }
    }

    /// <summary>The version unpacked and complete in <see cref="Staging"/>, or null.</summary>
    public ReleaseVersion? StagedVersion()
    {
        try
        {
            var marker = Path.Combine(Staging, ReadyMarker);
            return File.Exists(marker) && Directory.Exists(Path.Combine(Staging, ReadyFolder))
                ? ReleaseVersion.Parse(File.ReadAllText(marker))
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Removes <see cref="Staging"/> (an old or broken download, or after an update). Quiet on failure.</summary>
    public void ClearStaging()
    {
        try
        {
            if (Directory.Exists(Staging)) Directory.Delete(Staging, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Unpacks a downloaded package into <see cref="Staging"/>'s ready folder and marks it complete. Throws when the
    /// package is not what was expected (no app in it).
    /// </summary>
    public async Task UnpackAsync(string archive, ReleaseVersion version, CancellationToken cancel)
    {
        Directory.CreateDirectory(Staging);
        var unpacked = Path.Combine(Staging, "unpacked");
        var ready = Path.Combine(Staging, ReadyFolder);
        foreach (var dir in new[] { unpacked, ready })
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        File.Delete(Path.Combine(Staging, ReadyMarker));
        Directory.CreateDirectory(unpacked);

        switch (Platform)
        {
            case UpdatePlatform.MacOS:
                // ditto keeps the extended attributes the code signature of non-Mach-O files lives in.
                await RunAsync("/usr/bin/ditto", ["-x", "-k", archive, unpacked], cancel).ConfigureAwait(false);
                break;
            case UpdatePlatform.Windows:
                ZipFile.ExtractToDirectory(archive, unpacked, overwriteFiles: true);
                break;
            default:
                await using (var file = File.OpenRead(archive))
                await using (var gzip = new GZipStream(file, CompressionMode.Decompress))
                    await TarFile.ExtractToDirectoryAsync(gzip, unpacked, overwriteFiles: true, cancel).ConfigureAwait(false);
                break;
        }

        var app = Platform switch
        {
            UpdatePlatform.MacOS => Directory.GetDirectories(unpacked, "*.app").FirstOrDefault(),
            UpdatePlatform.Windows => Directory.GetDirectories(unpacked).FirstOrDefault(d => File.Exists(Path.Combine(d, ExecutableName))),
            _ => Directory.GetDirectories(unpacked).Select(d => Path.Combine(d, "app")).FirstOrDefault(d => File.Exists(Path.Combine(d, ExecutableName))),
        };
        if (app is null) throw new InvalidDataException($"{Path.GetFileName(archive)} does not contain azMUD.");
        Directory.Move(app, ready);
        Directory.Delete(unpacked, recursive: true);
        File.Delete(archive);
        await File.WriteAllTextAsync(Path.Combine(Staging, ReadyMarker), version.ToString(), cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// Puts the unpacked release in place of the install, as azMUD exits; with <paramref name="relaunch"/> starts it
    /// afterwards. macOS and Linux: two renames now (the old install is deleted, the running process keeps its files);
    /// Windows: a script that waits for this process to exit, then does the same. False when nothing was done.
    /// </summary>
    public bool InstallOnExit(bool relaunch)
    {
        if (StagedVersion() is null) return false;
        var ready = Path.Combine(Staging, ReadyFolder);
        var previous = Path.Combine(Staging, PreviousFolder);
        if (Platform == UpdatePlatform.Windows) return StartWindowsSwap(ready, previous, relaunch);
        try
        {
            if (Directory.Exists(previous)) Directory.Delete(previous, recursive: true);
            Directory.Move(Root, previous);
            try
            {
                Directory.Move(ready, Root);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Directory.Move(previous, Root); // put the old install back
                return false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        ClearStaging();
        if (relaunch) Relaunch();
        return true;
    }

    private void Relaunch()
    {
        try
        {
            if (Platform == UpdatePlatform.MacOS)
            {
                var open = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
                // open does not pass the environment on: a separate data folder goes with --env.
                if (Environment.GetEnvironmentVariable(Services.AppPaths.HomeVariable) is { Length: > 0 } home)
                {
                    open.ArgumentList.Add("--env");
                    open.ArgumentList.Add($"{Services.AppPaths.HomeVariable}={home}");
                }
                open.ArgumentList.Add("-n");
                open.ArgumentList.Add(Root);
                Process.Start(open)?.Dispose();
            }
            else
            {
                Process.Start(new ProcessStartInfo(Path.Combine(Root, ExecutableName)) { UseShellExecute = false })?.Dispose();
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }
    }

    /// <summary>Windows: a .cmd in the temp folder that waits for this process, swaps the folders, maybe relaunches, deletes itself.</summary>
    private bool StartWindowsSwap(string ready, string previous, bool relaunch)
    {
        var pid = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
        var script = new StringBuilder()
            .AppendLine("@echo off")
            .AppendLine(":wait")
            .AppendLine($"tasklist /FI \"PID eq {pid}\" 2>nul | find \"{pid}\" >nul && (ping -n 2 127.0.0.1 >nul & goto wait)")
            .AppendLine($"if exist \"{previous}\" rmdir /s /q \"{previous}\"")
            .AppendLine($"move \"{Root}\" \"{previous}\" >nul || goto end")
            .AppendLine($"move \"{ready}\" \"{Root}\" >nul || (move \"{previous}\" \"{Root}\" >nul & goto end)")
            .AppendLine($"rmdir /s /q \"{Staging}\"")
            .AppendLine(relaunch ? $"start \"\" \"{Path.Combine(Root, ExecutableName)}\"" : "rem no relaunch")
            .AppendLine(":end")
            .AppendLine("(goto) 2>nul & del \"%~f0\"")
            .ToString();
        try
        {
            var path = Path.Combine(Path.GetTempPath(), $"azmud-update-{pid}.cmd");
            File.WriteAllText(path, script);
            var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add("/c");
            start.ArgumentList.Add(path);
            Process.Start(start)?.Dispose();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static async Task RunAsync(string program, string[] args, CancellationToken cancel)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardError = true };
        foreach (var a in args) start.ArgumentList.Add(a);
        using var process = Process.Start(start) ?? throw new IOException($"{program} did not start.");
        var error = process.StandardError.ReadToEndAsync(cancel);
        await process.WaitForExitAsync(cancel).ConfigureAwait(false);
        if (process.ExitCode != 0) throw new IOException($"{Path.GetFileName(program)} failed: {(await error.ConfigureAwait(false)).Trim()}");
    }
}
