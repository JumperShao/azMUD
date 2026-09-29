using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.Core.Text;
using AMud.ZScript.Functions;
using AMud.ZScript.Patterns;
using AMud.ZScript.Runtime;
using AMud.ZScript.Syntax;

namespace AMud.ZScript;

/// <summary>Options for <see cref="ZScriptEngine"/>.</summary>
public sealed class ZScriptOptions
{
    /// <summary>Clock used by <c>%time</c>, <c>%secs</c> and friends (tests substitute a fake).</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Random source for <c>%random</c>, <c>%dice</c>... (tests pass a seeded one).</summary>
    public Random Random { get; init; } = Random.Shared;

    /// <summary>Accept zMUD's single <c>&amp;</c>/<c>|</c> as AND/OR in expressions (cMUD does not).</summary>
    public bool ZMudLogicalOperators { get; init; }

    /// <summary>The cMUD version reported by <c>%version</c> (3.34 → 334).</summary>
    public int CompatibleVersion { get; init; } = 334;

    /// <summary>Report syntax errors of scripts through <see cref="IClientHost.Error"/> the first time they run.</summary>
    public bool ReportSyntaxErrors { get; init; } = true;

    /// <summary>Maximum iterations of a #WHILE/#UNTIL loop before it is aborted (cMUD would hang).</summary>
    public int MaxLoopIterations { get; init; } = 1_000_000;

    /// <summary>Directory that #FILE, #READ and #SEND files are confined to (cMUD's data directory).</summary>
    public string DataDirectory { get; init; } = Environment.CurrentDirectory;
}

/// <summary>
/// The zScript (cMUD dialect) engine: script execution (<see cref="IScriptEngine"/>), command-line processing
/// (<see cref="ICommandProcessor"/>: aliases, #commands, speedwalks, variable expansion) and trigger pattern
/// compilation (<see cref="IPatternCompiler"/>). Also the public API used by other engines (Lua's <c>zs</c> object):
/// see <c>src/AMud.ZScript/README.md</c>.
/// </summary>
/// <remarks>All members must be called on the host's script thread.</remarks>
public sealed class ZScriptEngine : IScriptEngine, ICommandProcessor, IPatternCompiler
{
    private readonly Dictionary<(string Text, SyntaxChars Chars), ParsedScript> _scripts = new();
    private readonly ConditionalWeakTable<ParsedScript, object> _reported = new();
    private readonly HashSet<string> _warned = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<Task> _pending = new();
    private readonly long _startTimestamp;
    private Dictionary<string, Alias>? _aliasIndex;
    private Profile? _aliasProfile;
    private long _aliasIndexBuilt;
    private Profile? _directionsProfile;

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

    /// <summary>Speedwalk directions (#DIR).</summary>
    public DirectionTable Directions
    {
        get
        {
            if (!ReferenceEquals(_directionsProfile, Profile))
            {
                _directions.Load(Profile);
                _directionsProfile = Profile;
            }
            return _directions;
        }
    }

    private readonly DirectionTable _directions = new();

    /// <summary>The default class for new settings (<c>#CLASS name</c>); null = the root.</summary>
    public ClassFolder? DefaultClass { get; internal set; }

    /// <summary>False after <c>#VERBATIM 0</c>: command-line input is sent without parsing.</summary>
    public bool ParsingEnabled { get; internal set; } = true;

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
    internal readonly Dictionary<string, int> Sections = new(StringComparer.OrdinalIgnoreCase);
    internal readonly HashSet<string> SortedLists = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Stack<SyntaxChars> SyntaxStack = new();
    internal readonly Dictionary<string, Action> Waiters = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<int, Action> ThreadStopHandlers = new();
    internal int GagCounter;
    internal List<string>? RecordedCommands;
    internal int RoomMode;
    internal Trigger? LastTrigger;
    internal SettingItem? LastSuspended;
    internal DateTimeOffset? ConnectedSince;

    /// <summary>Raised when a script thread ends.</summary>
    internal event Action<ScriptThread>? ThreadFinished;

