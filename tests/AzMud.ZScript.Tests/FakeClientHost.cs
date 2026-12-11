using System.Text.RegularExpressions;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using AzMud.ZScript;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Tests;

/// <summary>
/// A test host: records everything scripts do, runs event handlers and triggers through the engine, and has a
/// manual scheduler (<see cref="Advance"/>) so that #WAIT and alarms can be tested deterministically. Like the real
/// host (AzMud.Client) it compiles patterns with <see cref="IPatternCompiler.CompilePattern"/>, assigns
/// <c>&amp;var</c> captures itself, applies #IGNORE/#GAGON/#GAGBLOCK, reports group spans and forwards settings
/// changes to the engine (<see cref="IScriptEngine.SettingsChanged"/>).
/// </summary>
public sealed class FakeClientHost : IClientHost, ITriggerControl, IAlarmControl
{
    private readonly List<(TimeSpan Due, long Seq, Action Action, Cancel Token)> _scheduled = new();
    private long _seq;

    public FakeClientHost(Profile? profile = null)
    {
        Profile = profile ?? new Profile { Name = "Test", Host = "mud.example.org", Port = 4000, Character = "Zugg", Password = "secret" };
    }

    public ZScriptEngine? Engine { get; set; }

    public Profile Profile { get; }

    public bool IsConnected { get; set; } = true;

    /// <summary>Plug a test plugin host in to exercise <c>%cs()</c> without loading a real DLL.</summary>
    public IPluginHost? PluginHostOverride { get; set; }

    IPluginHost? IClientHost.PluginHost => PluginHostOverride;

    public TimeSpan Now { get; private set; }

    public List<string> Sent { get; } = new();
    public List<string> SentRaw { get; } = new();

    /// <summary>Commands that were sent with their echo hidden (#GAG in an #ONINPUT trigger).</summary>
    public List<string> EchoGagged { get; } = new();

    /// <summary>Number of <see cref="HoldIncomingData"/> handles currently held, and the most ever held at once.</summary>
    public int Holds { get; private set; }

    public int MaxHolds { get; private set; }

    /// <summary>How many times incoming data was held (once per stretch of running between waits).</summary>
    public int TotalHolds { get; private set; }

    public IDisposable HoldIncomingData()
    {
        Holds++;
        MaxHolds = Math.Max(MaxHolds, Holds);
        TotalHolds++;
        return new Release(() => Holds--);
    }

    private sealed class Release(Action release) : IDisposable
    {
        private Action? _release = release;

        public void Dispose()
        {
            _release?.Invoke();
            _release = null;
        }
    }
    public List<StyledLine> EchoLines { get; } = new();
    public List<string> Echoes => EchoLines.Select(l => l.Text).ToList();
    public List<string> Shown { get; } = new();
    public List<string> Mxp { get; } = new();
    public List<string> Errors { get; } = new();
    public List<(string Name, string[] Args)> Events { get; } = new();
    public List<(string Package, string? Json)> Gmcp { get; } = new();
    public List<string> Statuses { get; } = new();
    public List<string?> Sounds { get; } = new();
    public List<(string Host, int Port)> Connects { get; } = new();
    public List<(string Code, ScriptLanguage Language)> ForeignScripts { get; } = new();
    public List<string> TriggerCalls { get; } = new();
    public int Disconnects { get; private set; }
    public int Clears { get; private set; }
    public int SettingsChanges { get; private set; }
    public List<SettingItem?> ChangedSettings { get; } = new();
    public Dictionary<string, string> GmcpValues { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>If true, <see cref="Show"/> runs the text through the triggers.</summary>
    public bool ShowFiresTriggers { get; set; } = true;

    public FakeMap? FakeMap { get; set; }

    public IMapService? Map => FakeMap;

    public FakeUi? FakeUi { get; set; }

    public IClientUi? Ui => CustomUi ?? FakeUi;

    /// <summary>Another UI implementation (e.g. one relying on the interface defaults); takes precedence over <see cref="FakeUi"/>.</summary>
    public IClientUi? CustomUi { get; set; }

    /// <summary>Scripts of other languages run by <see cref="IScriptEngine.Run"/> (e.g. Lua function bodies).</summary>
    public FakeEngine? OtherEngine { get; set; }

    public IReadOnlyDictionary<string, string> GmcpData => GmcpValues;

    public ITriggerControl? TriggerControl => this;

    public IAlarmControl? AlarmControl => this;

    // ------------------------------------------------------------------ output

    public void Send(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            var command = line.TrimEnd('\r');
            // Command input triggers (#ONINPUT), as the real session does.
            var ctx = new LineContext(new StyledLine(command) { IsLocal = true }, LineKind.Input);
            RunTriggers(ctx, TriggerFlags.OnInput);
            // cMUD: #NOINPUT stops the send; #GAG only hides the echo (EchoGagged records those).
            if (ctx.NoInput) continue;
            if (ctx.Gagged) EchoGagged.Add(ctx.Line.Text);
            Sent.Add(ctx.Line.Text);
        }
    }

    public void SendRaw(string text) => SentRaw.Add(text);

    public void Echo(string text) => EchoLines.Add(new StyledLine(text) { IsLocal = true });

    public void Echo(StyledLine line) => EchoLines.Add(line);

    public void Show(string text)
    {
        Shown.Add(text);
        if (ShowFiresTriggers) ReceiveLine(text);
    }

    public void ShowMxp(string text) => Mxp.Add(text);

    public void ExecuteInput(string input, ScriptContext? context = null) => Engine?.ProcessInput(input, context);

