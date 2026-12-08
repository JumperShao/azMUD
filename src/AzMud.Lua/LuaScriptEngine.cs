using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using KeraLua;
using LuaState = KeraLua.Lua;

namespace AzMud.Lua;

/// <summary>
/// Lua 5.4 scripting engine for azMUD. Runs cMUD Lua scripts unchanged (the <c>zs</c> object, <c>print</c>/<c>send</c>,
/// Lua 5.1 compatibility functions) and offers a modern native API (<c>azmud</c>, <c>gmcp</c>, <c>matches</c>).
/// See README.md for the user-facing API.
/// </summary>
/// <remarks>
/// <para><b>One Lua state per session.</b> Create one engine per session and register it with the session
/// (<see cref="Initialize"/>). All scripts share the global environment, as in cMUD.</para>
/// <para><b>Thread affinity.</b> The engine is not thread-safe. Every member except <see cref="RequestAbort"/> must be
/// called on the session's script thread, which is also where the engine calls back into <see cref="IClientHost"/>.
/// Timers (<c>azmud.after</c>, <c>azmud.every</c>, <c>azmud.wait</c>, <c>zs.wait</c>) are scheduled with
/// <see cref="IClientHost.Schedule"/>, which runs them on the script thread.</para>
/// <para><b>Compilation.</b> Script bodies are compiled once and cached by their text (LRU, see
/// <see cref="LuaEngineOptions.CacheCapacity"/>). Each execution runs in its own coroutine so that it can be
/// suspended by <c>azmud.wait</c> / <c>zs.wait</c> (cMUD <c>#WAIT</c>).</para>
/// <para><b>Errors</b> never escape as exceptions from <see cref="Execute"/>/<see cref="Evaluate"/>: they are reported
/// through <see cref="IClientHost.Error"/> (with the setting and line number) and <see cref="ScriptError"/>.</para>
/// <para><b>Safety.</b> Runaway scripts are stopped by instruction, time and memory limits; unsafe libraries are
/// removed (see <see cref="LuaEngineOptions.AllowedUnsafeFeatures"/>); <c>require</c>/<c>dofile</c> are confined
/// to <see cref="LuaEngineOptions.ScriptsDirectory"/>. .NET code is never exposed to scripts.</para>
/// </remarks>
public sealed partial class LuaScriptEngine : IScriptEngine, IDisposable
{
    /// <summary>Version string exposed to scripts as <c>azmud.version</c>.</summary>
    public const string ApiVersion = "1.0";

