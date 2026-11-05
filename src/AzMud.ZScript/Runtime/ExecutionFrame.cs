using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.ZScript.Runtime;

/// <summary>How a statement or block finished.</summary>
public enum Flow
{
    /// <summary>Continue with the next statement.</summary>
    Normal,
    /// <summary><c>#BREAK</c>: leave the innermost loop.</summary>
    Break,
    /// <summary><c>#CONTINUE</c>: next iteration of the innermost loop.</summary>
    Continue,
    /// <summary><c>#ABORT</c>: stop the current block (the enclosing #IF, #LOOP... or the top-level line).</summary>
    Abort,
    /// <summary><c>#ABORT all</c>: stop every running script level, including callers.</summary>
    AbortAll,
    /// <summary><c>#EXIT</c>: leave the current script (alias, trigger...) and return to the caller.</summary>
    Exit,
    /// <summary><c>#RETURN</c>: leave the current function (like #EXIT outside a function).</summary>
    Return,
}

/// <summary>One active loop (#LOOP, #FORALL, #nnn...): its index value and, for #LOOPDB, key and value.</summary>
internal sealed class LoopState
{
    public ZValue Value;
    public ZValue Key;
    public ZValue Val;
}

/// <summary>
/// Results of the dialogs (<c>%prompt</c>, <c>%pick</c>, <c>%yesno</c>) a statement has already shown. Expression
/// evaluation is synchronous, so a function whose dialog is still open throws <see cref="PendingDialogException"/>;
/// the statement runner waits for the dialog and then runs the statement again, and the function calls take their
/// results from here in order.
/// </summary>
internal sealed class DialogReplay
{
    public List<object?> Results { get; } = new();

    /// <summary>Index of the next result to hand out during the current run of the statement.</summary>
    public int Next { get; set; }
}

/// <summary>Thrown by a dialog function whose dialog has not been answered yet (see <see cref="DialogReplay"/>).</summary>
internal sealed class PendingDialogException(Task<object?> task) : Exception("A dialog is waiting for the user.")
{
    public Task<object?> Task { get; } = task;
}

/// <summary>
/// A script's hold on incoming MUD data (<see cref="IClientHost.HoldIncomingData"/>): taken at the first time-slice yield,
/// released when the script waits for real or ends.
/// </summary>
internal sealed class IncomingHold
{
    public IDisposable? Handle { get; set; }

    /// <summary>True while the script is parked in a time-slice yield (it has not finished running).</summary>
    public bool InYield { get; set; }

    public void Release()
    {
        var handle = Handle;
        Handle = null;
        handle?.Dispose();
    }
}

/// <summary>A script thread (created by #WAIT and friends, or #THREAD).</summary>
internal sealed class ScriptThread
{
    private static int _nextId;

    public ScriptThread(string name)
    {
        Id = Interlocked.Increment(ref _nextId);
        Name = name;
    }

    public int Id { get; }
    public string Name { get; set; }
    public bool Stopped { get; set; }
    public bool Suspended { get; set; }
    public Action? ResumeAction { get; set; }

    /// <summary>What started the thread (<c>trigger "x"</c>, <c>alias "y"</c>), for the debugger.</summary>
    public string? Origin { get; set; }
}

/// <summary>
/// The state of one script invocation (a trigger, alias, event, function, command line...): its context
/// (parameters, named parameters, the triggering line), local variable scopes, loop stack, function result
/// and captured output.
/// </summary>
internal sealed class ExecutionFrame
{
    private readonly List<Dictionary<string, ZValue>> _scopes = new();

    public ExecutionFrame(ScriptContext context, ExecutionFrame? caller, SettingItem? source = null)
    {
        Context = context;
        Caller = caller;
        Source = source ?? context.Source ?? caller?.Source;
        Depth = (caller?.Depth ?? 0) + 1;
        Capture = caller?.Capture;
        Thread = caller?.Thread;
        OutputWindow = caller?.OutputWindow;
        AbortGeneration = caller?.AbortGeneration ?? 0;
        Hold = caller?.Hold ?? new IncomingHold();
    }