    public void RunScript(string code, ScriptLanguage language, ScriptContext context)
    {
        if (language == ScriptLanguage.ZScript && Engine is not null) Engine.Execute(code, context);
        else ForeignScripts.Add((code, language));
    }

    public IScriptEngine? GetEngine(ScriptLanguage language) =>
        language == ScriptLanguage.ZScript ? Engine : OtherEngine is { } other && other.Language == language ? other : null;

    public void RaiseEvent(string name, params string[] args)
    {
        Events.Add((name, args));
        foreach (var handler in Profile.Active<EventSetting>().Where(h => string.Equals(h.EventName, name, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            var all = new List<string> { string.Join(' ', args) };
            all.AddRange(args);
            var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < handler.Parameters.Count; i++) named[handler.Parameters[i].TrimStart('$')] = i < args.Length ? args[i] : "";
            RunScript(handler.Script, handler.Language, new ScriptContext { Args = all, Named = named, Source = handler });
        }
    }

    public void SendGmcp(string package, string? json = null) => Gmcp.Add((package, json));

    public void Connect(string host, int port)
    {
        Connects.Add((host, port));
        IsConnected = true;
    }

    public void Disconnect()
    {
        Disconnects++;
        IsConnected = false;
    }

    public void NotifySettingsChanged(SettingItem? item = null)
    {
        SettingsChanges++;
        ChangedSettings.Add(item);
        Engine?.SettingsChanged(item); // as ClientSession does for every registered engine
    }

    public void SetStatus(string text) => Statuses.Add(text);

    public void PlaySound(string? path) => Sounds.Add(path);

    /// <summary>The numbers of #BEEP n (Windows event sounds).</summary>
    public List<int> Beeps { get; } = new();

    public void Beep(int sound) => Beeps.Add(sound);

    public void Error(string message) => Errors.Add(message);

    public void ClearScreen() => Clears++;

    // ------------------------------------------------------------------ members added for zScript

    public List<string> EchoPrompts { get; } = new();
    public List<string> ShownPrompts { get; } = new();
    public List<(int Option, string Data)> Subnegotiations { get; } = new();
    public List<(string? Raw, string? Readable)> DebugFiles { get; } = new();
    public List<byte[]> Replays { get; } = new();
    public List<string> MediaCommands { get; } = new();

    /// <summary>What <see cref="IClientHost.RecentLines"/> returns (lines shown, oldest first).</summary>
    public List<StyledLine> Recent { get; } = new();

    public Dictionary<string, IReadOnlyDictionary<string, string>> McpValues { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> MxpEntityValues { get; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTimeOffset? ConnectedAtValue { get; set; }

    public void EchoPrompt(StyledLine line) => EchoPrompts.Add(line.Text);
    public void ShowPrompt(string text) => ShownPrompts.Add(text);

    public bool SendSubnegotiation(int option, string data)
    {
        Subnegotiations.Add((option, data));
        return IsConnected;
    }

    public bool SetDebugFiles(string? rawPath, string? readablePath)
    {
        DebugFiles.Add((rawPath, readablePath));
        return true;
    }

    public bool ReplayData(byte[] data)
    {
        Replays.Add(data);
        return true;
    }

    public void ControlMedia(string command) => MediaCommands.Add(command);
    public IReadOnlyList<StyledLine> RecentLines => Recent;
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> McpData => McpValues;
    public IReadOnlyDictionary<string, string> MxpEntities => MxpEntityValues;
    public DateTimeOffset? ConnectedAt => ConnectedAtValue;

    // ------------------------------------------------------------------ scheduling

    private sealed class Cancel : IDisposable
    {
        public bool Cancelled;
        public void Dispose() => Cancelled = true;
    }

    public IDisposable Schedule(TimeSpan delay, Action action)
    {
        var token = new Cancel();
        _scheduled.Add((Now + (delay < TimeSpan.Zero ? TimeSpan.Zero : delay), _seq++, action, token));
        return token;
    }

    public int PendingActions => _scheduled.Count(s => !s.Token.Cancelled);

    /// <summary>Advances the virtual clock, running every action that becomes due (in order).</summary>
    public void Advance(TimeSpan by)
    {
        var target = Now + by;
        while (true)
        {
            var next = _scheduled.Where(s => !s.Token.Cancelled && s.Due <= target).OrderBy(s => s.Due).ThenBy(s => s.Seq).FirstOrDefault();
            if (next.Action is null) break;
            _scheduled.Remove(next);
            Now = next.Due;
            next.Action();
        }
        _scheduled.RemoveAll(s => s.Token.Cancelled);
        Now = target;
    }

    public void AdvanceMs(int ms) => Advance(TimeSpan.FromMilliseconds(ms));

    /// <summary>Runs all actions that are due now (zero-delay schedules).</summary>
    public void Drain() => Advance(TimeSpan.Zero);

    // ------------------------------------------------------------------ triggers

    /// <summary>Processes a line as if received from the MUD; returns its context (gag/substitution results).</summary>
    public LineContext ReceiveLine(string text, bool prompt = false) =>
        ReceiveLine(new StyledLine(text), prompt ? LineKind.Prompt : LineKind.Line);

    /// <summary>Processes a styled line as if received from the MUD.</summary>
    public LineContext ReceiveLine(StyledLine line) => ReceiveLine(line, LineKind.Line);

    private LineContext ReceiveLine(StyledLine line, LineKind kind)
    {
        var ctx = new LineContext(line, kind);
        // #GAGON / #GAGBLOCK, as ClientSession does: the blank line that ends a block is shown.
        var inGagBlock = GagBlock;
        if (GagLevel > 0) ctx.Gagged = true;
        if (inGagBlock)
        {
            if (line.Text.Trim().Length == 0) GagBlock = false;
            else ctx.Gagged = true;
        }
        RunTriggers(ctx, kind == LineKind.Prompt ? TriggerFlags.OnPrompt : TriggerFlags.OnLine);
        return ctx;
    }

    private void RunTriggers(LineContext ctx, TriggerFlags kind)
    {
        if (Engine is null || IgnoreTriggers) return;
        foreach (var t in Profile.Active<Trigger>().ToList())
        {
            if (ctx.StopProcessing) break;
            var flags = t.Flags;
            if ((flags & (TriggerFlags.OnLine | TriggerFlags.OnPrompt | TriggerFlags.OnInput)) == 0) flags |= TriggerFlags.OnLine;
            if ((flags & kind) == 0) continue;
            if (t.TriggerType is not (TriggerConditionType.Pattern or TriggerConditionType.CommandInput)) continue;
            CompiledPattern compiled;
            try
            {
                compiled = t.Has(TriggerFlags.Verbatim)
                    ? new CompiledPattern(new Regex(Regex.Escape(t.Pattern), t.Has(TriggerFlags.CaseSensitive) ? RegexOptions.None : RegexOptions.IgnoreCase))
                    : Engine.CompilePattern(t.Pattern, t.PatternType, t.Has(TriggerFlags.CaseSensitive));
            }
            catch (ArgumentException ex)
            {
                Errors.Add($"bad pattern {t.Pattern}: {ex.Message}");
                continue;
            }
            CompiledPatterns.Add((t.Pattern, compiled));
            var m = compiled.Regex.Match(ctx.MatchLine.Text);
            if (!m.Success) continue;
            ctx.MatchStart = m.Index;
            ctx.MatchLength = m.Length;
            var args = new List<string>();
            var spans = new List<MatchSpan>();
            var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Group g in m.Groups)
            {
                if (int.TryParse(g.Name, out var n))
                {
                    while (args.Count <= n) args.Add("");
                    while (spans.Count <= n) spans.Add(MatchSpan.None);
                    args[n] = g.Success ? g.Value : "";
                    if (g.Success) spans[n] = new MatchSpan(g.Index, g.Length);
                }
                else if (!compiled.VariableCaptures.ContainsKey(g.Name)) named[g.Name] = g.Success ? g.Value : "";
            }
            ctx.GroupSpans = spans;
            // &var captures are assigned by the host before the script runs (also when there is no script).
            foreach (var (group, path) in compiled.VariableCaptures)
                if (m.Groups[group] is { Success: true } g) AssignCapture(path, g.Value, t.Parent);
            if (t.Has(TriggerFlags.Temporary)) t.Parent?.Remove(t);
            if (t.Script.Length > 0)
                RunScript(t.Script, t.Language, new ScriptContext { Args = args, Named = named, Line = ctx, Source = t, StateCaptures = NextStateCaptures });
            if (t.Has(TriggerFlags.StopFurther)) ctx.StopProcessing = true;
        }
    }

    /// <summary>Every pattern compiled while processing lines (pattern text and result).</summary>
    public List<(string Pattern, CompiledPattern Compiled)> CompiledPatterns { get; } = new();

    /// <summary>State captures passed to the trigger scripts run next (to simulate multi-state triggers).</summary>
    public IReadOnlyList<IReadOnlyList<string>> NextStateCaptures { get; set; } = [];

    /// <summary>Assigns a <c>&amp;var</c> capture as ClientSession does (ResolveVariable, <c>name.key</c> record keys).</summary>
    private void AssignCapture(string path, string value, ClassFolder? scope)
    {
        var slash = path.LastIndexOf('/');
        var dot = path.IndexOf('.', slash + 1);
        Variable? v;
        if (dot > slash + 1)
        {
            v = Profile.ResolveVariable(path[..dot], scope, create: true);
            if (v is null) return;
            var record = ZFormat.ParseRecord(v.Value ?? "");
            record[path[(dot + 1)..]] = value;
            v.Value = ZFormat.FormatRecord(record);
            v.Type = VariableType.Record;
        }
        else
        {
            v = Profile.ResolveVariable(path, scope, create: true);
            if (v is null) return;
            v.Value = value;
            if (v.Type is VariableType.StringList or VariableType.Record or VariableType.Json) v.Type = VariableType.Auto;
        }
        NotifySettingsChanged(v);
    }

    // ------------------------------------------------------------------ ITriggerControl / IAlarmControl

    public Dictionary<Trigger, int> States { get; } = new();

    public int GetState(Trigger trigger) => States.GetValueOrDefault(trigger);
    public void SetState(Trigger trigger, int state) { States[trigger] = state; TriggerCalls.Add($"state {trigger.Name} {state}"); }
    public void SetCondition(Trigger trigger, int state, bool value = true) => TriggerCalls.Add($"set {trigger.Name} {state} {value}");
    public void Reset(Trigger trigger) { States.Remove(trigger); TriggerCalls.Add($"reset {trigger.Name}"); }
    public void ResetAll() { States.Clear(); TriggerCalls.Add("resetall"); }
    public void Fire(Trigger trigger, LineContext? line = null) => TriggerCalls.Add($"fire {trigger.Name}");
    public void Suspend(Trigger trigger) => TriggerCalls.Add($"suspend {trigger.Name}");
    public void Resume(Trigger trigger) => TriggerCalls.Add($"resume {trigger.Name}");
    public void CheckExpressions() => TriggerCalls.Add("check");
    public bool IgnoreTriggers { get; set; }
    public int GagLevel { get; set; }
    public bool GagBlock { get; set; }
    public int GagNextLines { get; set; }
    public bool GagBlankLines { get; set; }

    /// <summary>When set, #FIRE goes through <see cref="ProcessLine"/> (the host's trigger processor).</summary>
    public bool HostProcessesFire { get; set; }
    public List<string> FiredLines { get; } = new();

    public bool ProcessLine(LineContext line)
    {
        if (!HostProcessesFire) return false;
        FiredLines.Add(line.MatchLine.Text);
        RunTriggers(line, TriggerFlags.OnLine);
        return true;
    }

    public Dictionary<Alarm, TimeSpan> AlarmRemaining { get; } = new();
    public List<string> AlarmCalls { get; } = new();
    public TimeSpan? GetRemaining(Alarm alarm) => AlarmRemaining.TryGetValue(alarm, out var t) ? t : null;
    public bool SetRemaining(Alarm alarm, TimeSpan remaining) { AlarmRemaining[alarm] = remaining; return true; }
    public bool Suspend(Alarm alarm) { AlarmCalls.Add("suspend " + alarm.Name); return true; }
    public bool Resume(Alarm alarm) { AlarmCalls.Add("resume " + alarm.Name); return true; }
}

/// <summary>A small in-memory map for mapper command tests.</summary>
public sealed class FakeMap : IMapService
{
    public Dictionary<int, RoomInfo> Rooms { get; } = new();
    public Dictionary<(int, string), string> Properties { get; } = new();
    /// <summary>Movement commands (<see cref="NotifyMove"/> calls this fake recognises as moves).</summary>
    public List<string> Moves { get; } = new();

    /// <summary>Every command reported with <see cref="NotifyMove"/>.</summary>
    public List<string> Notified { get; } = new();

    /// <summary>The direction queue: recognised moves not yet confirmed or cancelled.</summary>
    public List<string> Queue { get; } = new();

    /// <summary>When set, a recognised move is followed at once (as if the MUD answered immediately).</summary>
    public bool AutoFollow { get; set; }

    public int Cancels { get; private set; }
    public int CancelAlls { get; private set; }
    public int Confirms { get; private set; }

    private static readonly HashSet<string> DirectionWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "n", "s", "e", "w", "ne", "nw", "se", "sw", "u", "d", "north", "south", "east", "west", "northeast", "northwest",
        "southeast", "southwest", "up", "down", "in", "out",
    };

    public int CurrentRoomId { get; set; } = -1;

    public RoomInfo? GetRoom(int id) => Rooms.GetValueOrDefault(id);

    public IReadOnlyList<RoomInfo> FindRooms(string query) =>
        Rooms.Values.Where(r => query.Length == 0 || r.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || r.ShortName == query).ToList();

    public bool SetCurrentRoom(int id)
    {
        if (!Rooms.ContainsKey(id)) return false;
        CurrentRoomId = id;
        CurrentRoomChanged?.Invoke(this, id);
        return true;
    }

    /// <summary>The clearQueue argument of the last <see cref="SetCurrentRoom(int, bool)"/>.</summary>
    public bool? LastClearQueue { get; private set; }

    public bool SetCurrentRoom(int id, bool clearQueue)
    {
        LastClearQueue = clearQueue;
        if (!Rooms.ContainsKey(id)) return false;
        if (clearQueue) Queue.Clear();
        return SetCurrentRoom(id);
    }

    /// <summary>Breadth-first search over exits.</summary>
    public IReadOnlyList<string>? FindPath(int fromId, int toId) => Bfs(fromId, toId)?.Select(s => s.Cmd).ToList();

    private List<(int Room, string Cmd)>? Bfs(int fromId, int toId)
    {
        var prev = new Dictionary<int, (int From, string Cmd)>();
        var queue = new Queue<int>([fromId]);
        var seen = new HashSet<int> { fromId };
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (id == toId)
            {
                var path = new List<(int, string)>();
                for (var at = toId; at != fromId; at = prev[at].From) path.Insert(0, (at, prev[at].Cmd));
                return path;
            }
            foreach (var e in Rooms.GetValueOrDefault(id)?.Exits ?? [])
                if (e.ToRoomId >= 0 && seen.Add(e.ToRoomId))
                {
                    prev[e.ToRoomId] = (id, e.Command);
                    queue.Enqueue(e.ToRoomId);
                }
        }
        return null;
    }

