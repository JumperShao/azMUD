using System.Globalization;
using System.Runtime.InteropServices;
using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.App.ViewModels;
using AzMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AzMud.App.Views;

/// <summary>
/// Developer aid for recorded demos: <c>AZMUD_DEVCONTROL_DIR=/dir</c> makes the app execute command files dropped into
/// <c>/dir/inbox</c> (one at a time, in name order), append everything the MUD sends (text, prompts and GMCP) to <c>/dir/transcript.log</c>, and
/// record the main window to <c>/dir/frames</c> (a PNG per changed frame, named by its Unix time in milliseconds). No
/// screen-recording permission is needed because the window renders itself. See "DevControl" in the App README.
/// </summary>
/// <remarks>
/// Command file lines: plain text is typed into the command line and submitted; an empty line is ignored and
/// <c>@enter</c> sends a bare Enter; <c>@password</c> types <c>AZMUD_DEV_PASSWORD</c> (never logged);
/// <c>@connect name host port [mapfile]</c>; <c>@mapper on|off</c>; <c>@record on [fps]|off</c>; <c>@shot name</c>;
/// <c>@wait ms</c>; <c>@size w h</c>; <c>@log text</c>; <c>@quit</c>. Lines starting with <c>//</c> are comments.
/// </remarks>
internal static class DevControl
{
    public const string EnvironmentVariable = "AZMUD_DEVCONTROL_DIR";

    private static readonly object TranscriptGate = new();
    private static StreamWriter? _transcript;

    /// <summary>Holds the App Nap activity while DevControl runs (a demo must not be throttled before it connects).</summary>
    private static readonly object ActivityOwner = new();

    public static async Task RunAsync(IClassicDesktopStyleApplicationLifetime desktop, MainWindow main, MainWindowViewModel vm, string dir)
    {
        try
        {
            await RunCoreAsync(desktop, main, vm, dir);
        }
        catch (Exception ex)
        {
            // The loop must never end silently: a demo would just stop responding.
            Log("X", "devcontrol stopped: " + ex);
        }
    }

