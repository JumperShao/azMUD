using System.Diagnostics;
using System.Globalization;
using AzMud.App.Services;
using AzMud.Mapper.Model;
using AzMud.Mapper.Pathing;

namespace AzMud.App.Mapping;

/// <summary>
/// The maps open in this process, keyed by the canonical full path of the <c>.dbm</c> file. Sessions that point at the
/// same file share one in-memory <see cref="MapDatabase"/>, so an edit or an automapped room made by one session shows
/// at once in the other's map view (the views listen to <see cref="MapDatabase.Changed"/>). Each session still has its
/// own <see cref="AzMud.Mapper.Services.MapService"/> on the shared database, and with it its own tracker (current room),
/// walker, undo history and view state.
/// </summary>
/// <remarks>
/// <para><b>Reference counting.</b> <see cref="AcquireAsync"/>/<see cref="Acquire"/> return a <see cref="MapLease"/>;
/// the map is saved and dropped when the last lease is released (<see cref="MapLease.Release"/>). Saves go through the
/// entry (<see cref="MapLease.Save"/>), one at a time, and only write when there are changes, so two sessions never
/// write the file at once and an unchanged map is not rewritten.</para>
/// <para><b>Sessions on a map.</b> Each <see cref="SessionMapper"/> on a shared map announces itself
/// (<see cref="SessionsChanged"/>) so the map panels can list and draw the other sessions' locations, and the map's
/// <c>.ini</c> preferences one session applies (Map Preferences, <c>#CONFIG</c>) are handed to the others
/// (<see cref="PreferencesApplied"/>): the <c>.ini</c> belongs to the map, so every session on it uses the same.</para>
/// <para><b>Other processes.</b> While a map is open, a lock file <c>&lt;map&gt;.azmud-lock</c> next to it names this
/// process. When another running azMUD already holds the map, the map opens read-only in this one: it is not saved, and
/// <see cref="MapLease.Warning"/> says so, rather than two processes overwriting each other's changes. A lock left by a
/// process that no longer runs is taken over.</para>
/// </remarks>
public sealed class SharedMapRegistry
{
    /// <summary>Suffix of the lock file written next to an open map.</summary>
    public const string LockSuffix = ".azmud-lock";

    private readonly Dictionary<string, Entry> _entries = new(AppPaths.PathComparer);

    /// <summary>The registry of the app.</summary>
    public static SharedMapRegistry Shared { get; } = new();

    /// <summary>Canonical key of a map file.</summary>
    public static string KeyOf(string path) => Path.GetFullPath(path);

    /// <summary>True while a session holds the map at <paramref name="path"/>.</summary>
    public bool IsOpen(string path)
    {
        lock (_entries) return _entries.ContainsKey(KeyOf(path));
    }

    /// <summary>How many leases the map at <paramref name="path"/> has (0 when it is not open).</summary>
    public int LeaseCount(string path)
    {
        lock (_entries) return _entries.TryGetValue(KeyOf(path), out var e) ? e.Leases : 0;
    }

    /// <summary>How often the map at <paramref name="path"/> was written since it was opened (tests).</summary>
    public int SaveCount(string path)
    {
        lock (_entries) return _entries.TryGetValue(KeyOf(path), out var e) ? e.Saves : 0;
    }

    /// <summary>Raised after a shared map was written (the path); tests count saves with it.</summary>
    public event Action<string>? Saved;

    /// <summary>
    /// Raised (the map's path) just before a shared map is written, inside the entry's save gate: one writer at a time,
    /// whichever session (or thread) asked. Tests check with it that saves never overlap.
    /// </summary>
    public event Action<string>? Writing;

    /// <summary>
    /// Raised (the map's path) when a session attached the map or let it go: the map panels read the other sessions on
    /// the map again (their trackers and location markers).
    /// </summary>
    public event Action<string>? SessionsChanged;

    /// <summary>A session attached or let go of the map at <paramref name="path"/> (see <see cref="SessionsChanged"/>).</summary>
    public void NotifySessionsChanged(string path) => SessionsChanged?.Invoke(KeyOf(path));

    /// <summary>
    /// Raised when a session applied new <c>.ini</c> preferences to its map (the path and the preferences): the other
    /// sessions on the same map apply them too (<see cref="SessionMapper"/>).
    /// </summary>
    public event Action<string, MapPreferences, object>? PreferencesApplied;

    /// <summary>
    /// <paramref name="source"/> applied <paramref name="preferences"/> to the map at <paramref name="path"/>: hands them
    /// to the other sessions on it. A session applying them in turn does not hand them on again.
    /// </summary>
    public void NotifyPreferencesApplied(string path, MapPreferences preferences, object source)
    {
        var key = KeyOf(path);
        Entry? entry;
        lock (_entries) _entries.TryGetValue(key, out entry);
        if (entry is null || entry.SharingPreferences) return;
        entry.SharingPreferences = true;
        try
        {
            PreferencesApplied?.Invoke(key, preferences, source);
        }
        finally
        {
            entry.SharingPreferences = false;
        }
    }

