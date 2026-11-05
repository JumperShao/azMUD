using System.Text;
using AzMud.App.Controls;
using AzMud.App.Output;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Text;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AzMud.App.Tests;

/// <summary>The output: lines edited after they were shown (#PSUB, #GAG -n), #FREEZE, #WRAP, find, copy and save, #IMAGE.</summary>
public class OutputFeatureTests
{
    private static OutputBuffer Buffer(params string[] lines)
    {
        var b = new OutputBuffer(100);
        b.AppendRange(lines.Select(l => new StyledLine(l)).ToList());
        return b;
    }

    // ------------------------------------------------------------------ ReplaceLine / RemoveLines

    [Fact]
    public void OutputBuffer_ReplacesAndRemovesLinesAlreadyShown()
    {
        var b = Buffer("a", "b", "c", "d");
        var changes = new List<(OutputBufferChange, int, long)>();
        b.Changed += (_, e) => changes.Add((e.Change, e.Count, e.Index));
        Assert.Equal(1, b.IndexOf(b[1]));
        Assert.True(b.Replace(1, new StyledLine("B")));
        Assert.Equal("B", b[1].Text);
        Assert.Equal(2, b.Remove([2, 0]));
        Assert.Equal(["B", "d"], Enumerable.Range(0, b.Count).Select(i => b[b.FirstIndex + i].Text));
        Assert.Equal([(OutputBufferChange.Replaced, 1, 1L), (OutputBufferChange.Removed, 2, 0L)], changes);

        // In a full ring buffer too.
        var ring = new OutputBuffer(100);
        ring.AppendRange(Enumerable.Range(0, 250).Select(i => new StyledLine($"l{i}")).ToList());
        Assert.Equal(1, ring.Remove([ring.EndIndex - 2]));
        Assert.Equal("l249", ring[ring.EndIndex - 1].Text);
        Assert.Equal("l247", ring[ring.EndIndex - 2].Text);
        Assert.Equal(99, ring.Count);
    }

