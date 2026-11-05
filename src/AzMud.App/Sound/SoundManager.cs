using AzMud.Client.Mxp;

namespace AzMud.App.Sound;

/// <summary>
/// A session's sounds: MSP <c>!!SOUND</c>/<c>!!MUSIC</c> and MXP <c>&lt;SOUND&gt;</c>/<c>&lt;MUSIC&gt;</c> requests,
/// <c>#PLAY</c>, <c>#BEEP</c>, <c>#MEDIA</c> and the telnet bell, played through an <see cref="ISoundPlayer"/>.
/// </summary>
/// <remarks>
/// <para>Following the MSP specification: there is one sound channel and one music channel. A sound request plays
/// when no sound is playing or its priority (<c>P</c>, 0-100) is higher than the playing sound's; otherwise it is
/// ignored. A music request replaces the music, except that the same file requested again with <c>C=1</c> (the
/// default) keeps playing. <c>L</c> is the number of plays (-1 loops until stopped), <c>V</c> the volume (0-100).
/// <c>Off</c> stops the channel; with <c>U=</c> it sets the default download URL.</para>
/// <para>Files are looked up under <see cref="SoundsDirectory"/>, in the <c>T</c> sub-folder first; a name without an
/// extension gets <c>.wav</c> (sounds) or <c>.mid</c> (music) as MSP says, then other common extensions; <c>*</c> and
/// <c>?</c> pick a random match. A file that is not there is downloaded from <c>U</c> (or the default URL) + the type
/// folder + the name into the same place, so it is cached (http and https only, at most <see cref="MaxDownloadBytes"/>).</para>
/// <para><c>#PLAY file</c> plays alongside everything else ("multiple files can be played at the same time");
/// <c>#PLAY off</c> stops those. <c>#MEDIA stop</c>/<c>close</c> stops everything, <c>pause</c>/<c>resume</c> pause.</para>
/// </remarks>
public sealed class SoundManager : IDisposable
{
    /// <summary>The largest sound file that is downloaded.</summary>
    public const long MaxDownloadBytes = 20 * 1024 * 1024;

    private static readonly string[] SoundExtensions = [".wav", ".mp3", ".ogg", ".aiff", ".aif", ".mid", ".midi", ".m4a", ".flac"];
    private static readonly string[] MusicExtensions = [".mid", ".midi", ".mp3", ".ogg", ".wav", ".m4a", ".flac"];

    private readonly ISoundPlayer _player;
    private readonly Func<HttpClient> _http;
    private readonly object _gate = new();
    private readonly List<Playing> _scripted = new();
    private Playing? _sound, _music;
    private readonly HashSet<string> _downloaded = new(StringComparer.Ordinal);
    private bool _disposed;

    /// <param name="player">Plays the files.</param>
    /// <param name="soundsDirectory">Where sounds are found and downloads are cached.</param>
    /// <param name="http">The HTTP client for downloads (tests pass one with a fake handler).</param>
    public SoundManager(ISoundPlayer player, string soundsDirectory, Func<HttpClient>? http = null)
    {
        _player = player;
        SoundsDirectory = soundsDirectory;
        _http = http ?? (() => SharedHttp.Value);
    }

    private static readonly Lazy<HttpClient> SharedHttp = new(() => new HttpClient { Timeout = TimeSpan.FromSeconds(30) });

    public string SoundsDirectory { get; }

    /// <summary>
    /// The MSP default download URL: set by <c>!!SOUND(Off U=...)</c> or <c>!!MUSIC(Off U=...)</c>, else the
    /// <see cref="PreferredUrl"/>.
    /// </summary>
    public string? DefaultUrl
    {
        get => _defaultUrl ?? (PreferredUrl is { Length: > 0 } url ? url : null);
        private set => _defaultUrl = value;
    }

    private string? _defaultUrl;

    /// <summary>The <c>SoundURL</c> preference: where missing sounds come from until the MUD names a URL.</summary>
    public string? PreferredUrl { get; set; }

    /// <summary>Sounds are off (the user's preference): requests are ignored.</summary>
    public bool Muted { get; set; }

    /// <summary>The <c>SoundDir</c> preference: a folder searched after <see cref="SoundsDirectory"/>; null = none.</summary>
    public string? ExtraDirectory { get; set; }

    /// <summary>The <c>BeepSound</c> preference: a file played for #BEEP and the bell instead of the system beep; null = the beep.</summary>
    public string? BeepFile { get; set; }

    /// <summary>The <c>DownloadSound</c> preference: missing MSP/MXP sounds are downloaded (on by default).</summary>
    public bool AllowDownloads { get; set; } = true;