    internal void OnThreadFinished(ScriptThread thread) => ThreadFinished?.Invoke(thread);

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
        if (ThreadStopHandlers.TryGetValue(thread.Id, out var stop)) stop();
        return true;
    }

    // ================================================================== IScriptEngine

    public void Initialize(IClientHost host)
    {
        Host = host;
        InvalidateCaches();
    }

    /// <summary>Drops cached lookups of aliases and variables (call after bulk changes to the settings tree).</summary>
    public void InvalidateCaches()
    {
        _aliasIndex = null;
        Variables.Invalidate();
        _directionsProfile = null;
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
        ReportDiagnostics(script, context.Source);
        var frame = new ExecutionFrame(context, null);
        if (context.Line is { } line) RememberLine(line.Line.Text);
        AssignNamedCaptures(context, frame);
        return Track(RunRootAsync(script.Root, frame));
    }

    public string Evaluate(string expression, ScriptContext context) => EvaluateExpression(expression, context).AsString();

    // ================================================================== ICommandProcessor

    public void ProcessInput(string input, ScriptContext? context = null) => _ = ProcessInputAsync(input, context);

    /// <summary>Processes command-line input; the task completes when all resulting scripts end.</summary>
    public Task ProcessInputAsync(string input, ScriptContext? context = null)
    {
        var host = Host ?? throw new InvalidOperationException("The engine is not initialized.");
        var chars = SyntaxChars.From(Profile.Syntax);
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
        Push(LastInputs, input);
        var script = GetScript(input, chars);
        ReportDiagnostics(script, null);
        var frame = new ExecutionFrame(context ?? new ScriptContext(), null);
        return Track(RunRootAsync(script.Root, frame));
    }

    // ================================================================== IPatternCompiler

    public Regex Compile(string pattern, TriggerPatternType type, bool caseSensitive) => Patterns.Compile(pattern, type, caseSensitive);

    /// <summary>Translates a pattern without compiling it (for diagnostics and tests).</summary>
    public TranslatedPattern TranslatePattern(string pattern, TriggerPatternType type) =>
        type == TriggerPatternType.Regex ? Patterns.Compiler.TranslateRegex(pattern) : Patterns.Compiler.Translate(pattern);

    // ================================================================== public API (Lua "zs" object)

    /// <summary>Parses a script (cached). Stored scripts use the default special characters.</summary>
    public ParsedScript Parse(string code, bool commandLine = false) =>
        GetScript(code, commandLine ? SyntaxChars.From(Profile.Syntax) : SyntaxChars.Default);

    /// <summary>Evaluates an expression (<c>zs.eval</c>).</summary>
    public ZValue EvaluateExpression(string expression, ScriptContext? context = null)
    {
        var frame = new ExecutionFrame(context ?? new ScriptContext(), null);
        frame.PushScope();
        var (expr, _) = ScriptParser.ParseExpressionText(expression, null, Options.ZMudLogicalOperators);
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
        var frame = new ExecutionFrame(context ?? new ScriptContext(), null);
        frame.PushScope();
        var parser = new ScriptParser(text);
        return Guard(() => ZValue.FromString(Evaluator.Render(parser.ParseTemplate(0, text.Length), frame))).AsString();
    }

    /// <summary>Calls a built-in <c>%function</c> (<c>zs.func.name(...)</c>) with already-evaluated arguments.</summary>
    public ZValue CallFunction(string name, IReadOnlyList<ZValue> args, ScriptContext? context = null)
    {
        name = name.TrimStart('%');
        var info = FunctionTable.Find(name) ?? throw new ArgumentException($"Unknown function %{name}", nameof(name));
        if (info.Handler is null) throw new NotSupportedException($"%{info.Name} is not implemented yet");
        var frame = new ExecutionFrame(context ?? new ScriptContext(), null);
        frame.PushScope();
        var funcArgs = args.Select(a => new FuncArg(null, Quote(a.AsString()), 0)).ToList();
        return Guard(() => info.Handler(new FunctionContext(this, Evaluator, frame, info, funcArgs)));
    }

    /// <summary>Calls a user function defined with #FUNCTION/#VARFUNC (<c>zs.execfunc</c>).</summary>
    public ZValue CallUserFunction(string name, IReadOnlyList<ZValue> args, ScriptContext? context = null)
    {
        var frame = new ExecutionFrame(context ?? new ScriptContext(), null);
        frame.PushScope();
        var v = Variables.Find(name.TrimStart('@'), frame) ?? throw new ArgumentException($"Unknown function @{name}", nameof(name));
        return Guard(() => CallUserFunction(v, args.Select(a => a.AsString()).ToList(), frame, textContext: false));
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
        var frame = new ExecutionFrame(context ?? new ScriptContext(), null);
        return Track(RunStatementRootAsync(stmt, frame));
    }

    /// <summary>Names of all known commands (without <c>#</c>).</summary>
    public static IEnumerable<string> CommandNames => Commands.CommandTable.All.Select(c => c.Name);

    /// <summary>Names of all known functions (without <c>%</c>).</summary>
    public static IEnumerable<string> FunctionNames => FunctionTable.All.Select(f => f.Name);

    /// <summary>Reads a predefined <c>%variable</c> (<c>zs.sys.name</c>).</summary>
    public ZValue GetPredefined(string name, ScriptContext? context = null) =>
        Predefined.Get(name.TrimStart('%').ToLowerInvariant(), new ExecutionFrame(context ?? new ScriptContext(), null));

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
            EndThread(frame);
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
    }

    private static string Describe(SettingItem? source) => source switch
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
        var key = (code, chars);
        if (_scripts.TryGetValue(key, out var cached)) return cached;
        var parsed = ScriptParser.Parse(code, chars, Options.ZMudLogicalOperators);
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
        foreach (var d in script.Errors) ReportError($"{Describe(source)}syntax {d}");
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
            Push(LastCommands, line);
            RecordedCommands?.Add(line);
            Host?.Send(line);
            if (line.Length > 0 && Directions.IsMovement(line)) Host?.Map?.NotifyMove(line.Trim());
            Speedwalk.OnCommandSent(line);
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
            if (f?.Line is { } ctx) ctx.InsertAfter.Add(line);
            else Host?.Echo(line);
        }
    }

    // ================================================================== variables and captures

    internal void OnVariableCreated(Variable v)
    {
        Patterns.OnVariableChanged(VariableStore.BaseName(v.Name));
        Host?.NotifySettingsChanged(v);
        if (Patterns.IsPatternVariable(VariableStore.BaseName(v.Name))) Host?.NotifySettingsChanged(null);
    }

    internal void OnVariableChanged(Variable v)
    {
        var name = VariableStore.BaseName(v.Name);
        Patterns.OnVariableChanged(name);
        Host?.NotifySettingsChanged(v);
        if (Patterns.IsPatternVariable(name)) Host?.NotifySettingsChanged(null);
    }

    /// <summary>Called when a setting is added or removed by a command.</summary>
    internal void OnSettingsChanged(SettingItem? item)
    {
        _aliasIndex = null;
        if (item is Variable or ClassFolder or null) Variables.Invalidate();
        Host?.NotifySettingsChanged(item);
    }

    /// <summary>
    /// Assigns trigger captures that target variables (<c>&amp;var</c>, regex <c>(?Var:...)</c>): the host passes them as
    /// named captures with the <see cref="PatternCompiler.CaptureVariablePrefix"/> prefix.
    /// </summary>
    private void AssignNamedCaptures(ScriptContext context, ExecutionFrame frame)
    {
        foreach (var (key, value) in context.Named)
        {
            if (PatternCompiler.DecodeCaptureVariable(key) is not { } path) continue;
            Interpreter.AssignTarget(path, value, frame);
        }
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
    /// Substitutes the creating script's <c>%1..%99</c> and defined <c>$locals</c> into text that will be stored in
    /// a setting (CommandStore arguments), and reduces zMUD's <c>%%</c> to <c>%</c>.
    /// </summary>
    internal string SubstituteStored(string raw, ExecutionFrame f)
    {
        if (raw.IndexOf('%') < 0 && raw.IndexOf('$') < 0) return raw;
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
            if (c == '%' && i + 1 < raw.Length)
            {
                if (raw[i + 1] == '%')
                {
                    sb.Append('%');
                    i++;
                    continue;
                }
                var j = i + 1;
                while (j < raw.Length && j - i <= 2 && char.IsAsciiDigit(raw[j])) j++;
                if (j > i + 1 && int.TryParse(raw.AsSpan(i + 1, j - i - 1), out var n) && n >= 1 && n < args.Count)
                {
                    sb.Append(args[n]);
                    i = j - 1;
                    continue;
                }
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

    // ================================================================== aliases

    /// <summary>Finds an enabled alias by name (a parameter list in the setting name is ignored).</summary>
    internal Alias? FindAlias(string name)
    {
        if (_aliasIndex is null || !ReferenceEquals(_aliasProfile, Profile) ||
            System.Diagnostics.Stopwatch.GetElapsedTime(_aliasIndexBuilt) > TimeSpan.FromSeconds(1))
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

    // ================================================================== user functions

    internal ZValue CallUserFunction(string path, IReadOnlyList<FuncArg> args, ExecutionFrame f, bool textContext)
    {
        var v = Variables.Find(path, f);
        if (v is null)
        {
            WarnOnce("ufunc:" + path, $"Unknown function @{path}");
            return ZValue.Null;
        }
        var values = args.Select(a => Evaluator.FuncArgValue(a, ParamKind.String, f).AsString()).ToList();
        return CallUserFunction(v, values, f, textContext);
    }

    /// <summary>
    /// Calls a function stored in a variable of type <see cref="VariableType.Expression"/>: a script function
    /// (#FUNCTION, result from #RETURN/#RESULT) or an inline expression (#VARFUNC).
    /// </summary>
    internal ZValue CallUserFunction(Variable v, IReadOnlyList<string> values, ExecutionFrame caller, bool textContext)
    {
        if (v.Type != VariableType.Expression) return Variables.Read(v);
        var parameters = VariableStore.DeclaredParameters(v.Name);
        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < parameters.Count; i++) named[parameters[i]] = i < values.Count ? values[i] : "";
        var args = new List<string>(values.Count + 1) { string.Join(' ', values) };
        args.AddRange(values);
        var ctx = new ScriptContext { Args = args, Named = named, Line = caller.Line, Source = v };
        var frame = new ExecutionFrame(ctx, caller, v) { IsFunction = true };
        try
        {
            return RunUserFunction(v, frame, textContext);
        }
        catch (ZScriptRuntimeException ex) when (ex.Setting is null)
        {
            ex.Setting = v;
            throw;
        }
    }

    private ZValue RunUserFunction(Variable v, ExecutionFrame frame, bool textContext)
    {
        var body = v.Value ?? "";
        if (IsScriptFunction(body))
        {
            var run = Interpreter.RunBlockAsync(GetScript(body).Root, frame);
            if (run.IsCompleted) run.GetAwaiter().GetResult();
            else Track(run.AsTask());
            return frame.Result ?? ZValue.Null;
        }
        frame.PushScope();
        var template = GetTemplate(body);
        var expanded = Evaluator.Render(template, frame);
        if (textContext) return ZValue.FromString(expanded);
        var expr = GetExpression(expanded);
        return expr is null ? ZValue.FromString(expanded) : Evaluator.Eval(expr, frame);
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
        if (_expressions.TryGetValue(text, out var e)) return e;
        if (_expressions.Count > 2000) _expressions.Clear();
        return _expressions[text] = new ScriptParser(text, null) { ZMudLogicalOperators = Options.ZMudLogicalOperators }.TryParseExpression(0, text.Length, report: false);
    }

    /// <summary>A function body is a script (not an inline expression) if it has several statements or starts with a command or assignment.</summary>
    internal bool IsScriptFunction(string body)
    {
        var script = GetScript(body);
        return script.Root.Statements.Count != 1 || script.Root.Statements[0] is not TextStatement;
    }
}
