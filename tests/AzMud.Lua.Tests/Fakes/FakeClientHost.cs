using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;

namespace AzMud.Lua.Tests.Fakes;

/// <summary>An <see cref="IClientHost"/> that records everything and runs scheduled work only when told to.</summary>
public sealed class FakeClientHost : IClientHost
{
    private readonly Dictionary<ScriptLanguage, IScriptEngine> _engines = new();

    public Profile Profile { get; } = new() { Name = "TestSession", Host = "mud.example.org", Port = 4000, Character = "Bob" };
    public bool IsConnected { get; set; } = true;

    public List<string> Sent { get; } = new();
    public List<string> SentRaw { get; } = new();
    public List<string> Echoes { get; } = new();
    public List<StyledLine> EchoLines { get; } = new();
    public List<string> Said { get; } = new();
    public List<string> Shown { get; } = new();
    public List<string> MxpShown { get; } = new();
    public List<string> Inputs { get; } = new();
    public List<(string Code, ScriptLanguage Language, ScriptContext Context)> ScriptsRun { get; } = new();
    public List<(string Name, string[] Args)> Events { get; } = new();
    public List<(string Package, string? Json)> GmcpSent { get; } = new();
    public Dictionary<string, string> Gmcp { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<SettingItem?> SettingsChanged { get; } = new();
    public List<string> Statuses { get; } = new();
    public List<string?> Sounds { get; } = new();
    public List<string> Errors { get; } = new();
    public List<(string Host, int Port)> Connects { get; } = new();
    public int Disconnects { get; private set; }
    public int Clears { get; private set; }

    public ManualScheduler Scheduler { get; } = new();
    public IMapService? Map { get; set; }
    public ITriggerControl? TriggerControl { get; set; }
    public IAlarmControl? AlarmControl { get; set; }

    /// <summary>Optional hook for ExecuteInput (defaults to recording and sending the text).</summary>
    public Action<string, ScriptContext?>? OnExecuteInput { get; set; }

    public IReadOnlyDictionary<string, string> GmcpData => Gmcp;

    public List<string> Supports { get; } = ["Char 1", "Room 1"];

    public IReadOnlyList<string> GmcpSupports => Supports;

    public void RegisterEngine(IScriptEngine engine)
    {
        _engines[engine.Language] = engine;
        engine.Initialize(this);
    }

    public void Send(string text) => Sent.Add(text);
    public void SendRaw(string text) => SentRaw.Add(text);
    public void Echo(string text) => Echoes.Add(text);

    public void Echo(StyledLine line)
    {
        EchoLines.Add(line);
        Echoes.Add(line.Text);
    }

    public void Say(StyledLine line, LineContext? trigger = null)
    {
        Said.Add(line.Text);
        if (trigger is not null) trigger.InsertAfter.Add(line);
    }

    public void Show(string text) => Shown.Add(text);
    public void ShowMxp(string text) => MxpShown.Add(text);

    public void ExecuteInput(string input, ScriptContext? context = null)
    {
        Inputs.Add(input);
        OnExecuteInput?.Invoke(input, context);
    }

    public void RunScript(string code, ScriptLanguage language, ScriptContext context)
    {
        ScriptsRun.Add((code, language, context));
        if (_engines.TryGetValue(language, out var engine)) engine.Execute(code, context);
    }

    public IScriptEngine? GetEngine(ScriptLanguage language) => _engines.GetValueOrDefault(language);

    /// <summary>Like ClientSession: runs matching enabled event settings with %0 = all args joined and $params bound.</summary>
    public void RaiseEvent(string name, params string[] args)
    {
        Events.Add((name, args));
        var handlers = Profile.Active<EventSetting>()
            .Where(h => string.Equals(h.EventName, name, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var handler in handlers)
        {
            var all = new List<string> { string.Join(' ', args) };
            all.AddRange(args);
            var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < handler.Parameters.Count; i++)
                named[handler.Parameters[i].TrimStart('$')] = i < args.Length ? args[i] : "";
            RunScript(handler.Script, handler.Language, new ScriptContext { Args = all, Named = named, Source = handler });
        }
    }

    /// <summary>Simulates a GMCP message: stores it and raises onGMCP / gmcp.Package like ClientSession.</summary>
    public void ReceiveGmcp(string package, string json)
    {
        Gmcp[package] = json;
        RaiseEvent("onGMCP", package, json);
        RaiseEvent("gmcp." + package, package, json);
    }

    public void SendGmcp(string package, string? json = null) => GmcpSent.Add((package, json));
    public void Connect(string host, int port) => Connects.Add((host, port));
    public void Disconnect() => Disconnects++;
    public IDisposable Schedule(TimeSpan delay, Action action) => Scheduler.Schedule(delay, action);
    /// <summary>Like ClientSession: records the change, then tells every engine so it can drop caches.</summary>
    public void NotifySettingsChanged(SettingItem? item = null)
    {
        SettingsChanged.Add(item);
        foreach (var engine in _engines.Values.ToList()) engine.SettingsChanged(item);
    }
    public void SetStatus(string text) => Statuses.Add(text);
    public void PlaySound(string? path) => Sounds.Add(path);
    public void Error(string message) => Errors.Add(message);
    public void ClearScreen() => Clears++;
}

/// <summary>A deterministic scheduler with a virtual clock.</summary>
public sealed class ManualScheduler
{
    private readonly List<Entry> _entries = new();
    private long _seq;

    public TimeSpan Now { get; private set; }

    public int PendingCount => _entries.Count(e => !e.Cancelled);

    public IDisposable Schedule(TimeSpan delay, Action action)
    {
        var entry = new Entry(Now + (delay < TimeSpan.Zero ? TimeSpan.Zero : delay), _seq++, action);
        _entries.Add(entry);
        return entry;
    }

    /// <summary>Advances the clock, running every action that falls due, in order (including ones scheduled meanwhile).</summary>
    public void Advance(TimeSpan by)
    {
        var target = Now + by;
        while (true)
        {
            var next = _entries.Where(e => !e.Cancelled && e.Due <= target).OrderBy(e => e.Due).ThenBy(e => e.Seq).FirstOrDefault();
            if (next is null) break;
            _entries.Remove(next);
            Now = next.Due;
            next.Action();
        }
        _entries.RemoveAll(e => e.Cancelled);
        Now = target;
    }

    public void Advance(double seconds) => Advance(TimeSpan.FromSeconds(seconds));

    public void RunDue() => Advance(TimeSpan.Zero);

    private sealed class Entry(TimeSpan due, long seq, Action action) : IDisposable
    {
        public TimeSpan Due { get; } = due;
        public long Seq { get; } = seq;
        public Action Action { get; } = action;
        public bool Cancelled { get; private set; }
        public void Dispose() => Cancelled = true;
    }
}
