using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace AzMud.App.Services;

/// <summary>
/// Last-resort error reporting. Exceptions that nothing else caught are written to logs in <see cref="Directory"/>
/// (<see cref="AppPaths.CrashDirectory"/>, <c>~/.azMUD/crash</c>), and the next launch tells the user where to find them. The handlers are
/// <see cref="AppDomain.UnhandledException"/> (fatal: a crash log), <see cref="TaskScheduler.UnobservedTaskException"/>
/// and the UI dispatcher's unhandled exceptions (<see cref="AttachDispatcher"/>; logged, and the app keeps running).
/// </summary>
/// <remarks>
/// <para>Some exits leave no exception behind: a stack overflow, a native crash, or another process killing azMUD. For
/// those, every run keeps a marker file (<c>running-&lt;pid&gt;.txt</c>) with its start time, and a heartbeat updates
/// the last time it was seen running and its memory use. <see cref="Stop"/> (a normal shutdown) deletes the marker. A
/// marker left behind by a process that no longer runs means that run ended abnormally; <see cref="PreviousRunNotice"/>
/// then describes what is known, including a termination signal (SIGTERM, SIGHUP, SIGINT, SIGQUIT) that the run
/// recorded before it ended.</para>
/// <para>Everything here is best effort: a failure to write a log never throws.</para>
/// </remarks>
public sealed class CrashReporter : IDisposable
{
    private const int KeepLogs = 20;

    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private readonly Dictionary<string, string> _marker = new(StringComparer.Ordinal);
    private readonly List<IDisposable> _registrations = new();
    private ITimer? _heartbeat;
    private string? _errorLog;
    private int _nonFatalCount;
    private bool _stopped;

    public CrashReporter(string directory, TimeProvider? time = null)
    {
        Directory = directory;
        _time = time ?? TimeProvider.System;
        MarkerPath = Path.Combine(directory, $"running-{Environment.ProcessId}.txt");
    }

    /// <summary>The reporter installed for the app (<see cref="Install"/>), if any.</summary>
    public static CrashReporter? Current { get; private set; }

    /// <summary>Where crash and error logs go.</summary>
    public string Directory { get; }

    /// <summary>This run's marker (deleted by <see cref="Stop"/>).</summary>
    public string MarkerPath { get; }

    /// <summary>A message for the user about the previous run, when it did not end normally (see the remarks).</summary>
    public string? PreviousRunNotice { get; private set; }

    /// <summary>The crash log of the previous run, when it wrote one.</summary>
    public string? PreviousCrashLog { get; private set; }

    /// <summary>How often the marker records that the app is still running.</summary>
    public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>A non-fatal error was logged (message, log file). Raised on the thread that reported it.</summary>
    public event Action<string, string>? NonFatalError;

    /// <summary>Creates the app's reporter in the data directory and hooks the process-wide handlers.</summary>
    public static CrashReporter Install(string? directory = null)
    {
        var reporter = new CrashReporter(directory ?? AppPaths.CrashDirectory);
        reporter.Start();
        reporter.HookProcess();
        Current = reporter;
        return reporter;
    }