    private static readonly ScriptContext NoContext = new();
    private static readonly string[] PreludeFiles = ["01_core", "02_compat51", "03_objects", "04_zs", "05_azmud"];
    private static readonly Regex ErrorLocation = new(@"\A(?<chunk>[^\r\n]+?):(?<line>\d+): (?<msg>.*)\z", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private readonly Stack<LuaState> _states = new();
    private readonly Stack<Frame> _frames = new();
    private readonly LinkedList<CacheEntry> _lru = new();
    private readonly Dictionary<string, LinkedListNode<CacheEntry>> _cache = new(StringComparer.Ordinal);
    private readonly Dictionary<int, WaitingExecution> _waiting = new();

    private LuaState? _lua;
    private IClientHost? _host;
    private int _depth;
    private long _ticks;
    private long _maxTicks;
    private long _startTimestamp;
    private string? _limitMessage;
    private volatile bool _abortRequested;
    private volatile int _abortGeneration;
    private bool _disposed;

    // Registry references to prelude values.
    private int _spawnRef, _waitRef, _handleKeyRef, _objMetaRef, _objCacheRef;
    private int _jsonNullRef, _jsonArrayRef, _jsonObjectRef, _gmcpRef, _gmcpMetaRef, _fireTimerRef, _fireRoomRef;

    /// <summary>Creates an engine. Call <see cref="Initialize"/> (normally done by the session) before use.</summary>
    public LuaScriptEngine(LuaEngineOptions? options = null)
    {
        Options = options ?? new LuaEngineOptions();
    }

    /// <inheritdoc />
    public ScriptLanguage Language => ScriptLanguage.Lua;

    /// <summary>The engine's configuration.</summary>
    public LuaEngineOptions Options { get; }

    /// <summary>
    /// The zScript engine, used by <c>zs.cmd</c>, <c>zs.func</c>, <c>zs.sys</c>, <c>zs.execfunc</c> and <c>azmud.eval</c>.
    /// When null, <c>zs</c> still supports output, sending, variables and settings through a built-in fallback.
    /// </summary>
    public IZScriptBridge? Bridge { get; set; }

    /// <summary>The host the engine was initialized with.</summary>
    public IClientHost Host => _host ?? throw new InvalidOperationException("The Lua engine has not been initialized.");

    /// <summary>True after <see cref="Initialize"/>.</summary>
    public bool IsInitialized => _lua is not null;

    /// <summary>Raised (on the script thread) for every Lua error, in addition to <see cref="IClientHost.Error"/>.</summary>
    public event EventHandler<LuaScriptError>? ScriptError;

    /// <summary>Number of compiled script bodies currently cached.</summary>
    public int CachedScriptCount => _cache.Count;

    /// <summary>Total number of script bodies compiled so far (cache misses). Useful for diagnostics.</summary>
    public long CompileCount { get; private set; }

    /// <summary>Number of executions currently suspended by <c>azmud.wait</c> / <c>zs.wait</c>.</summary>
    public int WaitingCount => _waiting.Count;

    /// <summary>Creates the Lua state, installs the sandbox and the <c>zs</c>/<c>azmud</c> APIs.</summary>
    public void Initialize(IClientHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_lua is not null) throw new InvalidOperationException("The Lua engine is already initialized.");
        _host = host;
        _maxTicks = Options.MaxInstructions is { } max && Options.CheckInterval > 0 ? Math.Max(1, max / Options.CheckInterval) : 0;

        var L = new LuaState(openLibs: true) { Encoding = Encoding.UTF8 };
        _lua = L;
        EnginesByState[L.Handle] = this;
        L.NewTable();
        var natives = L.GetTop();
        RegisterNatives(L, natives);
        L.NewTable();
        var internals = L.GetTop();
        PushPreludeOptions(L);
        var opts = L.GetTop();

        var assembly = typeof(LuaScriptEngine).Assembly;
        foreach (var file in PreludeFiles)
        {
            using var stream = assembly.GetManifestResourceStream($"AzMud.Lua.Prelude.{file}.lua")
                ?? throw new InvalidOperationException($"Missing embedded Lua prelude '{file}'.");
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            if (L.LoadBuffer(ms.ToArray(), $"=[azmud {file}]", "t") != LuaStatus.OK)
                throw new InvalidOperationException("Lua prelude failed to compile: " + L.ToString(-1, false));
            L.PushCopy(natives);
            L.PushCopy(internals);
            L.PushCopy(opts);
            if (L.PCall(3, 0, 0) != LuaStatus.OK)
                throw new InvalidOperationException("Lua prelude failed: " + L.ToString(-1, false));
        }

        int Ref(string name)
        {
            L.GetField(internals, name);
            return L.Ref(LuaRegistry.Index);
        }
        _spawnRef = Ref("spawn");
        _waitRef = Ref("WAIT");
        _handleKeyRef = Ref("HANDLE");
        _objMetaRef = Ref("objmeta");
        _objCacheRef = Ref("objcache");
        _jsonNullRef = Ref("jsonnull");
        _jsonArrayRef = Ref("jsonarray");
        _jsonObjectRef = Ref("jsonobject");
        _gmcpRef = Ref("gmcp");
        _gmcpMetaRef = Ref("gmcpmeta");
        _fireTimerRef = Ref("firetimer");
        _fireRoomRef = Ref("fireroom");
        L.SetTop(0);

        RemoveStaleCallbackSettings();
    }

    /// <inheritdoc />
    public void Execute(string code, ScriptContext context) => Run(code, context);

    /// <summary>
    /// <see cref="IScriptEngine.Run"/>: executes a script body and returns its first return value as a .NET value (null,
    /// bool, long, double, string, <see cref="List{T}"/>, <see cref="Dictionary{TKey,TValue}"/> or <see cref="SettingItem"/>).
    /// Used for Lua-language functions (<see cref="FunctionSetting"/>), whose <c>return</c> gives the result. Returns
    /// null on error or if the script suspended itself (<c>azmud.wait</c>).
    /// </summary>
    /// <remarks>Captures (<c>%1..%n</c>, i.e. <see cref="ScriptContext.Args"/> from index 1) are passed to the chunk as <c>...</c>.</remarks>
    public object? Run(string code, ScriptContext context)
    {
        ArgumentNullException.ThrowIfNull(code);
        RequireState();
        context ??= NoContext;
        return RunNamed(code, context, Describe(context.Source));
    }

