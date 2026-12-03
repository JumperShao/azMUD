using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AzMud.App.Services;

/// <summary>
/// Downloads and assembles a PKUXKX (北侠) <c>fullme</c> verification picture from a <c>filename</c> number, as in
/// <c>http://fullme.pkuxkx.net/robot.php?filename=1796092866859753</c>. The page at that URL contains the real image
/// id between <c>/b2evo_captcha_tmp</c> and <c>.jpg</c>. Callers can resolve that id into a picture URL without
/// downloading the picture (for #MXP's inline image), or fetch pictures one by one: three are all joined, four
/// report the first for a local-file fallback while joining the last three. The joined picture is saved under the
/// session's <c>images</c> folder as <c>&lt;filename&gt;_4.png</c>.
/// </summary>
public sealed class PkuCaptcha : IDisposable
{
    private const string BaseUrl = "http://fullme.pkuxkx.net";
    private const string StartMarker = "/b2evo_captcha_tmp";
    private const string EndMarker = ".jpg";
    private const int Wanted = 3;
    private const int MaxAttempts = 5;
    private const int Gap = 5;

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    /// <summary>Tests can inject an HttpClient with a fake handler.</summary>
    public PkuCaptcha(HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        _ownsHttp = http is null;
    }

    /// <summary>The result of a download: the saved file, the individual parts and any problems encountered.</summary>
    public sealed record Result(string SavedPath, IReadOnlyList<string> Parts, IReadOnlyList<string> Errors);

    /// <summary>The robot.php page URL for a filename number.</summary>
    internal static string PageUrl(string filename) => $"{BaseUrl}/robot.php?filename={Uri.EscapeDataString(filename)}";

    /// <summary>The real picture URL behind the id found in a robot.php page.</summary>
    internal static string ImageUrl(string id) => $"{BaseUrl}{StartMarker}{id}{EndMarker}";