    /// <summary>The <c>DownloadPlay</c> preference: a sound that had to be downloaded is played once it is there (on by default).</summary>
    public bool PlayAfterDownload { get; set; } = true;

    /// <summary>
    /// cMUD's MSP Sounds list: every sound requested is recorded there, and a sound (or class) switched off in it is not
    /// played; a file of the user's replaces the MUD's. Null: no list.
    /// </summary>
    public SoundList? List { get; set; }

    /// <summary>The file of the sound playing on the MSP sound channel, or null.</summary>
    public string? CurrentSound { get { lock (_gate) return _sound?.File; } }

    /// <summary>The file of the music playing, or null.</summary>
    public string? CurrentMusic { get { lock (_gate) return _music?.File; } }

    /// <summary>The number of #PLAY files playing.</summary>
    public int ScriptedCount { get { lock (_gate) return _scripted.Count; } }

    /// <summary>Raised with a message when a sound cannot be played or downloaded (for the status bar).</summary>
    public event Action<string>? Problem;

    // ------------------------------------------------------------------ requests

    /// <summary>An MSP/MXP sound or music request.</summary>
    public async Task HandleAsync(MediaRequest request)
    {
        if (_disposed) return;
        if (request.IsStop)
        {
            if (request.Url is { Length: > 0 } url) DefaultUrl = url;
            if (request.Kind == MediaKind.Music) StopChannel(ref _music);
            else StopChannel(ref _sound);
            return;
        }
        var requestedName = request.FileName;
        if (List is { } list)
        {
            if (list.Record(request) is not { } allowed) return; // switched off in the MSP Sounds list
            request = allowed;
        }
        if (Muted) return;
        lock (_gate)
        {
            if (request.Kind == MediaKind.Sound)
            {
                // Higher priority interrupts; an equal or lower one is ignored while a sound plays.
                if (_sound is { } current && request.Priority <= current.Priority) return;
            }
            else if (_music is { } music && request.Continue && string.Equals(music.Request?.FileName, request.FileName, StringComparison.OrdinalIgnoreCase))
                return; // C=1: the same music keeps playing
        }
        // A file the user chose in the MSP Sounds list may be anywhere on disk.
        var file = Path.IsPathRooted(request.FileName) && File.Exists(request.FileName) ? request.FileName : await ResolveAsync(request);
        List?.Resolved(request, file, requestedName);
        if (file is null)
        {
            Problem?.Invoke($"Sound not found: {request.FileName}");
            return;
        }
        bool downloaded;
        lock (_gate) downloaded = _downloaded.Remove(file);
        if (downloaded && !PlayAfterDownload) return; // cached for next time
        var playing = new Playing(file, request.Volume, request.Repeats == 0 ? 1 : request.Repeats, request.Priority, request);
        lock (_gate)
        {
            if (_disposed) return;
            if (request.Kind == MediaKind.Sound)
            {
                if (_sound is { } current && request.Priority <= current.Priority) return;
                _sound?.Stop();
                _sound = playing;
            }
            else
            {
                _music?.Stop();
                _music = playing;
            }
        }
        _ = RunAsync(playing, request.Kind == MediaKind.Music);
    }

    /// <summary>#PLAY: plays a file alongside the other sounds; <c>off</c> stops those; null beeps (#BEEP).</summary>
    public void PlayFile(string? path, string? baseDirectory = null)
    {
        if (_disposed) return;
        if (path is null)
        {
            Beep();
            return;
        }
        path = path.Trim().Trim('"');
        if (path.Equals("off", StringComparison.OrdinalIgnoreCase))
        {
            lock (_gate)
            {
                foreach (var p in _scripted) p.Stop();
                _scripted.Clear();
            }
            return;
        }
        if (Muted || path.Length == 0) return;
        var file = FindScriptFile(path, baseDirectory);
        if (file is null)
        {
            Problem?.Invoke($"Sound file not found: {path}");
            return;
        }
        var playing = new Playing(file, 100, 1, 0, null);
        lock (_gate) _scripted.Add(playing);
        _ = RunAsync(playing, music: false);
    }

    /// <summary>The system beep (#BEEP, the telnet bell), or the <see cref="BeepFile"/>.</summary>
    public void Beep()
    {
        if (Muted || _disposed) return;
        if (BeepFile is { Length: > 0 } beep && FindScriptFile(beep.Trim().Trim('"'), null) is { } file)
        {
            var playing = new Playing(file, 100, 1, 0, null);
            lock (_gate) _scripted.Add(playing);
            _ = RunAsync(playing, music: false);
            return;
        }
        _player.Beep();
    }

