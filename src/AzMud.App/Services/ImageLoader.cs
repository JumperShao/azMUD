using Avalonia.Media.Imaging;

namespace AzMud.App.Services;

/// <summary>
/// Loads images for #IMAGE and MXP &lt;IMAGE&gt;: local files and http(s) URLs, asynchronously, with limits on the
/// download size (<see cref="MaxBytes"/>), the time taken and the decoded dimensions (<see cref="MaxPixels"/> per side).
/// </summary>
public static class ImageLoader
{
    /// <summary>The largest file or download accepted.</summary>
    public static long MaxBytes { get; set; } = 16 * 1024 * 1024;

    /// <summary>The largest width or height accepted.</summary>
    public const int MaxPixels = 8192;

    /// <summary>The HTTP client for URLs (tests set one with a fake handler).</summary>
    public static HttpClient Http { get; set; } = new() { Timeout = TimeSpan.FromSeconds(20) };

    /// <summary>
    /// Loads and decodes the image at <paramref name="source"/> (a path or an http/https URL).
    /// </summary>
    /// <exception cref="ImageLoadException">The image is missing, too large, not an image, or the download failed.</exception>
    public static async Task<Bitmap> LoadAsync(string source, CancellationToken cancellationToken = default)
    {
        byte[] data;
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            data = await DownloadAsync(uri, cancellationToken).ConfigureAwait(false);
        else
        {
            if (Uri.TryCreate(source, UriKind.Absolute, out var fileUri) && fileUri.IsFile) source = fileUri.LocalPath;
            var info = new FileInfo(source);
            if (!info.Exists) throw new ImageLoadException($"Image not found: {source}");
            if (info.Length > MaxBytes) throw new ImageLoadException($"Image too large ({info.Length / 1024:N0} KB): {source}");
            try { data = await File.ReadAllBytesAsync(source, cancellationToken).ConfigureAwait(false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new ImageLoadException($"Cannot read {source}: {ex.Message}");
            }
        }
        return await Task.Run(() => Decode(data, source), cancellationToken).ConfigureAwait(false);
    }

    private static Bitmap Decode(byte[] data, string source)
    {
        Bitmap bitmap;
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            bitmap = new Bitmap(stream);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new ImageLoadException($"Not an image: {source}");
        }
        if (bitmap.PixelSize.Width > MaxPixels || bitmap.PixelSize.Height > MaxPixels)
        {
            bitmap.Dispose();
            throw new ImageLoadException($"Image too large ({bitmap.PixelSize.Width}×{bitmap.PixelSize.Height}): {source}");
        }
        return bitmap;
    }

    private static async Task<byte[]> DownloadAsync(Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new ImageLoadException($"Image download failed ({(int)response.StatusCode}): {uri}");
            if (response.Content.Headers.ContentLength > MaxBytes) throw new ImageLoadException($"Image too large: {uri}");
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var memory = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (memory.Length + read > MaxBytes) throw new ImageLoadException($"Image too large: {uri}");
                memory.Write(buffer, 0, read);
            }
            return memory.ToArray();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            throw new ImageLoadException($"Image download failed: {uri} ({ex.Message})");
        }
    }
}

/// <summary>An image could not be loaded (the message says why).</summary>
public sealed class ImageLoadException(string message) : Exception(message);
