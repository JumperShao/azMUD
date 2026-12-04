using AzMud.App.Services;
using Avalonia;

namespace AzMud.App;

internal static class Program
{
    // Don't use any Avalonia, third-party APIs or any SynchronizationContext-reliant code before AppMain is
    // called: things aren't initialized yet and stuff might break.
    [STAThread]
    public static int Main(string[] args)
    {
        // Claude's MCP server (Claude/McpBridge.cs): this process only relays Claude Code's stdio to the running azMUD's
        // socket. Before anything else: no window, no crash reporter, no Avalonia.
        if (args is [AzMud.App.Claude.McpBridge.Flag, var socket, ..])
            return AzMud.App.Claude.McpBridge.RunRelay(socket, Console.OpenStandardInput(), Console.OpenStandardOutput(),
                Environment.GetEnvironmentVariable(AzMud.App.Claude.McpBridge.TokenVariable));

        // The data-directory choice (Preferences › Application › Data directory) lives outside the data folder, so read
        // it before anything caches a path: CrashReporter.Install() is the first consumer of AppPaths. An explicit
        // AZMUD_HOME still wins, so portable installs and tests are unaffected.
        DataLocation.ApplyAtStartup();
        // Make the shared Lua folder visible from the first launch, even before a session is opened. A failure here
        // must not stop the app: the folder is optional until a script actually wants to use it.
        try { Directory.CreateDirectory(AppPaths.CommonDirectory); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }

        // First: crash logs for exceptions nothing else caught, and a marker that tells the next launch when this run
        // ended abnormally (see CrashReporter). Plain .NET code, so it is safe before Avalonia starts.
        var crashes = CrashReporter.Install();
        // The Dock icon's badge (Activity); set only once the app runs, so it is the real NSApp's (not the tests').
        if (OperatingSystem.IsMacOS()) AzMud.App.Views.DockBadge.Host = new AzMud.App.Views.MacDockBadge();
        // The picked app icon in the Dock (AppIcon); likewise only the real app's.
        if (OperatingSystem.IsMacOS()) AppIcons.Host = new MacAppIconHost();
        // macOS: Avalonia cannot start while no display is awake (lid closed, display sleep): wait for one.
        MacDisplayWait.WaitForDisplay();
        int code;
        try
        {
            code = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex) when (MacDisplayWait.IsNoDisplayFailure(ex))
        {
            // The display slept between the check and the start: start again in a new process once one is awake.
            if (!MacDisplayWait.RelaunchWhenDisplayWakes(args)) throw;
            crashes.Stop();
            return 0;
        }
        crashes.Stop(); // a normal exit only: after a crash the marker must stay for the next launch
        return code;
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont();
        // AZMUD_LOG=1 writes Avalonia's warnings (binding errors...) to stderr, e.g. for a launch check.
        return Environment.GetEnvironmentVariable("AZMUD_LOG") is { Length: > 0 }
            ? builder.LogToTextWriter(Console.Error, Avalonia.Logging.LogEventLevel.Warning)
            : builder.LogToTrace();
    }
}