    /// <summary>Reads what earlier runs left behind, then writes this run's marker and starts the heartbeat.</summary>
    public void Start()
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            PreviousRunNotice = DescribeAbnormalExits();
            PruneLogs();
            lock (_gate)
            {
                _marker["pid"] = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
                _marker["started"] = Now();
                _marker["processStarted"] = ProcessStartTime(Environment.ProcessId) ?? "";
                _marker["version"] = AppInfo.DisplayVersion;
                _marker["os"] = RuntimeInformation.OSDescription + " " + RuntimeInformation.ProcessArchitecture;
                _marker["runtime"] = RuntimeInformation.FrameworkDescription;
            }
            Heartbeat();
            _heartbeat = _time.CreateTimer(_ => Heartbeat(), null, HeartbeatInterval, HeartbeatInterval);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"azMUD: crash reporter could not start: {ex.Message}");
        }
    }

    /// <summary>Hooks <see cref="AppDomain.UnhandledException"/>, <see cref="TaskScheduler.UnobservedTaskException"/> and the termination signals.</summary>
    public void HookProcess()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => WriteCrash("Unhandled exception" + (e.IsTerminating ? " (fatal)" : ""), e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            LogNonFatal("Unobserved task exception", e.Exception, notify: false);
            e.SetObserved();
        };
        foreach (var signal in new[] { PosixSignal.SIGTERM, PosixSignal.SIGHUP, PosixSignal.SIGINT, PosixSignal.SIGQUIT })
        {
            try
            {
                // Recorded only: the default action (ending the process) still happens.
                _registrations.Add(PosixSignalRegistration.Create(signal, ctx => RecordSignal(ctx.Signal)));
            }
            catch (Exception ex) when (ex is PlatformNotSupportedException or IOException or UnauthorizedAccessException)
            {
                // not every platform has every signal
            }
        }
    }

    /// <summary>
    /// Logs exceptions the UI dispatcher did not handle and keeps the app running (they would end it otherwise).
    /// Disposing the result detaches it.
    /// </summary>
    public IDisposable AttachDispatcher(Avalonia.Threading.Dispatcher dispatcher)
    {
        void Handler(object? sender, Avalonia.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            LogNonFatal("Unhandled exception on the UI thread", e.Exception, notify: true);
            e.Handled = true;
        }
        dispatcher.UnhandledException += Handler;
        return new Detach(() => dispatcher.UnhandledException -= Handler);
    }

    private sealed class Detach(Action detach) : IDisposable
    {
        private Action? _detach = detach;

        public void Dispose() => Interlocked.Exchange(ref _detach, null)?.Invoke();
    }

    /// <summary>Logs a caught exception that should not have happened (async void handlers and the like) and tells the UI.</summary>
    public void ReportNonFatal(string context, Exception exception) => LogNonFatal(context, exception, notify: true);

    /// <summary>Logs through <see cref="Current"/>, or traces when no reporter is installed (tests, designer).</summary>
    public static void Report(string context, Exception exception)
    {
        if (Current is { } reporter) reporter.ReportNonFatal(context, exception);
        else Trace.WriteLine($"azMUD: {context}: {exception}");
    }

    /// <summary>A normal shutdown: deletes this run's marker and stops the heartbeat.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            if (_stopped) return;
            _stopped = true;
        }
        _heartbeat?.Dispose();
        foreach (var r in _registrations) r.Dispose();
        _registrations.Clear();
        try { File.Delete(MarkerPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose() => Stop();

    // ------------------------------------------------------------------ logs

    /// <summary>Writes a crash log and notes it in the marker; returns its path (null if it could not be written).</summary>
    public string? WriteCrash(string what, object? exception)
    {
        var path = Path.Combine(Directory, $"crash-{Stamp()}.log");
        if (!TryWrite(path, Describe(what, exception), append: false)) return null;
        lock (_gate) _marker["crash"] = path;
        WriteMarker();
        return path;
    }

    private void LogNonFatal(string what, Exception exception, bool notify)
    {
        string path;
        lock (_gate)
        {
            // One file per run, and a bound on it: a handler failing in a loop must not fill the disk.
            if (++_nonFatalCount > 200) return;
            path = _errorLog ??= Path.Combine(Directory, $"errors-{Stamp()}.log");
        }
        if (!TryWrite(path, Describe(what, exception) + Environment.NewLine, append: true)) return;
        if (notify) NonFatalError?.Invoke($"{what}: {exception.Message}", path);
    }

    private string Describe(string what, object? exception)
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"azMUD {AppInfo.DisplayVersion} — {what}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Time:     {Now()}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Process:  {Environment.ProcessId}, running since {_marker.GetValueOrDefault("started", "?")}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Thread:   {Environment.CurrentManagedThreadId} {Thread.CurrentThread.Name}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"OS:       {RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.FrameworkDescription}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Memory:   {Memory()}");
        sb.AppendLine();
        sb.AppendLine(exception?.ToString() ?? "(no exception object)");
        return sb.ToString();
    }

    private static bool TryWrite(string path, string text, bool append)
    {
        try
        {
            if (append) File.AppendAllText(path, text);
            else File.WriteAllText(path, text);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"azMUD: could not write {path}: {ex.Message}");
            return false;
        }
    }

    private void PruneLogs()
    {
        var logs = new DirectoryInfo(Directory).GetFiles("*.log").OrderByDescending(f => f.LastWriteTimeUtc).Skip(KeepLogs);
        foreach (var old in logs)
        {
            try { old.Delete(); }
            catch (IOException) { }
        }
    }

    // ------------------------------------------------------------------ the marker

    private void RecordSignal(PosixSignal signal)
    {
        lock (_gate) _marker["signal"] = $"{signal} at {Now()}";
        WriteMarker();
    }

    private void Heartbeat()
    {
        lock (_gate)
        {
            if (_stopped) return;
            _marker["alive"] = Now();
            _marker["memory"] = Memory();
        }
        WriteMarker();
    }

    private void WriteMarker()
    {
        string text;
        lock (_gate)
        {
            if (_stopped) return;
            text = string.Join('\n', _marker.Select(kv => $"{kv.Key}={kv.Value}")) + "\n";
        }
        try { AppPaths.WriteAllTextAtomic(MarkerPath, text); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The markers of runs that are no longer running: they did not end with <see cref="Stop"/>.</summary>
    private string? DescribeAbnormalExits()
    {
        string? notice = null;
        foreach (var file in System.IO.Directory.GetFiles(Directory, "running-*.txt"))
        {
            if (file == MarkerPath) continue;
            var values = ReadMarker(file);
            if (IsStillRunning(values)) continue; // another azMUD is open
            try { File.Delete(file); }
            catch (IOException) { }
            notice ??= Describe(values);
        }
        return notice;
    }

    private string Describe(IReadOnlyDictionary<string, string> run)
    {
        var started = run.GetValueOrDefault("started", "?");
        var alive = run.GetValueOrDefault("alive");
        var seen = alive is null ? "" : $", last seen running at {alive} using {run.GetValueOrDefault("memory", "?")}";
        if (run.GetValueOrDefault("crash") is { Length: > 0 } crash && File.Exists(crash))
        {
            PreviousCrashLog = crash;
            return $"azMUD crashed the last time it ran (started {started}). The crash log is {crash}";
        }
        if (run.GetValueOrDefault("signal") is { Length: > 0 } signal)
            return $"azMUD did not shut down normally the last time it ran (started {started}{seen}): it received {signal}, " +
                   "which another program sends to ask it to quit. No crash log was needed.";
        return $"azMUD did not shut down normally the last time it ran (started {started}{seen}). It was ended from outside " +
               $"(killed, or out of memory) or crashed in native code, so there is no crash log. Details: {Directory}";
    }

    private static Dictionary<string, string> ReadMarker(string file)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var line in File.ReadAllLines(file))
            {
                var eq = line.IndexOf('=');
                if (eq > 0) values[line[..eq]] = line[(eq + 1)..];
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return values;
    }

    private static bool IsStillRunning(IReadOnlyDictionary<string, string> run)
    {
        if (!int.TryParse(run.GetValueOrDefault("pid"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid)) return false;
        if (pid == Environment.ProcessId) return false;
        var started = ProcessStartTime(pid);
        // A reused pid belongs to a process that started at another time.
        return started is not null && (!run.TryGetValue("processStarted", out var recorded) || recorded.Length == 0 || recorded == started);
    }

    private static string? ProcessStartTime(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.StartTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    private string Now() => _time.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private string Stamp() => _time.GetLocalNow().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);

    private static string Memory()
    {
        try
        {
            using var self = Process.GetCurrentProcess();
            return string.Create(CultureInfo.InvariantCulture,
                $"{self.WorkingSet64 / (1024 * 1024)} MB working set, {GC.GetTotalMemory(false) / (1024 * 1024)} MB managed");
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            return "?";
        }
    }
}
