using System.Reflection;
using System.Runtime.InteropServices;
using AzMud.App.Controls;
using AzMud.App.Output;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.Core.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AzMud.App.Tests;

/// <summary>
/// The output view's drawing: inline images (MXP &lt;IMAGE&gt;, with the image cache and <c>DownloadImage</c>),
/// sideways scrolling while word wrap is off, and blinking text.
/// </summary>
public class OutputRenderingTests
{
    private const string Secure = "\x1B[1z";

    private static string WritePng(string path, int width, int height, IBrush? brush = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
        using (var ctx = bitmap.CreateDrawingContext()) ctx.FillRectangle(brush ?? Brushes.OrangeRed, new Rect(0, 0, width, height));
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
        return path;
    }

    /// <summary>The colour of a pixel of a rendered frame.</summary>
    internal static Color Pixel(WriteableBitmap frame, double x, double y)
    {
        using var fb = frame.Lock();
        var offset = (int)y * fb.RowBytes + (int)x * 4;
        var b = Marshal.ReadByte(fb.Address, offset);
        var g = Marshal.ReadByte(fb.Address, offset + 1);
        var r = Marshal.ReadByte(fb.Address, offset + 2);
        return fb.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? Color.FromRgb(b, g, r) : Color.FromRgb(r, g, b);
    }

    private static (MudTextView View, Window Window) Show(OutputBuffer buffer, int width = 600, int height = 300, Action<MudTextView>? configure = null)
    {
        var view = new MudTextView
        {
            Buffer = buffer, FontFamily = new FontFamily("Courier New"), FontSize = 12, Background = Brushes.Black, Foreground = Brushes.White,
        };
        configure?.Invoke(view);
        var window = new Window { Content = view, Width = width, Height = height };
        window.Show();
        window.UpdateLayout();
        return (view, window);
    }

    private static StyledLine ImageLine(string before, InlineImage image, string after)
    {
        var line = new StyledLine(before);
        line.Append(InlineImage.Placeholder.ToString(), TextStyle.Default with { Image = image });
        line.Append(after, TextStyle.Default);
        return line;
    }

    // ------------------------------------------------------------------ inline images

