using System.Text.RegularExpressions;
using AMud.Core.Mapping;
using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.Core.Text;
using AMud.ZScript;
using AMud.ZScript.Runtime;

namespace AMud.ZScript.Tests;

/// <summary>
/// A test host: records everything scripts do, runs event handlers and triggers through the engine, and has a
/// manual scheduler (<see cref="Advance"/>) so that #WAIT and alarms can be tested deterministically. Like the real
/// host (AMud.Client) it compiles patterns with <see cref="IPatternCompiler.CompilePattern"/>, assigns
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

    public TimeSpan Now { get; private set; }

    public List<string> Sent { get; } = new();
    public List<string> SentRaw { get; } = new();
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

    public IClientUi? Ui => FakeUi;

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
            if (ctx.Gagged) continue;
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

    public void Error(string message) => Errors.Add(message);

    public void ClearScreen() => Clears++;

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
            var m = compiled.Regex.Match(ctx.Line.Text);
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

    /// <summary>Breadth-first search over exits.</summary>
    public IReadOnlyList<string>? FindPath(int fromId, int toId)
    {
        var prev = new Dictionary<int, (int From, string Cmd)>();
        var queue = new Queue<int>([fromId]);
        var seen = new HashSet<int> { fromId };
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (id == toId)
            {
                var path = new List<string>();
                for (var at = toId; at != fromId; at = prev[at].From) path.Insert(0, prev[at].Cmd);
                return path;
            }
            foreach (var e in Rooms.GetValueOrDefault(id)?.Exits ?? [])
                if (seen.Add(e.ToRoomId))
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
        if (isMove) Moves.Add(command);
        return isMove;
    }

    public void CancelMove(bool all = false)
    {
        if (all) CancelAlls++;
        else Cancels++;
    }

    public void ConfirmMove() => Confirms++;

    public IReadOnlyList<int>? FindPathRooms(int fromId, int toId) => null;

    public string? GetRoomProperty(int id, string key) => Properties.GetValueOrDefault((id, key));

    public void SetRoomProperty(int id, string key, string value) => Properties[(id, key)] = value;

    public event EventHandler<int>? CurrentRoomChanged;

    public void AddRoom(int id, string name, params (Direction Dir, string Cmd, int To)[] exits) =>
        Rooms[id] = new RoomInfo(id, name, name + " description", 1, "Town", 0, 0, 0, null, null,
            exits.Select(e => new ExitInfo(e.Dir, e.Cmd, e.To, false, false, false)).ToList(), new Dictionary<string, string>());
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
