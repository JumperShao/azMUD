using AzMud.App.Docking;
using AzMud.App.Session;
using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;

namespace AzMud.App.Views;

/// <summary>
/// Developer aid: <c>AZMUD_SCREENSHOT_DIR=/some/dir dotnet run --project src/AzMud.App -- --demo</c> walks through the
/// main screens, renders each window to a PNG (no screen-recording permission needed) and exits.
/// </summary>
internal static class DevScreenshotTour
{
    public const string EnvironmentVariable = "AZMUD_SCREENSHOT_DIR";

    public static async Task RunAsync(IClassicDesktopStyleApplicationLifetime desktop, MainWindow main, MainWindowViewModel vm, string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            await Task.Delay(2500); // demo connect + banner
            vm.Input.Submit("colors");
            vm.Input.Submit("look");
            await Task.Delay(900);
            Save(main, Path.Combine(dir, "01-main.png"));

            var output = main.ActiveView!.Output;

            // Flood test: time until 20k lines have been appended and rendered.
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var target = vm.Output.EndIndex + 20_000;
            vm.Input.Submit("spam 20000");
            while (vm.Output.EndIndex < target && sw.Elapsed < TimeSpan.FromSeconds(30)) await Task.Delay(10);
            await File.WriteAllTextAsync(Path.Combine(dir, "flood-timing.txt"),
                $"20000 lines appended in {sw.ElapsedMilliseconds} ms; buffer holds {vm.Output.Count} lines\n");
            vm.Input.Submit("spam 60");
            await Task.Delay(700);
            vm.Input.Submit("slow"); // keeps producing output for ~2s
            await Task.Delay(200);
            output.Main.ScrollRows(25); // scrolled back while output arrives → live pane + indicator
            await Task.Delay(2200);
            Save(main, Path.Combine(dir, "02-scrollback-split.png"));
            output.ScrollToEnd();

            vm.Input.Submit("login");
            await Task.Delay(500);
            main.ActiveView!.CommandInput.Text = "hunter2";
            await Task.Delay(300);
            Save(main, Path.Combine(dir, "03-password-mode.png"));
            vm.Input.Submit("secret");

            await vm.ShowSettingsEditorCommand.ExecuteAsync(null);
            await Task.Delay(800);
            // The package editor's floating window (the session's Package Editor tool).
            var layout = vm.Active.Layout;
            if (layout.Editor.Editor is { } editor && layout.WindowOf(layout.Editor)?.Host is Window editorWindow)
            {
                editor.Selected = editor.Nodes.OfType<ClassNodeViewModel>().SelectMany(c => c.Children).OfType<TriggerNodeViewModel>().LastOrDefault();
                await Task.Delay(600);
                Save(editorWindow, Path.Combine(dir, "04-settings-trigger.png"));
                editor.Selected = editor.Nodes.OfType<ClassNodeViewModel>().SelectMany(c => c.Children).OfType<MacroNodeViewModel>().FirstOrDefault();
                await Task.Delay(400);
                Save(editorWindow, Path.Combine(dir, "05-settings-macro.png"));
                layout.Close(layout.Editor);
            }

            var wasShown = vm.IsMapperVisible;
            await MapperTourAsync(desktop, main, vm, dir);
            vm.IsMapperVisible = wasShown; // don't leave the user's preference changed

            var sessions = vm.ConnectCommand.ExecuteAsync(null);
            await Task.Delay(700);
            if (desktop.Windows.OfType<SessionsWindow>().FirstOrDefault() is { } sessionsWindow)
            {
                Save(sessionsWindow, Path.Combine(dir, "09-sessions.png"));
                sessionsWindow.Close();
            }
            await sessions;

            var prefs = vm.ShowPreferencesCommand.ExecuteAsync(null);
            await Task.Delay(700);
            if (desktop.Windows.OfType<PreferencesWindow>().FirstOrDefault() is { } prefsWindow)
            {
                Save(prefsWindow, Path.Combine(dir, "10-preferences.png"));
                prefsWindow.Close();
            }
            await prefs;
        }
        catch (Exception ex)
        {
            await File.WriteAllTextAsync(Path.Combine(dir, "tour-error.txt"), ex.ToString());
        }
        finally
        {
            desktop.Shutdown();
        }
    }

    /// <summary>
    /// Real client session against the in-process <see cref="LoopbackMud"/> (GMCP rooms, a synthetic map): measures a
    /// flood through the whole pipeline on the UI thread, then shows the docked mapper during a walk, the detached
    /// mapper window and the room properties dialog.
    /// </summary>
    private static async Task MapperTourAsync(IClassicDesktopStyleApplicationLifetime desktop, MainWindow main, MainWindowViewModel vm, string dir)
    {
        var loopback = new LoopbackMud();
        if (App.SessionFactory is ClientSessionFactory factory) factory.Loopback = loopback;
        var profile = LoopbackMud.CreateProfileWithMap(Path.Combine(Path.GetTempPath(), "azmud-tour-" + Environment.ProcessId));
        vm.IsMapperVisible = true;
        main.ActiveView!.CommandInput.Text = "";
        vm.ConnectTo(profile);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while ((vm.Mapper.Map is null || vm.Mapper.Map.CurrentRoomId < 0) && sw.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(20);
        var connectMs = sw.ElapsedMilliseconds;

        // Flood through the real pipeline (loopback transport → telnet → ANSI → triggers → UI) while probing how long
        // input-priority work waits on the UI thread. The first run warms up (JIT), the second is reported.
        foreach (var (lines, report) in new[] { (5_000, false), (50_000, true) })
        {
            AvaloniaScriptDispatcher.LongestActionMs = 0;
            MainWindowViewModel.LongestFlushMs = 0;
            var gcPause = GC.GetTotalPauseDuration();
            var gc0 = GC.CollectionCount(0);
            var gc2 = GC.CollectionCount(2);
            var probe = UiLatencyProbe.Start();
            sw.Restart();
            var target = vm.Output.EndIndex + lines;
            vm.Input.Submit($"flood {lines}");
            while (vm.Output.EndIndex < target && sw.Elapsed < TimeSpan.FromSeconds(60)) await Task.Delay(10);
            var floodMs = sw.ElapsedMilliseconds;
            var latency = await probe.StopAsync();
            if (!report) continue;
            await File.AppendAllTextAsync(Path.Combine(dir, "flood-timing.txt"),
                $"ClientSession (UI-thread script dispatcher, loopback transport): connected + located in {connectMs} ms; " +
                $"{lines} lines in {floodMs} ms ({lines * 1000.0 / Math.Max(1, floodMs):0} lines/s); " +
                $"input-priority probe latency max {latency.Max:0.0} ms, p99 {latency.P99:0.0} ms, mean {latency.Mean:0.0} ms over {latency.Count} probes; " +
                $"longest session job {AvaloniaScriptDispatcher.LongestActionMs:0.0} ms, longest output flush {MainWindowViewModel.LongestFlushMs:0.0} ms; " +
                $"GC: {GC.CollectionCount(0) - gc0} collections ({GC.CollectionCount(2) - gc2} gen2), {(GC.GetTotalPauseDuration() - gcPause).TotalMilliseconds:0} ms paused, " +
                $"server GC {System.Runtime.GCSettings.IsServerGC}, latency mode {System.Runtime.GCSettings.LatencyMode}\n");
        }
        vm.ClearOutputCommand.Execute(null);

        // Walk to the lighthouse slowly so the path highlight is visible.
        loopback.ResponseDelay = TimeSpan.FromMilliseconds(450);
        vm.Input.Submit("look");
        await Task.Delay(700);
        if (vm.Mapper.Map?.Database.RoomsByVnum(1015).FirstOrDefault() is { } lighthouse)
        {
            vm.Mapper.WalkTo(lighthouse.Id);
            await Task.Delay(1250);
            Save(main, Path.Combine(dir, "06-main-docked-mapper.png"));
        }
        await Task.Delay(2500);
        loopback.ResponseDelay = TimeSpan.Zero;

        await ScriptingTourAsync(desktop, main, vm, dir);
        await MultiSessionTourAsync(desktop, main, vm, dir);

        // The map floated into its own window (Tools › Map › Mapper Window), the named windows docked under the output.
        var layout = vm.Active.Layout;
        vm.Input.Submit("#WIN chat {[Gossip] Alice: the map has its own window now}");
        vm.Input.Submit("#WIN tells {Carol tells you: drag its title onto the main window to dock it}");
        vm.FloatMapperCommand.Execute(null);
        await Task.Delay(800);
        if (FloatingWindow(layout, layout.Map) is { } mapper)
        {
            mapper.Position = new PixelPoint(main.Position.X + (int)(main.Bounds.Width * main.RenderScaling) - 200, main.Position.Y + 120);
            vm.Mapper.ZoomToFitCommand.Execute(null);
            await Task.Delay(400);
            Save(mapper, Path.Combine(dir, "07-mapper-window.png"));
            Save(main, Path.Combine(dir, "07b-main-map-floating-windows-docked.png"));
        }
        // A capture window floated too, then everything docked again.
        if (vm.FindNamedWindow("chat") is { } chat && layout.WindowTool(chat) is { } chatTool)
        {
            layout.Float(chatTool);
            await Task.Delay(600);
            if (FloatingWindow(layout, chatTool) is { } chatWindow) Save(chatWindow, Path.Combine(dir, "07c-floating-capture-window.png"));
        }
        layout.DockAll();
        await Task.Delay(400);
        foreach (var w in vm.NamedWindows.ToList()) w.CloseCommand.Execute(null);

        if (vm.Mapper.CurrentRoom is { } room)
        {
            var edit = vm.Mapper.EditRoomAsync(room.Id);
            await Task.Delay(600);
            if (desktop.Windows.OfType<RoomPropertiesWindow>().FirstOrDefault() is { } props)
            {
                Save(props, Path.Combine(dir, "08-room-properties.png"));
                props.Close();
            }
            await edit;
        }
        vm.Mapper.FollowCurrentRoom = true;
    }

    /// <summary>
    /// The script engines on the loopback session: named windows (#WIN, docked tools below the output), the gauge/status
    /// strip (#GAUGE, #STATUS) and a script dialog (#PROMPT).
    /// </summary>
    private static async Task ScriptingTourAsync(IClassicDesktopStyleApplicationLifetime desktop, MainWindow main, MainWindowViewModel vm, string dir)
    {
        vm.Input.Submit("#VAR hp 640;#VAR maxhp 800;#VAR mana 120;#VAR maxmana 500;#VAR gold 1234");
        vm.Input.Submit("#GAUGE hpbar HP @hp @maxhp 200 {} green red");
        vm.Input.Submit("#GAUGE manabar Mana @mana @maxmana 150 {} blue red");
        vm.Input.Submit("#STATUS {Gold: @gold  Room: %roomname()}");
        vm.Input.Submit("#WIN chat {[Gossip] Alice: anyone up for the lighthouse run?}");
        vm.Input.Submit("#WIN chat {[Gossip] Bob: meet at the square in 5}");
        vm.Input.Submit("#WIN tells {Carol tells you: thanks for the map!}");
        vm.Input.Submit("#LUA {zs.cmd.win('chat', '[Lua] ' .. zs.func.upper('lua reaches zScript too'))}");
        vm.Input.Submit("#ECHO Scripting: zScript and Lua engines attached.");
        vm.SelectedNamedWindow = vm.NamedWindows.FirstOrDefault(w => w.Name == "chat");
        await Task.Delay(1500);
        Save(main, Path.Combine(dir, "11-named-windows-gauges.png"));

        vm.Input.Submit("#PROMPT charname {What is your character's name?}");
        await Task.Delay(700);
        if (main.OwnedWindows.LastOrDefault() is { } prompt)
        {
            Save(prompt, Path.Combine(dir, "12-script-prompt.png"));
            prompt.Close();
        }
        await Task.Delay(200);
        foreach (var w in vm.NamedWindows.ToList()) w.CloseCommand.Execute(null);
    }

    /// <summary>
    /// Two session tabs (the demo world and the loopback MUD), find in scrollback, the script debugger and the command
    /// reference.
    /// </summary>
    private static async Task MultiSessionTourAsync(IClassicDesktopStyleApplicationLifetime desktop, MainWindow main, MainWindowViewModel vm, string dir)
    {
        var session = vm.Active;
        session.Input.Submit("#ALL {look}");
        session.Input.Submit("#NAME scout");
        await Task.Delay(1200);
        Save(main, Path.Combine(dir, "13-multi-session-tabs.png"));

        session.Input.Submit("look");
        await Task.Delay(500);
        vm.OpenFindCommand.Execute(null);
        session.Find.Query = "square";
        await Task.Delay(500);
        session.Find.Previous();
        await Task.Delay(400);
        Save(main, Path.Combine(dir, "14-find.png"));
        session.Find.Close();

        vm.ShowDebuggerCommand.Execute(null);
        session.Input.Submit("#DEBUG Tour: the script debugger shows #DEBUG messages");
        session.Input.Submit("#VAR hp 640;#WATCH @hp;#VAR hp 600");
        session.Input.Submit("#TRIGGER {^(%w)house$} {#VAR where %1}");
        session.Input.Submit("look");
        session.Input.Submit("#NOSUCHCOMMAND");
        await Task.Delay(900);
        if (FloatingWindow(session.Layout, session.Layout.Debugger) is { } debugger)
        {
            Save(debugger, Path.Combine(dir, "15-debugger.png"));
            debugger.Close();
        }

        session.Input.Submit("#HELP alias");
        await Task.Delay(800);
        if (desktop.Windows.OfType<HelpWindow>().FirstOrDefault() is { } help)
        {
            Save(help, Path.Combine(dir, "16-help.png"));
            help.Close();
        }
    }

    /// <summary>
    /// From a dedicated thread, posts an Input-priority job every ~2 ms and records how long each waited for the UI
    /// thread: the worst case is how long a keystroke or click could be delayed by session work.
    /// </summary>
    internal sealed class UiLatencyProbe
    {
        private readonly List<double> _samples = new();
        private volatile bool _stop;
        private Thread? _thread;

        public static UiLatencyProbe Start()
        {
            var p = new UiLatencyProbe();
            p._thread = new Thread(() =>
            {
                using var done = new ManualResetEventSlim();
                while (!p._stop)
                {
                    done.Reset();
                    var posted = System.Diagnostics.Stopwatch.GetTimestamp();
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        var ms = System.Diagnostics.Stopwatch.GetElapsedTime(posted).TotalMilliseconds;
                        lock (p._samples) p._samples.Add(ms);
                        done.Set();
                    }, Avalonia.Threading.DispatcherPriority.Input);
                    if (!done.Wait(TimeSpan.FromSeconds(10))) break;
                    Thread.Sleep(2);
                }
            }) { IsBackground = true, Name = "UI latency probe" };
            p._thread.Start();
            return p;
        }

        public async Task<(double Max, double P99, double Mean, int Count)> StopAsync()
        {
            _stop = true;
            await Task.Run(() => _thread?.Join(TimeSpan.FromSeconds(11)));
            lock (_samples)
            {
                if (_samples.Count == 0) return (0, 0, 0, 0);
                var sorted = _samples.OrderBy(x => x).ToList();
                return (sorted[^1], sorted[(int)Math.Min(sorted.Count - 1, Math.Ceiling(sorted.Count * 0.99) - 1)], sorted.Average(), sorted.Count);
            }
        }
    }

    /// <summary>The floating window of a tool, when it floats and its window is shown.</summary>
    private static ToolHostWindow? FloatingWindow(SessionLayout layout, SessionTool tool) => layout.WindowOf(tool)?.Host as ToolHostWindow;

    private static void Save(Window window, string path)
    {
        var scale = window.RenderScaling;
        var size = new PixelSize((int)(window.ClientSize.Width * scale), (int)(window.ClientSize.Height * scale));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bitmap.Render(window);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }
}