    /// <summary>
    /// The host's hold on incoming MUD data taken when this script (the root frame and the frames it calls) yielded in
    /// the middle of running (<see cref="IClientHost.HoldIncomingData"/>). #THREAD gives its thread its own.
    /// </summary>
    public IncomingHold Hold { get; set; }

    /// <summary>What the debugger calls a root script with no setting ("command line").</summary>
    public string? Label { get; set; }

    /// <summary>
    /// The engine's abort generation when the root script started (<see cref="ZScriptEngine.Abort"/> increments the
    /// engine's counter, which stops every frame started before it).
    /// </summary>
    public long AbortGeneration { get; set; }

    public ScriptContext Context { get; }

    public ExecutionFrame? Caller { get; }

    /// <summary>The setting that runs this script (for class-relative variable lookup).</summary>
    public SettingItem? Source { get; }

    public int Depth { get; }

    public List<LoopState> Loops { get; } = new();

    /// <summary>Set by #RETURN / #RESULT.</summary>
    public ZValue? Result { get; set; }

    public bool IsFunction { get; init; }

    /// <summary>Sub-patterns from the last <c>=~</c> (for <c>%pat</c>).</summary>
    public IReadOnlyList<string> PatCaptures { get; set; } = [];

    /// <summary>When set (inside <c>%exec</c>), text that would be sent to the MUD is collected here.</summary>
    public List<string>? Capture { get; set; }

    public ScriptThread? Thread { get; set; }

    /// <summary>The alias running in this frame.</summary>
    public Alias? ExpandingAlias { get; init; }

    public IReadOnlyList<string> Args => Context.Args;

    /// <summary>For aliases: <c>%-n</c> values (index n = text from argument n on, with original spacing).</summary>
    public IReadOnlyList<string>? RestArgs { get; init; }

    public LineContext? Line => LineOverride ?? Context.Line;

    /// <summary>The line matched by #WAITFOR, used as %line and for #SAY after the wait.</summary>
    public LineContext? LineOverride { get; set; }

    /// <summary>
    /// Inside #EXECWIN name / <c>name:command</c> for a named (child) window of this session: #ECHO, #SAY, #SHOW and
    /// #CLR act on that window.
    /// </summary>
    public string? OutputWindow { get; set; }

    // ------------------------------------------------------------------ dialog replay (%prompt, %pick, %yesno)

    private List<DialogReplay?>? _replays;

    /// <summary>Number of statements of this frame that are running (nested blocks increase it).</summary>
    public int StatementDepth { get; private set; }

    /// <summary>Called when a statement starts; returns its depth.</summary>
    public int EnterStatement() => ++StatementDepth;

    /// <summary>Called when the statement at <paramref name="depth"/> ends: its dialog results are dropped.</summary>
    public void ExitStatement(int depth)
    {
        TruncateReplays(depth - 1);
        StatementDepth = depth - 1;
    }

    /// <summary>Drops the dialog results of statements nested deeper than <paramref name="depth"/>.</summary>
    public void TruncateReplays(int depth)
    {
        if (_replays is { } r && r.Count > depth) r.RemoveRange(depth, r.Count - depth);
    }

    /// <summary>The dialog results of the statement at <paramref name="depth"/> (created on first use).</summary>
    public DialogReplay ReplayAt(int depth)
    {
        _replays ??= new List<DialogReplay?>();
        while (_replays.Count < depth) _replays.Add(null);
        return _replays[depth - 1] ??= new DialogReplay();
    }

    /// <summary>
    /// The dialog results of the innermost running statement that can suspend and re-run (function bodies defer to
    /// the statement that called them), or null when there is none (an expression evaluated by the host).
    /// </summary>
    public DialogReplay? ActiveReplay()
    {
        for (var f = this; f is not null; f = f.Caller)
        {
            if (!f.IsFunction) return f.StatementDepth > 0 ? f.ReplayAt(f.StatementDepth) : null;
        }
        return null;
    }

    // ------------------------------------------------------------------ locals

    public void PushScope() => _scopes.Add(new Dictionary<string, ZValue>(StringComparer.OrdinalIgnoreCase));