    /// <summary>
    /// #BEEP value: a non-zero value is the Windows event sound of that number (cMUD's <c>#BEEP 16</c>), which only
    /// Windows has; the other platforms play their beep. 0 is <see cref="Beep()"/>.
    /// </summary>
    public void Beep(int sound)
    {
        if (sound == 0)
        {
            Beep();
            return;
        }
        if (Muted || _disposed) return;
        _player.Beep(sound);
    }

    /// <summary>
    /// #MEDIA: <c>stop</c>/<c>close</c> stop everything, <c>pause</c> pauses, <c>play</c>/<c>resume</c> resume, <c>rewind</c>
    /// starts what is playing again. cMUD's CD and video commands (<c>next</c>, <c>prev</c>, <c>eject</c>, <c>step</c>,
    /// <c>back</c>) have nothing to act on: files have no tracks or frames to step through.
    /// </summary>
    public void Command(string command)
    {
        List<Playing> all;
        lock (_gate) all = [.. _scripted, .. new[] { _sound, _music }.OfType<Playing>()];
        switch (command.Trim().ToLowerInvariant())
        {
            case "stop" or "close" or "off":
                StopAll();
                break;
            case "pause":
                foreach (var p in all) p.Handle?.Pause();
                break;
            case "play" or "resume":
                foreach (var p in all) p.Handle?.Resume();
                break;
            case "rewind":
                // cMUD: "send media back to beginning": what is playing starts again.
                lock (_gate)
                    foreach (var p in all) p.Rewind();
                break;
        }
    }

    /// <summary>Stops every sound and the music.</summary>
    public void StopAll()
    {
        StopChannel(ref _sound);
        StopChannel(ref _music);
        PlayFile("off");
    }

    private void StopChannel(ref Playing? channel)
    {
        lock (_gate)
        {
            channel?.Stop();
            channel = null;
        }
    }

