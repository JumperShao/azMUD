using AMud.App.Session;
using AMud.App.ViewModels;
using AMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace AMud.App.Views;

/// <summary>
/// Developer aid for recorded demos: <c>AMUD_DEVCONTROL_DIR=/dir</c> makes the app execute command files dropped into
/// <c>/dir/inbox</c> (one at a time, in name order), append everything the MUD sends to <c>/dir/transcript.log</c>, and
/// record the main window to <c>/dir/frames</c> (PNG per frame, timestamp in the name). No screen-recording
/// permission is needed because the window renders itself.
/// </summary>
/// <remarks>
/// Command file lines: plain text is typed into the command line and submitted; <c>@password</c> types
/// <c>AMUD_DEV_PASSWORD</c> (never logged); <c>@connect name host port [mapfile]</c>; <c>@mapper on|off</c>;
/// <c>@record on|off</c>; <c>@shot name</c>; <c>@wait ms</c>; <c>@size w h</c>; <c>@quit</c>.
/// </remarks>
internal static class DevControl
{
    public const string EnvironmentVariable = "AMUD_DEVCONTROL_DIR";

    private static StreamWriter? _transcript;

    public static async Task RunAsync(IClassicDesktopStyleApplicationLifetime desktop, MainWindow main, MainWindowViewModel vm, string dir)
    {
        var inbox = Directory.CreateDirectory(Path.Combine(dir, "inbox")).FullName;
        var done = Directory.CreateDirectory(Path.Combine(dir, "done")).FullName;
        var frames = Directory.CreateDirectory(Path.Combine(dir, "frames")).FullName;
        var shots = Directory.CreateDirectory(Path.Combine(dir, "shots")).FullName;
        _transcript = new StreamWriter(Path.Combine(dir, "transcript.log"), append: true) { AutoFlush = true };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log("X", "unhandled: " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => Log("X", "unobserved: " + e.Exception);
        Dispatcher.UIThread.UnhandledException += (_, e) => Log("X", "dispatcher: " + e.Exception);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Log("X", "process exit");
        var recording = false;
        IMudSession? attached = null;

        var frameTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) =>
        {
            if (!recording) return;
            try { Save(main, Path.Combine(frames, $"{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds():D13}.png"), 1.0); }
            catch (Exception ex) { Log("E", "frame: " + ex.Message); }
        });
        frameTimer.Start();

        var commandLine = main.FindControl<Controls.CommandTextBox>("CommandLine")!;
        while (true)
        {
            if (vm.Session is { } s && !ReferenceEquals(s, attached))
            {
                attached = s;
                s.LineAdded += (_, line) => Log("L", line.Text);
                s.PromptUpdated += (_, prompt) => { if (prompt is not null) Log("P", prompt.Text); };
                s.Disconnected += (_, reason) => Log("D", reason ?? "");
                s.EchoModeChanged += (_, password) => Log("E", "password mode " + password);
            }

            var next = Directory.EnumerateFiles(inbox, "*.cmd").Order(StringComparer.Ordinal).FirstOrDefault();
            if (next is null)
            {
                await Task.Delay(150);
                continue;
            }

            foreach (var raw in await File.ReadAllLinesAsync(next))
            {
                var line = raw.TrimEnd();
                if (line.Length == 0) continue;
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                switch (parts[0])
                {
                    case "@connect":
                        vm.ConnectTo(new Profile
                        {
                            Name = parts[1],
                            Host = parts[2],
                            Port = int.Parse(parts[3]),
                            MapFile = parts.Length > 4 ? parts[4] : null,
                        });
                        Log("C", $"connect {parts[2]}:{parts[3]}");
                        break;
                    case "@password":
                        await TypeAsync(commandLine, new string('•', 10), mask: true);
                        vm.Input.SubmitText(Environment.GetEnvironmentVariable("AMUD_DEV_PASSWORD") ?? "");
                        commandLine.Text = "";
                        Log("C", "(password sent)");
                        break;
                    case "@mapper":
                        vm.IsMapperDocked = parts[1] == "on";
                        break;
                    case "@record":
                        recording = parts[1] == "on";
                        break;
                    case "@shot":
                        Save(main, Path.Combine(shots, parts[1] + ".png"), main.RenderScaling);
                        break;
                    case "@wait":
                        await Task.Delay(int.Parse(parts[1]));
                        break;
                    case "@size":
                        main.Width = double.Parse(parts[1]);
                        main.Height = double.Parse(parts[2]);
                        break;
                    case "@quit":
                        recording = false;
                        desktop.Shutdown();
                        return;
                    default:
                        await TypeAsync(commandLine, line, mask: false);
                        vm.Input.SubmitText(line);
                        Log("C", "> " + line);
                        break;
                }
            }
            File.Move(next, Path.Combine(done, Path.GetFileName(next)), overwrite: true);
        }
    }

    /// <summary>Types text into the command line a character at a time so the recording shows it being entered.</summary>
    private static async Task TypeAsync(TextBox box, string text, bool mask)
    {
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
        try { _transcript?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {kind} {text}"); }
        catch (ObjectDisposedException) { }
    }

    private static void Save(Window window, string path, double scale)
    {
        var size = new PixelSize((int)(window.ClientSize.Width * scale), (int)(window.ClientSize.Height * scale));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bitmap.Render(window);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }
}