    public string? GetSpeedwalk(int fromId, int toId) => FindPath(fromId, toId) is { } p ? string.Concat(p) : null;

    /// <summary>As the real mapper: a direction word or an exit command of the current room is a move.</summary>
    public bool NotifyMove(string command)
    {
        Notified.Add(command);
        var isMove = DirectionWords.Contains(command) ||
                     GetRoom(CurrentRoomId)?.Exits.Any(e => string.Equals(e.Command, command, StringComparison.OrdinalIgnoreCase)) == true;
        if (!isMove) return false;
        Moves.Add(command);
        if (AutoFollow && Follow(CurrentRoomId, command) is >= 0 and var to) SetCurrentRoom(to);
        else Queue.Add(command);
        return true;
    }

    public void CancelMove(bool all = false)
    {
        if (all) CancelAlls++;
        else Cancels++;
        if (Queue.Count == 0) return;
        if (all) Queue.Clear();
        else Queue.RemoveAt(Queue.Count - 1);
    }

    public void ConfirmMove()
    {
        Confirms++;
        if (Queue.Count == 0) return;
        var move = Queue[0];
        Queue.RemoveAt(0);
        if (Follow(CurrentRoomId, move) is >= 0 and var to) SetCurrentRoom(to);
    }

    public IReadOnlyList<int>? FindPathRooms(int fromId, int toId) =>
        Bfs(fromId, toId) is { } p ? [fromId, .. p.Select(s => s.Room)] : null;

