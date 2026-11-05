using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace AzMud.App.Sound;

/// <summary>
/// A playback that is a helper process (<c>afplay</c>, <c>paplay</c>...): stopping kills it, pausing sends SIGSTOP.
/// The arguments are passed as an argument list, never through a shell.
/// </summary>
internal sealed class ProcessPlayback : ISoundPlayback
{
    private readonly Process _process;
    private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _stopped;

    private ProcessPlayback(Process process)
    {
        _process = process;
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) => _done.TrySetResult();
        if (process.HasExited) _done.TrySetResult();
    }

    public Task Completion => _done.Task;

    /// <summary>Starts <paramref name="program"/> with <paramref name="arguments"/>; null if it cannot be started.</summary>
    public static ProcessPlayback? Start(string program, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        try
        {
            var process = Process.Start(info);
            if (process is null) return null;
            // Drain the pipes so a chatty player never blocks on a full buffer.
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return new ProcessPlayback(process);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    public void Stop()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0) return;
        try
        {
            if (!_process.HasExited)
            {
                Signal(SigCont); // a paused process must run to die
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        _done.TrySetResult();
    }

    public void Pause() => Signal(SigStop);

    public void Resume() => Signal(SigCont);

    private const int SigStop = 17; // macOS; Linux uses 19 (see Signal)
    private const int SigCont = 19; // macOS; Linux uses 18

    private void Signal(int macSignal)
    {
        if (OperatingSystem.IsWindows()) return;
        try
        {
            if (_process.HasExited) return;
            var signal = OperatingSystem.IsMacOS() ? macSignal : macSignal == SigStop ? 19 : 18;
            _ = kill(_process.Id, signal);
        }
        catch (InvalidOperationException) { }
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int kill(int pid, int sig);

    public void Dispose()
    {
        Stop();
        _process.Dispose();
    }
}

/// <summary>macOS: <c>/usr/bin/afplay</c> (WAV, AIFF, MP3, AAC, CAF...) with <c>-v</c> for the volume; <c>NSBeep</c>.</summary>
public sealed class MacSoundPlayer : ISoundPlayer
{
    public const string AfPlay = "/usr/bin/afplay";

    public bool IsAvailable => File.Exists(AfPlay);

    public ISoundPlayback? Play(string path, int volume)
    {
        if (!IsAvailable || !File.Exists(path)) return null;
        var v = (Math.Clamp(volume, 0, 100) / 100.0).ToString("0.###", CultureInfo.InvariantCulture);
        return ProcessPlayback.Start(AfPlay, ["-v", v, path]);
    }

    public void Beep()
    {
        try { NSBeep(); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    }

    [DllImport("/System/Library/Frameworks/AppKit.framework/AppKit")]
    private static extern void NSBeep();
}

/// <summary>
/// Linux: the first of <c>ffplay</c> (any format, volume 0-100), <c>paplay</c> (PulseAudio/PipeWire: WAV, OGG, FLAC),
/// <c>pw-play</c> (PipeWire) and <c>aplay</c> (ALSA, WAV only) found on the PATH.
/// </summary>
public sealed class LinuxSoundPlayer : ISoundPlayer
{
    private readonly string _program;
    private readonly string _kind;

    private LinuxSoundPlayer(string program, string kind)
    {
        _program = program;
        _kind = kind;
    }

    /// <summary>A player using the first helper found, or null.</summary>
    public static LinuxSoundPlayer? TryCreate()
    {
        foreach (var kind in new[] { "ffplay", "paplay", "pw-play", "aplay" })
            if (FindOnPath(kind) is { } path) return new LinuxSoundPlayer(path, kind);
        return null;
    }

    public bool IsAvailable => true;

    public ISoundPlayback? Play(string path, int volume)
    {
        if (!File.Exists(path)) return null;
        volume = Math.Clamp(volume, 0, 100);
        IEnumerable<string> args = _kind switch
        {
            "ffplay" => ["-nodisp", "-autoexit", "-loglevel", "quiet", "-volume", volume.ToString(CultureInfo.InvariantCulture), path],
            "paplay" => ["--volume=" + (volume * 65536 / 100).ToString(CultureInfo.InvariantCulture), path],
            "pw-play" => ["--volume", (volume / 100.0).ToString("0.###", CultureInfo.InvariantCulture), path],
            _ => ["-q", path],
        };
        return ProcessPlayback.Start(_program, args);
    }

    public void Beep()
    {
        const string bell = "/usr/share/sounds/freedesktop/stereo/bell.oga";
        if (_kind != "aplay" && File.Exists(bell)) Play(bell, 100);
        else
            try { Console.Out.Write('\a'); }
            catch (IOException) { }
    }

    internal static string? FindOnPath(string program)
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir, program);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
