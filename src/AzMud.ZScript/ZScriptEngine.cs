using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using AzMud.ZScript.Functions;
using AzMud.ZScript.Patterns;
using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript;

/// <summary>Options for <see cref="ZScriptEngine"/>.</summary>
public sealed class ZScriptOptions
{
    /// <summary>Clock used by <c>%time</c>, <c>%secs</c> and friends (tests substitute a fake).</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Random source for <c>%random</c>, <c>%dice</c>... (tests pass a seeded one).</summary>
    public Random Random { get; init; } = Random.Shared;

    /// <summary>
    /// Accept zMUD's single <c>&amp;</c>/<c>|</c> as AND/OR in expressions (cMUD does not) for every profile. A profile
    /// turns it on for itself with its <c>zMUDCompat</c> preference (<see cref="ZScriptEngine.ZMudCompatOption"/>,
    /// <c>%pref(zMUDCompat, 1)</c>); off by default, which is cMUD's behaviour.
    /// </summary>
    public bool ZMudLogicalOperators { get; init; }

    /// <summary>The cMUD version reported by <c>%version</c> (3.34 → 334).</summary>
    public int CompatibleVersion { get; init; } = 334;

    /// <summary>Report syntax errors of scripts through <see cref="IClientHost.Error"/> the first time they run.</summary>
    public bool ReportSyntaxErrors { get; init; } = true;

    /// <summary>
    /// How long a script may run before it yields to the host's thread (<see cref="IClientHost.Schedule"/> with no
    /// delay), so that a long loop keeps the user interface responsive and ESC (<see cref="ZScriptEngine.Abort"/>) can
    /// interrupt it. Function bodies and %exec never yield (their callers need the result at once).
    /// </summary>
    public TimeSpan YieldInterval { get; init; } = TimeSpan.FromMilliseconds(50);

    /// <summary>Maximum iterations of a #WHILE/#UNTIL loop before it is aborted (cMUD would hang).</summary>
    public int MaxLoopIterations { get; init; } = 1_000_000;

    /// <summary>Directory that #FILE, #READ and #SEND files are confined to (cMUD's data directory).</summary>
    public string DataDirectory { get; init; } = Environment.CurrentDirectory;

    /// <summary>
    /// The file that keeps <c>%setglobal</c> values between runs (cMUD's <c>[User]</c> section of CMUD.INI), shared by
    /// every engine of the application. Null keeps them in memory for the application's lifetime.
    /// </summary>
    public string? GlobalsFile { get; init; }

    /// <summary>
    /// The HTTP handler used by <c>%url</c> objects (null = a new <see cref="SocketsHttpHandler"/> per request). Tests
    /// pass a fake so that no request reaches the network. The engine does not dispose it.
    /// </summary>
    public HttpMessageHandler? HttpHandler { get; init; }