    public string? GetRoomProperty(int id, string key) => Properties.GetValueOrDefault((id, key));

    public void SetRoomProperty(int id, string key, string value) => Properties[(id, key)] = value;

    public event EventHandler<int>? CurrentRoomChanged;

    public void AddRoom(int id, string name, params (Direction Dir, string Cmd, int To)[] exits) =>
        Rooms[id] = new RoomInfo(id, name, name + " description", 1, "Town", 0, 0, 0, null, null,
            exits.Select(e => new ExitInfo(e.Dir, e.Cmd, e.To, false, false, false)).ToList(), new Dictionary<string, string>());

    // ------------------------------------------------------------------ optional IMapService members

    public bool UseRoomKeys { get; set; }

    /// <summary>Like the real mapper: a key (or vnum), a short name or a name; the zone (name or number) restricts the search.</summary>
    public int ResolveRoom(string reference, string? zone = null)
    {
        var s = reference.Trim();
        if (s.Length == 0) return CurrentRoomId;
        var rooms = Rooms.Values.Where(r => zone is null || r.ZoneName.Equals(zone, StringComparison.OrdinalIgnoreCase) ||
                                            r.ZoneId.ToString(System.Globalization.CultureInfo.InvariantCulture) == zone).ToList();
        if (int.TryParse(s, out var n)) return rooms.FirstOrDefault(r => (UseRoomKeys ? r.Id : r.Vnum ?? r.Id) == n)?.Id ?? -1;
        return (rooms.FirstOrDefault(r => string.Equals(r.ShortName, s, StringComparison.OrdinalIgnoreCase))
                ?? rooms.FirstOrDefault(r => string.Equals(r.Name, s, StringComparison.OrdinalIgnoreCase)))?.Id ?? -1;
    }

