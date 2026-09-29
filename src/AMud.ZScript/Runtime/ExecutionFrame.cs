using AMud.Core.Model;
using AMud.Core.Scripting;

namespace AMud.ZScript.Runtime;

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
    }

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

    /// <summary>The alias currently expanding in this frame (recursion guard).</summary>
    public Alias? ExpandingAlias { get; init; }

    public IReadOnlyList<string> Args => Context.Args;

    /// <summary>For aliases: <c>%-n</c> values (index n = text from argument n on, with original spacing).</summary>
    public IReadOnlyList<string>? RestArgs { get; init; }

    public LineContext? Line => Context.Line;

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

    // ------------------------------------------------------------------ loops

    /// <summary>The innermost loop in this frame, or in a caller frame (so %i reaches into called aliases).</summary>
    public LoopState? CurrentLoop(int depth = 0)
    {
        for (var f = this; f is not null; f = f.Caller)
        {
            if (f.Loops.Count > depth) return f.Loops[^(depth + 1)];
            depth -= f.Loops.Count;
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
