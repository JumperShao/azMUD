using AMud.App.Services;
using AMud.App.Session;
using AMud.App.Sound;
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
    /// Creates sessions for profiles: real <see cref="ClientSessionFactory"/> sessions (the demo profile stays fake).
    /// </summary>
    public static ISessionFactory SessionFactory { get; set; } = new ClientSessionFactory();

    /// <summary>Settings and map importer (AMud.Import).</summary>
    public static IImportService ImportService { get; set; } = new CmudImportService();

    /// <summary>Plays sounds: the platform's player in the desktop app, nothing elsewhere (tests, headless).</summary>
    public static ISoundPlayer SoundPlayer { get; set; } = NullSoundPlayer.Instance;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Resources["MonospaceFontFamily"] = new FontFamily(PlatformInfo.DefaultMonospaceFont);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            SoundPlayer = SoundPlayers.CreateDefault();
            // Passwords go to the Keychain / Credential Manager / Secret Service, never into the profile files.
            var library = new ProfileLibrary(new CredentialProfileStore(new NativeProfileStore(), CredentialStores.CreateDefault()));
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
                if (Environment.GetEnvironmentVariable(DevControl.EnvironmentVariable) is { Length: > 0 } control)
                    _ = DevControl.RunAsync(desktop, window, vm, control);
                await vm.StartupAsync(args);
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
