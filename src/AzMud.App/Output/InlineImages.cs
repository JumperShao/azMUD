using AzMud.App.Services;
using AzMud.Core.Text;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace AzMud.App.Output;

/// <summary>Where an output view gets the images of its lines (MXP &lt;IMAGE&gt;).</summary>
public interface IInlineImageSource
{
    /// <summary>The image to draw, or null while it loads or when it cannot be shown (its place stays blank).</summary>
    Bitmap? Get(InlineImage image);

    /// <summary>An image the view asked for has loaded: the lines with images are laid out again.</summary>
    event EventHandler? ImagesChanged;
}

/// <summary>
/// The images the output shows, shared by all sessions: each file or URL is read once (through <see cref="ImageLoader"/>,
/// with its size limits) and kept while the cache is within <see cref="MaxEntries"/> and <see cref="MaxPixels"/> decoded
/// pixels; the least recently used go first. A source that failed is not tried again until <see cref="Clear"/>.
/// </summary>
public sealed class InlineImageCache
{
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private long _tick;

    /// <summary>The app's cache.</summary>
    public static InlineImageCache Shared { get; } = new();

    /// <summary>The most images kept.</summary>
    public int MaxEntries { get; set; } = 256;

    /// <summary>The most decoded pixels kept (about 128 MB at 4 bytes a pixel).</summary>
    public long MaxPixels { get; set; } = 32L * 1024 * 1024;

    /// <summary>Reads and decodes a source (tests use a fake).</summary>
    public Func<string, CancellationToken, Task<Bitmap>> Loader { get; set; } = ImageLoader.LoadAsync;

    /// <summary>The images kept and loading (tests).</summary>
    public int Count => _entries.Count;

    /// <summary>
    /// The image at <paramref name="source"/> (a path or an http/https URL), or null while it loads or when it failed.
    /// The first request starts loading it; <paramref name="loaded"/> runs on the UI thread when it has loaded.
    /// </summary>
    public Bitmap? Get(string source, Action? loaded = null)
    {
        if (_entries.TryGetValue(source, out var entry))
        {
            entry.LastUsed = ++_tick;
            if (entry.Loading is not null && loaded is not null && !entry.Loading.Contains(loaded)) entry.Loading.Add(loaded); // once per caller
            return entry.Bitmap;
        }
        entry = new Entry { LastUsed = ++_tick, Loading = loaded is null ? [] : [loaded] };
        _entries[source] = entry;
        _ = LoadAsync(source, entry);
        return null;
    }

    /// <summary>True when the image at <paramref name="source"/> could not be loaded.</summary>
    public bool HasFailed(string source) => _entries.TryGetValue(source, out var e) && e.Failed;

    /// <summary>Forgets every image (failed ones are tried again).</summary>
    public void Clear() => _entries.Clear();

    private async Task LoadAsync(string source, Entry entry)
    {
        Bitmap? bitmap = null;
        try { bitmap = await Loader(source, CancellationToken.None).ConfigureAwait(false); }
        catch (Exception ex) when (ex is ImageLoadException or IOException or UnauthorizedAccessException or HttpRequestException or OperationCanceledException) { }
        Dispatcher.UIThread.Post(() =>
        {
            entry.Bitmap = bitmap;
            entry.Failed = bitmap is null;
            var callbacks = entry.Loading ?? [];
            entry.Loading = null;
            if (bitmap is not null) Trim(entry);
            foreach (var callback in callbacks) callback();
        });
    }

    /// <summary>Drops the least recently used images until the cache is within its limits (never <paramref name="keep"/>).</summary>
    private void Trim(Entry keep)
    {
        long Pixels() => _entries.Values.Sum(e => e.Bitmap is { } b ? (long)b.PixelSize.Width * b.PixelSize.Height : 0);
        while (_entries.Count > MaxEntries || Pixels() > MaxPixels)
        {
            var oldest = _entries.Where(kv => kv.Value != keep && kv.Value.Loading is null).OrderBy(kv => kv.Value.LastUsed).FirstOrDefault();
            if (oldest.Key is null) break;
            // Not disposed: a line laid out with it may still draw it; the collector frees it.
            _entries.Remove(oldest.Key);
        }
    }

    private sealed class Entry
    {
        public Bitmap? Bitmap { get; set; }
        public bool Failed { get; set; }
        public List<Action>? Loading { get; set; }
        public long LastUsed { get; set; }
    }
}

/// <summary>
/// A session's images: a file in the session folder's <c>images</c> folder (in the <c>T</c> subfolder when given), or
/// in the session folder, else (with cMUD's <c>DownloadImage</c> on) the file at the tag's URL.
/// </summary>
public sealed class SessionImages(Func<string?> folder, Func<bool> downloadsAllowed, InlineImageCache? cache = null) : IInlineImageSource
{
    private readonly InlineImageCache _cache = cache ?? InlineImageCache.Shared;

    public event EventHandler? ImagesChanged;

    public Bitmap? Get(InlineImage image) => Resolve(image) is { } source ? _cache.Get(source, _loaded ??= () => ImagesChanged?.Invoke(this, EventArgs.Empty)) : null;

    private Action? _loaded; // one delegate, so a source loading is told to this session once

    /// <summary>The path or URL the image is read from, or null when it is not on disk and may not be downloaded.</summary>
    public string? Resolve(InlineImage image)
    {
        var file = image.FileName.Replace('\\', '/').Trim();
        if (Uri.TryCreate(file, UriKind.Absolute, out var direct) && direct.Scheme is "http" or "https")
            return image.Url is null && downloadsAllowed() ? direct.ToString() : null; // a URL as the file name
        if (file.Length > 0 && !file.Contains("..", StringComparison.Ordinal))
        {
            if (Path.IsPathRooted(file) && File.Exists(file)) return file;
            if (folder() is { Length: > 0 } dir)
            {
                var candidates = new List<string>();
                if (image.Type is { Length: > 0 } type && !type.Contains("..", StringComparison.Ordinal)) candidates.Add(Path.Combine(dir, "images", type, file));
                candidates.Add(Path.Combine(dir, "images", file));
                candidates.Add(Path.Combine(dir, file));
                foreach (var c in candidates)
                    if (File.Exists(c)) return c;
            }
        }
        if (image.Url is not { Length: > 0 } url || !downloadsAllowed()) return null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var baseUri) || baseUri.Scheme is not ("http" or "https")) return null;
        if (file.Length == 0) return baseUri.ToString();
        var folderUrl = url.TrimEnd('/') + "/";
        if (image.Type is { Length: > 0 } t) folderUrl += Uri.EscapeDataString(t.Trim('/')) + "/";
        return folderUrl + string.Join('/', file.TrimStart('/').Split('/').Select(Uri.EscapeDataString));
    }
}