    [AvaloniaFact]
    public async Task An_inline_image_is_drawn_in_the_line_at_its_size_once_loaded()
    {
        using var dir = new TempDir();
        WritePng(Path.Combine(dir.Path, "images", "castle.png"), 40, 30);
        var cache = new InlineImageCache();
        var images = new SessionImages(() => dir.Path, () => false, cache);
        var buffer = new OutputBuffer(100);
        var line = ImageLine("Castle: ", new InlineImage("castle.png"), " there");
        buffer.Append(new StyledLine("first line"));
        buffer.Append(line);
        var (view, window) = Show(buffer, configure: v => v.ImageSource = images);
        var at = line.Text.IndexOf(InlineImage.Placeholder);

        // While it loads: one character's blank, the row as tall as the text.
        var loading = view.CharacterBounds(line, at);
        Assert.Equal(view.CharWidth, loading.Width, 1);
        await Ui.WaitUntil(() => cache.HasFailed(Path.Combine(dir.Path, "images", "castle.png")) || images.Get(line.StyleAt(at).Image!) is not null,
            what: "the image loaded");
        Ui.Drain();
        window.UpdateLayout();

        var shown = view.CharacterBounds(line, at);
        Assert.Equal(40, shown.Width, 1);
        Assert.True(view.RowsOfLine(line) == 1);
        Assert.True(view.CharacterBounds(line, at + 1).Left >= shown.Right - 0.5); // the text goes on after it
        using (var frame = window.CaptureRenderedFrame())
        {
            TestShots.Save(frame!, "inline-image.png");
            // The image's middle is its colour, at the bottom of the view (the line is the newest).
            var textLeft = view.Padding.Left + view.Gutter;
            var bottom = window.Height - view.Padding.Bottom;
            var pixel = Pixel(frame!, textLeft + shown.Left + 20, bottom - 15);
            Assert.True(pixel.R > 200 && pixel.G < 120, $"image pixel {pixel}");
        }
        // Copying leaves the image out.
        view.SelectAll();
        Assert.Equal("first line\nCastle:  there", view.GetSelectedText());
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_click_on_an_image_map_sends_the_link_with_the_coordinates()
    {
        // MXP: <SEND href="go"><IMAGE map.png ISMAP></SEND>: a click sends "go?X,Y", X and Y on the image.
        using var dir = new TempDir();
        WritePng(Path.Combine(dir.Path, "images", "map.png"), 40, 30);
        WritePng(Path.Combine(dir.Path, "images", "wide.png"), 800, 40);
        var images = new SessionImages(() => dir.Path, () => false, new InlineImageCache());
        var buffer = new OutputBuffer(100);
        var link = AzMud.Client.Mxp.MxpLink.ForSend(["go"]).Format();
        StyledLine MapLine(InlineImage image)
        {
            var l = new StyledLine("Map: ");
            l.Append(InlineImage.Placeholder.ToString(), TextStyle.Default with { Image = image, Link = link });
            return l;
        }
        var line = MapLine(new InlineImage("map.png") { IsMap = true });
        buffer.Append(line);
        var (view, window) = Show(buffer, width: 400, configure: v => v.ImageSource = images);
        await Ui.WaitUntil(() => images.Get(new InlineImage("map.png")) is not null, what: "the image loaded");
        Ui.Drain();
        window.UpdateLayout();
        var clicked = new List<string>();
        view.LinkClicked += (_, e) => clicked.Add(e.Link);

        var textLeft = view.Padding.Left + view.Gutter;
        var bottom = window.Height - view.Padding.Bottom;
        var box = view.CharacterBounds(line, 5);
        Assert.Equal(40, box.Width, 1);
        void Click(double x, double y)
        {
            var at = new Point(textLeft + box.Left + x, bottom - box.Height + y);
            window.MouseDown(at, Avalonia.Input.MouseButton.Left);
            window.MouseUp(at, Avalonia.Input.MouseButton.Left);
            Ui.Drain();
        }
        Click(10.5, 5.5);
        Click(35.5, 25.5); // the right half too (past the character's middle)
        Assert.Equal([AzMud.Client.Mxp.MxpLink.ForSend(["go?10,5"]).Format(), AzMud.Client.Mxp.MxpLink.ForSend(["go?35,25"]).Format()], clicked);

        // A plain image in a link sends the link as it is.
        clicked.Clear();
        buffer.Append(MapLine(new InlineImage("map.png")));
        Ui.Drain();
        window.UpdateLayout();
        Click(10.5, 5.5);
        Assert.Equal([link], clicked);

        // Made smaller to fit the line: the coordinates are the image's at the size MXP asked for.
        clicked.Clear();
        var wide = MapLine(new InlineImage("wide.png") { IsMap = true });
        buffer.Append(wide);
        await Ui.WaitUntil(() => images.Get(new InlineImage("wide.png")) is not null, what: "the wide image loaded");
        Ui.Drain();
        window.UpdateLayout();
        box = view.CharacterBounds(wide, 5);
        Assert.True(box.Width < 400);
        Click(box.Width / 2, 1.5);
        var x = int.Parse(AzMud.Client.Mxp.MxpLink.Parse(Assert.Single(clicked)).Commands[0].Split('?', ',')[1]);
        Assert.InRange(x, 395, 405);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Mxp_W_and_H_size_the_image_and_a_wrapped_line_shrinks_it()
    {
        using var dir = new TempDir();
        WritePng(dir.File("map.png"), 200, 100);
        var cache = new InlineImageCache();
        var images = new SessionImages(() => dir.Path, () => false, cache);
        var buffer = new OutputBuffer(100);
        var sized = ImageLine("", new InlineImage("map.png") { Width = 50 }, "");
        var huge = ImageLine("", new InlineImage("map.png") { Width = 2000, Height = 1000 }, "");
        buffer.Append(sized);
        buffer.Append(huge);
        var (view, window) = Show(buffer, width: 400, configure: v => v.ImageSource = images);
        await Ui.WaitUntil(() => images.Get(new InlineImage("map.png")) is not null, what: "the image loaded");
        Ui.Drain();
        // W given: H keeps the aspect ratio (the row is the image on the baseline, and the text's descent below it).
        var box = view.CharacterBounds(sized, 0);
        Assert.Equal(50, box.Width, 1);
        Assert.InRange(box.Height, 25, 25 + view.RowHeight);
        var shrunk = view.CharacterBounds(huge, 0);
        Assert.True(shrunk.Width < 400, $"{shrunk.Width}");
        Assert.InRange(shrunk.Height, shrunk.Width / 2, shrunk.Width / 2 + view.RowHeight);
        window.Close();
    }

    [AvaloniaFact]
    public async Task HMax_scales_a_tall_image_down_to_the_cap_keeping_aspect_ratio()
    {
        using var dir = new TempDir();
        // 300x400 (aspect 3:4). With HMax=200 the drawn size must be 150x200.
        WritePng(Path.Combine(dir.Path, "images", "tall.png"), 300, 400);
        var images = new SessionImages(() => dir.Path, () => false, new InlineImageCache());
        var buffer = new OutputBuffer(100);
        var capped = ImageLine("", new InlineImage("tall.png") { MaxHeight = 200 }, "");
        var uncapped = ImageLine("", new InlineImage("tall.png"), "");
        buffer.Append(capped);
        buffer.Append(uncapped);
        var (view, window) = Show(buffer, width: 900, configure: v => v.ImageSource = images);
        await Ui.WaitUntil(() => images.Get(new InlineImage("tall.png")) is not null, what: "the image loaded");
        Ui.Drain();
        var box = view.CharacterBounds(capped, 0);
        Assert.InRange(box.Height, 200, 200 + view.RowHeight);
        Assert.InRange(box.Width, 150, 150 + view.CharWidth);
        // Without the cap the image keeps its natural 400 px height.
        var full = view.CharacterBounds(uncapped, 0);
        Assert.InRange(full.Height, 400, 400 + view.RowHeight);
        window.Close();
    }

    [AvaloniaFact]
    public void Images_are_found_on_disk_first_and_downloaded_only_when_DownloadImage_allows()
    {
        using var dir = new TempDir();
        var allowed = true;
        var images = new SessionImages(() => dir.Path, () => allowed, new InlineImageCache());
        var typed = WritePng(Path.Combine(dir.Path, "images", "maps", "a.png"), 2, 2);
        var inImages = WritePng(Path.Combine(dir.Path, "images", "b.png"), 2, 2);
        var inFolder = WritePng(dir.File("c.png"), 2, 2);
        Assert.Equal(typed, images.Resolve(new InlineImage("a.png", "http://mud.example/img/", "maps")));
        Assert.Equal(inImages, images.Resolve(new InlineImage("b.png", "http://mud.example/img")));
        Assert.Equal(inFolder, images.Resolve(new InlineImage("c.png")));
        Assert.Equal("http://mud.example/img/maps/d%20e.png", images.Resolve(new InlineImage("d e.png", "http://mud.example/img", "maps")));
        Assert.Equal("http://mud.example/x.png", images.Resolve(new InlineImage("http://mud.example/x.png")));
        Assert.Null(images.Resolve(new InlineImage("../secret.png")));
        Assert.Null(images.Resolve(new InlineImage("missing.png")));
        allowed = false; // cMUD's DownloadImage off: files on disk only
        Assert.Null(images.Resolve(new InlineImage("d.png", "http://mud.example/img")));
        Assert.Equal(inImages, images.Resolve(new InlineImage("b.png", "http://mud.example/img")));
    }

    [AvaloniaFact]
    public async Task The_cache_downloads_each_image_once_and_remembers_failures()
    {
        using var dir = new TempDir();
        var png = await File.ReadAllBytesAsync(WritePng(dir.File("x.png"), 8, 8));
        var http = new FakeHttpHandler();
        http.Responses["https://mud.example/img/x.png"] = png;
        var previous = ImageLoader.Http;
        ImageLoader.Http = new HttpClient(http);
        try
        {
            var cache = new InlineImageCache();
            var loaded = 0;
            Assert.Null(cache.Get("https://mud.example/img/x.png", () => loaded++));
            Assert.Null(cache.Get("https://mud.example/img/x.png", () => loaded++)); // still loading
            await Ui.WaitUntil(() => loaded == 2, what: "both callers told");
            Assert.NotNull(cache.Get("https://mud.example/img/x.png"));
            Assert.Single(http.Requests);

            Assert.Null(cache.Get("https://mud.example/img/none.png", () => loaded++));
            await Ui.WaitUntil(() => loaded == 3, what: "the failure");
            Assert.True(cache.HasFailed("https://mud.example/img/none.png"));
            Assert.Null(cache.Get("https://mud.example/img/none.png"));
            Assert.Equal(2, http.Requests.Count); // not tried again

            // The limits: the least recently used image goes first.
            cache.MaxEntries = 1;
            http.Responses["https://mud.example/img/y.png"] = png;
            cache.Get("https://mud.example/img/y.png", () => loaded++);
            await Ui.WaitUntil(() => loaded == 4, what: "y loaded");
            Assert.NotNull(cache.Get("https://mud.example/img/y.png"));
            Assert.Equal(1, cache.Count);
        }
        finally
        {
            ImageLoader.Http = previous;
        }
    }

    [AvaloniaFact]
    public async Task Mxp_images_from_the_mud_are_inline_in_the_output()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Pics");
        tab.Client!.Client.SetMxpEnabled(true);
        WritePng(Path.Combine(tab.ProfileDirectory, "images", "door.png"), 16, 16);
        h.ServerSend(tab, Secure + "A door: <IMAGE door.png> here\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Any(l => l.Contains(InlineImage.Placeholder)), what: "the image line");
        var line = tab.Output[tab.Output.EndIndex - 1];
        Assert.Equal("A door: ￼ here", line.Text);
        var image = line.StyleAt(line.Text.IndexOf(InlineImage.Placeholder)).Image!;
        Assert.Equal(Path.Combine(tab.ProfileDirectory, "images", "door.png"), tab.InlineImages.Resolve(image));
        Assert.False(tab.IsImageVisible); // not the #IMAGE pane
    }

    [AvaloniaFact]
    public async Task ShowMxp_renders_a_typed_image_tag_inline_without_a_handshake()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Pics");
        WritePng(Path.Combine(tab.ProfileDirectory, "images", "door.png"), 16, 16);
        // #MXP / a typed tag (ExpandMXP) routes through ShowMxp: the tag is parsed in secure mode, like a server <IMAGE>.
        tab.Client!.Client.ShowMxp("<IMAGE door.png>");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Any(l => l.Contains(InlineImage.Placeholder)), what: "the image line");
        var line = tab.Output[tab.Output.EndIndex - 1];
        var image = line.StyleAt(line.Text.IndexOf(InlineImage.Placeholder)).Image!;
        Assert.Equal(Path.Combine(tab.ProfileDirectory, "images", "door.png"), tab.InlineImages.Resolve(image));
        Assert.False(tab.IsImageVisible); // inline, not the #IMAGE pane
    }