    /// <summary>
    /// A lease on the map at <paramref name="path"/>: the one already open, else loaded on a worker thread (with its path
    /// graph, see <see cref="Load"/>).
    /// </summary>
    public async Task<MapLease> AcquireAsync(string path)
    {
        var key = KeyOf(path);
        if (TryLease(key) is { } existing) return existing;
        var db = await Task.Run(() => Load(key));
        return Add(key, db);
    }

    /// <summary>A lease on the map at <paramref name="path"/>, loading it on this thread if it is not open.</summary>
    public MapLease Acquire(string path)
    {
        var key = KeyOf(path);
        return TryLease(key) ?? Add(key, Load(key));
    }

    /// <summary>
    /// Loads a map and prepares its path finding (<see cref="PathFinder.Prepare"/>: the graph, the landmark distances and
    /// the search code), while nothing else has the map yet: a slower open (a quarter of a second on a 29,000-room map)
    /// for a first walk as quick as the rest.
    /// </summary>
    private static MapDatabase Load(string key)
    {
        var db = MapDatabase.Load(key);
        PathFinder.Prepare(db);
        return db;
    }

    /// <summary>Registers a map this process just created at <paramref name="path"/> (New Map) and leases it.</summary>
    public MapLease Adopt(string path, MapDatabase database) => Add(KeyOf(path), database);

    private MapLease? TryLease(string key)
    {
        lock (_entries)
        {
            if (!_entries.TryGetValue(key, out var e)) return null;
            e.Leases++;
            return new MapLease(this, e);
        }
    }

    private MapLease Add(string key, MapDatabase db)
    {
        lock (_entries)
        {
            // Another session may have loaded it while this one was loading: share that one.
            if (_entries.TryGetValue(key, out var e))
            {
                e.Leases++;
                return new MapLease(this, e);
            }
            e = new Entry(key, db) { Leases = 1 };
            e.Warning = e.TakeFileLock();
            _entries[key] = e;
            return new MapLease(this, e);
        }
    }

    internal bool Save(Entry e)
    {
        bool saved;
        lock (e.SaveGate)
        {
            if (e.ReadOnly || !e.Database.HasChanges) return false;
            Writing?.Invoke(e.Path);
            e.Database.Save();
            e.Saves++;
            saved = true;
        }
        if (saved) Saved?.Invoke(e.Path);
        return saved;
    }

    internal void Release(Entry e, bool save)
    {
        bool last;
        lock (_entries)
        {
            last = --e.Leases <= 0;
            if (last && _entries.TryGetValue(e.Path, out var current) && ReferenceEquals(current, e)) _entries.Remove(e.Path);
        }
        if (!last) return;
        try
        {
            if (save) Save(e);
        }
        finally
        {
            e.ReleaseFileLock();
        }
    }

    internal sealed class Entry(string path, MapDatabase database)
    {
        public string Path { get; } = path;
        public MapDatabase Database { get; } = database;
        public object SaveGate { get; } = new();
        public int Leases;
        public int Saves;
        public string? Warning;
        public bool ReadOnly;
        public bool SharingPreferences;
        private bool _ownsLock;

        private string LockFile => Path + LockSuffix;

        /// <summary>Writes the lock file; returns a warning (and opens read-only) when another live azMUD holds the map.</summary>
        public string? TakeFileLock()
        {
            try
            {
                if (File.Exists(LockFile) && ReadLockOwner(LockFile) is { } owner && owner.Pid != Environment.ProcessId && owner.IsAlive)
                {
                    ReadOnly = true;
                    return $"{System.IO.Path.GetFileName(Path)} is open in another copy of azMUD (process {owner.Pid}{(owner.Machine != Environment.MachineName ? " on " + owner.Machine : "")}). " +
                           "It is read-only here: changes made in this window are not saved, so they cannot overwrite the other copy's.";
                }
                File.WriteAllText(LockFile, string.Create(CultureInfo.InvariantCulture,
                    $"pid={Environment.ProcessId}\nmachine={Environment.MachineName}\nopened={DateTimeOffset.Now:O}\n"));
                _ownsLock = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A read-only folder: no lock file, no cross-process check.
            }
            return null;
        }