    public int RoomKeyOfVnum(int vnum, string? zone = null) =>
        Rooms.Values.Where(r => (r.Vnum ?? r.Id) == vnum).Select(r => r.Id).DefaultIfEmpty(-1).First();

    public string MapFilter { get; set; } = "";

    private List<int> Filtered => MapFilter.Length == 0
        ? Rooms.Keys.Order().ToList()
        : AzMud.ZScript.Functions.MapQuery.Evaluate(this, MapFilter).Order().ToList();

    public int FilteredRoomCount => Filtered.Count;

    public int FilteredRoom(int index) => Filtered is var f && index >= 1 && index <= f.Count ? f[index - 1] : -1;

    private ExitInfo? FindExit(int roomId, string direction)
    {
        var room = GetRoom(roomId);
        if (room is null) return null;
        var byCommand = room.Exits.FirstOrDefault(e => string.Equals(e.Command, direction, StringComparison.OrdinalIgnoreCase));
        if (byCommand is not null) return byCommand;
        var dir = DirectionTable.ParseMapDirection(direction);
        return dir == Direction.Other ? null : room.Exits.FirstOrDefault(e => e.Direction == dir);
    }

    private int Follow(int roomId, string direction) => FindExit(roomId, direction) is { ToRoomId: >= 0 } e ? e.ToRoomId : -1;

    private void ReplaceExits(int roomId, Func<List<ExitInfo>, List<ExitInfo>> change)
    {
        if (GetRoom(roomId) is { } room) Rooms[roomId] = room with { Exits = change(room.Exits.ToList()) };
    }

    public int GetRoomLink(int roomId, string direction) => FindExit(roomId, direction) is { } e ? e.ToRoomId < 0 ? -2 : e.ToRoomId : -1;

    public bool SetRoomLink(int roomId, string direction, int toRoomId, string? reverseDirection = null)
    {
        if (GetRoom(roomId) is null) return false;
        var dir = DirectionTable.ParseMapDirection(direction);
        var old = FindExit(roomId, direction);
        ReplaceExits(roomId, l => l.Where(e => e != old).ToList());
        if (toRoomId == -1) return true;
        var to = toRoomId == -2 ? -1 : toRoomId == -3 ? roomId : toRoomId;
        ReplaceExits(roomId, l => [.. l, new ExitInfo(dir, direction, to, false, false, false)]);
        if (to >= 0 && to != roomId && reverseDirection is not "")
        {
            var rev = reverseDirection ?? Reverse(direction);
            var oldBack = FindExit(to, rev);
            ReplaceExits(to, l => [.. l.Where(e => e != oldBack), new ExitInfo(DirectionTable.ParseMapDirection(rev), rev, roomId, false, false, false)]);
        }
        return true;
    }

    private static string Reverse(string d) => d.ToLowerInvariant() switch
    {
        "n" => "s", "s" => "n", "e" => "w", "w" => "e", "ne" => "sw", "sw" => "ne", "nw" => "se", "se" => "nw", "u" => "d", "d" => "u",
        _ => d,
    };

    public int GetRoomPortal(int roomId, string exitName) =>
        GetRoom(roomId)?.Exits.FirstOrDefault(e => e.Direction == Direction.Other && string.Equals(e.Command, exitName, StringComparison.OrdinalIgnoreCase)) is { } e
            ? e.ToRoomId < 0 ? -2 : e.ToRoomId
            : -1;

    public bool SetRoomPortal(int roomId, string exitName, int toRoomId)
    {
        if (GetRoom(roomId) is null || GetRoom(toRoomId) is null) return false;
        ReplaceExits(roomId, l => [.. l.Where(e => !string.Equals(e.Command, exitName, StringComparison.OrdinalIgnoreCase)),
            new ExitInfo(Direction.Other, exitName, toRoomId, false, false, false)]);
        return true;
    }