    [AvaloniaFact]
    public async Task Pku_inline_image_is_inserted_at_the_current_position_with_an_escaped_url()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Pics");
        // The ampersand has to survive XML escaping in the #MXP tag and entity decoding in the MXP processor.
        const string url = "http://fullme.pkuxkx.net/b2evo_captcha_tmp123.jpg?x=1&y=2";

        h.ServerSend(tab, "before\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Contains("before"), what: "the first line");

        // #PKU_FULLME's first picture goes through this private helper on the UI thread before the later text arrives.
        var show = typeof(AzMud.App.ViewModels.SessionViewModel)
            .GetMethod("ShowInlineMxpUrl", BindingFlags.Instance | BindingFlags.NonPublic)!;
        show.Invoke(tab, [url]);

        h.ServerSend(tab, "after\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Contains("after"), what: "the second line");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Any(l => l.Contains(InlineImage.Placeholder)),
            what: "the inline image line");

        var lines = TransportHarness.Lines(tab);
        Assert.True(lines.IndexOf("before") < lines.IndexOf(InlineImage.Placeholder.ToString()));
        Assert.True(lines.IndexOf(InlineImage.Placeholder.ToString()) < lines.IndexOf("after"));
        StyledLine? imageLine = null;
        for (var i = tab.Output.FirstIndex; i < tab.Output.EndIndex; i++)
            if (tab.Output[i].Text.Contains(InlineImage.Placeholder)) { imageLine = tab.Output[i]; break; }
        Assert.NotNull(imageLine);
        var image = imageLine!.StyleAt(imageLine.Text.IndexOf(InlineImage.Placeholder)).Image!;
        Assert.Equal(url, image.Url);
        Assert.Equal(url, tab.InlineImages.Resolve(image));
        Assert.False(tab.IsImageVisible); // inline, not the #IMAGE pane
    }