    public void PopScope()
    {
        if (_scopes.Count > 0) _scopes.RemoveAt(_scopes.Count - 1);
    }

    /// <summary>Looks up <c>$name</c>: block scopes (innermost first), then the context's locals, then named parameters.</summary>
    public bool TryGetLocal(string name, out ZValue value)
    {
        for (var i = _scopes.Count - 1; i >= 0; i--)
            if (_scopes[i].TryGetValue(name, out value)) return true;
        if (Context.Locals.TryGetValue(name, out var o))
        {
            value = o switch
            {
                ZValue z => z,
                null => ZValue.Null,
                long l => l,
                int n => n,
                double d => d,
                bool b => b,
                _ => ZValue.FromString(o.ToString()),
            };
            return true;
        }
        if (Context.Named.TryGetValue(name, out var s))
        {
            value = s;
            return true;
        }
        value = ZValue.Null;
        return false;
    }

    public bool IsLocalDefined(string name) => TryGetLocal(name, out _);

    /// <summary>Whether any <c>$name</c> is defined here: a block scope's, the context's locals or named parameters.</summary>
    public bool HasLocals => _scopes.Any(s => s.Count > 0) || Context.Locals.Count > 0 || Context.Named.Count > 0;

    /// <summary>Assigns <c>$name</c>: updates the scope that defines it, or defines it in the innermost scope.</summary>
    public void SetLocal(string name, ZValue value)
    {
        for (var i = _scopes.Count - 1; i >= 0; i--)
        {
            if (!_scopes[i].ContainsKey(name)) continue;
            _scopes[i][name] = value;
            return;
        }
        if (Context.Locals.ContainsKey(name) || _scopes.Count == 0)
        {
            Context.Locals[name] = value;
            return;
        }
        _scopes[^1][name] = value;
    }

    /// <summary>Declares <c>$name</c> in the innermost scope (#LOCAL).</summary>
    public void DeclareLocal(string name, ZValue value)
    {
        if (_scopes.Count == 0) Context.Locals[name] = value;
        else _scopes[^1][name] = value;
    }

    // ------------------------------------------------------------------ %exp

    private List<ZValue?[]>? _expressions;

    /// <summary>Records an evaluated expression (index 0) and its parenthesised sub-expressions (1..n) for %exp.</summary>
    public void RecordExpression(ZValue?[] values)
    {
        _expressions ??= new List<ZValue?[]>();
        _expressions.Add(values);
        if (_expressions.Count > 16) _expressions.RemoveAt(0);
    }

    /// <summary>
    /// The recorded expression <paramref name="level"/> steps back (0 = the last one evaluated), searching this frame
    /// and then the frames that called it; null if there is none.
    /// </summary>
    public ZValue?[]? RecordedExpression(int level)
    {
        for (var f = this; f is not null; f = f.Caller)
        {
            var list = f._expressions;
            if (list is null) continue;
            if (level < list.Count) return list[^(level + 1)];
            level -= list.Count;
        }
        return null;
    }

    // ------------------------------------------------------------------ loops

    /// <summary>
    /// The loop <paramref name="depth"/> levels in from the outermost one, counting loops in caller frames first.
    /// cMUD 3.34's %i is the outermost loop counter and %j the next one in.
    /// </summary>
    public LoopState? OuterLoop(int depth = 0)
    {
        var frames = new List<ExecutionFrame>();
        for (var f = this; f is not null; f = f.Caller) frames.Add(f);
        for (var i = frames.Count - 1; i >= 0; i--)
        {
            var loops = frames[i].Loops;
            if (loops.Count > depth) return loops[depth];
            depth -= loops.Count;
        }
        return null;
    }

    /// <summary>The innermost #LOOPDB state (the one with a key).</summary>
    public LoopState? CurrentDbLoop()
    {
        for (var f = this; f is not null; f = f.Caller)
            for (var i = f.Loops.Count - 1; i >= 0; i--)
                if (f.Loops[i].Key.Kind != ZValueKind.Null) return f.Loops[i];
        return null;
    }
}