        public void ReleaseFileLock()
        {
            if (!_ownsLock) return;
            _ownsLock = false;
            try
            {
                if (ReadLockOwner(LockFile) is { Pid: var pid } && pid == Environment.ProcessId) File.Delete(LockFile);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        private sealed record LockOwner(int Pid, string Machine)
        {
            public bool IsAlive
            {
                get
                {
                    if (!string.Equals(Machine, Environment.MachineName, StringComparison.OrdinalIgnoreCase)) return true; // cannot tell
                    try
                    {
                        using var p = Process.GetProcessById(Pid);
                        return !p.HasExited;
                    }
                    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
                    catch (System.ComponentModel.Win32Exception) { return true; } // exists, but not ours to inspect
                }
            }
        }

        private static LockOwner? ReadLockOwner(string file)
        {
            try
            {
                var values = File.ReadAllLines(file).Select(l => l.Split('=', 2)).Where(p => p.Length == 2)
                    .ToDictionary(p => p[0].Trim(), p => p[1].Trim(), StringComparer.OrdinalIgnoreCase);
                return values.TryGetValue("pid", out var pid) && int.TryParse(pid, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
                    ? new LockOwner(n, values.GetValueOrDefault("machine") ?? Environment.MachineName)
                    : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }
    }
}

/// <summary>One session's hold on a shared map (see <see cref="SharedMapRegistry"/>).</summary>
public sealed class MapLease
{
    private readonly SharedMapRegistry _owner;
    private readonly SharedMapRegistry.Entry _entry;
    private int _released;

    internal MapLease(SharedMapRegistry owner, SharedMapRegistry.Entry entry)
    {
        _owner = owner;
        _entry = entry;
    }

    /// <summary>The shared map database.</summary>
    public MapDatabase Database => _entry.Database;

    /// <summary>The map file (canonical full path).</summary>
    public string Path => _entry.Path;

    /// <summary>Why the map is read-only in this process (another azMUD has it open), or null.</summary>
    public string? Warning => _entry.Warning;

    /// <summary>True when changes are not saved (see <see cref="Warning"/>).</summary>
    public bool IsReadOnly => _entry.ReadOnly;

    /// <summary>Writes the map if it has changes (whichever session made them). False if nothing was written.</summary>
    public bool Save() => _owner.Save(_entry);

    /// <summary>Gives the lease back; the last one saves (when <paramref name="save"/>) and closes the map.</summary>
    public void Release(bool save = true)
    {
        if (Interlocked.Exchange(ref _released, 1) == 0) _owner.Release(_entry, save);
    }
}

/// <summary>Where maps go in a session folder.</summary>
public static class SessionMaps
{
    /// <summary>
    /// The file New Map creates in <paramref name="sessionDirectory"/>: <c>map.dbm</c>, else <c>map (2).dbm</c>… so an
    /// existing map is never overwritten.
    /// </summary>
    public static string NewMapPath(string sessionDirectory) => Unique(Path.Combine(sessionDirectory, SessionPaths.DefaultMapFileName));

    /// <summary>
    /// Copies the map <paramref name="source"/> (and its cMUD <c>.ini</c> preferences, if any) into
    /// <paramref name="sessionDirectory"/> under its own name, and returns the copy. A file of that name with the same
    /// contents is reused; a different one is kept and the copy gets <c>Name (2).dbm</c>. The original is not changed.
    /// </summary>
    public static string CopyIntoSession(string source, string sessionDirectory)
    {
        var from = Path.GetFullPath(source);
        Directory.CreateDirectory(sessionDirectory);
        var target = Path.Combine(sessionDirectory, Path.GetFileName(from));
        if (File.Exists(target) && SameContents(from, target)) return target;
        target = Unique(target);
        var temp = Path.Combine(sessionDirectory, $".{Path.GetFileName(target)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.Copy(from, temp);
            File.Move(temp, target);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
        var ini = Path.ChangeExtension(from, ".ini");
        var iniTarget = Path.ChangeExtension(target, ".ini");
        if (File.Exists(ini) && !File.Exists(iniTarget)) File.Copy(ini, iniTarget);
        return target;
    }

    /// <summary><paramref name="path"/>, or <c>name (2).ext</c>, <c>name (3).ext</c>… whichever does not exist.</summary>
    public static string Unique(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var n = 2; ; n++)
        {
            var candidate = Path.Combine(dir, $"{stem} ({n}){ext}");
            if (!File.Exists(candidate)) return candidate;
        }
    }

    /// <summary>True when both files have the same length and bytes.</summary>
    public static bool SameContents(string a, string b)
    {
        var fa = new FileInfo(a);
        var fb = new FileInfo(b);
        if (!fa.Exists || !fb.Exists || fa.Length != fb.Length) return false;
        using var sa = fa.OpenRead();
        using var sb = fb.OpenRead();
        var ha = System.Security.Cryptography.SHA256.HashData(sa);
        var hb = System.Security.Cryptography.SHA256.HashData(sb);
        return ha.AsSpan().SequenceEqual(hb);
    }
}