    /// <summary>
    /// Fetches only the small robot.php page and returns the real picture URL, without downloading the picture.
    /// Callers can hand that URL straight to #MXP: the placeholder is inserted at the current output position at
    /// once and the app's MXP image loader downloads the picture in the background. Returns null when the page has
    /// no usable image id or the request failed.
    /// </summary>
    public async Task<string?> ResolveImageUrlAsync(string filename, CancellationToken cancellationToken = default)
    {
        filename = filename.Trim();
        if (filename.Length == 0) throw new ArgumentException("filename is required", nameof(filename));
        try
        {
            var page = await _http.GetStringAsync(PageUrl(filename), cancellationToken).ConfigureAwait(false);
            var id = ExtractImageId(page);
            return id is null ? null : ImageUrl(id);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException
                                      or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Extracts the captcha id between the two markers, or null when the page has no image reference.</summary>
    internal static string? ExtractImageId(string page)
    {
        var start = page.IndexOf(StartMarker, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        start += StartMarker.Length;
        var end = page.IndexOf(EndMarker, start, StringComparison.OrdinalIgnoreCase);
        if (end < 0) return null;
        var id = page[start..end].Trim();
        return id.Length > 0 ? id : null;
    }

    /// <summary>
    /// Downloads three captcha images for <paramref name="filename"/>, joins them and saves the result into
    /// <paramref name="imagesDirectory"/> as <c>&lt;filename&gt;_4.png</c>. Missing images are replaced by blank tiles
    /// so a partial download still produces a usable picture.
    /// </summary>
    public Task<Result> DownloadAsync(string filename, string imagesDirectory, CancellationToken cancellationToken = default) =>
        DownloadAsync(filename, imagesDirectory, Wanted, null, cancellationToken);

    /// <summary>
    /// Downloads <paramref name="count"/> captcha images. Three behave exactly as above. With four, the first is
    /// saved as <c>&lt;filename&gt;_0.jpg</c> and reported through <paramref name="onDownloaded"/> (index 0) so the
    /// UI can display it inline; the other three keep the old <c>_1</c>..<c>_3</c> names and are joined into
    /// <c>&lt;filename&gt;_4.png</c>. The callback runs on a thread-pool continuation, not on the UI thread.
    /// </summary>
    public async Task<Result> DownloadAsync(string filename, string imagesDirectory, int count,
        Action<int, string>? onDownloaded, CancellationToken cancellationToken = default)
    {
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
        filename = filename.Trim();
        if (filename.Length == 0) throw new ArgumentException("filename is required", nameof(filename));

        Directory.CreateDirectory(imagesDirectory);
        var pageUrl = PageUrl(filename);
        var parts = new List<Bitmap>(count);
        var partPaths = new List<string>(count);
        var errors = new List<string>();

        for (var attempt = 0; attempt < Math.Max(MaxAttempts, count + 2) && parts.Count < count; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var page = await _http.GetStringAsync(pageUrl, cancellationToken).ConfigureAwait(false);
                var id = ExtractImageId(page);
                if (id is null) { errors.Add("captcha id not found in the page"); continue; }

                var bytes = await _http.GetByteArrayAsync(ImageUrl(id), cancellationToken).ConfigureAwait(false);
                // Decode first: a corrupt response must not count as a part or leave a broken file behind.
                var bitmap = new Bitmap(new MemoryStream(bytes, writable: false));
                // With four pictures the first one is _0.jpg (inline MXP); the other three keep the old names.
                var number = count > Wanted ? (parts.Count == 0 ? 0 : parts.Count) : parts.Count + 1;
                var partPath = Path.Combine(imagesDirectory, $"{filename}_{number}.jpg");
                await File.WriteAllBytesAsync(partPath, bytes, cancellationToken).ConfigureAwait(false);
                parts.Add(bitmap);
                partPaths.Add(partPath);
                onDownloaded?.Invoke(parts.Count - 1, partPath);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException
                                          or UnauthorizedAccessException or ArgumentException)
            {
                errors.Add(ex.Message);
            }
        }

        // Not enough pictures: pad with blank tiles so the join always has three images.
        while (parts.Count < count)
        {
            parts.Add(new RenderTargetBitmap(new PixelSize(108, 108)));
            partPaths.Add(string.Empty);
        }

        // The first of four pictures is shown inline and is not part of the joined picture.
        var skip = Math.Max(0, parts.Count - Wanted);
        try
        {
            var joined = Join(parts.Skip(skip).Take(Wanted).ToList(), Gap);
            var saved = Path.Combine(imagesDirectory, $"{filename}_4.png");
            using (var stream = File.Create(saved)) joined.Save(stream, PngBitmapEncoderOptions.Default);
            joined.Dispose();
            return new Result(saved, partPaths.Skip(skip).Take(Wanted).ToList(), errors);
        }
        finally
        {
            foreach (var part in parts) part.Dispose();
        }
    }

    /// <summary>
    /// Joins the tiles side by side when the overall shape is wide, stacked when it is tall. The canvas background is
    /// black and <paramref name="gap"/> pixels separate the tiles (mirrors lsTrayApp's merge).
    /// </summary>
    internal static Bitmap Join(IReadOnlyList<Bitmap> tiles, int gap)
    {
        if (tiles.Count == 0) throw new ArgumentException("at least one tile is required", nameof(tiles));

        var maxWidth = tiles.Max(t => t.PixelSize.Width);
        var maxHeight = tiles.Max(t => t.PixelSize.Height);
        var horizontal = maxWidth < maxHeight;
        var width = horizontal ? tiles.Sum(t => t.PixelSize.Width) + gap * (tiles.Count - 1) : maxWidth;
        var height = horizontal ? maxHeight : tiles.Sum(t => t.PixelSize.Height) + gap * (tiles.Count - 1);

        var canvas = new RenderTargetBitmap(new PixelSize(Math.Max(1, width), Math.Max(1, height)));
        using (var ctx = canvas.CreateDrawingContext())
        {
            ctx.FillRectangle(Brushes.Black, new Rect(0, 0, canvas.PixelSize.Width, canvas.PixelSize.Height));
            var offset = 0.0;
            foreach (var tile in tiles)
            {
                var rect = horizontal
                    ? new Rect(offset, 0, tile.PixelSize.Width, tile.PixelSize.Height)
                    : new Rect(0, offset, tile.PixelSize.Width, tile.PixelSize.Height);
                ctx.DrawImage(tile, rect);
                offset += (horizontal ? tile.PixelSize.Width : tile.PixelSize.Height) + gap;
            }
        }
        return canvas;
    }

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }
}