    /// <summary>Timeout of a <c>%url</c> request (they are synchronous, as in cMUD).</summary>
    public TimeSpan HttpTimeout { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>
/// The zScript (cMUD dialect) engine: script execution (<see cref="IScriptEngine"/>), command-line processing
/// (<see cref="ICommandProcessor"/>: aliases, #commands, speedwalks, variable expansion) and trigger pattern
/// compilation (<see cref="IPatternCompiler"/>). Also the public API used by other engines (Lua's <c>zs</c> object):
/// see <c>src/AzMud.ZScript/README.md</c>.
/// </summary>
/// <remarks>All members must be called on the host's script thread.</remarks>
public sealed partial class ZScriptEngine : IScriptEngine, ICommandProcessor, IPatternCompiler
{
    private readonly Dictionary<(string Text, SyntaxChars Chars), ParsedScript> _scripts = new();
    private readonly ConditionalWeakTable<ParsedScript, object> _reported = new();
    private readonly HashSet<string> _warned = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<Task> _pending = new();
    private readonly long _startTimestamp;
    private static readonly TimeSpan IndexLifetime = TimeSpan.FromSeconds(1);
    private Dictionary<string, Alias>? _aliasIndex;
    private Profile? _aliasProfile;
    private long _aliasIndexBuilt;
    private Dictionary<string, FunctionSetting>? _functionIndex;
    private Profile? _functionProfile;
    private long _functionIndexBuilt;
    private DirectionTable? _directions;
    private Profile? _directionsProfile;
    private long _directionsBuilt;
    private string? _directionsSignature;
    private long _abortGeneration;
    private CancellationTokenSource _abortSource = new();

    /// <summary>Creates an engine. Call <see cref="Initialize"/> (the host does) before running scripts.</summary>
    public ZScriptEngine(ZScriptOptions? options = null)
    {
        Options = options ?? new ZScriptOptions();
        _startTimestamp = Options.Time.GetTimestamp();
        Variables = new VariableStore(this);
        Evaluator = new Evaluator(this);
        Interpreter = new Interpreter(this);
        Patterns = new PatternService(this);
        Speedwalk = new Speedwalker(this);
        Predefined = new PredefinedVariables(this);
        Files = new ScriptFiles(this);
        Ticks = new TickTimer(this);
        ThreadStopHandlers.Waiting += OnThreadWaiting;
        ThreadStopHandlers.Released += OnThreadReleased;
    }

    /// <summary>The command-line history (#HISTORY, #H-/#H+, <c>!!</c>, <c>!3</c>, <c>!text</c>).</summary>
    public InputHistory History { get; } = new();

    /// <summary>The history character (<c>!</c>; #DEFAULT position 4). Only used on the command line.</summary>
    /// <summary>
    /// cMUD's Smart command line (<c>SmartCom</c>, on by default): "the command line will perform additional checks to
    /// determine if a script is being entered, or if the line should be sent to the MUD verbatim. If disabled, then the
    /// command line is always parsed as if it were a CMUD script." The checks (cMUD 3's change log, the help says no more):
    /// a line that does not compile, whose first word is neither a #command nor an alias, is sent to the MUD as typed
    /// instead of reporting the error ("say {oops" says "{oops"); and <c>name:</c> only sends to a window when a window of
    /// that name is open ("tell bob:)" goes to the MUD). Off: the error is reported and <c>name:</c> always names a window.
    /// Spaces, quotes and <c>&amp;xxx</c> in MUD text are kept either way.
    /// </summary>
    public bool SmartCommandLine { get; set; } = true;

    /// <summary>
    /// cMUD's <c>SendDelay</c> ("Delay between sending lines"): milliseconds between the steps of a speedwalk
    /// (<c>.3n2e</c>, <c>.path</c>). 0 (cMUD's default) sends them all at once; otherwise the script waits for the walk.
    /// </summary>
    public int SendDelay { get; set; }

    public char HistoryChar { get; set; } = '!';

    /// <summary>The window focus character (<c>:</c> in <c>name:command</c>; #DEFAULT position 7).</summary>
    public char FocusChar { get; set; } = ':';

    /// <summary>The map direction character (<c>&gt;</c> in <c>&gt;enter</c>; #DEFAULT position 9).</summary>
    public char MapDirChar { get; set; } = '>';

    /// <summary>
    /// The class character of the command line (<c>/</c> in <c>@Class/name</c>; #DEFAULT position 11, <c>%pref(iClassChar)</c>).
    /// Stored scripts always use <c>/</c>.
    /// </summary>
    public char ClassChar { get; set; } = '/';

    /// <summary>The database character (<c>&amp;</c> in <c>&amp;field</c>; #DEFAULT position 10, <c>%char("&amp;")</c>).</summary>
    public char DbChar { get; set; } = '&';

    internal ClientState State { get; } = new();

    /// <summary>
    /// Sets the tick timer (the host's saved <c>TickTime</c>, <c>TickMargin</c>, <c>TickMess</c> and <c>TickCommand</c>
    /// preferences). A running timer keeps running with the new interval. An empty command means none.
    /// </summary>
    public void ConfigureTicks(TimeSpan interval, TimeSpan margin, bool showMessage, string? warningCommand)
    {
        if (interval >= TimeSpan.FromSeconds(1))
        {
            if (Ticks.Running) Ticks.SetInterval(interval);
            else Ticks.Interval = interval;
        }
        if (margin >= TimeSpan.FromSeconds(1)) Ticks.Margin = margin;
        Ticks.ShowMessage = showMessage;
        Ticks.WarningCommand = string.IsNullOrEmpty(warningCommand) ? null : warningCommand;
    }

    /// <summary>The tick timer is counting down (#TON, #TSET; the host's "Show tick timer" status item).</summary>
    public bool TickTimerRunning => Ticks.Running;

    /// <summary>Seconds until the next tick (<c>%tick</c>; 0 when the timer is off).</summary>
    public int TickSecondsLeft => Ticks.SecondsLeft;

    /// <summary>The word-wrap state <c>%pref(WordWrap)</c> and <c>#WRAP</c> start from (the host applies its saved preference).</summary>
    public void SetWordWrapState(bool wordWrap, int column)
    {
        State.WordWrap = wordWrap;
        State.WrapColumn = Math.Max(0, column);
    }

    public ScriptLanguage Language => ScriptLanguage.ZScript;

    public ZScriptOptions Options { get; }

    /// <summary>The host, once <see cref="Initialize"/> has been called.</summary>
    public IClientHost? Host { get; private set; }

    /// <summary>The host's profile (an empty profile before initialization).</summary>
    public Profile Profile => Host?.Profile ?? _detachedProfile;

    private readonly Profile _detachedProfile = new();

    internal VariableStore Variables { get; }
    internal Evaluator Evaluator { get; }
    internal Interpreter Interpreter { get; }
    internal PatternService Patterns { get; }
    internal Speedwalker Speedwalk { get; }
    internal PredefinedVariables Predefined { get; }
    internal ScriptFiles Files { get; }
    internal TickTimer Ticks { get; }

    /// <summary>
    /// Speedwalk directions: the profile's enabled <see cref="DirectionSetting"/>s (#DIR), or the stock English
    /// directions when the profile has none.
    /// </summary>
    public DirectionTable Directions
    {
        get
        {
            if (_directions is null || !ReferenceEquals(_directionsProfile, Profile) ||
                System.Diagnostics.Stopwatch.GetElapsedTime(_directionsBuilt) > IndexLifetime)
            {
                var table = DirectionTable.For(Profile);
                var signature = string.Join('\u0001', table.All.Select(d => $"{d.Char}{d.Reverse}:{string.Join('|', d.Commands)}"));
                if (_directionsSignature is not null && signature != _directionsSignature) Patterns.OnDirectionsChanged();
                _directionsSignature = signature;
                _directions = table;
                _directionsProfile = Profile;
                _directionsBuilt = System.Diagnostics.Stopwatch.GetTimestamp();
            }
            return _directions;
        }
    }

    /// <summary>The default class for new settings (<c>#CLASS name</c>); null = the root.</summary>
    public ClassFolder? DefaultClass { get; internal set; }

    /// <summary>
    /// False after <c>#VERBATIM 0</c>, <c>%pref(DoParse, 0)</c> or the host's parse toggle (cMUD's Ctrl-R): command-line
    /// input is sent without parsing. <see cref="ParsingChanged"/> reports every change.
    /// </summary>
    public bool ParsingEnabled
    {
        get => _parsingEnabled;
        set
        {
            if (_parsingEnabled == value) return;
            _parsingEnabled = value;
            ParsingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool _parsingEnabled = true;

    /// <summary>The location marker <c>#TRACK</c> made the tracked one (it is the mapper's current room), or null.</summary>
    public string? TrackedLocation => Runtime.MapperState.For(this).TrackedLocation;

    /// <summary>Raised when <see cref="ParsingEnabled"/> changes (the host's parse indicator follows it).</summary>
    public event EventHandler? ParsingChanged;

    /// <summary>Number of scripts currently suspended in a wait (#WAIT, #WAITFOR...).</summary>
    public int PendingScripts => _pending.Count;

    /// <summary>Raised whenever a warning or error is reported (in addition to <see cref="IClientHost.Error"/>).</summary>
    public event Action<string>? Diagnostic;

    // Engine state used by commands and functions.
    internal readonly List<string> LastCommands = new();
    internal readonly List<string> LastInputs = new();
    internal readonly List<string> LastLines = new();
    internal readonly Dictionary<string, ColorSpec> Styles = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string, bool> Signals = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string, List<Action>> SignalWaiters = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<int, ScriptThread> Threads = new();
    internal readonly Stack<SyntaxChars> SyntaxStack = new();
    internal readonly Stack<(char History, char Focus, char MapDir, char Class, char Db)> ExtraCharStack = new();
    internal readonly Dictionary<string, Action<ScriptContext>> Waiters = new(StringComparer.OrdinalIgnoreCase);
    internal readonly ThreadStopTable ThreadStopHandlers = new();
    internal List<string>? RecordedCommands;
    internal int RoomMode;
    internal Trigger? LastTrigger;
    internal SettingItem? LastSuspended;
    internal DateTimeOffset? ConnectedSince;

    /// <summary>Raised when a script thread ends.</summary>
    internal event Action<ScriptThread>? ThreadFinished;

    internal void OnThreadFinished(ScriptThread thread) => ThreadFinished?.Invoke(thread);

    /// <summary>Raised when a thread is suspended (#SUSPEND) or starts waiting (#WAIT, #WAITFOR...): #WAITTHREAD id suspend.</summary>
    internal event Action<ScriptThread>? ThreadSuspended;

    internal void OnThreadSuspended(ScriptThread thread) => ThreadSuspended?.Invoke(thread);

    /// <summary>True while a thread is suspended (#SUSPEND) or waiting.</summary>
    internal bool IsThreadSuspended(ScriptThread thread) => thread.Suspended || ThreadStopHandlers.Contains(thread.Id);

    /// <summary>Finds a running thread by numeric id or name.</summary>
    internal ScriptThread? FindThread(string id)
    {
        if (id.Length == 0) return null;
        if (int.TryParse(id, out var n) && Threads.TryGetValue(n, out var byId)) return byId;
        return Threads.Values.FirstOrDefault(t => string.Equals(t.Name, id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Stops a thread: its pending wait ends and the rest of its script is abandoned.</summary>
    internal bool StopThread(string id)
    {
        if (FindThread(id) is not { } thread) return false;
        thread.Stopped = true;
        if (Trace is not null) RaiseTrace(ScriptTraceKind.ThreadEnd, $"{DescribeThread(thread)} stopped", null);
        if (ThreadStopHandlers.TryGetValue(thread.Id, out var stop)) stop();
        return true;
    }

    // ================================================================== IScriptEngine

    public void Initialize(IClientHost host)
    {
        Host = host;
        InvalidateCaches();
    }

    /// <summary>Drops cached lookups of aliases, functions, variables, directions and patterns (call after bulk changes).</summary>
    public void InvalidateCaches() => InvalidateFor(null);

    /// <summary>
    /// The host tells the engine that a setting changed (<see cref="IScriptEngine.SettingsChanged"/>): the lookups
    /// that depend on it are dropped. Never calls the host back.
    /// </summary>
    public void SettingsChanged(SettingItem? item) => InvalidateFor(item);

    private void InvalidateFor(SettingItem? item)
    {
        if (item is not Variable) _statusItemsProfile = null; // a status item may have been added or removed
        switch (item)
        {
            case Alias:
                _aliasIndex = null;
                break;
            case FunctionSetting:
                _functionIndex = null;
                break;
            case Variable v:
                Variables.OnVariableChanged(v);
                Patterns.OnVariableChanged(VariableStore.BaseName(v.Name));
                ScheduleStatusRefresh();
                break;
            case StatusBarItem:
                ScheduleStatusRefresh();
                break;
            case DirectionSetting:
                _directions = null;
                Patterns.OnDirectionsChanged();
                break;
            case null or ClassFolder:
                _aliasIndex = null;
                _functionIndex = null;
                _directions = null;
                Variables.Invalidate();
                Patterns.OnVariablesChanged();
                Patterns.OnDirectionsChanged();
                ScheduleStatusRefresh();
                break;
        }
    }

    public void Execute(string code, ScriptContext context)
    {
        _ = ExecuteAsync(code, context);
    }

    /// <summary>Runs a script; the task completes when the script ends, including any time spent in #WAIT.</summary>
    public Task ExecuteAsync(string code, ScriptContext context)
    {
        if (string.IsNullOrWhiteSpace(code)) return Task.CompletedTask;
        var script = GetScript(code);
        var root = Runnable(script, context.Source);
        var frame = RootFrame(context);
        if (context.Line is { } line) RememberLine(line.Line.Text);
        return Track(RunRootAsync(root, frame));
    }

    public string Evaluate(string expression, ScriptContext context) => EvaluateExpression(expression, context).AsString();

    /// <summary>
    /// Runs a script body as a function (<see cref="IScriptEngine.Run"/>) and returns its <c>#RETURN</c>/<c>#RESULT</c>
    /// value as a .NET value: a <see cref="string"/>, <see cref="long"/> or <see cref="double"/>, or null when there is no
    /// result or the script is still waiting (#WAIT).
    /// </summary>
    public object? Run(string code, ScriptContext context)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var script = GetScript(code);
        var root = Runnable(script, context.Source);
        var frame = new ExecutionFrame(context, null) { IsFunction = true, AbortGeneration = AbortGeneration };
        try
        {
            var run = Interpreter.RunBlockAsync(root, frame);
            if (!run.IsCompleted)
            {
                Track(run.AsTask());
                return null;
            }
            run.GetAwaiter().GetResult();
        }
        catch (ZScriptRuntimeException ex)
        {
            ReportError(Describe(ex.Setting ?? frame.Source) + ex.Message);
            return null;
        }
        return ToClrValue(frame.Result);
    }

    /// <summary>Converts a value to .NET: integers to <see cref="long"/>, floats to <see cref="double"/>, lists and records to their text, null to null.</summary>
    public static object? ToClrValue(ZValue? value) => value switch
    {
        null => null,
        { Kind: ZValueKind.Null } => null,
        { Kind: ZValueKind.Integer } v => v.AsInteger(),
        { Kind: ZValueKind.Float } v => v.AsDouble(),
        { } v => v.AsString(),
    };

    /// <summary>Converts a .NET value (e.g. the result of a Lua function) to a zScript value.</summary>
    public static ZValue FromClrValue(object? value) => value switch
    {
        null => ZValue.Null,
        ZValue z => z,
        string s => s,
        long l => l,
        int i => i,
        short i => (long)i,
        byte i => (long)i,
        double d => d,
        float f => (double)f,
        decimal m => (double)m,
        bool b => b,
        IEnumerable<object?> items => ZValue.FromList(new ZList(items.Select(FromClrValue))),
        _ => ZValue.FromString(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)),
    };

    /// <summary>
    /// Stops every running and waiting script: threads, #WAIT, #WAITFOR, #WAITSIGNAL, dialogs and loops (the user
    /// pressed ESC). Safe to call from any thread; scripts started afterwards run normally.
    /// </summary>
    public void Abort()
    {
        Interlocked.Increment(ref _abortGeneration);
        var old = Interlocked.Exchange(ref _abortSource, new CancellationTokenSource());
        old.Cancel();
    }

    /// <summary>Incremented by <see cref="Abort"/>; frames started before the current value stop.</summary>
    internal long AbortGeneration => Interlocked.Read(ref _abortGeneration);

    /// <summary>Cancelled by the next <see cref="Abort"/>; waits register on it.</summary>
    internal CancellationToken AbortToken => Volatile.Read(ref _abortSource).Token;

    /// <summary>A frame for a new top-level script.</summary>
    internal ExecutionFrame RootFrame(ScriptContext context, SettingItem? source = null) =>
        new(context, null, source) { AbortGeneration = AbortGeneration };

    /// <summary>
    /// Waits for a dialog task (or an abort). Returns (false, null) when the script was aborted; a faulted or
    /// cancelled dialog counts as cancelled by the user (null result).
    /// </summary>
    internal async Task<(bool Answered, T? Result)> WaitForDialogAsync<T>(Task<T> task)
    {
        if (!task.IsCompleted)
        {
            var aborted = new TaskCompletionSource();
            using (AbortToken.Register(() => aborted.TrySetResult()))
                await Task.WhenAny(task, aborted.Task);
            if (!task.IsCompleted) return (false, default);
        }
        return (true, task.IsCompletedSuccessfully ? task.Result : default);
    }

    // ================================================================== ICommandProcessor

    public void ProcessInput(string input, ScriptContext? context = null) => _ = ProcessInputAsync(input, context);

    /// <summary>Processes command-line input; the task completes when all resulting scripts end.</summary>
    public Task ProcessInputAsync(string input, ScriptContext? context = null)
    {
        var host = Host ?? throw new InvalidOperationException("The engine is not initialized.");
        var chars = CommandLineChars(); // the profile's characters, less the ones switched off (ComCharEn...)
        if (input.Length > 0 && input[0] == chars.Direct)
        {
            SendCommand(input[1..], null);
            return Task.CompletedTask;
        }
        if (input.Trim().Length == 0 || !ParsingEnabled)
        {
            host.Send(input);
            return Task.CompletedTask;
        }
        // History: !! (last command), !3 (third entry), !text (last command starting with text).
        if (input.Length > 1 && input[0] == HistoryChar && !char.IsWhiteSpace(input[1]) && SpecialCharEnabled("HistCharEn"))
        {
            if (History.Resolve(input[1..]) is not { } recalled)
            {
                ReportError($"No command in the history matches \"{input}\"");
                return Task.CompletedTask;
            }
            input = recalled;
        }
        History.Add(input);
        Push(LastInputs, input);
        string? window = null;
        if (SpecialCharEnabled("FocusCharEn") && TryFocusPrefix(ref input, out var focusWindow, out var focus))
        {
            if (focusWindow is null) Host?.Ui?.FocusWindow(null);
            else if (Host?.Ui?.ExecuteInWindow(focusWindow, input, focus) == true) return Task.CompletedTask;
            else window = focusWindow;
            if (input.Trim().Length == 0) return Task.CompletedTask;
        }
        // >enter>e: non-standard directions for the mapper.
        if (input.Length > 1 && input[0] == MapDirChar && char.IsLetter(input[1]) && SpecialCharEnabled("MapDirCharEn"))
        {
            foreach (var dir in input.Split(MapDirChar, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                Speedwalk.Recording?.Add(dir);
                SendCommand(dir, null);
            }
            return Task.CompletedTask;
        }
        var script = GetScript(input, chars);
        // The smart command line: a line that does not compile and is not a script (no #command or alias first) is MUD text.
        if (script.HasErrors && SmartCommandLine && !StartsWithCommandOrAlias(input, chars))
        {
            SendCommand(input, null);
            return Task.CompletedTask;
        }
        var root = Runnable(script, null);
        var frame = RootFrame(context ?? new ScriptContext());
        frame.OutputWindow = window;
        frame.Label = "command line";
        return Track(RunRootAsync(root, frame));
    }

    /// <summary>True when the line's first word is a #command or an alias (the smart command line then reports a syntax error).</summary>
    private bool StartsWithCommandOrAlias(string input, SyntaxChars chars)
    {
        var line = input.TrimStart();
        if (line.Length == 0) return false;
        if (line[0] == chars.Command) return true;
        var end = 0;
        while (end < line.Length && !char.IsWhiteSpace(line[end]) && line[end] != chars.Separator) end++;
        return end > 0 && FindAlias(line[..end]) is not null;
    }

    /// <summary>
    /// The multiplaying focus prefix (cMUD §14): <c>name:command</c> (with focus), <c>:name:command</c> (without) and
    /// <c>::command</c> (back to this window, <paramref name="window"/> null). A name is only recognised when a window of
    /// that name is open, so ordinary text such as <c>say hi:there</c> is left alone. The prefix is removed from
    /// <paramref name="input"/>. A prefix naming this window itself is removed and runs the command here.
    /// </summary>
    private bool TryFocusPrefix(ref string input, out string? window, out bool focus)
    {
        window = null;
        focus = true;
        var fc = FocusChar;
        if (input.Length >= 2 && input[0] == fc && input[1] == fc)
        {
            input = input[2..];
            return true;
        }
        var start = 0;
        if (input.Length > 0 && input[0] == fc)
        {
            focus = false;
            start = 1;
        }
        var end = start;
        while (end < input.Length && input[end] != fc && !char.IsWhiteSpace(input[end])) end++;
        if (end == start || end >= input.Length || input[end] != fc) return false;
        var name = input[start..end];
        if (SmartCommandLine && !IsOpenWindow(name, exact: true)) return false; // the smart command line's check
        input = input[(end + 1)..];
        if (!string.Equals(name, State.CurrentWindow(Profile), StringComparison.OrdinalIgnoreCase)) window = name;
        else focus = false;
        return true;
    }

    /// <summary>
    /// True if a window of that name is open: this session's own window, a named window opened by its scripts, or a
    /// window the UI reports (<see cref="IClientUi.WindowNames"/>). Without <paramref name="exact"/>, a prefix matches (%window).
    /// </summary>
    internal bool IsOpenWindow(string name, bool exact)
    {
        bool Matches(string candidate) => exact
            ? string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase)
            : candidate.StartsWith(name, StringComparison.OrdinalIgnoreCase);
        return name.Length > 0 && OpenWindowNames().Any(Matches);
    }

    /// <summary>This window, the named windows opened by scripts, and the windows the UI reports.</summary>
    internal IEnumerable<string> OpenWindowNames()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var w in new[] { State.CurrentWindow(Profile) }.Concat(Host?.Ui?.WindowNames ?? []).Concat(State.Windows))
            if (w.Length > 0 && seen.Add(w)) yield return w;
    }

    // ================================================================== IPatternCompiler

    public Regex Compile(string pattern, TriggerPatternType type, bool caseSensitive) => Patterns.Compile(pattern, type, caseSensitive);

    /// <summary>
    /// Compiles a pattern and reports the <c>@variables</c> it embeds (<see cref="CompiledPattern.VariableDependencies"/>)
    /// and its <c>&amp;var</c> / <c>(?var:...)</c> captures (<see cref="CompiledPattern.VariableCaptures"/>: encoded
    /// group name → variable path), which the host assigns when the pattern matches.
    /// </summary>
    public CompiledPattern CompilePattern(string pattern, TriggerPatternType type, bool caseSensitive) =>
        Patterns.CompilePattern(pattern, type, caseSensitive);

    /// <summary>Translates a pattern without compiling it (for diagnostics and tests).</summary>
    public TranslatedPattern TranslatePattern(string pattern, TriggerPatternType type) =>
        type == TriggerPatternType.Regex ? Patterns.Compiler.TranslateRegex(pattern) : Patterns.Compiler.Translate(pattern);

    // ================================================================== public API (Lua "zs" object)

    /// <summary>Parses a script (cached). Stored scripts use the default special characters.</summary>
    public ParsedScript Parse(string code, bool commandLine = false) =>
        GetScript(code, commandLine ? CommandLineChars() : SyntaxChars.Default);

    /// <summary>Evaluates an expression (<c>zs.eval</c>).</summary>
    public ZValue EvaluateExpression(string expression, ScriptContext? context = null)
    {
        var frame = RootFrame(context ?? new ScriptContext());
        frame.PushScope();
        var (expr, _) = ScriptParser.ParseExpressionText(expression, null, ZMudOperators);
        if (expr is null)
        {
            var parser = new ScriptParser(expression);
            return ZValue.FromString(Evaluator.Render(parser.ParseTemplate(0, expression.Length), frame));
        }
        return Guard(() => Evaluator.Eval(expr, frame));
    }

    /// <summary>Expands variables and functions in text, as a String argument would be (<c>%expand</c>).</summary>
    public string Expand(string text, ScriptContext? context = null)
    {
        var frame = RootFrame(context ?? new ScriptContext());
        frame.PushScope();
        var parser = new ScriptParser(text);
        return Guard(() => ZValue.FromString(Evaluator.Render(parser.ParseTemplate(0, text.Length), frame))).AsString();
    }

    /// <summary>Calls a built-in <c>%function</c> (<c>zs.func.name(...)</c>) with already-evaluated arguments.</summary>
    public ZValue CallFunction(string name, IReadOnlyList<ZValue> args, ScriptContext? context = null)
    {
        name = name.TrimStart('%');
        var info = FunctionTable.Find(name) ?? throw new ArgumentException($"Unknown function %{name}", nameof(name));
        if (info.Handler is null)
            throw new NotSupportedException(info.Status == Commands.ImplementationStatus.NotApplicable
                ? $"%{info.Name} is not supported on this platform: {info.Note}"
                : $"%{info.Name} is not implemented yet");
        var frame = RootFrame(context ?? new ScriptContext());
        frame.PushScope();
        var funcArgs = args.Select(a => new FuncArg(null, Quote(a.AsString()), 0)).ToList();
        return Guard(() => info.Handler(new FunctionContext(this, Evaluator, frame, info, funcArgs)));
    }

    /// <summary>
    /// Calls a user function (<c>zs.execfunc</c>): a <see cref="FunctionSetting"/> (#FUNCTION) first, else a
    /// variable called as an inline function (#VARFUNC).
    /// </summary>
    public ZValue CallUserFunction(string name, IReadOnlyList<ZValue> args, ScriptContext? context = null)
    {
        var frame = RootFrame(context ?? new ScriptContext());
        frame.PushScope();
        var path = name.TrimStart('@');
        var values = args.Select(a => a.AsString()).ToList();
        if (FindFunction(path, frame) is { } fn) return Guard(() => CallFunctionSetting(fn, values, frame));
        var v = Variables.Find(path, frame) ?? throw new ArgumentException($"Unknown function @{name}", nameof(name));
        return Guard(() => CallVariableFunction(v, values, frame, textContext: false));
    }

    /// <summary>Reads a variable by name or path (<c>zs.var.name</c>); null value if undefined.</summary>
    public ZValue GetVariable(string path)
    {
        var frame = new ExecutionFrame(new ScriptContext(), null);
        var (baseName, keys) = Interpreter.SplitKeys(path.TrimStart('@'), frame);
        var v = Variables.Find(baseName, frame);
        if (v is null) return ZValue.Null;
        var value = Variables.Read(v);
        foreach (var k in keys) Evaluator.TryGetMember(value, k, out value);
        return value;
    }

    /// <summary>Assigns a variable by name or path (<c>zs.var.name = value</c>), creating it if needed.</summary>
    public void SetVariable(string path, ZValue value, string? className = null)
    {
        var frame = new ExecutionFrame(new ScriptContext(), null);
        Interpreter.AssignTarget(path.TrimStart('@'), value, frame, null, className);
    }

    /// <summary>Runs a #command with literal (already evaluated) arguments (<c>zs.cmd.name(...)</c>).</summary>
    public Task ExecuteCommandAsync(string command, IReadOnlyList<string> args, ScriptContext? context = null)
    {
        var info = Commands.CommandTable.Resolve(command.TrimStart('#')) ?? throw new ArgumentException($"Unknown command #{command}", nameof(command));
        var stmt = new CommandStatement
        {
            Command = info,
            TypedName = info.Name,
            Args = args.Select((a, i) =>
            {
                var arg = Arg.FromValue(a);
                arg.Kind = info.KindAt(i);
                return arg;
            }).ToList(),
            RawArgs = string.Join(' ', args),
        };
        var frame = RootFrame(context ?? new ScriptContext());
        return Track(RunStatementRootAsync(stmt, frame));
    }

    /// <summary>Names of all known commands (without <c>#</c>).</summary>
    public static IEnumerable<string> CommandNames => Commands.CommandTable.All.Select(c => c.Name);

    /// <summary>Names of all known functions (without <c>%</c>).</summary>
    public static IEnumerable<string> FunctionNames => FunctionTable.All.Select(f => f.Name);

    /// <summary>Reads a predefined <c>%variable</c> (<c>zs.sys.name</c>).</summary>
    public ZValue GetPredefined(string name, ScriptContext? context = null) =>
        Predefined.Get(name.TrimStart('%').ToLowerInvariant(), RootFrame(context ?? new ScriptContext()));

    private static string Quote(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";

    private ZValue Guard(Func<ZValue> f)
    {
        try
        {
            return f();
        }
        catch (ZScriptRuntimeException ex)
        {
            ReportError(ex.Message);
            return ZValue.Null;
        }
    }

    // ================================================================== execution helpers

    private async Task RunRootAsync(ScriptBlock block, ExecutionFrame frame)
    {
        Interpreter.StartTimeSlice();
        if (Trace is not null) TraceScript(ScriptTraceKind.ThreadStart, frame, "started");
        try
        {
            await Interpreter.RunBlockAsync(block, frame);
            EndThread(frame);
        }
        catch (ZScriptRuntimeException ex)
        {
            ReportError(Describe(ex.Setting ?? frame.Source) + ex.Message);
        }
        catch (RegexMatchTimeoutException)
        {
            ReportError(Describe(frame.Source) + "pattern match timed out");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ReportError(Describe(frame.Source) + "script error: " + ex.Message);
        }
        finally
        {
            frame.Hold.Release();
            EndThread(frame);
            if (Trace is not null) TraceScript(ScriptTraceKind.ThreadEnd, frame, "ended");
        }
    }

    private void EndThread(ExecutionFrame frame)
    {
        if (frame.Thread is not { } thread || !Threads.Remove(thread.Id)) return;
        thread.Stopped = true;
        OnThreadFinished(thread);
    }

    private async Task RunStatementRootAsync(Statement stmt, ExecutionFrame frame)
    {
        frame.PushScope();
        try
        {
            await Interpreter.RunStatementAsync(stmt, frame);
        }
        catch (ZScriptRuntimeException ex)
        {
            ReportError(ex.Message);
        }
        finally
        {
            frame.Hold.Release();
            EndThread(frame);
        }
    }

    internal static string Describe(SettingItem? source) => source switch
    {
        null => "",
        Trigger t => $"Trigger \"{(t.Name.Length > 0 ? t.Name : t.Pattern)}\": ",
        Alias a => $"Alias \"{a.Name}\": ",
        _ => $"{source.Kind} \"{source.Name}\": ",
    };

    internal Task Track(Task task)
    {
        if (task.IsCompleted) return task;
        _pending.Add(task);
        task.ContinueWith(t => _pending.Remove(t), TaskContinuationOptions.ExecuteSynchronously);
        return task;
    }

    /// <summary>Gets a parsed script from the cache (stored scripts use the default characters).</summary>
    internal ParsedScript GetScript(string code, SyntaxChars? chars = null)
    {
        chars ??= SyntaxChars.Default;
        var zmud = ZMudOperators;
        var key = (code, chars);
        if (_scripts.TryGetValue(key, out var cached)) return cached;
        var parsed = ScriptParser.Parse(code, chars, zmud);
        if (Trace is not null) RaiseTrace(ScriptTraceKind.Compile, "compiled " + Excerpt(code), null);
        if (_scripts.Count > 4000) _scripts.Clear();
        _scripts[key] = parsed;
        return parsed;
    }

    /// <summary>Reports a script's syntax errors once.</summary>
    internal void ReportDiagnostics(ParsedScript script, SettingItem? source)
    {
        if (!Options.ReportSyntaxErrors || !script.HasErrors) return;
        if (_reported.TryGetValue(script, out _)) return;
        _reported.Add(script, true);
        foreach (var d in script.Errors) ReportError($"{Describe(source)}syntax {d} (not run)");
    }

    /// <summary>
    /// The statements to run of a script, after reporting its syntax errors. A script that does not compile does not run at
    /// all, as in cMUD 3.34: an unknown function anywhere on a line stops the whole line, and #ALIAS with such a body
    /// creates nothing.
    /// </summary>
    internal ScriptBlock Runnable(ParsedScript script, SettingItem? source)
    {
        ReportDiagnostics(script, source);
        return script.HasErrors ? ScriptBlock.Empty : script.Root;
    }

    internal void ReportError(string message)
    {
        Diagnostic?.Invoke(message);
        Host?.Error(message);
    }

    /// <summary>Reports a warning only the first time its key is seen.</summary>
    internal void WarnOnce(string key, string message)
    {
        if (!_warned.Add(key)) return;
        ReportError(message);
    }

    internal static void Push(List<string> history, string value)
    {
        history.Insert(0, value);
        if (history.Count > 10) history.RemoveAt(history.Count - 1);
    }

    internal void RememberLine(string text)
    {
        if (LastLines.Count > 0 && ReferenceEquals(LastLines[0], text)) return;
        Push(LastLines, text);
    }

    // ================================================================== sending and output

    /// <summary>True while a door link's commands run before a move (<see cref="SendCommand"/>).</summary>
    private bool _sendingDoorCommands;

    /// <summary>The last lines <see cref="SendCommand"/> was given, as given (a walk's door commands among them).</summary>
    private readonly List<string> _recentLines = new();

    /// <summary>
    /// The lines sent just before this one are <paramref name="doors"/>: a walk sends a door link's commands with its step
    /// (or the user typed them), so the move must not open the door a second time.
    /// </summary>
    private bool JustSent(IReadOnlyList<string> doors)
    {
        if (doors.Count > _recentLines.Count) return false;
        for (var i = 0; i < doors.Count; i++)
            if (!string.Equals(_recentLines[_recentLines.Count - doors.Count + i].Trim(), doors[i].Trim(), StringComparison.OrdinalIgnoreCase))
                return false;
        return true;
    }

    /// <summary>Sends a command to the MUD (or captures it inside %exec), tells the mapper about moves and records paths.</summary>
    internal void SendCommand(string text, ExecutionFrame? f)
    {
        foreach (var line in SplitLines(text))
        {
            if (f?.Capture is { } capture)
            {
                capture.Add(line);
                continue;
            }
            // cMUD: a direction towards a door link opens the door first (the link kind's door script, run as a command
            // so that an alias such as "opendoor %1 %2" works), as a walk does. Door commands do not open doors again.
            if (!_sendingDoorCommands && Host?.Map is { } doorMap && doorMap.DoorCommandsFor(line) is { Count: > 0 } doors && !JustSent(doors))
            {
                _sendingDoorCommands = true;
                try
                {
                    foreach (var door in doors) Execute(door, new ScriptContext());
                }
                finally
                {
                    _sendingDoorCommands = false;
                }
                // "Only send door command, do not send direction": the door script makes the move itself.
                if (doorMap.DoorCommandReplacesMove) continue;
            }
            if (_recentLines.Count == 8) _recentLines.RemoveAt(0);
            _recentLines.Add(line);
            // cMUD: a direction towards an exit with its own command (north = "enter underbrush") sends that command.
            var sent = Host?.Map?.ExitCommandFor(line) ?? line;
            Push(LastCommands, sent);
            RecordedCommands?.Add(sent);
            if (ReferenceEquals(sent, line)) Host?.Send(sent);
            else foreach (var part in sent.Split(';')) Host?.Send(part.Trim()); // an exit command may be several
            // The mapper decides what is a movement (it knows the exits of the expected room, portals...).
            if (sent.Trim() is { Length: > 0 } command) Host?.Map?.NotifyMove(command);
            Speedwalk.OnCommandSent(line);
        }
    }

    /// <summary>
    /// Sends <paramref name="line"/> as one command that makes the moves <paramref name="moves"/> (the speedwalk run
    /// command): the mapper and path recording are told about each move.
    /// </summary>
    internal void SendRaw(string line, IReadOnlyList<string> moves, ExecutionFrame? f)
    {
        if (f?.Capture is { } capture)
        {
            capture.Add(line);
            return;
        }
        Push(LastCommands, line);
        RecordedCommands?.Add(line);
        Host?.Send(line);
        foreach (var move in moves)
        {
            if (move.Trim() is { Length: > 0 } command) Host?.Map?.NotifyMove(command);
            Speedwalk.OnCommandSent(move);
        }
    }

    internal static IEnumerable<string> SplitLines(string text)
    {
        if (text.IndexOfAny(['\r', '\n']) < 0)
        {
            yield return text;
            yield break;
        }
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is not ('\r' or '\n')) continue;
            yield return text[start..i];
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            start = i + 1;
        }
        if (start < text.Length) yield return text[start..];
    }

    /// <summary>Displays local text (#SAY/#ECHO): after the triggering line inside a trigger, else immediately.</summary>
    internal void EchoText(string text, ExecutionFrame? f, bool newline = true)
    {
        foreach (var line in DisplayText.ToLines(text))
        {
            if (f?.OutputWindow is { } window) WindowLine(window, line);
            else if (f?.Line is { } ctx) ctx.InsertAfter.Add(line);
            else Host?.Echo(line);
        }
    }

    /// <summary>
    /// #SAY, #ECHO: local text that triggers see (<see cref="IClientHost.Say"/>), in the script's window. #ECHO
    /// (<paramref name="focused"/>) goes to the session window with the keyboard focus when that is another one.
    /// </summary>
    internal void SayText(string text, ExecutionFrame? f, bool focused)
    {
        foreach (var line in DisplayText.ToLines(text))
        {
            if (f?.OutputWindow is { } window) WindowLine(window, line);
            else if (!focused || Host?.Ui?.EchoToFocusedWindow(line) != true) Host?.Say(line, f?.Line);
        }
    }

    /// <summary>Shows a line in a named window (the UI's <see cref="IClientUi.WindowText"/>, else the WindowText event).</summary>
    internal void WindowLine(string window, StyledLine? line)
    {
        State.Windows.Add(window);
        if (Host?.Ui is { } ui) ui.WindowText(window, line);
        else Host?.RaiseEvent(ZScriptEvents.WindowText, window, line?.Text ?? "");
    }

    /// <summary>
    /// Schedules one refresh of the status bar items and #WATCH expressions after variables changed (coalesced, and
    /// never inside the host's settings-changed callback).
    /// </summary>
    internal void ScheduleStatusRefresh()
    {
        if (State.StatusRefreshPending || Host is not { } host) return;
        if (State.Watches.Count == 0 && !HasStatusItems()) return;
        State.StatusRefreshPending = true;
        var version = State.StatusVersion;
        host.Schedule(TimeSpan.Zero, () =>
        {
            State.StatusRefreshPending = false;
            if (State.StatusVersion == version) RefreshStatus();
            RefreshWatches();
        });
    }

    /// <summary>
    /// True when the profile has status-line items (#STATUS). Remembered until a setting other than a variable changes:
    /// variables are assigned all the time (every trigger's #VAR), and searching the whole settings tree each time
    /// would cost more than the triggers themselves in a large profile.
    /// </summary>
    private bool HasStatusItems()
    {
        var profile = Profile;
        if (!ReferenceEquals(_statusItemsProfile, profile))
        {
            _hasStatusItems = profile.All<StatusBarItem>().Any();
            _statusItemsProfile = profile;
        }
        return _hasStatusItems;
    }

    private Profile? _statusItemsProfile;
    private bool _hasStatusItems;

    /// <summary>
    /// Redraws the status bar: the status-line items (#STATUS) are expanded and joined with a space
    /// (<see cref="IClientHost.SetStatus"/>); every item also goes to <see cref="IClientUi.SetStatusItem"/>, and the
    /// status window items (#STWIN, id "stwin") are joined with new lines ("" while it is turned off).
    /// </summary>
    internal void RefreshStatus()
    {
        if (Host is not { } host) return;
        State.StatusVersion++;
        var items = Profile.All<StatusBarItem>().ToList();
        if (items.Count == 0) return;
        var line = new List<string>();
        var window = new List<string>();
        var anyWindow = false;
        foreach (var item in items)
        {
            var isWindow = IsStatusWindow(item);
            anyWindow |= isWindow;
            if (!item.IsEffectivelyEnabled) continue;
            var text = ExpandStatus(item.Expression);
            if (isWindow) window.Add(text);
            else
            {
                line.Add(text);
                SetStatusItem(item.Name, text);
            }
        }
        var status = string.Join(' ', line);
        if (!State.StatusShown.TryGetValue("\0line", out var shown) || shown != status)
        {
            State.StatusShown["\0line"] = status;
            host.SetStatus(status);
        }
        if (anyWindow) SetStatusItem(StatusWindowId, string.Join("\n", window));
    }

    /// <summary>Sends a status item to the UI when its text changed.</summary>
    private void SetStatusItem(string id, string text)
    {
        if (Host?.Ui is not { } ui) return;
        if (State.StatusShown.TryGetValue(id, out var shown) && shown == text) return;
        State.StatusShown[id] = text;
        ui.SetStatusItem(id, text);
    }

    /// <summary>The status item id used for #STWIN (the status window).</summary>
    internal const string StatusWindowId = "stwin";

    /// <summary>A #STWIN item: named "stwin", or created by #STWIN with an id (extension <c>status.window</c>).</summary>
    internal static bool IsStatusWindow(StatusBarItem item) =>
        string.Equals(item.Name, StatusWindowId, StringComparison.OrdinalIgnoreCase) || item.GetExtension("status.window") == "1";

    private string ExpandStatus(string expression)
    {
        var frame = RootFrame(new ScriptContext());
        frame.PushScope();
        try
        {
            return Evaluator.Render(GetTemplate(expression), frame);
        }
        catch (ZScriptRuntimeException ex)
        {
            WarnOnce("status:" + expression, "Status bar: " + ex.Message);
            return "";
        }
        catch (PendingDialogException)
        {
            return "";
        }
    }

    /// <summary>#WATCH: shows each watched expression in the debugger when its value changed.</summary>
    internal void RefreshWatches()
    {
        foreach (var (expression, last) in State.Watches.ToList())
        {
            string value;
            try
            {
                value = EvaluateExpression(expression).AsString();
            }
            catch (PendingDialogException)
            {
                continue;
            }
            if (value == last) continue;
            State.Watches[expression] = value;
            DebugMessage($"{expression} = {value}");
        }
    }

    /// <summary>Writes to the script debugger (#DEBUG, #WATCH): the UI's debugger, else the azMUD.Debug event.</summary>
    internal void DebugMessage(string text)
    {
        if (!State.DebugEnabled) return;
        if (Host?.Ui is { } ui) ui.DebugMessage(text);
        else Host?.RaiseEvent(ZScriptEvents.Debug, text);
    }

    // ================================================================== variables and captures

    /// <summary>
    /// A variable was created or changed. The host is told with <see cref="IClientHost.NotifySettingsChanged"/>; it
    /// recompiles the trigger patterns that embed the variable.
    /// </summary>
    internal void OnVariableCreated(Variable v) => OnSettingsChanged(v);

    internal void OnVariableChanged(Variable v) => OnSettingsChanged(v);

    /// <summary>Called when a setting is added, changed or removed by a command.</summary>
    internal void OnSettingsChanged(SettingItem? item)
    {
        InvalidateFor(item);
        Host?.NotifySettingsChanged(item);
    }

    /// <summary>
    /// Assigns a trigger capture to a variable as the host does for <see cref="CompiledPattern.VariableCaptures"/>
    /// (used by #FIRE): the path is resolved with <see cref="Profile.ResolveVariable"/> relative to the trigger's class
    /// and created if needed; <c>name.key</c> sets a key of a record variable.
    /// </summary>
    internal void AssignCapture(string path, string value, ClassFolder? scope)
    {
        path = path.Trim();
        var slash = path.LastIndexOf('/');
        var dot = path.IndexOf('.', slash + 1);
        if (dot > slash + 1 && dot < path.Length - 1)
        {
            if (Profile.ResolveVariable(path[..dot], scope, create: true) is not { } rec) return;
            var current = Variables.Read(rec);
            var record = current.IsEmpty ? new ZRecord() : current.AsRecord().Clone();
            record[path[(dot + 1)..]] = value;
            Variables.Write(rec, ZValue.FromRecord(record));
            OnVariableChanged(rec);
            return;
        }
        if (Profile.ResolveVariable(path, scope, create: true) is not { } v) return;
        Variables.Write(v, value);
        OnVariableChanged(v);
    }

    /// <summary>
    /// The class a new setting created without a class goes into: the running setting's class when that class (or a
    /// class containing it) has the <c>setdef</c> option, else the default class (#CLASS), else the root.
    /// </summary>
    internal ClassFolder ClassForNewSetting(ExecutionFrame? frame)
    {
        if (frame?.Source?.Parent is { } own)
            for (var c = own; c is not null && !c.IsRoot; c = c.Parent)
                if (c.Has(ClassFlags.SetDefault))
                    return own;
        return DefaultClass is { Parent: not null } d ? d : Profile.Root;
    }

    /// <summary>Assigns <c>&amp;var</c> and <c>$local</c> captures of a match made inside a script (=~, %match).</summary>
    internal void AssignPatternCaptures(Match m, ExecutionFrame f)
    {
        foreach (Group g in m.Groups)
        {
            if (!g.Success || int.TryParse(g.Name, out _)) continue;
            if (PatternCompiler.DecodeCaptureVariable(g.Name) is { } path) Interpreter.AssignTarget(path, g.Value, f);
            else f.SetLocal(g.Name, g.Value);
        }
    }

    /// <summary>
    /// Substitutes the creating script's parameters and defined <c>$locals</c> into text that will be stored in a setting
    /// (CommandStore, ExpressionStore and StringStore arguments), as cMUD does. cMUD counts parameter levels: code runs at
    /// level 1, a stored argument is one level deeper, and a stored argument inside it deeper again. Only a reference
    /// with as many <c>%</c> signs as its level is the creating script's parameter (<c>%%1</c> in a stored block,
    /// <c>%%%1</c> two blocks down); every other <c>%1</c> or <c>%%1</c> is kept as written, for the new setting's own
    /// parameters. So <c>#ALIAS make {#ALIAS %1 {cast %%1 %1}}</c> then <c>make heal</c> stores <c>cast heal %1</c>.
    /// </summary>
    /// <param name="raw">The argument text as written.</param>
    /// <param name="f">The frame of the script that creates the setting (its parameters and locals).</param>
    /// <param name="level">The level of <paramref name="raw"/>: 2 for a stored argument, 1 for text at the creating
    /// script's own level (a setting name).</param>
    internal string SubstituteStored(string raw, ExecutionFrame f, int level = 2)
    {
        if (raw.IndexOf('%') < 0 && raw.IndexOf('$') < 0) return raw;
        if (level > 1 && IsOptionOn(Profile, ZMudParamsOption)) return SubstituteZMud(raw, f);
        var depth = raw.IndexOf('%') >= 0 && level > 1 ? StoredDepths(raw) : null;
        var sb = new StringBuilder(raw.Length);
        var args = f.Args;
        for (var i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            if (c == '~' && i + 1 < raw.Length)
            {
                sb.Append(c).Append(raw[++i]);
                continue;
            }
            if (c == '%')
            {
                var k = i;
                while (k < raw.Length && raw[k] == '%') k++;
                var signs = k - i;
                var j = k;
                while (j < raw.Length && j - k < 2 && char.IsAsciiDigit(raw[j])) j++;
                if (j > k)
                {
                    var wanted = level + (depth?[i] ?? 0);
                    if (signs == wanted && int.TryParse(raw.AsSpan(k, j - k), out var n) && n >= 1 && n < args.Count)
                        sb.Append(args[n]);
                    else sb.Append(raw, i, j - i);
                    i = j - 1;
                    continue;
                }
                sb.Append(raw, i, signs);
                i = k - 1;
                continue;
            }
            if (c == '$' && i + 1 < raw.Length && Scan.IsNameStart(raw[i + 1]))
            {
                var j = i + 1;
                while (j < raw.Length && Scan.IsNameChar(raw[j])) j++;
                var name = raw[(i + 1)..j];
                if (f.TryGetLocal(name, out var value))
                {
                    sb.Append(value.AsString());
                    i = j - 1;
                    continue;
                }
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>
    /// zMUD's parameters (<see cref="ZMudParamsOption"/>): a running setting's body has its <c>%1..%99</c> replaced at any
    /// depth, and every other run of <c>%</c> signs before a number loses one (<c>%%1</c> becomes <c>%1</c>). Text typed
    /// on the command line has no parameters and is stored as written. Defined <c>$locals</c> are substituted as usual.
    /// </summary>
    private string SubstituteZMud(string raw, ExecutionFrame f)
    {
        var running = f.Context.Source is not null;
        var sb = new StringBuilder(raw.Length);
        var args = f.Args;
        for (var i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            if (c == '~' && i + 1 < raw.Length)
            {
                sb.Append(c).Append(raw[++i]);
                continue;
            }
            if (c == '%')
            {
                var k = i;
                while (k < raw.Length && raw[k] == '%') k++;
                var signs = k - i;
                var j = k;
                while (j < raw.Length && j - k < 2 && char.IsAsciiDigit(raw[j])) j++;
                if (running && j > k)
                {
                    if (signs == 1 && int.TryParse(raw.AsSpan(k, j - k), out var n) && n >= 1 && n < args.Count) sb.Append(args[n]);
                    else sb.Append('%', signs == 1 ? 1 : signs - 1).Append(raw, k, j - k);
                    i = j - 1;
                    continue;
                }
                sb.Append(raw, i, (j > k ? j : k) - i);
                i = (j > k ? j : k) - 1;
                continue;
            }
            if (c == '$' && i + 1 < raw.Length && Scan.IsNameStart(raw[i + 1]))
            {
                var j = i + 1;
                while (j < raw.Length && Scan.IsNameChar(raw[j])) j++;
                if (f.TryGetLocal(raw[(i + 1)..j], out var value))
                {
                    sb.Append(value.AsString());
                    i = j - 1;
                    continue;
                }
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>
    /// For each character of stored script text, how many stored arguments (of commands inside it) enclose it. A
    /// command block such as <c>#IF {..}</c> runs in place and adds nothing. Null when the text does not parse.
    /// </summary>
    private static int[]? StoredDepths(string text)
    {
        try
        {
            var depths = new int[text.Length];
            var parser = new ScriptParser(text);
            Walk(parser.ParseBlock(0, text.Length));
            return depths;

            void Walk(ScriptBlock block)
            {
                foreach (var st in block.Statements)
                {
                    if (st is not CommandStatement cs) continue;
                    foreach (var a in cs.Args) WalkArg(a);
                    foreach (var e in cs.ElseClauses) WalkArg(e.Block);
                }
            }

            void WalkArg(Arg a)
            {
                if (a.Kind is ParamKind.CommandStore or ParamKind.ExpressionStore or ParamKind.StringStore)
                {
                    var from = Math.Clamp(a.Offset, 0, text.Length);
                    var to = Math.Clamp(a.Offset + a.Raw.Length, from, text.Length);
                    for (var x = from; x < to; x++) depths[x]++;
                    if (a.Kind == ParamKind.CommandStore && a.Form == ArgForm.Brace) Walk(a.Block);
                }
                else if (a.Kind == ParamKind.Command && a.Form == ArgForm.Brace) Walk(a.Block);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>
    /// Fills a trigger pattern from the creating script, as cMUD does when #TRIGGER runs: <c>${name}</c> and
    /// <c>$name</c> become the value of a defined local (the forum confirms <c>$mob=orc;#TRIGGER {$mob arrives}</c>;
    /// the older cMUD source reads a bare <c>$</c> there as the end anchor, which could never match). Any other
    /// <c>$</c> is the anchor, and <c>%N</c> is a wildcard, never the creating script's parameter.
    /// </summary>
    internal string SubstitutePattern(string raw, ExecutionFrame f)
    {
        // zMUD parameters: a pattern made by a running alias takes its %1 (#TEMP {%1 arrives} in a hunt alias).
        if (raw.IndexOf('%') >= 0 && IsOptionOn(Profile, ZMudParamsOption)) raw = SubstituteZMud(raw, f);
        if (raw.IndexOf('$') < 0) return raw;
        var sb = new StringBuilder(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            if (c == '~' && i + 1 < raw.Length)
            {
                sb.Append(c).Append(raw[++i]);
                continue;
            }
            if (c == '$' && i + 2 < raw.Length && raw[i + 1] == '{' && Scan.IsNameStart(raw[i + 2]))
            {
                var j = i + 2;
                while (j < raw.Length && Scan.IsNameChar(raw[j])) j++;
                if (j < raw.Length && raw[j] == '}' && f.TryGetLocal(raw[(i + 2)..j], out var value))
                {
                    sb.Append(value.AsString());
                    i = j;
                    continue;
                }
            }
            else if (c == '$' && i + 1 < raw.Length && Scan.IsNameStart(raw[i + 1]))
            {
                var j = i + 1;
                while (j < raw.Length && Scan.IsNameChar(raw[j])) j++;
                if (f.TryGetLocal(raw[(i + 1)..j], out var value))
                {
                    sb.Append(value.AsString());
                    i = j - 1;
                    continue;
                }
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    // ================================================================== aliases and functions

    /// <summary>Finds an enabled alias by name (a legacy parameter list in the setting name is ignored).</summary>
    internal Alias? FindAlias(string name)
    {
        if (_aliasIndex is null || !ReferenceEquals(_aliasProfile, Profile) ||
            System.Diagnostics.Stopwatch.GetElapsedTime(_aliasIndexBuilt) > IndexLifetime)
        {
            var index = new Dictionary<string, Alias>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in Profile.Active<Alias>())
                if (!a.IsRegex) index.TryAdd(VariableStore.BaseName(a.Name), a);
            _aliasIndex = index;
            _aliasProfile = Profile;
            _aliasIndexBuilt = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        if (!_aliasIndex.TryGetValue(name, out var alias)) return null;
        if (alias.Parent is null || !alias.IsEffectivelyEnabled)
        {
            _aliasIndex = null;
            return FindAlias(name);
        }
        return alias;
    }

    /// <summary>
    /// Finds an enabled user function (#FUNCTION) by name or class path (<c>Pkg/Class/name</c>). Plain names are
    /// looked up in the running setting's class and its parents first.
    /// </summary>
    internal FunctionSetting? FindFunction(string path, ExecutionFrame? frame)
    {
        var slash = path.LastIndexOf('/');
        if (slash >= 0)
        {
            var (cls, name, _) = Variables.SplitPath(path, frame);
            return cls?.Children.OfType<FunctionSetting>().FirstOrDefault(fn =>
                fn.IsEffectivelyEnabled && string.Equals(VariableStore.BaseName(fn.Name), name, StringComparison.OrdinalIgnoreCase));
        }
        for (var c = frame?.Source?.Parent; c is not null && !c.IsRoot; c = c.Parent)
            foreach (var child in c.Children)
                if (child is FunctionSetting fn && fn.Enabled && string.Equals(VariableStore.BaseName(fn.Name), path, StringComparison.OrdinalIgnoreCase))
                    return fn;
        if (_functionIndex is null || !ReferenceEquals(_functionProfile, Profile) ||
            System.Diagnostics.Stopwatch.GetElapsedTime(_functionIndexBuilt) > IndexLifetime)
        {
            var index = new Dictionary<string, FunctionSetting>(StringComparer.OrdinalIgnoreCase);
            foreach (var fn in Profile.Active<FunctionSetting>()) index.TryAdd(VariableStore.BaseName(fn.Name), fn);
            _functionIndex = index;
            _functionProfile = Profile;
            _functionIndexBuilt = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        if (!_functionIndex.TryGetValue(path, out var hit)) return null;
        if (hit.Parent is null || !hit.IsEffectivelyEnabled)
        {
            _functionIndex = null;
            return FindFunction(path, frame);
        }
        return hit;
    }

    /// <summary><c>@name(args)</c>: a #FUNCTION setting, else a variable called as an inline function.</summary>
    internal ZValue CallUserFunction(string path, IReadOnlyList<FuncArg> args, ExecutionFrame f, bool textContext)
    {
        var fn = FindFunction(path, f);
        var v = fn is null ? Variables.Find(path, f) : null;
        if (fn is null && v is null)
        {
            WarnOnce("ufunc:" + path, $"Unknown function @{path}");
            return ZValue.Null;
        }
        var values = args.Select(a => Evaluator.FuncArgValue(a, ParamKind.String, f).AsString()).ToList();
        return fn is not null ? CallFunctionSetting(fn, values, f) : CallVariableFunction(v!, values, f, textContext);
    }

    private static (List<string> Args, Dictionary<string, string> Named) BindArguments(SettingItem setting, IReadOnlyList<string> values)
    {
        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var parameters = Interpreter.ParameterNames(setting);
        for (var i = 0; i < parameters.Count; i++) named[parameters[i]] = i < values.Count ? values[i] : "";
        var args = new List<string>(values.Count + 1) { string.Join(' ', values) };
        args.AddRange(values);
        return (args, named);
    }

    /// <summary>
    /// Calls a <see cref="FunctionSetting"/>: a zScript body returns its value with #RETURN/#RESULT; a body in another
    /// language runs through that language's engine (<see cref="IScriptEngine.Run"/>).
    /// </summary>
    internal ZValue CallFunctionSetting(FunctionSetting fn, IReadOnlyList<string> values, ExecutionFrame caller)
    {
        if (caller.Depth > 200) throw new ZScriptRuntimeException($"Function @{fn.Name} nesting too deep (recursive function?)");
        var (args, named) = BindArguments(fn, values);
        var ctx = new ScriptContext { Args = args, Named = named, Line = caller.Line, Source = fn };
        if (fn.Language != ScriptLanguage.ZScript)
        {
            if (Host?.GetEngine(fn.Language) is not { } engine)
            {
                WarnOnce("ufunc-lang:" + fn.Name, $"Function @{fn.Name}: no {fn.Language} engine is available");
                return ZValue.Null;
            }
            return FromClrValue(engine.Run(fn.Script, ctx));
        }
        var frame = new ExecutionFrame(ctx, caller, fn) { IsFunction = true };
        try
        {
            var script = GetScript(fn.Script);
            var run = Interpreter.RunBlockAsync(Runnable(script, fn), frame);
            if (run.IsCompleted) run.GetAwaiter().GetResult();
            else Track(run.AsTask());
            return frame.Result ?? ZValue.Null;
        }
        catch (ZScriptRuntimeException ex) when (ex.Setting is null)
        {
            ex.Setting = fn;
            throw;
        }
    }

    /// <summary>
    /// Calls a variable as a function. An <see cref="VariableType.ExpandedString"/> (#VARFUNC) or
    /// <see cref="VariableType.Expression"/> variable is an inline function: its value is expanded with the arguments
    /// bound to <c>%1..</c> and its named parameters, then evaluated unless it is used as text. Other variables return
    /// their value.
    /// </summary>
    internal ZValue CallVariableFunction(Variable v, IReadOnlyList<string> values, ExecutionFrame caller, bool textContext)
    {
        var raw = v.Value ?? "";
        switch (v.Type)
        {
            case VariableType.Expression or VariableType.ExpandedString:
                break;
            case VariableType.Auto:
                // cMUD evaluates or expands an Auto value that looks like an expression or holds references, on each read.
                var kind = VariableStore.ClassifyAuto(raw, Profile.Syntax.VariableChar, Profile.Syntax.ParamChar, DbChar);
                if (kind == VariableStore.AutoKind.Plain) return Variables.Read(v);
                return EvaluateStoredValue(v, values, caller, kind == VariableStore.AutoKind.Expand ? Mode.Expand : Mode.Evaluate);
            case VariableType.Integer or VariableType.Float when raw.Length > 0 && !ZNumber.TryParse(raw.Trim(), out _):
                // cMUD: a numeric variable holding something else is evaluated as an expression.
                return EvaluateStoredValue(v, values, caller, Mode.Evaluate);
            default:
                return Variables.Read(v);
        }
        return EvaluateStoredValue(v, values, caller, textContext ? Mode.Expand : Mode.RenderThenEvaluate);
    }

    private enum Mode { Expand, Evaluate, RenderThenEvaluate }

    private ZValue EvaluateStoredValue(Variable v, IReadOnlyList<string> values, ExecutionFrame caller, Mode mode)
    {
        if (caller.Depth > 200) throw new ZScriptRuntimeException($"@{v.Name} nesting too deep (recursive function?)");
        var (args, named) = BindArguments(v, values);
        var ctx = new ScriptContext { Args = args, Named = named, Line = caller.Line, Source = v };
        var frame = new ExecutionFrame(ctx, caller, v) { IsFunction = true };
        try
        {
            frame.PushScope();
            var text = v.Value ?? "";
            if (mode == Mode.Evaluate && GetExpression(text) is { } direct) return Evaluator.Eval(direct, frame);
            var expanded = Evaluator.Render(GetTemplate(text), frame);
            if (mode != Mode.RenderThenEvaluate) return ZValue.FromString(expanded);
            var expr = GetExpression(expanded);
            return expr is null ? ZValue.FromString(expanded) : Evaluator.Eval(expr, frame);
        }
        catch (ZScriptRuntimeException ex) when (ex.Setting is null)
        {
            ex.Setting = v;
            throw;
        }
    }

    private readonly Dictionary<string, TextTemplate> _templates = new();
    private readonly Dictionary<string, Expr?> _expressions = new();

    internal TextTemplate GetTemplate(string text)
    {
        if (_templates.TryGetValue(text, out var t)) return t;
        if (_templates.Count > 2000) _templates.Clear();
        return _templates[text] = new ScriptParser(text).ParseTemplate(0, text.Length);
    }

    internal Expr? GetExpression(string text)
    {
        var zmud = ZMudOperators;
        if (_expressions.TryGetValue(text, out var e)) return e;
        if (_expressions.Count > 2000) _expressions.Clear();
        return _expressions[text] = new ScriptParser(text, null) { ZMudLogicalOperators = zmud }.TryParseExpression(0, text.Length, report: false);
    }

    /// <summary>
    /// The per-profile zMUD compatibility preference (<c>%pref(zMUDCompat)</c>, cMUD's "zMUDCompat" preference ID),
    /// kept in <see cref="Profile.Options"/> like every preference. "1"/"true"/"yes" turns on zMUD's single
    /// <c>|</c>/<c>&amp;</c> as OR/AND; missing or "0" is cMUD's behaviour.
    /// </summary>
    public const string ZMudCompatOption = "pref.zMUDCompat";

    /// <summary>
    /// azMUD's per-profile "zMUD parameters" switch (<c>%pref(zMUDParams)</c>): when a running alias or trigger stores
    /// text in a new setting, <c>%1</c> is its parameter at any depth and <c>%%1</c> becomes <c>%1</c>, as zMUD did
    /// (<c>#ALIAS make {#ALIAS %1 {cast %1 %%1}}</c>). Off is cMUD's parameter levels, the reverse.
    /// </summary>
    public const string ZMudParamsOption = "pref.zMUDParams";

    /// <summary>True when <paramref name="profile"/> has the zMUD compatibility preference turned on (<see cref="ZMudCompatOption"/>).</summary>
    public static bool IsZMudCompatible(Profile profile) => IsOptionOn(profile, ZMudCompatOption);

    /// <summary>
    /// The cMUD 3.34 bugs a profile can opt in to (the Preferences page Scripting / cMUD Compatibility), by preference ID;
    /// each is kept as <c>pref.&lt;id&gt;</c> in <see cref="Profile.Options"/> and is off by default.
    /// </summary>
    public static class CmudBugs
    {
        /// <summary>A condition tests only the low 32 bits of a whole number: #IF (4294967296) is false.</summary>
        public const string Truth32 = "CmudTruth32";

        /// <summary>A //name path reaches only packages, modules and windows: @//cls/var is "" for an ordinary class cls.</summary>
        public const string PackagePaths = "CmudPackagePaths";

        /// <summary>
        /// Tables keep their keys in SuperObject's hash order (descending), not the order they were added in: a stored
        /// table lists level=20|name=Zugg, and %iskey("Name=Zugg|Level=20",level) is 1.
        /// </summary>
        public const string TableOrder = "CmudTableOrder";

        /// <summary>Text comparisons see case: abc=ABC is 0 (cMUD's help says comparisons ignore case).</summary>
        public const string CaseCompare = "CmudCaseCompare";

        /// <summary>Dividing by zero gives 0 (/, \ and %mod) instead of stopping the script with an error.</summary>
        public const string DivideByZero = "CmudDivideByZero";

        /// <summary>Text on the right of - makes the result 0: 5-abc is 0 and 7-"2" is 0 (abc-5 is -5).</summary>
        public const string TextSubtract = "CmudTextSubtract";

        /// <summary>Numbers added to a sum that ends in a number join it when the line compiles: abc+1+2 is abc3, not abc12.</summary>
        public const string FoldSums = "CmudFoldSums";

        /// <summary>An assigned value that is not an expression loses the space before its first |: zr = a b | c stores "a b| c".</summary>
        public const string BarSpace = "CmudBarSpace";

        /// <summary>&amp;name inside a word is a database field: R&amp;D is "R" (the field D, empty with no database).</summary>
        public const string AmpersandFields = "CmudAmpersandFields";

        /// <summary>
        /// String function edge cases: %begins(x,"") is 0, %numwords and %word count the empty words between two spaces,
        /// %hexnum reads a character that is not a hex digit as -1 (in 32 bits), and %concat of digits gives a number
        /// (%concat("00",5) is 5).
        /// </summary>
        public const string StringQuirks = "CmudStringQuirks";

        /// <summary>
        /// Whole-number arithmetic beyond 2^53 is done in floating point and printed with about 17 significant digits:
        /// 1234567890123456789+0 is 1234567890123456600 (the last digits approximate cMUD's, which uses 80-bit arithmetic).
        /// </summary>
        public const string BigNumbers = "CmudBigNumbers";

        /// <summary>
        /// A braced list holding a table field or list item ({X|@t.hp}) is built in that field: it reads 50|X, and t.hp
        /// becomes 50|X.
        /// </summary>
        public const string ListInPlace = "CmudListInPlace";

        /// <summary>
        /// An assignment or #VAR value that is a function's result is expanded once more: zr = %upper("@v") stores @v's
        /// value, zr = %concat("@v","x") the value of @vx.
        /// </summary>
        public const string ReexpandResults = "CmudReexpandResults";

        /// <summary>
        /// #READ works as cMUD's does: lines starting with ; are skipped, lines are joined until their braces balance, and
        /// each statement runs on its own (its $locals end with it).
        /// </summary>
        public const string ReadStatements = "CmudReadStatements";

        /// <summary>Every switch, in the order the Preferences page lists them.</summary>
        public static IReadOnlyList<string> All { get; } =
        [
            Truth32, CaseCompare, TextSubtract, DivideByZero, BigNumbers, FoldSums, AmpersandFields, BarSpace, ListInPlace,
            ReexpandResults, PackagePaths, TableOrder, StringQuirks, ReadStatements,
        ];

        /// <summary>
        /// The extension of a package's module that sets its mode: <c>cmud</c> (every cMUD bug on for its scripts),
        /// <c>azmud</c> (the session's switches) or absent (auto: <see cref="PackageRunsAsCmud"/>). Written to the
        /// package's files as the module's <c>azmudcompat</c> attribute.
        /// </summary>
        public const string ModeExtension = "xml:@azmudcompat";

        /// <summary>
        /// The azMUD marker: set on a package created or saved by azMUD (the module's <c>azmudsaved</c> attribute in its
        /// files). Without it, a package loaded from a file is a cMUD package and runs in cMUD mode.
        /// </summary>
        public const string SavedExtension = "xml:@azmudsaved";

        /// <summary>The extension that marks a module loaded from a package file (its value is the file).</summary>
        public const string PackageFileExtension = "azmud.package";

        /// <summary>
        /// True when a package module runs in cMUD mode: set to cmud, or set to auto (no mode) and loaded from a package
        /// file that azMUD did not create or save.
        /// </summary>
        public static bool PackageRunsAsCmud(ClassFolder module) => module.GetExtension(ModeExtension)?.Trim().ToLowerInvariant() switch
        {
            "cmud" => true,
            "azmud" => false,
            _ => module.GetExtension(PackageFileExtension) is not null && module.GetExtension(SavedExtension) is null,
        };
    }

    /// <summary>
    /// True when cMUD 3.34's bug <paramref name="id"/> (<see cref="CmudBugs"/>) applies to the script running in
    /// <paramref name="frame"/>: its package runs in cMUD mode (<see cref="CmudBugs.PackageRunsAsCmud"/>), or the
    /// session opted in to it (Preferences, Scripting / cMUD Compatibility).
    /// </summary>
    internal bool CmudBug(string id, ExecutionFrame? frame)
    {
        if (PackageOf(frame?.Source) is { } module && CmudBugs.PackageRunsAsCmud(module)) return true;
        return IsOptionOn(Profile, "pref." + id);
    }

    /// <summary>The top-level class (package module, window or class) a setting belongs to, or null for the root.</summary>
    private static ClassFolder? PackageOf(SettingItem? item)
    {
        ClassFolder? top = null;
        for (var p = item as ClassFolder ?? item?.Parent; p is { IsRoot: false }; p = p.Parent) top = p;
        return top;
    }

    private static bool IsOptionOn(Profile profile, string key) =>
        profile.Options.TryGetValue(key, out var v) && v.Trim() is { Length: > 0 } t &&
        (t == "1" || t == "-1" || t.Equals("true", StringComparison.OrdinalIgnoreCase) || t.Equals("yes", StringComparison.OrdinalIgnoreCase) ||
         t.Equals("on", StringComparison.OrdinalIgnoreCase));

    private bool? _zmudOperatorsCached;

    /// <summary>
    /// Whether zMUD's single <c>|</c>/<c>&amp;</c> are OR/AND for the current profile: <see cref="ZScriptOptions.ZMudLogicalOperators"/>
    /// or the profile's zMUDCompat preference. The parse caches are dropped when it changes.
    /// </summary>
    internal bool ZMudOperators
    {
        get
        {
            var now = Options.ZMudLogicalOperators || IsZMudCompatible(Profile);
            if (_zmudOperatorsCached != now)
            {
                if (_zmudOperatorsCached is not null)
                {
                    _scripts.Clear();
                    _expressions.Clear();
                }
                _zmudOperatorsCached = now;
            }
            return now;
        }
    }
}
