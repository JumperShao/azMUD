using System.Globalization;
using System.Text.Json;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using KeraLua;
using LuaState = KeraLua.Lua;

namespace AzMud.Lua;

public sealed partial class LuaScriptEngine
{
    private void RegisterServiceNatives(LuaState L, int t)
    {
        // GMCP
        Add(L, t, "sendgmcp", l =>
        {
            var package = Str(l, 1, "azmud.sendgmcp");
            string? json = l.Type(2) switch
            {
                LuaType.None or LuaType.Nil => null,
                LuaType.String => l.ToString(2, false),
                _ => EncodeJson(l, 2, pretty: false),
            };
            Host.SendGmcp(package, json);
            return 0;
        });

        Add(L, t, "gmcpsupports", l =>
        {
            PushValue(l, Host.GmcpSupports.ToList());
            return 1;
        });
        Add(L, t, "gmcpsupport", l =>
        {
            var verb = Str(l, 1, "azmud.gmcp.add");
            var modules = new List<string>();
            for (var i = 2; i <= l.GetTop(); i++)
            {
                if (l.Type(i) == LuaType.Table && ToObject(l, i) is IEnumerable<object?> items)
                    modules.AddRange(items.Select(o => o?.ToString() ?? "").Where(s => s.Length > 0));
                else if (l.Type(i) is LuaType.String or LuaType.Number) modules.Add(l.ToString(i, false));
            }
            if (modules.Count > 0)
                Host.SendGmcp(verb == "remove" ? "Core.Supports.Remove" : "Core.Supports.Add", EncodeStrings(modules));
            return 0;
        });

        // timers
        Add(L, t, "schedule", NSchedule);
        Add(L, t, "cancel", l =>
        {
            if (_timers.Remove((int)Int(l, 1, "timer:cancel"), out var timer)) timer.Handle?.Dispose();
            return 0;
        });

        // JSON
        Add(L, t, "jsonencode", l => { l.PushString(EncodeJson(l, 1, Truthy(l, 2))); return 1; });
        Add(L, t, "jsondecode", l =>
        {
            var text = Str(l, 1, "azmud.json.decode");
            try
            {
                PushJsonText(l, text);
            }
            catch (JsonException ex)
            {
                throw new LuaApiException("azmud.json.decode: invalid JSON: " + ex.Message);
            }
            return 1;
        });

        // colours
        Add(L, t, "ansi", l => { l.PushString(LuaStyles.ToAnsi(OptStyle(l, 1, "azmud.ansi") ?? default)); return 1; });
        Add(L, t, "stripansi", l => { l.PushString(StripAnsi(Str(l, 1, "azmud.stripansi"))); return 1; });
        Add(L, t, "colornames", l => { PushValue(l, LuaStyles.ColorNames.ToList()); return 1; });
        Add(L, t, "colorparse", l =>
        {
            var spec = OptStyle(l, 1, "azmud.color.parse") ?? default;
            var attrs = spec.Attributes;
            PushValue(l, new Dictionary<string, object?>
            {
                ["fg"] = spec.Foreground?.ToHex(),
                ["bg"] = spec.Background?.ToHex(),
                ["bold"] = attrs.HasFlag(Core.Text.TextAttributes.Bold),
                ["italic"] = attrs.HasFlag(Core.Text.TextAttributes.Italic),
                ["underline"] = attrs.HasFlag(Core.Text.TextAttributes.Underline),
                ["blink"] = attrs.HasFlag(Core.Text.TextAttributes.Blink),
                ["reverse"] = attrs.HasFlag(Core.Text.TextAttributes.Reverse),
                ["strike"] = attrs.HasFlag(Core.Text.TextAttributes.Strikethrough),
                ["faint"] = attrs.HasFlag(Core.Text.TextAttributes.Faint),
            });
            return 1;
        });
        Add(L, t, "frombgr", l => { l.PushString(LuaStyles.FromBgr(Int(l, 1, "azmud.color.frombgr")).ToHex().ToLowerInvariant()); return 1; });
        Add(L, t, "tobgr", l =>
        {
            var s = Str(l, 1, "azmud.color.tobgr");
            if (!LuaStyles.TryParseColor(s, out var c) || c.IsDefault) throw new LuaApiException($"azmud.color.tobgr: unknown colour '{s}'");
            l.PushInteger(LuaStyles.ToBgr(c));
            return 1;
        });

        // files (require / dofile / loadfile / writefile)
        Add(L, t, "readfile", NReadFile);
        Add(L, t, "writefile", NWriteFile);
        Add(L, t, "findmodule", NFindModule);

        // map
        Add(L, t, "mapavailable", l => { l.PushBoolean(Host.Map is not null); return 1; });
        Add(L, t, "mapcurrent", l =>
        {
            var id = Host.Map?.CurrentRoomId ?? -1;
            if (id < 0) l.PushNil();
            else l.PushInteger(id);
            return 1;
        });
        Add(L, t, "maproom", l =>
        {
            var map = RequireMap();
            var id = OptInt(l, 1, "azmud.map.room") ?? map.CurrentRoomId;
            PushRoom(l, id < 0 ? null : map.GetRoom((int)id));
            return 1;
        });
        Add(L, t, "mapfind", l =>
        {
            var rooms = RequireMap().FindRooms(Str(l, 1, "azmud.map.find"));
            l.CreateTable(rooms.Count, 0);
            for (var i = 0; i < rooms.Count; i++)
            {
                PushRoom(l, rooms[i]);
                l.RawSetInteger(-2, i + 1);
            }
            return 1;
        });
        Add(L, t, "mappath", l =>
        {
            var map = RequireMap();
            var (from, to) = PathEnds(l, map, "azmud.map.path");
            PushValue(l, from < 0 ? null : map.FindPath(from, to));
            return 1;
        });
        Add(L, t, "mapspeedwalk", l =>
        {
            var map = RequireMap();
            var (from, to) = PathEnds(l, map, "azmud.map.speedwalk");
            PushValue(l, from < 0 ? null : map.GetSpeedwalk(from, to));
            return 1;
        });
        Add(L, t, "mapwalk", l =>
        {
            var map = RequireMap();
            var (from, to) = PathEnds(l, map, "azmud.map.walk");
            var path = from < 0 ? null : map.FindPath(from, to);
            if (path is not null)
                foreach (var command in path) Host.ExecuteInput(command, CurrentContext);
            l.PushBoolean(path is not null);
            return 1;
        });
        Add(L, t, "mapsetroom", l => { l.PushBoolean(RequireMap().SetCurrentRoom((int)Int(l, 1, "azmud.map.setroom"))); return 1; });
        Add(L, t, "mapgetprop", l =>
        {
            PushValue(l, RequireMap().GetRoomProperty((int)Int(l, 1, "azmud.map.getprop"), Str(l, 2, "azmud.map.getprop")));
            return 1;
        });
        Add(L, t, "mapsetprop", l =>
        {
            RequireMap().SetRoomProperty((int)Int(l, 1, "azmud.map.setprop"), Str(l, 2, "azmud.map.setprop"), Text(l, 3));
            return 0;
        });
        // Room types (the map's KindTbl): read at any time; changing needs Edit map.
        Add(L, t, "mapkinds", l =>
        {
            var kinds = RequireMap().RoomKinds;
            l.CreateTable(0, kinds.Count);
            foreach (var k in kinds)
            {
                l.PushString(k.Name);
                l.RawSetInteger(-2, k.Id);
            }
            return 1;
        });
        Add(L, t, "mapsetkind", l =>
        {
            var number = OptInt(l, 3, "azmud.map.setkind");
            l.PushInteger(RequireMap().SetRoomKind(Str(l, 1, "azmud.map.setkind"), OptStr(l, 2), number is { } n ? (int)n : null));
            return 1;
        });
        Add(L, t, "mapremovekind", l => { l.PushBoolean(RequireMap().RemoveRoomKind(Text(l, 1))); return 1; });
        Add(L, t, "mapkindprop", l =>
        {
            var map = RequireMap();
            var kind = Text(l, 1);
            var property = Str(l, 2, "azmud.map.kindprop");
            if (l.Type(3) is not (LuaType.None or LuaType.Nil)) l.PushBoolean(map.SetRoomKindProperty(kind, property, Text(l, 3)));
            else PushValue(l, map.GetRoomKindProperty(kind, property));
            return 1;
        });
        Add(L, t, "mapmove", l => { l.PushBoolean(RequireMap().NotifyMove(Str(l, 1, "azmud.map.move"))); return 1; });
        Add(L, t, "mapcancelmove", l => { RequireMap().CancelMove(Truthy(l, 1)); return 0; });
        Add(L, t, "mapconfirmmove", _ => { RequireMap().ConfirmMove(); return 0; });
        Add(L, t, "mappathrooms", l =>
        {
            var map = RequireMap();
            var (from, to) = PathEnds(l, map, "azmud.map.pathrooms");
            PushValue(l, from < 0 ? null : map.FindPathRooms(from, to)?.Select(id => (long)id).ToList());
            return 1;
        });
        Add(L, t, "mapdirections", l => { PushValue(l, DirectionTable()); return 1; });
        Add(L, t, "maplisten", _ =>
        {
            _mapListening = true;
            CheckMapSubscription();
            return 0;
        });
    }