    /// <summary>
    /// Runs a line typed on the Lua command line (cMUD's Ctrl-` mode): an expression is evaluated and its value printed
    /// (like the Lua REPL); anything else is executed as a statement.
    /// </summary>
    public void ExecuteCommandLine(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var L = RequireState();
        var isExpression = L.LoadBuffer(Encoding.UTF8.GetBytes("return " + input), "=command line", "t") == LuaStatus.OK;
        L.Pop(1);
        var code = isExpression
            ? "local r = table.pack(" + input + "\n) if r.n > 0 then print(table.unpack(r, 1, r.n)) end"
            : input;
        RunNamed(code, new ScriptContext(), "command line");
    }

    private object? RunNamed(string code, ScriptContext context, string where)
    {
        var entry = GetCompiled(code, code, where);
        if (entry.CompileError is not null)
        {
            ReportSyntaxError(entry.CompileError, entry.ChunkLabel, context.Source, where);
            return null;
        }
        return Start(entry.Ref, context, where, entry.ChunkLabel, co => PushCaptures(co, context), wantResult: true);
    }

    /// <summary>
    /// Evaluates a Lua expression (or, failing that, a chunk whose <c>return</c> gives the value) and formats the result
    /// for zScript: nil → "", booleans → "1"/"0", tables → string lists/records.
    /// </summary>
    public string Evaluate(string expression, ScriptContext context)
    {
        ArgumentNullException.ThrowIfNull(expression);
        RequireState();
        context ??= NoContext;
        var where = context.Source is null ? "expression" : Describe(context.Source);
        var entry = GetCompiled("\u0001return " + expression, "return " + expression, where);
        if (entry.CompileError is not null)
        {
            var statements = GetCompiled(expression, expression, where);
            if (statements.CompileError is not null)
            {
                ReportSyntaxError(entry.CompileError, entry.ChunkLabel, context.Source, where);
                return "";
            }
            entry = statements;
        }
        var result = Start(entry.Ref, context, where, entry.ChunkLabel, co => PushCaptures(co, context), wantResult: true);
        return ZScriptValues.ToText(result);
    }

    /// <summary>
    /// Calls a global Lua function (dotted names such as <c>"mylib.onprompt"</c> are allowed) with .NET arguments and
    /// returns its first result. Errors are reported like script errors and yield null.
    /// </summary>
    public object? CallFunction(string name, params object?[] args)
    {
        ArgumentNullException.ThrowIfNull(name);
        RequireState();
        var L = CurrentState;
        var top = L.GetTop();
        try
        {
            L.PushGlobalTable();
            foreach (var part in name.Split('.'))
            {
                if (L.Type(-1) != LuaType.Table) { L.PushNil(); break; }
                L.PushString(part);
                L.RawGet(-2);
                L.Remove(-2);
            }
            if (L.Type(-1) != LuaType.Function)
            {
                Report(new LuaScriptError($"'{name}' is not a Lua function", null, $"call to {name}", null, null, false, false, null));
                return null;
            }
            var fref = L.Ref(LuaRegistry.Index);
            try
            {
                return Start(fref, NoContext, $"function {name}", null, co =>
                {
                    foreach (var a in args) PushValue(co, a);
                    return args.Length;
                }, wantResult: true);
            }
            finally
            {
                L.Unref(LuaRegistry.Index, fref);
            }
        }
        finally
        {
            L.SetTop(top);
        }
    }

    /// <summary>
    /// Signals an abort (cMUD: ESC pressed). <c>zs.aborted</c> / <c>azmud.aborted()</c> return true until the next
    /// top-level execution starts, and executions suspended by <c>wait</c> are cancelled. Safe to call from any thread.
    /// </summary>
    public void RequestAbort()
    {
        _abortRequested = true;
        Interlocked.Increment(ref _abortGeneration);
    }

    /// <summary><see cref="IScriptEngine.Abort"/>: the same as <see cref="RequestAbort"/>. Safe to call from any thread.</summary>
    public void Abort() => RequestAbort();

