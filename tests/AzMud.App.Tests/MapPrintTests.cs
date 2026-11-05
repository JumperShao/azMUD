using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>The map panel's File › Print: the shown zone and level as an image, through the output's print path.</summary>
public sealed class MapPrintTests
{
    [AvaloniaFact]
    public async Task Print_sends_the_shown_level_as_an_image_page_to_the_print_dialog()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var zone = vm.View.Zone!;
        Assert.Equal("The print dialog is open.", await vm.PrintMapAsync());
        var (html, title, background) = Assert.Single(h.Windows.Prints);
        Assert.Equal($"{zone.Name} (level 0)", title);
        Assert.Contains($"{zone.Name} — level 0", html);
        Assert.Contains("<img src=\"data:image/png;base64,", html);
        var bg = vm.View.Settings.Background;
        Assert.Equal(new AzMud.Core.Text.RgbColor(bg.R, bg.G, bg.B), background);

        // The image is a PNG of the level, fitted to the page's width.
        var start = html.IndexOf("base64,", StringComparison.Ordinal) + 7;
        var png = Convert.FromBase64String(html[start..html.IndexOf('"', start)]);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], png[..4]);
        var width = int.Parse(System.Text.RegularExpressions.Regex.Match(html, "width=\"(\\d+)\"").Groups[1].Value);
        Assert.InRange(width, 1, (int)MapperViewModel.PrintWidth);

        // No map: nothing to print.
        h.Mapper.Close(save: false);
        Assert.Null(await vm.PrintMapAsync());
        Assert.Single(h.Windows.Prints);
    }

    [Fact]
    public void The_page_scales_a_wide_image_to_the_page_and_reads_well_on_a_dark_map()
    {
        // A PNG header for a 1040 × 520 image (the rest is not read).
        var png = new byte[32];
        png[0] = 0x89;
        png[18] = 0x04; png[19] = 0x10; // 1040
        png[22] = 0x02; png[23] = 0x08; // 520
        var html = MapperViewModel.MapPrintPage("Town & Docks", 2, png, Avalonia.Media.Color.FromRgb(20, 20, 30));
        Assert.Contains("width=\"520\" height=\"260\"", html);
        Assert.Contains("Town &amp; Docks — level 2", html);
        Assert.Contains("color:#E6E6E6", html);
        Assert.Contains("background:#14141E", html);
    }
}