    private async Task RunAsync(Playing playing, bool music)
    {
        try
        {
            for (var i = 0; playing.Repeats < 0 || i < playing.Repeats; i++)
            {
                ISoundPlayback? handle;
                lock (_gate)
                {
                    if (playing.Stopped || _disposed) break;
                    handle = _player.Play(playing.File, playing.Volume);
                    playing.Handle = handle;
                }
                if (handle is null)
                {
                    Problem?.Invoke($"Cannot play {Path.GetFileName(playing.File)}");
                    break;
                }
                await handle.Completion.ConfigureAwait(false);
                handle.Dispose();
                bool rewound;
                lock (_gate) rewound = playing.TakeRewind();
                if (rewound) i--; // #MEDIA rewind: the same play again, from the start
            }
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        {
            // The player process went away underneath us (typically while the session closes); nothing to report.
            if (!_disposed) Problem?.Invoke($"Cannot play {Path.GetFileName(playing.File)}: {ex.Message}");
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_sound, playing)) _sound = null;
                if (ReferenceEquals(_music, playing)) _music = null;
                _scripted.Remove(playing);
            }
        }
    }

    // ------------------------------------------------------------------ files

    /// <summary>The local file for a request (downloading it when it is missing and a URL is known), or null.</summary>
    public async Task<string?> ResolveAsync(MediaRequest request)
    {
        var name = request.FileName.Replace('\\', '/').Trim();
        if (!IsSafeRelative(name) || request.Type is { } t && !IsSafeRelative(t)) return null;
        var extensions = request.Kind == MediaKind.Music ? MusicExtensions : SoundExtensions;
        var folders = new List<string>();
        if (request.Type is { Length: > 0 } type) folders.Add(Path.Combine(SoundsDirectory, type));
        folders.Add(SoundsDirectory);
        if (ExtraDirectory is { Length: > 0 } extra)
        {
            if (request.Type is { Length: > 0 } extraType) folders.Add(Path.Combine(extra, extraType));
            folders.Add(extra);
        }
        foreach (var folder in folders)
            if (FindLocal(folder, name, extensions) is { } found) return found;

        // Download: U (or the default URL) + type folder + file name, cached under the sounds folder.
        if (!AllowDownloads || name.IndexOfAny(['*', '?']) >= 0) return null;
        var baseUrl = request.Url is { Length: > 0 } u ? u : DefaultUrl;
        if (baseUrl is null) return null;
        var fileName = Path.HasExtension(name) ? name : name + extensions[0];
        var relative = request.Type is { Length: > 0 } ty ? ty.TrimEnd('/') + "/" + fileName : fileName;
        Uri uri;
        try
        {
            // U= may be the file's own URL (ending in its name) or a base URL.
            uri = baseUrl.EndsWith(fileName, StringComparison.OrdinalIgnoreCase)
                ? new Uri(baseUrl)
                : new Uri(new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/"), relative);
        }
        catch (UriFormatException)
        {
            return null;
        }
        if (uri.Scheme is not ("http" or "https")) return null;
        var target = Path.GetFullPath(Path.Combine(SoundsDirectory, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!target.StartsWith(Path.GetFullPath(SoundsDirectory), StringComparison.Ordinal)) return null;
        if (!await DownloadAsync(uri, target)) return null;
        lock (_gate) _downloaded.Add(target);
        return target;
    }

    private async Task<bool> DownloadAsync(Uri uri, string target)
    {
        var temp = target + ".download";
        try
        {
            using var response = await _http().GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Problem?.Invoke($"Sound download failed ({(int)response.StatusCode}): {uri}");
                return false;
            }
            if (response.Content.Headers.ContentLength > MaxDownloadBytes)
            {
                Problem?.Invoke($"Sound too large to download: {uri}");
                return false;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await using (var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            await using (var file = File.Create(temp))
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > MaxDownloadBytes)
                    {
                        Problem?.Invoke($"Sound too large to download: {uri}");
                        file.Close();
                        File.Delete(temp);
                        return false;
                    }
                    await file.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
                }
            }
            File.Move(temp, target, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException)
        {
            Problem?.Invoke($"Sound download failed: {uri} ({ex.Message})");
            try { File.Delete(temp); }
            catch (IOException) { }
            return false;
        }
    }

    private static string? FindLocal(string folder, string name, string[] extensions)
    {
        if (!Directory.Exists(folder)) return null;
        var dir = Path.GetDirectoryName(name.Replace('/', Path.DirectorySeparatorChar)) ?? "";
        var fileName = Path.GetFileName(name);
        var searchIn = Path.Combine(folder, dir);
        if (!Directory.Exists(searchIn)) return null;
        if (fileName.IndexOfAny(['*', '?']) >= 0)
        {
            var pattern = Path.HasExtension(fileName) ? fileName : fileName + ".*";
            var matches = Directory.GetFiles(searchIn, pattern)
                .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).ToList();
            return matches.Count == 0 ? null : matches[Random.Shared.Next(matches.Count)];
        }
        var exact = Path.Combine(searchIn, fileName);
        if (Path.HasExtension(fileName)) return File.Exists(exact) ? exact : null;
        foreach (var ext in extensions)
            if (File.Exists(exact + ext)) return exact + ext;
        return null;
    }

    /// <summary>
    /// A #PLAY file: an absolute path, else relative to the sounds folder, <paramref name="baseDirectory"/> or the
    /// <see cref="ExtraDirectory"/>.
    /// </summary>
    private string? FindScriptFile(string path, string? baseDirectory) => FindFile(path, SoundsDirectory, baseDirectory, ExtraDirectory);

    /// <summary>A sound file: an absolute path, else the first of <paramref name="folders"/> that has it; null when none has.</summary>
    public static string? FindFile(string? path, params string?[] folders)
    {
        path = path?.Trim().Trim('"');
        if (string.IsNullOrEmpty(path)) return null;
        if (Path.IsPathRooted(path)) return File.Exists(path) ? path : null;
        foreach (var folder in folders.OfType<string>().Where(f => f.Length > 0))
        {
            var candidate = Path.GetFullPath(Path.Combine(folder, path));
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static bool IsSafeRelative(string name) =>
        name.Length > 0 && !Path.IsPathRooted(name) && !name.Split('/', '\\').Any(part => part == "..") && name.IndexOf(':') < 0;

    public void Dispose()
    {
        if (_disposed) return;
        StopAll();
        _disposed = true;
    }

    private sealed class Playing(string file, int volume, int repeats, int priority, MediaRequest? request)
    {
        public string File { get; } = file;
        public int Volume { get; } = volume;
        public int Repeats { get; } = repeats;
        public int Priority { get; } = priority;
        public MediaRequest? Request { get; } = request;
        public ISoundPlayback? Handle { get; set; }
        public bool Stopped { get; private set; }

        public void Stop()
        {
            Stopped = true;
            Handle?.Stop();
        }

        private bool _rewind;

        /// <summary>Ends the current play so that it starts again from the beginning (#MEDIA rewind).</summary>
        public void Rewind()
        {
            if (Stopped || Handle is not { } handle) return;
            _rewind = true;
            handle.Stop();
        }

        public bool TakeRewind()
        {
            var rewind = _rewind;
            _rewind = false;
            return rewind;
        }
    }
}