    // ================================================================== GMCP table

    private readonly Dictionary<string, string> _gmcpSeen = new(StringComparer.Ordinal);

    /// <summary>
    /// Brings the Lua <c>gmcp</c> table up to date with <see cref="IClientHost.GmcpData"/>: <c>"Char.Vitals"</c> becomes
    /// <c>gmcp.Char.Vitals</c> (decoded JSON). Only packages whose JSON changed are decoded.
    /// </summary>
    private void SyncGmcp()
    {
        var data = _host?.GmcpData;
        if (data is null || _lua is null) return;
        List<string>? changed = null;
        var added = 0;
        foreach (var (package, json) in data)
        {
            var known = _gmcpSeen.TryGetValue(package, out var old);
            if (known && (ReferenceEquals(old, json) || old == json)) continue;
            if (!known) added++;
            (changed ??= new()).Add(package);
        }
        List<string>? removed = null;
        if (_gmcpSeen.Count > data.Count - added)
            foreach (var package in _gmcpSeen.Keys)
                if (!data.ContainsKey(package)) (removed ??= new()).Add(package);
        if (changed is null && removed is null) return;

        var L = CurrentState;
        var top = L.GetTop();
        try
        {
            // Parents before children so that child tables are re-attached to fresh parent tables.
            foreach (var package in (changed ?? []).OrderBy(p => p.Count(c => c == '.')))
            {
                var json = data[package];
                _gmcpSeen[package] = json;
                SetGmcpNode(L, package, json);
            }
            foreach (var package in removed ?? [])
            {
                _gmcpSeen.Remove(package);
                SetGmcpNode(L, package, null);
            }
        }
        finally
        {
            L.SetTop(top);
        }
    }

