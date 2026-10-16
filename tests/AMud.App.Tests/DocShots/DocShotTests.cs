using AMud.App.Tests.Support;
using AMud.App.Views;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;

namespace AMud.App.Tests.DocShots;

/// <summary>
/// The documentation site's screenshots (pages/docs/images/shots), rendered headless from the real windows against the
/// built-in loopback MUD. Opt-in: they run only with <c>AMUD_DOCSHOTS=1</c> (see pages/README.md).
/// </summary>
[Trait("Category", "DocShots")]
public sealed class DocShotTests
{
    private static string? OutDir =>
        Environment.GetEnvironmentVariable("AMUD_DOCSHOTS") is { Length: > 0 }
            ? Environment.GetEnvironmentVariable("AMUD_DOCSHOTS_DIR") ?? Path.Combine(RepoRoot(), "pages", "docs", "images", "shots")
            : null;

    private static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "pages")) && File.Exists(Path.Combine(d.FullName, "AMud.slnx"))) return d.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static void Save(Avalonia.Controls.TopLevel window, string name)
    {
        Ui.Drain();
        using var frame = window.CaptureRenderedFrame()!;
        Directory.CreateDirectory(OutDir!);
        frame.Save(Path.Combine(OutDir!, name), PngBitmapEncoderOptions.Default);
    }

    [AvaloniaFact]
    public async Task Main_window_with_the_map()
    {
        Assert.SkipWhen(OutDir is null, "set AMUD_DOCSHOTS=1 to render the documentation's screenshots");
        await using var h = await LoopbackHarness.StartAsync();
        var window = new MainWindow { DataContext = h.ViewModel, Width = 1280, Height = 800 };
        window.Show();
        h.ViewModel.IsMapperVisible = true;
        h.ViewModel.Input.Submit("look");
        await Task.Delay(400);
        Save(window, "main-window.png");
        window.Close();
    }
}