    /// <summary>Cancels timers and waits, removes settings that call Lua functions, and closes the Lua state.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var w in _waiting.Values) w.Timer?.Dispose();
        _waiting.Clear();
        DisposeTimers();
        UnsubscribeMap();
        RemoveCallbackSettings();
        if (_lua is not null)
        {
            EnginesByState.TryRemove(_lua.Handle, out _);
            _lua.Close();
            _lua = null;
        }
    }

    /// <summary>
    /// Replaces the Lua state with a fresh one: globals and <c>package.loaded</c> are emptied, compiled chunks,
    /// timers, suspended scripts and settings created with Lua functions are discarded. The host and options stay,
    /// so <see cref="Initialize"/> can rebuild the sandbox in place. Call from the script thread only.
    /// </summary>
    /// <exception cref="InvalidOperationException">A Lua script is currently running (including one suspended by <c>azmud.wait</c>).</exception>
    public void Reset()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var host = _host ?? throw new InvalidOperationException("The Lua engine has not been initialized.");
        if (_depth > 0 || _states.Count > 0 || _frames.Count > 0)
            throw new InvalidOperationException("cannot reload Lua while a Lua script is running");

        // Invalidate any completion that still belongs to a suspended script.
        RequestAbort();

        foreach (var w in _waiting.Values) w.Timer?.Dispose();
        _waiting.Clear();
        DisposeTimers();
        UnsubscribeMap();
        RemoveCallbackSettings();

        if (_lua is not null)
        {
            EnginesByState.TryRemove(_lua.Handle, out _);
            _lua.Close();
            _lua = null;
        }

        _lru.Clear();
        _cache.Clear();
        _natives.Clear();              // closure indices start over with the new state
        _handleItems.Clear();
        _handleItems.Add(null);
        _handles.Clear();
        _gmcpSeen.Clear();
        _mapListening = false;
        _subscribedMap = null;
        _nextTimerId = 0;
        _depth = 0;
        _ticks = 0;
        _maxTicks = 0;
        _startTimestamp = 0;
        _limitMessage = null;
        _abortRequested = false;
        CompileCount = 0;

        Initialize(host);
    }

    // ================================================================== execution core

    private sealed record Frame(ScriptContext Context, string Where, string? Chunk);

    private sealed class WaitingExecution
    {
        public required Frame Frame { get; init; }
        public required int Generation { get; init; }
        public IDisposable? Timer { get; set; }
    }

    private sealed class CacheEntry
    {
        public required string Key { get; init; }
        public required string ChunkLabel { get; init; }
        public int Ref { get; set; } = -1;
        public string? CompileError { get; set; }
    }

    /// <summary>The Lua thread currently running native code (or the main state at top level).</summary>
    private LuaState CurrentState => _states.Count > 0 ? _states.Peek() : _lua ?? throw new ObjectDisposedException(nameof(LuaScriptEngine));

    private ScriptContext CurrentContext => _frames.Count > 0 ? _frames.Peek().Context : NoContext;

    private LuaState RequireState()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _lua ?? throw new InvalidOperationException("The Lua engine has not been initialized.");
    }

    private CacheEntry GetCompiled(string key, string code, string where)
    {
        if (_cache.TryGetValue(key, out var node))
        {
            _lru.Remove(node);
            _lru.AddFirst(node);
            return node.Value;
        }
        var label = Truncate(where.Length > 0 ? where : "lua", 48);
        var L = CurrentState;
        var entry = new CacheEntry { Key = key, ChunkLabel = label };
        CompileCount++;
        if (L.LoadBuffer(Encoding.UTF8.GetBytes(code), "=" + label, "t") == LuaStatus.OK)
            entry.Ref = L.Ref(LuaRegistry.Index);
        else
        {
            entry.CompileError = ErrorText(L, -1);
            L.Pop(1);
        }
        _cache[key] = _lru.AddFirst(entry);
        while (_cache.Count > Math.Max(1, Options.CacheCapacity))
        {
            var last = _lru.Last!;
            _lru.RemoveLast();
            _cache.Remove(last.Value.Key);
            if (last.Value.Ref >= 0) L.Unref(LuaRegistry.Index, last.Value.Ref);
        }
        return entry;
    }

    private static int PushCaptures(LuaState co, ScriptContext context)
    {
        var args = context.Args;
        var n = Math.Max(0, args.Count - 1);
        if (n == 0) return 0;
        co.CheckStack(n + 2);
        for (var i = 1; i < args.Count; i++) co.PushString(args[i] ?? "");
        return n;
    }

    /// <summary>Starts a new execution of the function in registry slot <paramref name="funcRef"/> in its own coroutine.</summary>
    private object? Start(int funcRef, ScriptContext context, string where, string? chunk, Func<LuaState, int>? pushArgs, bool wantResult)
    {
        if (_depth >= Options.MaxNestingDepth)
        {
            Report(new LuaScriptError($"scripts are nested too deeply ({Options.MaxNestingDepth} levels); is an alias or event calling itself?",
                context.Source, where, null, null, false, false, null));
            return null;
        }
        var L = CurrentState;
        var top = L.GetTop();
        L.CheckStack(8);
        L.RawGetInteger(LuaRegistry.Index, _spawnRef);
        L.RawGetInteger(LuaRegistry.Index, funcRef);
        if (L.PCall(1, 1, 0) != LuaStatus.OK)
        {
            var msg = ErrorText(L, -1);
            L.SetTop(top);
            Report(new LuaScriptError(msg, context.Source, where, null, null, false, false, null));
            return null;
        }
        var co = L.ToThread(-1);
        var nargs = 0;
        try
        {
            nargs = pushArgs?.Invoke(co) ?? 0;
        }
        catch (Exception ex)
        {
            L.SetTop(top);
            Report(new LuaScriptError(ex.Message, context.Source, where, null, null, false, false, null));
            return null;
        }
        return Resume(L, co, top, nargs, new Frame(context, where, chunk), wantResult);
    }

    /// <summary>Resumes <paramref name="co"/> (which is at <c>top + 1</c> on <paramref name="L"/>'s stack) and handles the outcome.</summary>
    private object? Resume(LuaState L, LuaState co, int top, int nargs, Frame frame, bool wantResult)
    {
        _frames.Push(frame);
        _depth++;
        if (_depth == 1) BeginTopLevel();
        object? result = null;
        try
        {
            var status = co.Resume(L, nargs, out var nres);
            switch (status)
            {
                case LuaStatus.OK:
                    if (wantResult && nres > 0) result = ToObjectSafe(co, co.GetTop() - nres + 1);
                    break;
                case LuaStatus.Yield:
                    Suspend(L, co, top, nres, frame);
                    break;
                default:
                    ReportRuntimeError(L, co, frame);
                    break;
            }
        }
        finally
        {
            _depth--;
            _frames.Pop();
            L.SetTop(top);
        }
        return result;
    }

    private void BeginTopLevel()
    {
        _ticks = 0;
        _limitMessage = null;
        _abortRequested = false;
        _startTimestamp = Stopwatch.GetTimestamp();
        SyncGmcp();
        CheckMapSubscription();
    }

    private object? ToObjectSafe(LuaState L, int index)
    {
        try
        {
            return ToObject(L, index);
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private void Suspend(LuaState L, LuaState co, int top, int nres, Frame frame)
    {
        var first = co.GetTop() - nres + 1;
        if (nres < 1 || !IsRegistryValue(co, first, _waitRef))
        {
            Report(new LuaScriptError("attempt to yield from outside a coroutine (use azmud.wait to pause a script)",
                frame.Context.Source, frame.Where, null, null, false, false, null));
            return;
        }
        var seconds = nres >= 2 && co.Type(first + 1) == LuaType.Number ? co.ToNumber(first + 1) : 0;
        co.Pop(nres);
        L.PushCopy(top + 1);
        var threadRef = L.Ref(LuaRegistry.Index);
        var waiting = new WaitingExecution { Frame = frame, Generation = _abortGeneration };
        _waiting[threadRef] = waiting;
        waiting.Timer = Host.Schedule(TimeSpan.FromSeconds(Math.Max(0, seconds)), () => ResumeWaiting(threadRef));
    }

    private void ResumeWaiting(int threadRef)
    {
        if (_lua is null || !_waiting.Remove(threadRef, out var waiting)) return;
        var L = CurrentState;
        var top = L.GetTop();
        L.RawGetInteger(LuaRegistry.Index, threadRef);
        L.Unref(LuaRegistry.Index, threadRef);
        if (waiting.Generation != _abortGeneration)
        {
            L.SetTop(top);
            return; // cancelled by RequestAbort
        }
        var co = L.ToThread(-1);
        Resume(L, co, top, 0, waiting.Frame, wantResult: false);
    }

    // ================================================================== limits

    /// <summary>Called by the Lua limit hook every <see cref="LuaEngineOptions.CheckInterval"/> instructions.</summary>
    private int NativeOver(LuaState L)
    {
        _ticks++;
        if (_limitMessage is null)
        {
            if (_maxTicks > 0 && _ticks > _maxTicks)
                _limitMessage = $"script stopped: it exceeded the limit of {Options.MaxInstructions:N0} instructions (is it stuck in an endless loop?)";
            else if (Options.TimeLimit is { } limit && (_ticks & 7) == 0 && Stopwatch.GetElapsedTime(_startTimestamp) > limit)
                _limitMessage = $"script stopped: it ran for longer than {limit.TotalSeconds:0.###} seconds (is it stuck in an endless loop?)";
            else if (Options.MemoryLimitBytes is { } mem && (_ticks & 15) == 0 && LuaMemory(L) > mem)
            {
                L.GarbageCollector(LuaGC.Collect, 0);
                if (LuaMemory(L) > mem)
                    _limitMessage = $"script stopped: Lua memory use exceeded {mem / (1024 * 1024)} MB";
            }
        }
        if (_limitMessage is null) return 0;
        L.PushString(_limitMessage);
        return 1;
    }

    private static long LuaMemory(LuaState L) =>
        (long)L.GarbageCollector(LuaGC.Count, 0) * 1024 + L.GarbageCollector(LuaGC.Countb, 0);

    // ================================================================== error reporting

    private void ReportRuntimeError(LuaState L, LuaState co, Frame frame)
    {
        var message = ErrorText(co, -1);
        string? traceback = null;
        try
        {
            L.Traceback(co, 0);
            traceback = L.ToString(-1, false);
            L.Pop(1);
        }
        catch
        {
            // traceback is best effort
        }
        var (text, line, chunk) = SplitLocation(message, frame.Chunk);
        var limit = _limitMessage is not null && message.Contains(_limitMessage, StringComparison.Ordinal);
        Report(new LuaScriptError(text, frame.Context.Source, frame.Where, line, chunk, false, limit, traceback));
    }

    private void ReportSyntaxError(string message, string chunk, SettingItem? source, string where)
    {
        var (text, line, otherChunk) = SplitLocation(message, chunk);
        Report(new LuaScriptError(text, source, where, line, otherChunk, true, false, null));
    }

    private static (string Text, int? Line, string? Chunk) SplitLocation(string message, string? chunk)
    {
        var m = ErrorLocation.Match(message);
        if (!m.Success) return (message, null, null);
        var line = int.Parse(m.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture);
        var c = m.Groups["chunk"].Value;
        return (m.Groups["msg"].Value, line, c == chunk ? null : c);
    }

    private void Report(LuaScriptError error)
    {
        ScriptError?.Invoke(this, error);
        var text = error.FormattedMessage;
        if (Options.IncludeTraceback && error.Traceback is { Length: > 0 } tb) text += "\n" + tb;
        _host?.Error(text);
    }

    private static string ErrorText(LuaState L, int index) => L.Type(index) switch
    {
        LuaType.String => L.ToString(index, false) ?? "",
        LuaType.Number => L.IsInteger(index) ? L.ToInteger(index).ToString(System.Globalization.CultureInfo.InvariantCulture) : ZScriptValues.FormatNumber(L.ToNumber(index)),
        LuaType.Nil => "nil",
        var t => $"(error object is a {t.ToString().ToLowerInvariant()} value)",
    };

    /// <summary>Describes a setting for messages, e.g. <c>trigger "^You are hungry" (Food)</c>.</summary>
    internal string Describe(SettingItem? item)
    {
        if (item is null) return "";
        var name = item switch
        {
            Trigger t => $"trigger \"{(t.Name.Length > 0 ? t.Name : t.Pattern)}\"",
            Alarm a => $"alarm \"{(a.Name.Length > 0 ? a.Name : a.TimeSpec)}\"",
            Alias a => $"alias \"{a.Name}\"",
            EventSetting e => e.Name.Length > 0 ? $"event \"{e.EventName}\" ({e.Name})" : $"event \"{e.EventName}\"",
            FunctionSetting f => $"function \"{f.Name}\"",
            MenuItem m => $"menu \"{(m.Name.Length > 0 ? m.Name : m.Caption)}\"",
            Macro m => $"key \"{m.Key}\"",
            Button b => $"button \"{(b.Name.Length > 0 ? b.Name : b.Caption)}\"",
            _ => $"{KindName(item)} \"{item.Name}\"",
        };
        var cls = item.ClassPath;
        return cls.Length > 0 ? $"{name} ({cls})" : name;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 3)] + "...";

    private bool IsRegistryValue(LuaState L, int index, int reference)
    {
        index = L.AbsIndex(index);
        L.RawGetInteger(LuaRegistry.Index, reference);
        var equal = L.RawEqual(index, -1);
        L.Pop(1);
        return equal;
    }
}
