using AMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;

namespace AMud.App.Views;

/// <summary>
/// Developer aid: <c>AMUD_SCREENSHOT_DIR=/some/dir dotnet run --project src/AMud.App -- --demo</c> walks through the
/// main screens, renders each window to a PNG (no screen-recording permission needed) and exits.
/// </summary>
internal static class DevScreenshotTour
{
    public const string EnvironmentVariable = "AMUD_SCREENSHOT_DIR";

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

            var output = main.FindControl<Controls.MudOutputView>("OutputView")!;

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
            main.FindControl<Controls.CommandTextBox>("CommandLine")!.Text = "hunter2";
            await Task.Delay(300);
            Save(main, Path.Combine(dir, "03-password-mode.png"));
            vm.Input.Submit("secret");

            await vm.ShowSettingsEditorCommand.ExecuteAsync(null);
            await Task.Delay(800);
            if (desktop.Windows.OfType<SettingsEditorWindow>().FirstOrDefault() is { DataContext: SettingsEditorViewModel editor } editorWindow)
            {
                editor.Selected = editor.Nodes.OfType<ClassNodeViewModel>().SelectMany(c => c.Children).OfType<TriggerNodeViewModel>().LastOrDefault();
                await Task.Delay(600);
                Save(editorWindow, Path.Combine(dir, "04-settings-trigger.png"));
                editor.Selected = editor.Nodes.OfType<ClassNodeViewModel>().SelectMany(c => c.Children).OfType<MacroNodeViewModel>().FirstOrDefault();
                await Task.Delay(400);
                Save(editorWindow, Path.Combine(dir, "05-settings-macro.png"));
                editorWindow.Close();
            }

            vm.ShowMapperCommand.Execute(null);
            await Task.Delay(500);
            if (desktop.Windows.OfType<MapperWindow>().FirstOrDefault() is { } mapper)
            {
                Save(mapper, Path.Combine(dir, "06-mapper.png"));
                mapper.Close();
            }

            var sessions = vm.ConnectCommand.ExecuteAsync(null);
            await Task.Delay(700);
            if (desktop.Windows.OfType<SessionsWindow>().FirstOrDefault() is { } sessionsWindow)
            {
                Save(sessionsWindow, Path.Combine(dir, "07-sessions.png"));
                sessionsWindow.Close();
            }
            await sessions;

            var prefs = vm.ShowPreferencesCommand.ExecuteAsync(null);
            await Task.Delay(700);
            if (desktop.Windows.OfType<PreferencesWindow>().FirstOrDefault() is { } prefsWindow)
            {
                Save(prefsWindow, Path.Combine(dir, "08-preferences.png"));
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

    private static void Save(Window window, string path)
    {
        var scale = window.RenderScaling;
        var size = new PixelSize((int)(window.ClientSize.Width * scale), (int)(window.ClientSize.Height * scale));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        bitmap.Render(window);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }
}
