using System.Net;
using System.Reflection;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// The PKUXKX (北侠) fullme downloader: filename -> robot.php page -> image id -> three pictures joined and saved.
/// </summary>
public class PkuCaptchaTests
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly string _page;
        private readonly byte[] _image;
        public readonly List<string> Requests = [];

        public FakeHandler(string page, byte[] image) { _page = page; _image = image; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.ToString());
            var body = request.RequestUri.AbsolutePath.EndsWith("robot.php", StringComparison.OrdinalIgnoreCase)
                ? (object)_page : _image;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ToBytes(body)) });
        }

        private static byte[] ToBytes(object body) => body is string s ? System.Text.Encoding.UTF8.GetBytes(s) : (byte[])body;
    }

    private static byte[] PngBytes()
    {
        // A tiny valid PNG (1x1) is enough: the downloader only decodes it while joining.
        return Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAEUlEQVR4nGP4z8DwH4QZYAwAR8oH+WdZbrcAAAAASUVORK5CYII=");
    }

    [Fact]
    public void Builds_robot_url_and_extracts_the_image_id()
    {
        Assert.Equal("http://fullme.pkuxkx.net/robot.php?filename=1796092866859753",
            PkuCaptcha.PageUrl("1796092866859753"));
        Assert.Equal("12345", PkuCaptcha.ExtractImageId("...(http://fullme.pkuxkx.net/b2evo_captcha_tmp12345.jpg)..."));
        Assert.Null(PkuCaptcha.ExtractImageId("no image here"));
    }

    [AvaloniaFact]
    public async Task Resolves_the_real_picture_url_without_downloading_the_picture()
    {
        const string filename = "1796092866859755";
        var page = $"<img src=\"/b2evo_captcha_tmp{filename}a.jpg\">";
        var handler = new FakeHandler(page, PngBytes());
        using var http = new HttpClient(handler);
        using var captcha = new PkuCaptcha(http);

        var url = await captcha.ResolveImageUrlAsync(filename);

        Assert.Equal($"http://fullme.pkuxkx.net/b2evo_captcha_tmp{filename}a.jpg", url);
        // Only the small robot.php page: the picture itself is left to #MXP's image loader.
        Assert.Equal(["http://fullme.pkuxkx.net/robot.php?filename=" + filename], handler.Requests);
    }

    [AvaloniaFact]
    public async Task Downloads_three_images_and_saves_a_joined_picture()
    {
        const string filename = "1796092866859753";
        var page = $"<img src=\"/b2evo_captcha_tmp{filename}a.jpg\">";
        var handler = new FakeHandler(page, PngBytes());
        using var http = new HttpClient(handler);
        using var captcha = new PkuCaptcha(http);
        var dir = Path.Combine(Path.GetTempPath(), "azmud-pku-" + Guid.NewGuid().ToString("N"));

        try
        {
            var result = await captcha.DownloadAsync(filename, dir);

            Assert.Equal(Path.Combine(dir, filename + "_4.png"), result.SavedPath);
            Assert.True(File.Exists(result.SavedPath));
            Assert.True(new FileInfo(result.SavedPath).Length > 0);
            Assert.Equal(3, result.Parts.Count);
            Assert.All(result.Parts, p => Assert.True(File.Exists(p)));
            Assert.Empty(result.Errors);

            // Every request is either the robot page or the discovered real image URL.
            Assert.Contains("http://fullme.pkuxkx.net/robot.php?filename=" + filename, handler.Requests);
            Assert.Contains($"http://fullme.pkuxkx.net/b2evo_captcha_tmp{filename}a.jpg", handler.Requests);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    [AvaloniaFact]
    public async Task Downloads_four_images_reports_the_first_and_joins_the_last_three()
    {
        const string filename = "1796092866859754";
        var page = $"<img src=\"/b2evo_captcha_tmp{filename}a.jpg\">";
        var handler = new FakeHandler(page, PngBytes());
        using var http = new HttpClient(handler);
        using var captcha = new PkuCaptcha(http);
        var dir = Path.Combine(Path.GetTempPath(), "azmud-pku-" + Guid.NewGuid().ToString("N"));

        try
        {
            var seen = new List<(int Index, string Path)>();
            var result = await captcha.DownloadAsync(filename, dir, 4, (i, p) => seen.Add((i, p)));

            Assert.Equal(new[] { 0, 1, 2, 3 }, seen.Select(x => x.Index).ToArray());
            Assert.Equal(Path.Combine(dir, filename + "_0.jpg"), seen[0].Path);
            for (var n = 0; n <= 3; n++)
                Assert.True(File.Exists(Path.Combine(dir, $"{filename}_{n}.jpg")));

            // The joined picture keeps the old name and only contains the last three downloads.
            Assert.Equal(Path.Combine(dir, filename + "_4.png"), result.SavedPath);
            Assert.True(File.Exists(result.SavedPath));
            Assert.Equal(new[] { filename + "_1.jpg", filename + "_2.jpg", filename + "_3.jpg" },
                result.Parts.Select(Path.GetFileName).ToArray());
            Assert.Empty(result.Errors);

            // One robot page and one image request per picture.
            Assert.Equal(8, handler.Requests.Count);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }

    [AvaloniaFact]
    public async Task Fullme_status_is_triggerable_and_does_not_open_the_picture_window()
    {
        const string filename = "1796204598128488";
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Pics");
        // Keep the MXP image loader local: the fallback still downloads through the injected fake HTTP client.
        h.ViewModel.Prefs.Set("DownloadImage", tab.Client!.Profile, "0");

        var handler = new FakeHandler($"<img src=\"/b2evo_captcha_tmp{filename}a.jpg\">", PngBytes());
        using var http = new HttpClient(handler);
        using var captcha = new PkuCaptcha(http);
        typeof(SessionViewModel).GetField("_pkuCaptcha", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(tab, captcha);

        tab.Input.Submit("#TRIGGER {fullme *: saved *} {#SHOW status-seen;#GAG}");
        tab.PkuFullme(filename);

        // The trigger sees the status line: its own output appears, and #GAG suppresses the status line itself.
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Contains("status-seen"), what: "the trigger on the fullme status line");
        Assert.DoesNotContain(TransportHarness.Lines(tab), l => l.StartsWith("fullme ", StringComparison.Ordinal));

        // The joined picture stays on disk: opening it is the user's #SHOWPIC, not the command's job.
        Assert.True(File.Exists(Path.Combine(tab.ProfileDirectory, "images", filename + "_4.png")));
        Assert.Empty(h.Windows.PictureWindows);
    }
}
