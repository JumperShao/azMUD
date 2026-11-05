using System.Globalization;
using System.Text;
using AzMud.Client.Mxp;
using AzMud.Core.Model;

namespace AzMud.App.Sound;

/// <summary>One sound of cMUD's MSP Sounds list: what the MUD asked to play, and what the user made of it.</summary>
public sealed class SoundListEntry
{
    public SoundListEntry(string name) => Name = name;

    /// <summary>The file name as the MUD sends it (<c>!!SOUND(combat/hit.wav …)</c>), the key of the list.</summary>
    public string Name { get; }

    /// <summary>Music (<c>!!MUSIC</c>) rather than a sound.</summary>
    public bool IsMusic { get; set; }

    /// <summary>The sound class (MSP's <c>T=</c>), or "".</summary>
    public string Class { get; set; } = "";

    /// <summary>The download URL: the user's, else the one the MUD gave (<c>U=</c>), or "".</summary>
    public string Url { get; set; } = "";

    /// <summary>The file to play instead of <see cref="Name"/> (the user's), or "" for the MUD's.</summary>
    public string File { get; set; } = "";

    /// <summary>cMUD's "Enable this sound": off, the sound is not played.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The last trigger received for it (<c>!!SOUND(hit.wav V=50 T=combat)</c>).</summary>
    public string Trigger { get; set; } = "";

    /// <summary>The file played last time, or null when it could not be found (cMUD shows those in red).</summary>
    public string? Resolved { get; set; }

    /// <summary>It was looked for and not found (on disk or by download).</summary>
    public bool Missing { get; set; }

    /// <summary>How many times the MUD asked for it since the session opened.</summary>
    public int Count { get; set; }

    public SoundListEntry Clone() => (SoundListEntry)MemberwiseClone();
}

/// <summary>
/// cMUD's MSP Sounds page for one session: every sound and music file the MUD asked for (MSP <c>!!SOUND</c>/<c>!!MUSIC</c>,
/// MXP <c>&lt;SOUND&gt;</c>, GMCP Client.Media), with its class, trigger, URL and file, each one of them or a whole class
/// switched off, and a file of the user's played instead. Kept in the profile (<c>azmud.msp.sounds</c>, one tab-separated
/// line per sound; <c>azmud.msp.classesOff</c>), so the list and its switches survive the session.
/// </summary>
public sealed class SoundList
{
    public const string SoundsKey = "azmud.msp.sounds";
    public const string ClassesOffKey = "azmud.msp.classesOff";

    private readonly object _gate = new();
    private readonly Dictionary<string, SoundListEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _classesOff = new(StringComparer.OrdinalIgnoreCase);

    public SoundList(Profile profile)
    {
        Profile = profile;
        Load();
    }

    public Profile Profile { get; }

    /// <summary>Raised when the list changed (a new sound, a switch; from any thread).</summary>
    public event EventHandler? Changed;

    /// <summary>Raised when a sound the list did not have was received (the profile has changed and should be saved).</summary>
    public event EventHandler? EntryAdded;

    /// <summary>A copy of the sounds, in the order they were first received.</summary>
    public IReadOnlyList<SoundListEntry> Entries
    {
        get { lock (_gate) return _entries.Values.Select(e => e.Clone()).ToList(); }
    }

    /// <summary>The classes switched off.</summary>
    public IReadOnlyCollection<string> ClassesOff
    {
        get { lock (_gate) return _classesOff.ToList(); }
    }

    public bool IsClassEnabled(string soundClass)
    {
        lock (_gate) return soundClass.Length == 0 || !_classesOff.Contains(soundClass);
    }