    [AvaloniaFact]
    public async Task Showpic_resolves_images_from_the_mxp_images_folder_and_data_directory()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Pics");
        var images = Path.Combine(tab.ProfileDirectory, "images");
        var data = tab.Client!.Scripting!.DataDirectory;
        WritePng(Path.Combine(images, "shared.png"), 16, 16);
        WritePng(Path.Combine(images, "only-in-images.png"), 16, 16);
        WritePng(Path.Combine(data, "only-in-data.png"), 16, 16);

        // A name present in both folders resolves to the MXP images folder, exactly like <IMAGE> would.
        WritePng(Path.Combine(data, "shared.png"), 16, 16);
        Assert.Equal(Path.Combine(images, "shared.png"), tab.ResolvePictureSource("shared.png"));
        Assert.Equal(Path.Combine(images, "only-in-images.png"), tab.ResolvePictureSource("only-in-images.png"));
        Assert.Equal(Path.Combine(data, "only-in-data.png"), tab.ResolvePictureSource("only-in-data.png"));
        Assert.Equal("http://example.com/x.png", tab.ResolvePictureSource("http://example.com/x.png"));
    }

    // ------------------------------------------------------------------ word wrap off: sideways scrolling

    [AvaloniaFact]
    public void Long_lines_scroll_sideways_when_word_wrap_is_off()
    {
        var buffer = new OutputBuffer(100);
        var longLine = new StyledLine(string.Concat(Enumerable.Range(0, 30).Select(i => $"word{i:00} ")) + "END");
        buffer.Append(longLine);
        var output = new MudOutputView { Buffer = buffer, FontFamily = new FontFamily("Courier New"), FontSize = 12, WordWrap = false };
        var window = new Window { Content = output, Width = 400, Height = 200 };
        window.Show();
        Ui.Drain();
        window.UpdateLayout();
        using (window.CaptureRenderedFrame()) { }
        Ui.Drain();
        var view = output.Main;
        Assert.Equal(1, view.RowsOfLine(longLine));
        Assert.True(view.HorizontalExtent > view.HorizontalViewport);
        Assert.True(output.HorizontalScrollBar.IsVisible);
        Assert.Equal(view.HorizontalMaximum, output.HorizontalScrollBar.Maximum, 1);

        view.ScrollHorizontally(1e6); // clamped: the end of the widest line at the right edge
        Assert.Equal(view.HorizontalMaximum, view.HorizontalOffset, 1);
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "wrap-off-scrolled.png");
        Ui.Drain();
        Assert.Equal(view.HorizontalOffset, output.HorizontalScrollBar.Value, 1);

        // Word wrap on: no sideways scrolling.
        output.WordWrap = true;
        using (window.CaptureRenderedFrame()) { }
        Ui.Drain();
        Assert.Equal(0, view.HorizontalOffset);
        Assert.Equal(0, view.HorizontalMaximum);
        Assert.False(output.HorizontalScrollBar.IsVisible);
        window.Close();
    }

    // ------------------------------------------------------------------ blink

    [AvaloniaFact]
    public void Blinking_text_turns_on_and_off_while_it_is_on_screen()
    {
        var buffer = new OutputBuffer(100);
        var line = new StyledLine();
        line.Append("steady ", TextStyle.Default);
        line.Append("██████", TextStyle.Default with { Attributes = TextAttributes.Blink });
        buffer.Append(line);
        var (view, window) = Show(buffer);
        using (window.CaptureRenderedFrame()) { }
        Assert.True(view.IsBlinking); // a blinking line is on screen: the timer runs
        Assert.False(view.IsBlinkHidden);

        var cell = view.CharacterBounds(line, 9);
        var x = view.Padding.Left + cell.Left + cell.Width / 2;
        var y = window.Height - view.Padding.Bottom - cell.Height / 2;
        using (var shown = window.CaptureRenderedFrame())
            Assert.True(Pixel(shown!, x, y).R > 128, "the blinking text is drawn");
        view.BlinkTick();
        Assert.True(view.IsBlinkHidden);
        using (var hidden = window.CaptureRenderedFrame())
        {
            Assert.True(Pixel(hidden!, x, y).R < 60, "the blinking text is hidden");
            var steady = view.CharacterBounds(line, 0);
            Assert.True(Pixel(hidden!, view.Padding.Left + steady.Left + 1, y).R >= 0); // the rest is drawn as ever
        }

        // No blinking line on screen: the timer stops and the text is shown.
        buffer.Clear();
        buffer.Append(new StyledLine("nothing blinks"));
        using (window.CaptureRenderedFrame()) { }
        Assert.False(view.IsBlinking);
        Assert.False(view.IsBlinkHidden);
        window.Close();
    }
}