    [AvaloniaFact]
    public async Task Psub_OnADisplayedLine_AndGagMinusN_EditTheOutput()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Edit");
        s.Input.Submit("#TRIGGER {^gamma} {#PSUB {XX} 1 2 1 1}");
        s.Input.Submit("#TRIGGER {^delta} {#GAG -1}");
        h.ServerSend(s, "alpha\r\nbeta\r\ngamma\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(s).Contains("gamma"), what: "gamma shown");
        Ui.Drain();
        Assert.Contains("XXta", TransportHarness.Lines(s)); // beta, edited by the trigger on the next line
        Assert.DoesNotContain("beta", TransportHarness.Lines(s));
        h.ServerSend(s, "delta\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(s).Contains("delta"), what: "delta shown");
        Ui.Drain();
        var lines = TransportHarness.Lines(s);
        Assert.DoesNotContain("gamma", lines); // removed by #GAG -1
        var at = lines.IndexOf("alpha");
        Assert.Equal(["alpha", "XXta", "delta"], lines.Skip(at).Where(l => l is "alpha" or "XXta" or "delta").ToList());

        // A second edit of the same line builds on the first (the line is edited in place).
        s.Input.Submit("#PCOL red 1 2 2 2");
        Ui.Drain();
        var edited = s.Output[s.Output.IndexOf(s.Client!.Client.RecentLines.First(l => l.Text == "XXta"))];
        Assert.Equal("XXta", edited.Text);
    }

    // ------------------------------------------------------------------ #FREEZE and #WRAP

    [AvaloniaFact]
    public async Task Freeze_KeepsTheOutputStill_UntilUnfrozen()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Freeze");
        for (var i = 0; i < 80; i++) s.Output.Append(new StyledLine($"line {i}"));
        var window = new MainWindow { DataContext = h.ViewModel, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        var main = window.ActiveView!.Output.Main;
        Assert.False(main.IsScrolledBack);

        s.Input.Submit("#FREEZE");
        Ui.Drain();
        Assert.True(s.IsFrozen);
        Assert.True(main.IsFrozen);
        var value = main.ScrollValue;
        for (var i = 0; i < 20; i++) s.Output.Append(new StyledLine($"more {i}"));
        s.Output.RequestScrollToEnd(); // sending a command does not unfreeze
        Ui.Drain();
        Assert.True(main.IsScrolledBack);
        Assert.Equal(value, main.ScrollValue);
        Assert.Equal(20, main.NewLinesBelow);
        Assert.True(h.ViewModel.IsFrozen);

        s.Input.Submit("#FREEZE 0");
        Ui.Drain();
        Assert.False(s.IsFrozen);
        Assert.False(main.IsScrolledBack);

        // #WRAP: off, then at a column.
        s.Input.Submit("#WRAP");
        Ui.Drain();
        Assert.False(s.WordWrap);
        Assert.False(main.WordWrap);
        s.Input.Submit("#WRAP 40");
        Ui.Drain();
        Assert.True(main.WordWrap);
        Assert.Equal(40, main.WrapColumn);
        window.Close();
    }

    // ------------------------------------------------------------------ find

    [AvaloniaFact]
    public void Find_SearchesIncrementally_WithNextPreviousRegexAndCase()
    {
        var b = Buffer("The orc hits you.", "You hit the ORC.", "nothing here", "An orc and an orc.");
        var find = new FindViewModel(b);
        find.Open();
        find.Query = "orc";
        Assert.Equal(4, find.MatchCount);
        Assert.Equal(new OutputMatch(3, 14, 3), find.Current); // the newest match first
        Assert.Equal("4 of 4", find.Summary);
        find.Previous();
        Assert.Equal(new OutputMatch(3, 3, 3), find.Current);
        find.Previous();
        Assert.Equal(1, find.Current!.Value.Line);
        find.Next();
        find.Next();
        find.Next(); // wraps to the oldest
        Assert.Equal(new OutputMatch(0, 4, 3), find.Current);

        find.MatchCase = true;
        Assert.Equal(3, find.MatchCount);
        find.UseRegex = true;
        find.Query = @"\b(hit|hits)\b";
        Assert.Equal(2, find.MatchCount);
        find.Query = "(unclosed";
        Assert.True(find.HasError);
        Assert.Null(find.Pattern);
        Assert.Equal("Invalid pattern", find.Summary);
        find.Query = "zzz";
        Assert.Equal("No matches", find.Summary);
        find.Close();
        Assert.Null(find.Pattern);
    }

    [AvaloniaFact]
    public void Find_InTheWindow_HighlightsAndScrollsToTheMatch()
    {
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var s = vm.Active;
        s.Output.Append(new StyledLine("The dragon's hoard glitters."));
        for (var i = 0; i < 300; i++) s.Output.Append(new StyledLine($"filler line {i}"));
        var window = new MainWindow { DataContext = vm, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        vm.OpenFindCommand.Execute(null);
        Ui.Drain();
        var view = window.ActiveView!;
        Assert.True(view.FindTextBox.IsVisible);
        view.FindTextBox.Text = "hoard";
        Ui.Drain();
        Assert.Equal(1, s.Find.MatchCount);
        Assert.NotNull(view.Output.Main.SearchPattern);
        Assert.Equal(s.Find.Current, view.Output.Main.CurrentMatch);
        Assert.True(view.Output.Main.IsScrolledBack); // revealed the old line

        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        TestShots.Save(frame!, "find-in-scrollback.png");

        // Escape in the find box closes it.
        view.FindTextBox.Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Ui.Drain();
        Assert.False(s.Find.IsOpen);
        window.Close();
    }

    // ------------------------------------------------------------------ copy and save

    [Fact]
    public void Formatter_WritesTextAnsiAndHtml()
    {
        var line = new StyledLine();
        line.Append("red", new TextStyle(new RgbColor(255, 0, 0), RgbColor.Default, TextAttributes.Bold));
        line.Append(" <plain>", TextStyle.Default);
        IReadOnlyList<StyledLine> lines = [line, new StyledLine("second")];
        Assert.Equal("red <plain>\nsecond", OutputFormatter.ToText(lines));
        var ansi = OutputFormatter.ToAnsi(lines);
        Assert.Contains("\e[", ansi);
        Assert.Contains("red", ansi);
        var html = OutputFormatter.ToHtmlFragment(lines);
        Assert.Contains("color:#FF0000", html);
        Assert.Contains("font-weight:bold", html);
        Assert.Contains("&lt;plain&gt;", html);
        Assert.Equal(OutputCopyFormat.Html, OutputFormatter.FormatFor("x.HTML"));
        Assert.Equal(OutputCopyFormat.Ansi, OutputFormatter.FormatFor("x.ans"));

        // Windows' CF_HTML header offsets point at the fragment.
        var cf = OutputFormatter.WindowsHtmlClipboard("<b>x</b>");
        var text = Encoding.UTF8.GetString(cf);
        int Offset(string key) => int.Parse(text[(text.IndexOf(key, StringComparison.Ordinal) + key.Length)..].Split('\r')[0]);
        Assert.Equal("<b>x</b>", Encoding.UTF8.GetString(cf, Offset("StartFragment:"), Offset("EndFragment:") - Offset("StartFragment:")));
    }

    [AvaloniaFact]
    public async Task SaveScrollback_WritesTheFormatOfTheExtension()
    {
        using var dir = new TempDir();
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var s = vm.Active;
        s.Output.Append(new StyledLine("<saved line>"));
        Assert.True(await s.SaveScrollbackAsync(dir.File("out.html")));
        var html = await File.ReadAllTextAsync(dir.File("out.html"));
        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("&lt;saved line&gt;", html);
        Assert.True(await s.SaveScrollbackAsync(dir.File("out.txt")));
        Assert.Contains("<saved line>", await File.ReadAllTextAsync(dir.File("out.txt")));
    }

    [AvaloniaFact]
    public void Selection_IsCopiedWithItsColours()
    {
        var b = new OutputBuffer();
        var line = new StyledLine();
        line.Append("one ", TextStyle.Default);
        line.Append("two", new TextStyle(new RgbColor(0, 255, 0), RgbColor.Default));
        b.Append(line);
        var view = new MudTextView { Buffer = b };
        view.SelectAll();
        var lines = view.GetSelectedLines();
        Assert.Equal("one two", Assert.Single(lines).Text);
        Assert.Equal(new RgbColor(0, 255, 0), lines[0].Runs[^1].Style.Foreground);
        Assert.Equal("wo", MudTextView.Slice(line, 5, 7).Text);
    }

    // ------------------------------------------------------------------ #IMAGE

    private static string WritePng(string path, int width, int height)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
        using (var ctx = bitmap.CreateDrawingContext()) ctx.FillRectangle(Brushes.OrangeRed, new Rect(0, 0, width, height));
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
        return path;
    }

    [AvaloniaFact]
    public async Task ImageLoader_LoadsLocalFilesAndUrls_WithLimits()
    {
        using var dir = new TempDir();
        var png = WritePng(dir.File("map.png"), 40, 30);
        using (var bitmap = await ImageLoader.LoadAsync(png))
            Assert.Equal(new PixelSize(40, 30), bitmap.PixelSize);

        await Assert.ThrowsAsync<ImageLoadException>(() => ImageLoader.LoadAsync(dir.File("missing.png")));
        await File.WriteAllTextAsync(dir.File("not.png"), "not an image");
        await Assert.ThrowsAsync<ImageLoadException>(() => ImageLoader.LoadAsync(dir.File("not.png")));

        var previous = (ImageLoader.MaxBytes, ImageLoader.Http);
        try
        {
            ImageLoader.MaxBytes = 16;
            var tooLarge = await Assert.ThrowsAsync<ImageLoadException>(() => ImageLoader.LoadAsync(png));
            Assert.Contains("too large", tooLarge.Message);
            ImageLoader.MaxBytes = previous.MaxBytes;

            var http = new FakeHttpHandler();
            http.Responses["https://mud.example/img/map.png"] = await File.ReadAllBytesAsync(png);
            ImageLoader.Http = new HttpClient(http);
            using (var fromUrl = await ImageLoader.LoadAsync("https://mud.example/img/map.png"))
                Assert.Equal(40, fromUrl.PixelSize.Width);
            await Assert.ThrowsAsync<ImageLoadException>(() => ImageLoader.LoadAsync("https://mud.example/img/none.png"));
        }
        finally
        {
            (ImageLoader.MaxBytes, ImageLoader.Http) = previous;
        }
    }

    [AvaloniaFact]
    public async Task ImageCommand_ShowsTheImagePane_AndClosesIt()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Pics");
        var data = s.Client!.Scripting!.DataDirectory; // #IMAGE reads zScript's data folder (data/ in the session folder)
        Directory.CreateDirectory(data);
        WritePng(Path.Combine(data, "castle.png"), 64, 48);
        s.Input.Submit("#IMAGE castle.png");
        await Ui.WaitUntil(() => s.IsImageVisible, what: "the image shown");
        Assert.Equal(new PixelSize(64, 48), s.Image!.PixelSize);
        Assert.Equal("castle.png", s.ImageCaption);
        var window = new MainWindow { DataContext = h.ViewModel, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "image-pane.png");
        s.Input.Submit("#IMAGE");
        Ui.Drain();
        Assert.False(s.IsImageVisible);
        window.Close();
    }
}