    /// <summary>
    /// Records a request (a new sound joins the list) and returns what to play: null when the sound or its class is
    /// switched off, else the request with the user's file and URL.
    /// </summary>
    public MediaRequest? Record(MediaRequest request)
    {
        if (request.IsStop || request.FileName.Length == 0) return request;
        MediaRequest? result;
        var added = false;
        lock (_gate)
        {
            if (!_entries.TryGetValue(request.FileName, out var entry))
            {
                entry = new SoundListEntry(request.FileName);
                _entries[request.FileName] = entry;
                added = true;
            }
            entry.IsMusic = request.Kind == MediaKind.Music;
            if (request.Type is { Length: > 0 } type) entry.Class = type;
            if (entry.Url.Length == 0 && request.Url is { Length: > 0 } url) entry.Url = url;
            entry.Trigger = TriggerText(request);
            entry.Count++;
            result = !entry.Enabled || entry.Class.Length > 0 && _classesOff.Contains(entry.Class)
                ? null
                : request with
                {
                    FileName = entry.File.Length > 0 ? entry.File : request.FileName,
                    Url = entry.Url.Length > 0 ? entry.Url : request.Url,
                };
            if (added) Save();
        }
        if (added) EntryAdded?.Invoke(this, EventArgs.Empty);
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    /// <summary>Notes where a request's file was found (null: not found), for the list's red entries.</summary>
    public void Resolved(MediaRequest request, string? file, string originalName)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(originalName, out var entry)) return;
            entry.Resolved = file;
            entry.Missing = file is null;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Replaces the user's choices (the MSP Sounds window's Save): each entry's switch, file and URL, and the classes switched off.</summary>
    public void Apply(IEnumerable<SoundListEntry> entries, IEnumerable<string> classesOff)
    {
        lock (_gate)
        {
            foreach (var e in entries)
            {
                if (!_entries.TryGetValue(e.Name, out var entry)) _entries[e.Name] = entry = new SoundListEntry(e.Name);
                entry.Enabled = e.Enabled;
                entry.File = e.File.Trim();
                entry.Url = e.Url.Trim();
                entry.Class = e.Class.Trim();
            }
            _classesOff.Clear();
            foreach (var c in classesOff) if (c.Trim().Length > 0) _classesOff.Add(c.Trim());
            Save();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Forgets a sound.</summary>
    public void Remove(string name)
    {
        lock (_gate)
        {
            _entries.Remove(name);
            Save();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string TriggerText(MediaRequest r)
    {
        var sb = new StringBuilder(r.Kind == MediaKind.Music ? "!!MUSIC(" : "!!SOUND(").Append(r.FileName);
        if (r.Volume != 100) sb.Append(CultureInfo.InvariantCulture, $" V={r.Volume}");
        if (r.Repeats != 1) sb.Append(CultureInfo.InvariantCulture, $" L={r.Repeats}");
        if (r.Kind == MediaKind.Sound && r.Priority != 50) sb.Append(CultureInfo.InvariantCulture, $" P={r.Priority}");
        if (r.Kind == MediaKind.Music && !r.Continue) sb.Append(" C=0");
        if (r.Type is { Length: > 0 } t) sb.Append(" T=").Append(t);
        if (r.Url is { Length: > 0 } u) sb.Append(" U=").Append(u);
        return sb.Append(')').ToString();
    }

    // Persistence: one line per sound: name, music (1/0), class, url, file, enabled (1/0), last trigger.
    private void Load()
    {
        if (Profile.Options.GetValueOrDefault(SoundsKey) is { Length: > 0 } text)
            foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var f = line.Split('\t');
                if (f.Length < 6 || f[0].Length == 0) continue;
                _entries[f[0]] = new SoundListEntry(f[0])
                {
                    IsMusic = f[1] == "1", Class = f[2], Url = f[3], File = f[4], Enabled = f[5] != "0", Trigger = f.Length > 6 ? f[6] : "",
                };
            }
        if (Profile.Options.GetValueOrDefault(ClassesOffKey) is { Length: > 0 } classes)
            foreach (var c in classes.Split('|', StringSplitOptions.RemoveEmptyEntries)) _classesOff.Add(c);
    }

    /// <summary>Writes the list to the profile (under the lock).</summary>
    private void Save()
    {
        static string Clean(string s) => s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
        var lines = _entries.Values.Select(e => string.Join('\t', Clean(e.Name), e.IsMusic ? "1" : "0", Clean(e.Class), Clean(e.Url), Clean(e.File),
            e.Enabled ? "1" : "0", Clean(e.Trigger)));
        var text = string.Join('\n', lines);
        if (text.Length == 0) Profile.Options.Remove(SoundsKey);
        else Profile.Options[SoundsKey] = text;
        if (_classesOff.Count == 0) Profile.Options.Remove(ClassesOffKey);
        else Profile.Options[ClassesOffKey] = string.Join('|', _classesOff);
    }

    /// <summary>Saves new entries received since the last save (called when the session closes).</summary>
    public void Flush()
    {
        lock (_gate) Save();
    }
}