    public Dictionary<(int Room, string Dir), string> Doors { get; } = new();

    public string? DoorName(int roomId, string direction) => Doors.GetValueOrDefault((roomId, direction.ToLowerInvariant())) ?? "";

    public bool SetDoor(int roomId, string direction, string? name = null)
    {
        if (GetRoom(roomId) is null || direction.Length == 0) return false;
        Doors[(roomId, direction.ToLowerInvariant())] = name ?? "";
        return true;
    }

    public Dictionary<string, (int To, bool Enabled)> Portals { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int GetPortal(string name) => Portals.TryGetValue(name, out var p) ? p.To : -1;

    public bool SetPortal(string name, int toRoomId)
    {
        if (GetRoom(toRoomId) is null) return false;
        Portals[name] = (toRoomId, !Portals.TryGetValue(name, out var p) || p.Enabled);
        return true;
    }

    public bool RemovePortal(string name) => Portals.Remove(name);

    public bool? PortalEnabled(string name, bool? value = null)
    {
        if (!Portals.TryGetValue(name, out var p)) return null;
        if (value is { } v) Portals[name] = (p.To, v);
        return p.Enabled;
    }

    /// <summary>#MAKEROOM calls: (direction, name, description, from).</summary>
    public List<(string Direction, string? Name, string? Description, int From)> MadeRooms { get; } = new();

    public int MakeRoom(string direction, string? name = null, string? description = null, int fromRoomId = -1)
    {
        var from = fromRoomId >= 0 ? fromRoomId : CurrentRoomId;
        if (GetRoom(from) is null || direction.Length == 0 && Queue.Count == 0) return -1;
        if (direction.Length == 0)
        {
            direction = Queue[0];
            Queue.RemoveAt(0);
        }
        MadeRooms.Add((direction, name, description, fromRoomId));
        var parts = direction.Split('|');
        var id = Rooms.Keys.DefaultIfEmpty(0).Max() + 1;
        Rooms[id] = new RoomInfo(id, name ?? "", description ?? "", GetRoom(from)!.ZoneId, GetRoom(from)!.ZoneName, 0, 0, 0, null, null,
            [], new Dictionary<string, string>());
        SetRoomLink(from, parts[0], id, parts.Length >= 3 ? parts[2] : parts.Length == 2 ? parts[0] : null);
        if (fromRoomId < 0) SetCurrentRoom(id);
        return id;
    }

    public List<int> Merged { get; } = new();

    public int MergeRooms(int roomId)
    {
        Merged.Add(roomId);
        return 0;
    }

    public List<ZoneInfo> ZoneTable { get; } = new();

    public IReadOnlyList<ZoneInfo> Zones => ZoneTable
        .Concat(Rooms.Values.Select(r => new ZoneInfo(r.ZoneId, r.ZoneName)))
        .GroupBy(z => z.Id).Select(g => g.First()).OrderBy(z => z.Id).ToList();

    public bool RenameZone(int zoneId, string name)
    {
        if (Zones.All(z => z.Id != zoneId)) return false;
        ZoneTable.RemoveAll(z => z.Id == zoneId);
        ZoneTable.Add(new ZoneInfo(zoneId, name));
        foreach (var r in Rooms.Values.Where(r => r.ZoneId == zoneId).ToList()) Rooms[r.Id] = r with { ZoneName = name };
        return true;
    }

    public int SwitchZone(string name)
    {
        var zone = Zones.FirstOrDefault(z => string.Equals(z.Name, name, StringComparison.OrdinalIgnoreCase));
        if (zone is null)
        {
            zone = new ZoneInfo(Zones.Select(z => z.Id).DefaultIfEmpty(0).Max() + 1, name);
            ZoneTable.Add(zone);
        }
        if (GetRoom(CurrentRoomId) is { } r) Rooms[r.Id] = r with { ZoneId = zone.Id, ZoneName = zone.Name };
        return zone.Id;
    }

    public IReadOnlyList<string> PendingMoves => Queue;

    public int NextRoomId => Queue.Count > 0 ? Follow(CurrentRoomId, Queue[0]) : -1;

    public List<IReadOnlyList<string>> Requeued { get; } = new();

    public void RequeueMoves(IReadOnlyList<string> commands)
    {
        Requeued.Add(commands);
        Queue.InsertRange(0, commands);
    }

    public bool MoveCurrentRoom(string direction, bool clearQueue = false)
    {
        var to = Follow(CurrentRoomId, direction);
        if (to < 0) return false;
        if (clearQueue) Queue.Clear();
        return SetCurrentRoom(to);
    }

    public int RecallRoomId { get; set; } = -1;

    public List<IReadOnlyList<int>> Highlighted { get; } = new();

    public void HighlightPath(IReadOnlyList<int> roomIds) => Highlighted.Add(roomIds);

    public int WalkMode { get; set; }

    public List<(string Kind, string Value)> Tags { get; } = new();

    public void TagRoom(string kind, string value) => Tags.Add((kind, value));

    public List<string> IgnoredLines { get; } = new();

    public void IgnoreLine(string text) => IgnoredLines.Add(text);

    public string LookCommand { get; set; } = "look";

    public List<MapLookMode> Looks { get; } = new();

    public void ExpectLook(MapLookMode mode) => Looks.Add(mode);

    public bool? MapLocked { get; set; } = true;

    public int ParseMode { get; set; }

    public HashSet<string> Configurations { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> LoadedConfigurations { get; } = new();

    public bool LoadConfiguration(string fileName)
    {
        if (!Configurations.Contains(fileName)) return false;
        LoadedConfigurations.Add(fileName);
        return true;
    }

    public Dictionary<string, int> Locations { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void SetLocation(string name, int roomId) => Locations[name] = roomId;

    public void RemoveLocation(string name) => Locations.Remove(name);
}

/// <summary>
/// A test UI: records window text, messages and logging, and answers dialogs either immediately
/// (<see cref="AnswerImmediately"/>) or later through the pending task sources.
/// </summary>
public sealed class FakeUi : IClientUi
{
    public List<(string Window, string? Text)> WindowLines { get; } = new();
    public List<(string Text, TimeSpan Duration)> Messages { get; } = new();
    public List<(string Text, bool Select)> CommandLines { get; } = new();
    public List<string> Urls { get; } = new();
    public List<string> Commands { get; } = new();
    public List<(string Id, string Text)> StatusItems { get; } = new();
    public List<string> LogLines { get; } = new();
    public List<(string? Path, bool Append)> LogStarts { get; } = new();
    public int LogStops { get; private set; }
    public int Saves { get; private set; }
    public bool Logging { get; set; }

    /// <summary>Known UI commands (#CMD, #MENU); others are reported as unknown.</summary>
    public HashSet<string> KnownCommands { get; } = new(StringComparer.OrdinalIgnoreCase) { "Aliases", "File|Exit" };

    /// <summary>When set, dialogs complete at once with these answers; otherwise they wait for Complete*.</summary>
    public bool AnswerImmediately { get; set; }
    public string? PromptAnswer { get; set; }
    public IReadOnlyList<int>? PickAnswer { get; set; }
    public int? YesNoAnswer { get; set; }

    public List<(string Caption, string? Default, bool Password)> Prompts { get; } = new();
    public List<(string? Caption, IReadOnlyList<PickItem> Items, bool Multiple)> Picks { get; } = new();
    public List<(string Question, IReadOnlyList<DialogButton> Buttons)> Questions { get; } = new();

    private readonly Queue<TaskCompletionSource<string?>> _prompts = new();
    private readonly Queue<TaskCompletionSource<IReadOnlyList<int>?>> _picks = new();
    private readonly Queue<TaskCompletionSource<int?>> _yesNos = new();

    public int OpenDialogs => _prompts.Count + _picks.Count + _yesNos.Count;

    public void WindowText(string window, StyledLine? line) => WindowLines.Add((window, line?.Text));
    public void ShowMessage(string text, TimeSpan duration) => Messages.Add((text, duration));
    public void SetCommandLine(string text, bool select) => CommandLines.Add((text, select));
    public void OpenUrl(string url) => Urls.Add(url);

    public bool ExecuteCommand(string command)
    {
        Commands.Add(command);
        return KnownCommands.Contains(command);
    }

    public Task<string?> PromptAsync(string caption, string? defaultValue = null, bool password = false)
    {
        Prompts.Add((caption, defaultValue, password));
        if (AnswerImmediately) return Task.FromResult(PromptAnswer);
        var tcs = new TaskCompletionSource<string?>();
        _prompts.Enqueue(tcs);
        return tcs.Task;
    }

    public Task<IReadOnlyList<int>?> PickAsync(string? caption, IReadOnlyList<PickItem> items, bool multiple)
    {
        Picks.Add((caption, items, multiple));
        if (AnswerImmediately) return Task.FromResult(PickAnswer);
        var tcs = new TaskCompletionSource<IReadOnlyList<int>?>();
        _picks.Enqueue(tcs);
        return tcs.Task;
    }

    public Task<int?> YesNoAsync(string question, IReadOnlyList<DialogButton> buttons)
    {
        Questions.Add((question, buttons));
        if (AnswerImmediately) return Task.FromResult(YesNoAnswer);
        var tcs = new TaskCompletionSource<int?>();
        _yesNos.Enqueue(tcs);
        return tcs.Task;
    }

    public void CompletePrompt(string? answer) => _prompts.Dequeue().SetResult(answer);
    public void CompletePick(params int[]? answer) => _picks.Dequeue().SetResult(answer);
    public void CompleteYesNo(int? answer) => _yesNos.Dequeue().SetResult(answer);

    public void SetStatusItem(string id, string text) => StatusItems.Add((id, text));
    public bool IsLogging => Logging;

    public bool StartLog(string? path, bool append = true)
    {
        LogStarts.Add((path, append));
        Logging = true;
        return true;
    }

    public void StopLog()
    {
        LogStops++;
        Logging = false;
    }

    public void WriteLog(string text) => LogLines.Add(text);
    public void SaveSettings() => Saves++;

    // ------------------------------------------------------------------ members added for zScript

    /// <summary>Every call of the added members, as "Member arg1 arg2".</summary>
    public List<string> Calls { get; } = new();

    public List<string> OpenWindows { get; } = new();
    public HashSet<string> OtherSessions { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<(string Window, string Commands, bool Focus)> WindowCommands { get; } = new();
    public bool MultipleSessions { get; set; }
    public List<string> AllSessionCommands { get; } = new();
    public string? Clipboard { get; set; }
    public List<string> DebugLines { get; } = new();
    public List<(int Back, string Text)> ReplacedLines { get; } = new();
    public Dictionary<string, string> Preferences { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string>? Packages { get; set; }
    public string? UnlockPassword { get; set; }

    public void OpenWindow(string window, IReadOnlyDictionary<string, string> options)
    {
        OpenWindows.Add(window);
        Calls.Add($"OpenWindow {window} {string.Join("|", options.Select(o => o.Value.Length == 0 ? o.Key : o.Key + "=" + o.Value))}".TrimEnd());
    }

    public void CloseWindow(string window)
    {
        OpenWindows.Remove(window);
        Calls.Add("CloseWindow " + window);
    }

    public void ClearWindow(string window) => Calls.Add("ClearWindow " + window);
    public void RedirectOutput(string? window) => Calls.Add("RedirectOutput " + (window ?? "(main)"));
    public IReadOnlyList<string> WindowNames => OpenWindows.Concat(OtherSessions).ToList();

    public bool ExecuteInWindow(string window, string commands, bool focus)
    {
        if (!OtherSessions.Contains(window)) return false;
        WindowCommands.Add((window, commands, focus));
        return true;
    }

    public bool ExecuteInAllSessions(string commands)
    {
        if (!MultipleSessions) return false;
        AllSessionCommands.Add(commands);
        return true;
    }

    public bool OpenSession(string hostOrSession, int? port)
    {
        Calls.Add($"OpenSession {hostOrSession} {port}".TrimEnd());
        return true;
    }

    public void RenameWindow(string name) => Calls.Add("RenameWindow " + name);
    public void FocusWindow(string? window) => Calls.Add("FocusWindow " + (window ?? "(main)"));

    public int? AutoHide(string window, int? newState)
    {
        Calls.Add($"AutoHide {window} {newState}".TrimEnd());
        return null;
    }

    public async Task LockAsync(string password)
    {
        Calls.Add("Lock " + password);
        UnlockPassword = password;
        await Task.CompletedTask;
    }

    public bool EditSetting(AzMud.Core.Model.SettingItem item)
    {
        Calls.Add("EditSetting " + item.Name);
        return true;
    }

    public void SetFrozen(bool frozen) => Calls.Add("SetFrozen " + frozen);
    public void SetWordWrap(bool enabled, int column) => Calls.Add($"SetWordWrap {enabled} {column}");
    public void ShowImage(string? path) => Calls.Add("ShowImage " + (path is null ? "(close)" : Path.GetFileName(path)));
    public void ShowPicture(string path) => Calls.Add("ShowPicture " + (string.IsNullOrEmpty(path) ? "(close)" : Path.GetFileName(path)));
    public void InsertPicture(string source) => Calls.Add("InsertPicture " + source);
    public void PkuFullme(string filename) => Calls.Add("PkuFullme " + filename);
    public void SetIconState(int state) => Calls.Add("SetIconState " + state);
    public string? ClipboardText { get => Clipboard; set => Clipboard = value; }

    public bool LaunchProgram(string commandLine)
    {
        Calls.Add("LaunchProgram " + commandLine);
        return true;
    }

    public bool ShowHelp(string? topic) => false;

    public void SetSystemStyle(int style, IReadOnlyDictionary<string, string> definition) =>
        Calls.Add($"SetSystemStyle {style} {string.Join(",", definition.Select(d => d.Key + ":" + d.Value))}");

    public List<StyledLine> Replacements { get; } = new();
    public void ReplaceLine(int linesBack, StyledLine line)
    {
        ReplacedLines.Add((linesBack, line.Text));
        Replacements.Add(line);
    }
    public void RemoveLines(int count) => Calls.Add("RemoveLines " + count);
    public void RemoveLine(int linesBack) => Calls.Add("RemoveLine " + linesBack);

    /// <summary>Another session window has the focus: #ECHO goes to <see cref="FocusedWindowLines"/>.</summary>
    public bool OtherWindowFocused { get; set; }
    public List<string> FocusedWindowLines { get; } = new();

    public bool EchoToFocusedWindow(StyledLine line)
    {
        if (!OtherWindowFocused) return false;
        FocusedWindowLines.Add(line.Text);
        return true;
    }

    public string? Preference(string id, string? newValue)
    {
        var previous = Preferences.GetValueOrDefault(id);
        if (newValue is not null) Preferences[id] = newValue;
        return previous;
    }

    public bool LoadPackage(string path)
    {
        Calls.Add("LoadPackage " + Path.GetFileName(path));
        return true;
    }

    public bool UnloadPackage(string name)
    {
        Calls.Add("UnloadPackage " + name);
        return true;
    }

    public IReadOnlyList<string>? GetPackages(string? window) => Packages;

    public bool SetPackages(string? window, IReadOnlyList<string> packages)
    {
        Packages = packages.ToList();
        return true;
    }

    public void ShowDebugger(bool? show) => Calls.Add("ShowDebugger " + (show?.ToString() ?? "toggle"));
    public void DebugMessage(string text) => DebugLines.Add(text);

    public string? ActiveWindow { get; set; }
    public int SessionNumber { get; set; } = 1;
    public string SelectedText { get; set; } = "";
    public string ClickedLine { get; set; } = "";
    public string ClickedWord { get; set; } = "";
    public int ClickedColumn { get; set; }
    public string MenuCaption { get; set; } = "";
}

/// <summary>A stand-in for another script engine (e.g. Lua) that returns canned results from <see cref="Run"/>.</summary>
public sealed class FakeEngine(ScriptLanguage language) : IScriptEngine
{
    public ScriptLanguage Language { get; } = language;
    public List<(string Code, ScriptContext Context)> Runs { get; } = new();
    public Func<string, ScriptContext, object?> Result { get; set; } = (_, _) => null;

    public void Initialize(IClientHost host) { }
    public void Execute(string code, ScriptContext context) => Runs.Add((code, context));
    public string Evaluate(string expression, ScriptContext context) => "";

    public object? Run(string code, ScriptContext context)
    {
        Runs.Add((code, context));
        return Result(code, context);
    }
}
