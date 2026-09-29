using AMud.App.Services;
using AMud.App.Session;
using AMud.App.ViewModels;
using AMud.App.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

namespace AMud.App;

public partial class App : Application
{
    /// <summary>
    /// Creates sessions for profiles. Composition-root seam: replace <see cref="DemoSessionFactory"/> with a factory
    /// that adapts AMud.Client's session to <see cref="IMudSession"/> (see README).
    /// </summary>
    public static ISessionFactory SessionFactory { get; set; } = new DemoSessionFactory();

    /// <summary>Importer hook (AMud.Import); placeholder until wired.</summary>
    public static IImportService ImportService { get; set; } = new UnavailableImportService();

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Resources["MonospaceFontFamily"] = new FontFamily(PlatformInfo.DefaultMonospaceFont);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var library = new ProfileLibrary(new JsonProfileStore());
            var window = new MainWindow();
            var windows = new WindowService(window, library);
            var vm = new MainWindowViewModel(library, SessionFactory, windows, ImportService, new JsonPreferencesStore());
            window.DataContext = vm;
            NativeMenu.SetMenu(this, MainMenu.BuildApplicationMenu(vm));

            desktop.MainWindow = window;
            desktop.ShutdownRequested += (_, _) => vm.Dispose();
            var args = desktop.Args ?? [];
            window.Opened += async (_, _) =>
            {
                if (Environment.GetEnvironmentVariable(DevScreenshotTour.EnvironmentVariable) is { Length: > 0 } dir)
                    _ = DevScreenshotTour.RunAsync(desktop, window, vm, dir);
                await vm.StartupAsync(args);
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
