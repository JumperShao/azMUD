using AMud.App.Services;
using Avalonia;

namespace AMud.App;

internal static class Program
{
    // Don't use any Avalonia, third-party APIs or any SynchronizationContext-reliant code before AppMain is
    // called: things aren't initialized yet and stuff might break.
    [STAThread]
    public static int Main(string[] args)
    {
        // First: crash logs for exceptions nothing else caught, and a marker that tells the next launch when this run
        // ended abnormally (see CrashReporter). Plain .NET code, so it is safe before Avalonia starts.
        var crashes = CrashReporter.Install();
        // The Dock icon's badge (Activity); set only once the app runs, so it is the real NSApp's (not the tests').
        if (OperatingSystem.IsMacOS()) AMud.App.Views.DockBadge.Host = new AMud.App.Views.MacDockBadge();
        var code = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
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
        // AMUD_LOG=1 writes Avalonia's warnings (binding errors...) to stderr, e.g. for a launch check.
        return Environment.GetEnvironmentVariable("AMUD_LOG") is { Length: > 0 }
            ? builder.LogToTextWriter(Console.Error, Avalonia.Logging.LogEventLevel.Warning)
            : builder.LogToTrace();
    }
}