    private static async Task RunCoreAsync(IClassicDesktopStyleApplicationLifetime desktop, MainWindow main, MainWindowViewModel vm, string dir)
    {
        var inbox = Directory.CreateDirectory(Path.Combine(dir, "inbox")).FullName;
        var done = Directory.CreateDirectory(Path.Combine(dir, "done")).FullName;
        var frames = Directory.CreateDirectory(Path.Combine(dir, "frames")).FullName;
        var shots = Directory.CreateDirectory(Path.Combine(dir, "shots")).FullName;
        lock (TranscriptGate) _transcript = new StreamWriter(Path.Combine(dir, "transcript.log"), append: true) { AutoFlush = true };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log("X", "unhandled: " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => Log("X", "unobserved: " + e.Exception);
        Dispatcher.UIThread.UnhandledException += (_, e) => Log("X", "dispatcher: " + e.Exception);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Log("X", "process exit");
        if (CrashReporter.Current is { } crashes) crashes.NonFatalError += (message, log) => Log("X", $"{message} ({log})");
        vm.Activity.SetConnected(ActivityOwner, true);
        Log("C", $"devcontrol started, pid {Environment.ProcessId}");

        var recorder = new FrameRecorder(main, frames);
        var attached = new HashSet<IMudSession>(ReferenceEqualityComparer.Instance);
        while (true)
        {
            if (vm.Session is { } s && attached.Add(s))
            {
                s.LineAdded += (_, line) => Log("L", line.Text);
                s.PromptUpdated += (_, prompt) => { if (prompt is not null) Log("P", prompt.Text); };
                s.Disconnected += (_, reason) => Log("D", reason ?? "");
                s.EchoModeChanged += (_, password) => Log("E", "password mode " + password);
                if (s is ClientMudSession { Client: { } client }) client.GmcpReceived += (_, m) => Log("G", m.Package + " " + m.Json); // which rooms send Room.Info
            }

            string? next = null;
            try { next = Directory.EnumerateFiles(inbox, "*.cmd").Order(StringComparer.Ordinal).FirstOrDefault(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log("E", "inbox: " + ex.Message); }
            if (next is null)
            {
                await Task.Delay(150);
                continue;
            }

            string[] lines;
            try { lines = await File.ReadAllLinesAsync(next); }
            catch (IOException ex)
            {
                Log("E", $"{Path.GetFileName(next)}: {ex.Message}"); // still being written: try again
                await Task.Delay(150);
                continue;
            }
            foreach (var raw in lines)
            {
                var line = raw.TrimEnd();
                if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
                try
                {
                    if (await ExecuteAsync(line, desktop, main, vm, recorder, shots)) return; // @quit
                }
                catch (Exception ex)
                {
                    Log("E", $"{line}: {ex.GetType().Name}: {ex.Message}");
                }
            }
            try { File.Move(next, Path.Combine(done, Path.GetFileName(next)), overwrite: true); }
            catch (IOException ex)
            {
                Log("E", $"{Path.GetFileName(next)} could not be moved to done: {ex.Message}");
                File.Delete(next); // never run a file twice
            }
        }
    }

    /// <summary>Runs one command-file line; true for <c>@quit</c>. <paramref name="desktop"/> is null in tests.</summary>
    internal static async Task<bool> ExecuteAsync(string line, IClassicDesktopStyleApplicationLifetime? desktop, MainWindow main,
        MainWindowViewModel vm, FrameRecorder recorder, string shots)
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string Arg(int i) => i < parts.Length ? parts[i] : throw new ArgumentException($"{parts[0]} needs {i} argument(s)");
        switch (parts[0])
        {
            case "@connect":
                vm.ConnectTo(new Profile
                {
                    Name = Arg(1),
                    Host = Arg(2),
                    Port = int.Parse(Arg(3), CultureInfo.InvariantCulture),
                    MapFile = parts.Length > 4 ? parts[4] : null,
                });
                Log("C", $"connect {parts[2]}:{parts[3]}");
                break;
            case "@password":
                await TypeAsync(CommandLine(main), new string('•', 10), mask: true);
                vm.Input.SubmitText(Environment.GetEnvironmentVariable("AZMUD_DEV_PASSWORD") ?? "");
                CommandLine(main)?.Clear();
                Log("C", "(password sent)");
                break;
            case "@enter":
                await Task.Delay(250);
                vm.Input.SubmitText("");
                Log("C", "> (enter)");
                break;
            case "@mapper":
                vm.IsMapperVisible = Arg(1) == "on";
                break;
            case "@record":
                if (Arg(1) == "on")
                    recorder.Start(parts.Length > 2 ? double.Parse(parts[2], CultureInfo.InvariantCulture) : 4);
                else recorder.Stop();
                Log("C", $"record {parts[1]} ({recorder.Saved} frames saved, {recorder.Skipped} unchanged skipped)");
                break;
            case "@shot":
                Save(main, Path.Combine(shots, Arg(1) + ".png"), main.RenderScaling);
                break;
            case "@ui":
                Log("C", $"ui {line[4..].Trim()}: {vm.Active.ExecuteUiCommand(line[4..].Trim())}"); // a menu command by name (#CMD's list)
                break;
            case "@activate":
                main.Activate(); // as clicking the main window does
                break;
            case "@windows":
                // Each open window: title, owner, Topmost, active, and on macOS the AppKit level and front-to-back order.
                if (desktop is not null)
                    foreach (var w in desktop.Windows)
                        Log("W", $"{w.Title} | owner={(w.Owner as Window)?.Title ?? "-"} | topmost={w.Topmost} | active={w.IsActive} | {MacWindows.Describe(w)}");
                break;
            case "@wait":
                await Task.Delay(int.Parse(Arg(1), CultureInfo.InvariantCulture));
                break;
            case "@size":
                main.Width = double.Parse(Arg(1), CultureInfo.InvariantCulture);
                main.Height = double.Parse(Arg(2), CultureInfo.InvariantCulture);
                break;
            case "@log":
                Log("C", "# " + line[4..].Trim());
                break;
            case "@quit":
                recorder.Stop();
                await recorder.FlushAsync();
                Log("C", "quit");
                vm.Activity.SetConnected(ActivityOwner, false);
                desktop?.Shutdown();
                return true;
            default:
                if (line.StartsWith('@') && !line.StartsWith("@@", StringComparison.Ordinal) && parts[0].Length > 1 && char.IsLetter(parts[0][1]))
                    throw new ArgumentException($"unknown directive {parts[0]} (type @@ for a line that starts with @)");
                if (line.StartsWith("@@", StringComparison.Ordinal)) line = line[1..];
                await TypeAsync(CommandLine(main), line, mask: false);
                vm.Input.SubmitText(line);
                Log("C", "> " + line);
                break;
        }
        return false;
    }

    /// <summary>The active tab's command line (each tab has its own).</summary>
    private static TextBox? CommandLine(MainWindow main) => main.ActiveView?.CommandInput;

    /// <summary>Types text into the command line a character at a time so the recording shows it being entered.</summary>
    private static async Task TypeAsync(TextBox? box, string text, bool mask)
    {
        if (box is null) return;
        box.Focus();
        for (var i = 1; i <= text.Length; i++)
        {
            box.Text = text[..i];
            box.CaretIndex = i;
            await Task.Delay(mask ? 40 : 55);
        }
        await Task.Delay(250);
    }

    private static void Log(string kind, string text)
    {
        try
        {
            lock (TranscriptGate) _transcript?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {kind} {text}");
        }
        catch (Exception)
        {
            // Also runs in ProcessExit and exception handlers, which must never throw.
        }
    }

    private static void Save(Window window, string path, double scale)
    {
        var size = new PixelSize((int)(window.ClientSize.Width * scale), (int)(window.ClientSize.Height * scale));
        if (size.Width <= 0 || size.Height <= 0) return;
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bitmap.Render(window);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }

    /// <summary>
    /// Records the window: renders it on the UI thread at the frame rate, drops frames identical to the previous one (an
    /// idle window costs no disk), and encodes the PNGs on a worker thread so the UI keeps its pace. The command lines'
    /// carets do not blink while recording, so an idle window really is identical from frame to frame.
    /// </summary>
    internal sealed class FrameRecorder(Window window, string directory)
    {
        private static readonly TimeSpan SteadyCaret = TimeSpan.FromDays(1);
        private readonly Dictionary<TextBox, TimeSpan> _carets = new(ReferenceEqualityComparer.Instance);
        private DispatcherTimer? _timer;
        private byte[]? _previous;
        private int _encoding;
        private Task _encoder = Task.CompletedTask;

        public int Saved { get; private set; }
        public int Skipped { get; private set; }
        public int Dropped { get; private set; }

        /// <summary>Scale of the frames (1 = the window's size in logical pixels).</summary>
        public double Scale { get; init; } = 1.0;

        public bool IsRecording => _timer is not null;

        public void Start(double fps)
        {
            Stop();
            _timer = new DispatcherTimer(TimeSpan.FromSeconds(1 / Math.Clamp(fps, 0.5, 30)), DispatcherPriority.Background, (_, _) => Capture());
            _timer.Start();
        }

        public void Stop()
        {
            _timer?.Stop();
            _timer = null;
            foreach (var (box, interval) in _carets) box.CaretBlinkInterval = interval;
            _carets.Clear();
            _previous = null;
        }

        /// <summary>Waits for the frames still being encoded.</summary>
        public Task FlushAsync() => _encoder;

        /// <summary>Renders one frame (UI thread); true when it was new and is being saved.</summary>
        public bool Capture()
        {
            try
            {
                SteadyCarets();
                var size = new PixelSize((int)(window.ClientSize.Width * Scale), (int)(window.ClientSize.Height * Scale));
                if (!window.IsVisible || window.WindowState == WindowState.Minimized || size.Width <= 0 || size.Height <= 0) return false;
                if (Volatile.Read(ref _encoding) > 2)
                {
                    Dropped++; // the encoder is behind: keep the UI responsive rather than queueing frames
                    return false;
                }
                var dpi = new Vector(96 * Scale, 96 * Scale);
                var stride = size.Width * 4;
                var pixels = new byte[stride * size.Height];
                PixelFormat format;
                AlphaFormat alpha;
                using (var bitmap = new RenderTargetBitmap(size, dpi))
                {
                    bitmap.Render(window);
                    format = bitmap.Format ?? PixelFormat.Bgra8888;
                    alpha = bitmap.AlphaFormat ?? AlphaFormat.Premul;
                    var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                    try { bitmap.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), pixels.Length, stride); }
                    finally { handle.Free(); }
                }
                if (_previous is { } previous && previous.AsSpan().SequenceEqual(pixels))
                {
                    Skipped++;
                    return false;
                }
                _previous = pixels;
                Saved++;
                var path = Path.Combine(directory, $"{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds():D13}.png");
                Interlocked.Increment(ref _encoding);
                var previousEncoder = _encoder;
                _encoder = Task.Run(async () =>
                {
                    try
                    {
                        await previousEncoder; // in order
                        Encode(pixels, size, dpi, stride, format, alpha, path);
                    }
                    catch (Exception ex)
                    {
                        Log("E", "frame: " + ex.Message);
                    }
                    finally
                    {
                        Interlocked.Decrement(ref _encoding);
                    }
                });
                return true;
            }
            catch (Exception ex)
            {
                // e.g. the window is closing, or resizing while the frame renders
                Log("E", "frame: " + ex.Message);
                return false;
            }
        }

        private static void Encode(byte[] pixels, PixelSize size, Vector dpi, int stride, PixelFormat format, AlphaFormat alpha, string path)
        {
            var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                using var bitmap = new Bitmap(format, alpha, handle.AddrOfPinnedObject(), size, dpi, stride);
                bitmap.Save(path, PngBitmapEncoderOptions.Default);
            }
            finally
            {
                handle.Free();
            }
        }

        private void SteadyCarets()
        {
            foreach (var box in window.GetVisualDescendants().OfType<TextBox>())
            {
                if (_carets.ContainsKey(box)) continue;
                _carets[box] = box.CaretBlinkInterval;
                box.CaretBlinkInterval = SteadyCaret;
            }
        }
    }
}