    private void SetGmcpNode(LuaState L, string package, string? json)
    {
        var segments = package.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return;
        L.CheckStack(segments.Length + 8);
        L.RawGetInteger(LuaRegistry.Index, _gmcpRef);
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (!GetGmcpChild(L, -1, segments[i]))
            {
                L.Pop(1);
                L.NewTable();
                SetGmcpMeta(L, -1);
                L.PushString(segments[i]);
                L.PushCopy(-2);
                L.RawSet(-4);
            }
            L.Remove(-2);
        }
        var parent = L.GetTop();
        var last = ExistingGmcpKey(L, parent, segments[^1]);
        L.PushString(last);
        L.RawGet(parent);
        var old = L.GetTop();

        if (json is null)
        {
            L.PushString(last);
            L.PushNil();
            L.RawSet(parent);
            return;
        }
        try
        {
            PushJsonText(L, json.Length == 0 ? "{}" : json);
        }
        catch (JsonException)
        {
            L.PushString(json);
        }
        var fresh = L.GetTop();
        if (L.Type(fresh) == LuaType.Table && !L.GetMetaTable(fresh)) SetGmcpMeta(L, fresh);
        else if (L.Type(fresh) == LuaType.Table) L.Pop(1); // GetMetaTable pushed it
        // Keep sub-package tables (e.g. gmcp.Char.Vitals when Char itself is replaced).
        if (L.Type(old) == LuaType.Table && L.Type(fresh) == LuaType.Table)
        {
            var prefix = package + ".";
            foreach (var child in _gmcpSeen.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal))
                         .Select(k => k[prefix.Length..].Split('.')[0]).Distinct())
            {
                L.PushString(child);
                if (L.RawGet(old) == LuaType.Table)
                {
                    L.PushString(child);
                    L.Insert(-2);
                    L.RawSet(fresh);
                }
                else L.Pop(1);
            }
        }
        L.PushString(last);
        L.PushCopy(fresh);
        L.RawSet(parent);
    }

    private static string EncodeStrings(IEnumerable<string> items)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartArray();
            foreach (var item in items) w.WriteStringValue(item);
            w.WriteEndArray();
        }
        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>Pushes the child table <paramref name="name"/> (any case) of the table at <paramref name="index"/>; false (nil pushed) when there is none.</summary>
    private static bool GetGmcpChild(LuaState L, int index, string name)
    {
        index = L.AbsIndex(index);
        L.PushString(ExistingGmcpKey(L, index, name));
        return L.RawGet(index) == LuaType.Table;
    }

    /// <summary>The key of the table at <paramref name="index"/> that equals <paramref name="name"/> ignoring case, else <paramref name="name"/>.</summary>
    private static string ExistingGmcpKey(LuaState L, int index, string name)
    {
        index = L.AbsIndex(index);
        L.PushString(name);
        var exact = L.RawGet(index) != LuaType.Nil;
        L.Pop(1);
        if (exact) return name;
        L.PushNil();
        while (L.Next(index))
        {
            if (L.Type(-2) == LuaType.String && L.ToString(-2, false) is { } key && key.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                L.Pop(2);
                return key;
            }
            L.Pop(1);
        }
        return name;
    }

    private void SetGmcpMeta(LuaState L, int index)
    {
        index = L.AbsIndex(index);
        L.RawGetInteger(LuaRegistry.Index, _gmcpMetaRef);
        L.SetMetaTable(index);
    }

    // ================================================================== transient timers

    private sealed class TimerEntry
    {
        public required TimeSpan Interval { get; init; }
        public required bool Repeat { get; init; }
        public IDisposable? Handle { get; set; }
    }

    private readonly Dictionary<int, TimerEntry> _timers = new();
    private int _nextTimerId;

    private int NSchedule(LuaState L)
    {
        var seconds = Num(L, 1, "azmud.after");
        var repeat = Truthy(L, 2);
        if (double.IsNaN(seconds) || seconds < 0 || (repeat && seconds <= 0))
            throw new LuaApiException(repeat ? "azmud.every: interval must be greater than zero" : "azmud.after: delay must not be negative");
        var id = ++_nextTimerId;
        var entry = new TimerEntry { Interval = TimeSpan.FromSeconds(seconds), Repeat = repeat };
        _timers[id] = entry;
        entry.Handle = Host.Schedule(entry.Interval, () => FireTimer(id));
        L.PushInteger(id);
        return 1;
    }

    private void FireTimer(int id)
    {
        if (_lua is null || !_timers.TryGetValue(id, out var entry)) return;
        if (entry.Repeat) entry.Handle = Host.Schedule(entry.Interval, () => FireTimer(id));
        else _timers.Remove(id);
        Start(_fireTimerRef, new ScriptContext(), "timer", null, co =>
        {
            co.PushInteger(id);
            co.PushBoolean(!entry.Repeat);
            return 2;
        }, wantResult: false);
    }

    private void DisposeTimers()
    {
        foreach (var t in _timers.Values) t.Handle?.Dispose();
        _timers.Clear();
    }

    // ================================================================== map

    private bool _mapListening;
    private IMapService? _subscribedMap;

    private IMapService RequireMap() => Host.Map ?? throw new LuaApiException("no map is loaded");

    private (int From, int To) PathEnds(LuaState L, IMapService map, string fn)
    {
        var to = (int)Int(L, 1, fn);
        var from = (int)(OptInt(L, 2, fn) ?? map.CurrentRoomId);
        return (from, to);
    }

    /// <summary>cMUD's stock English directions, used when the profile has no <see cref="DirectionSetting"/> at all.</summary>
    private static readonly (string Char, string Reverse, Direction Dir, string[] Commands)[] StockDirections =
    [
        ("n", "s", Direction.North, ["n", "north"]),
        ("s", "n", Direction.South, ["s", "south"]),
        ("w", "e", Direction.West, ["w", "west"]),
        ("e", "w", Direction.East, ["e", "east"]),
        ("u", "d", Direction.Up, ["u", "up"]),
        ("d", "u", Direction.Down, ["d", "down"]),
        ("h", "l", Direction.NorthWest, ["nw", "northwest"]),
        ("j", "k", Direction.NorthEast, ["ne", "northeast"]),
        ("k", "j", Direction.SouthWest, ["sw", "southwest"]),
        ("l", "h", Direction.SouthEast, ["se", "southeast"]),
    ];

    /// <summary>
    /// The speedwalk/mapper directions: the profile's enabled <see cref="DirectionSetting"/>s in priority order, or the
    /// stock English directions when the profile defines none (as the mapper and the zScript speedwalker do).
    /// </summary>
    private List<object?> DirectionTable()
    {
        var profile = Host.Profile;
        if (!profile.All<DirectionSetting>().Any())
            return StockDirections.Select(d => (object?)new Dictionary<string, object?>
            {
                ["char"] = d.Char,
                ["reverse"] = d.Reverse,
                ["dir"] = DirectionName(d.Dir),
                ["commands"] = d.Commands.ToList(),
                ["command"] = d.Commands[0],
            }).ToList();
        return profile.Active<DirectionSetting>().Select(d => (object?)new Dictionary<string, object?>
        {
            ["char"] = d.Character,
            ["reverse"] = d.ReverseCharacter,
            ["dir"] = d.MapDirection is { } md ? DirectionName(md) : null,
            ["commands"] = d.Commands.ToList(),
            ["command"] = d.Command,
            ["setting"] = d,
        }).ToList();
    }

    private void PushRoom(LuaState L, RoomInfo? room)
    {
        if (room is null)
        {
            L.PushNil();
            return;
        }
        PushValue(L, new Dictionary<string, object?>
        {
            ["id"] = (long)room.Id,
            ["vnum"] = room.Vnum is { } vnum ? (long)vnum : null,
            ["name"] = room.Name,
            ["description"] = room.Description,
            ["zone"] = room.ZoneName,
            ["zoneid"] = (long)room.ZoneId,
            ["x"] = (long)room.X,
            ["y"] = (long)room.Y,
            ["z"] = (long)room.Z,
            ["shortname"] = room.ShortName,
            ["notes"] = room.Notes,
            ["exits"] = room.Exits.Select(e => new Dictionary<string, object?>
            {
                ["dir"] = DirectionName(e.Direction),
                ["command"] = e.Command,
                ["to"] = (long)e.ToRoomId,
                ["door"] = e.IsDoor,
                ["locked"] = e.IsLocked,
                ["hidden"] = e.IsHidden,
            }).ToList(),
            ["properties"] = room.Properties.ToDictionary(kv => kv.Key, kv => (object?)kv.Value),
        });
    }

    private void CheckMapSubscription()
    {
        if (!_mapListening) return;
        var map = _host?.Map;
        if (ReferenceEquals(map, _subscribedMap)) return;
        UnsubscribeMap();
        if (map is null) return;
        map.CurrentRoomChanged += OnRoomChanged;
        _subscribedMap = map;
    }

    private void UnsubscribeMap()
    {
        if (_subscribedMap is not null) _subscribedMap.CurrentRoomChanged -= OnRoomChanged;
        _subscribedMap = null;
    }

    private void OnRoomChanged(object? sender, int roomId)
    {
        if (_lua is null) return;
        Start(_fireRoomRef, new ScriptContext(), "map room change", null, co =>
        {
            co.PushInteger(roomId);
            return 1;
        }, wantResult: false);
    }

    // ================================================================== files

    /// <summary>
    /// Allowed roots in search order: the profile's own scripts directory first, then the shared ones.
    /// The label is null for the profile folder and the folder name for shared folders, so error messages can
    /// tell a profile's util.lua from the shared common/util.lua.
    /// </summary>
    private IReadOnlyList<(string Directory, string? Label)> ScriptRoots
    {
        get
        {
            var roots = new List<(string, string?)>();
            var seen = new HashSet<string>(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
                ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

            void Add(string? path, string? label)
            {
                if (path is not { Length: > 0 }) return;
                string full;
                try { full = Path.GetFullPath(path); }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return; }
                if (!seen.Add(full)) return;
                roots.Add((full, label));
            }

            Add(Options.ScriptsDirectory, null);
            if (Options.AdditionalScriptDirectories is not null)
                foreach (var dir in Options.AdditionalScriptDirectories)
                {
                    var trimmed = dir?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    Add(dir, trimmed is { Length: > 0 } ? Path.GetFileName(trimmed) : null);
                }
            return roots;
        }
    }

    /// <summary>Resolves a path for dofile/loadfile: first match in the allowed roots, which it may not leave.</summary>
    private string ResolveScriptPath(string path)
    {
        if (Options.AllowedUnsafeFeatures.HasFlag(LuaUnsafeFeatures.AnyFilePath) && Path.IsPathRooted(path))
            return Path.GetFullPath(path);
        var roots = ScriptRoots;
        if (roots.Count == 0) throw new LuaApiException("no scripts directory is configured for this profile");
        foreach (var (dir, _) in roots)
        {
            var full = Path.GetFullPath(Path.Combine(dir, path));
            if (IsInside(dir, full) && File.Exists(full)) return full;
        }
        throw new LuaApiException($"cannot open {path}: scripts may only load files from the profile's scripts directory or a shared script directory");
    }

    private static bool IsInside(string dir, string full)
    {
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var root = dir.EndsWith(Path.DirectorySeparatorChar) ? dir : dir + Path.DirectorySeparatorChar;
        return full.StartsWith(root, comparison);
    }

    private int NReadFile(LuaState L)
    {
        var path = Str(L, 1, "loadfile");
        var full = ResolveScriptPath(path);
        if (!File.Exists(full)) throw new LuaApiException($"cannot open {path}");
        L.PushString(File.ReadAllText(full));
        L.PushString("@" + ChunkPath(full));
        return 2;
    }

    /// <summary>Resolves a path for azmud.writefile: like loadfile, but the file need not exist yet.</summary>
    private string ResolveScriptPathForWrite(string path)
    {
        if (Options.AllowedUnsafeFeatures.HasFlag(LuaUnsafeFeatures.AnyFilePath) && Path.IsPathRooted(path))
            return Path.GetFullPath(path);
        var roots = ScriptRoots;
        if (roots.Count == 0) throw new LuaApiException("no scripts directory is configured for this profile");
        // Prefer the first root that already has the file (a shared module wins over creating a copy in the
        // profile's own folder); otherwise create it in the profile's own scripts directory.
        foreach (var (dir, _) in roots)
        {
            var full = Path.GetFullPath(Path.Combine(dir, path));
            if (IsInside(dir, full) && File.Exists(full)) return full;
        }
        var first = Path.GetFullPath(Path.Combine(roots[0].Directory, path));
        if (IsInside(roots[0].Directory, first)) return first;
        throw new LuaApiException($"cannot write {path}: scripts may only write files inside the profile's scripts directory or a shared script directory");
    }

    private int NWriteFile(LuaState L)
    {
        var path = Str(L, 1, "azmud.writefile");
        var contents = Str(L, 2, "azmud.writefile");
        var full = ResolveScriptPathForWrite(path);
        try
        {
            File.WriteAllText(full, contents);
            L.PushString(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new LuaApiException($"azmud.writefile: cannot write {path}: {ex.Message}");
        }
        return 1;
    }

    private int NFindModule(LuaState L)
    {
        var name = Str(L, 1, "require");
        if (name.Length == 0 || name.Contains("..") || name.IndexOfAny(['/', '\\', ':']) >= 0 || name.StartsWith('.'))
            throw new LuaApiException($"module '{name}' not found: invalid module name (use dots, e.g. 'mylib.utils')");
        var roots = ScriptRoots;
        if (roots.Count == 0)
        {
            L.PushNil();
            L.PushString("no scripts directory is configured for this profile");
            return 2;
        }
        var rel = name.Replace('.', Path.DirectorySeparatorChar);
        var candidates = new[] { rel + ".lua", Path.Combine(rel, "init.lua") };
        foreach (var candidate in candidates)
            foreach (var (dir, _) in roots)
            {
                var full = Path.GetFullPath(Path.Combine(dir, candidate));
                if (!IsInside(dir, full) || !File.Exists(full)) continue;
                L.PushString(File.ReadAllText(full));
                L.PushString("@" + ChunkPath(full));
                return 2;
            }
        L.PushNil();
        L.PushString(string.Join("\n\t", candidates.Select(c => $"no file '{c.Replace('\\', '/')}' in the scripts directory or a shared script directory")));
        return 2;
    }

    private string ChunkPath(string full)
    {
        foreach (var (dir, label) in ScriptRoots)
        {
            if (!IsInside(dir, full)) continue;
            var relative = Path.GetRelativePath(dir, full).Replace('\\', '/');
            return label is null ? relative : $"{label}/{relative}";
        }
        return Path.GetFileName(full);
    }
}
