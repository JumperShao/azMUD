using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.ZScript.Commands;
using AMud.ZScript.Syntax;

namespace AMud.ZScript.Runtime;

/// <summary>
/// Tree-walking interpreter. Blocks and statements run as <see cref="ValueTask{Flow}"/>: they complete
/// synchronously unless a command suspends (#WAIT, #WAITFOR...), in which case the rest of the script continues
/// on the host's script thread when the wait ends (cMUD's "the rest of the script runs in a new thread").
/// </summary>
internal sealed class Interpreter
{
    private const int MaxDepth = 200;

    private readonly ZScriptEngine _engine;

    public Interpreter(ZScriptEngine engine) => _engine = engine;

    private Evaluator Ev => _engine.Evaluator;

    // ================================================================== blocks

    /// <summary>Runs a block in a new local-variable scope.</summary>
    public async ValueTask<Flow> RunBlockAsync(ScriptBlock block, ExecutionFrame f)
    {
        f.PushScope();
        try
        {
            foreach (var stmt in block.Statements)
            {
                if (f.Thread is { Stopped: true }) return Flow.AbortAll;
                var flow = await RunStatementAsync(stmt, f);
                if (flow != Flow.Normal) return flow;
            }
            return Flow.Normal;
        }
        finally
        {
            f.PopScope();
        }
    }

    /// <summary>Runs a nested command block (#IF branch etc.): #ABORT stops only this block.</summary>
    public async ValueTask<Flow> RunNestedAsync(ScriptBlock block, ExecutionFrame f)
    {
        var flow = await RunBlockAsync(block, f);
        return flow == Flow.Abort ? Flow.Normal : flow;
    }

    public ValueTask<Flow> RunStatementAsync(Statement stmt, ExecutionFrame f)
    {
        if (f.Depth > MaxDepth) throw new ZScriptRuntimeException("Script nesting too deep (recursive alias or function?)");
        switch (stmt)
        {
            case CommandStatement c:
                return RunCommandAsync(c, f);
            case TextStatement t:
                return RunTextAsync(t, f);
            case AssignmentStatement a:
                Assign(a, f);
                return new ValueTask<Flow>(Flow.Normal);
            case SpeedwalkStatement s:
                _engine.Speedwalk.Run(s.Path, s.Reverse, f);
                return new ValueTask<Flow>(Flow.Normal);
            case RepeatStatement r:
                return RunRepeatAsync(r, f);
            case UnknownCommandStatement u:
                _engine.WarnOnce("cmd:" + u.Name, $"Unknown command #{u.Name.ToUpperInvariant()}");
                return new ValueTask<Flow>(Flow.Normal);
            default:
                return new ValueTask<Flow>(Flow.Normal);
        }
    }

    private ValueTask<Flow> RunCommandAsync(CommandStatement c, ExecutionFrame f)
    {
        var info = c.Command;
        var ctx = new CommandContext(_engine, f, c);
        if (info.AsyncHandler is { } asyncHandler) return asyncHandler(ctx);
        if (info.Handler is { } handler) return new ValueTask<Flow>(handler(ctx));
        _engine.WarnOnce("cmd:" + info.Name, $"#{info.Name} is not implemented yet");
        return new ValueTask<Flow>(Flow.Normal);
    }

    private async ValueTask<Flow> RunRepeatAsync(RepeatStatement r, ExecutionFrame f)
    {
        var loop = new LoopState();
        f.Loops.Add(loop);
        try
        {
            for (long i = 1; i <= r.Count; i++)
            {
                loop.Value = i;
                var flow = await RunBlockAsync(r.Body, f);
                if (flow == Flow.Break || flow == Flow.Abort) break;
                if (flow == Flow.Continue) continue;
                if (flow != Flow.Normal) return flow;
            }
            return Flow.Normal;
        }
        finally
        {
            f.Loops.Remove(loop);
        }
    }

    // ================================================================== text statements (aliases, MUD text)

    private async ValueTask<Flow> RunTextAsync(TextStatement t, ExecutionFrame f)
    {
        if (t.FirstWord is { } word && _engine.FindAlias(word) is { } alias && !IsExpanding(alias, f))
            return await CallAliasAsync(alias, t, f);

        var text = Ev.Render(t.Template, f, mud: true);
        if (text.Length == 0) return Flow.Normal;
        _engine.SendCommand(text, f);
        return Flow.Normal;
    }

    private static bool IsExpanding(Alias alias, ExecutionFrame f)
    {
        for (var x = f; x is not null; x = x.Caller)
            if (ReferenceEquals(x.ExpandingAlias, alias)) return true;
        return false;
    }

    /// <summary>Runs an alias with the arguments of a text statement.</summary>
    public async ValueTask<Flow> CallAliasAsync(Alias alias, TextStatement t, ExecutionFrame f)
    {
        var values = t.Args.Select(a => Ev.ArgText(a, f)).ToList();
        // %-n: the text from argument n on, with the original spacing (MUD rendering keeps quotes).
        var rest = new string[values.Count + 1];
        rest[0] = t.Args.Count == 0 ? "" : RenderRest(t, 0, f);
        for (var i = 0; i < t.Args.Count; i++) rest[i + 1] = RenderRest(t, i, f);
        return await CallAliasAsync(alias, values, rest, f);
    }

    private string RenderRest(TextStatement t, int from, ExecutionFrame f)
    {
        var sb = new System.Text.StringBuilder();
        for (var i = from; i < t.Args.Count; i++)
        {
            if (i > from)
            {
                var prev = t.Args[i - 1];
                var gapStart = prev.Offset + prev.Raw.Length - t.Offset;
                var gapEnd = t.Args[i].Offset - t.Offset;
                sb.Append(gapEnd > gapStart && gapEnd <= t.Raw.Length ? t.Raw[gapStart..gapEnd] : " ");
            }
            sb.Append(Ev.Render(t.Args[i].Template, f, mud: true));
        }
        return sb.ToString();
    }

    /// <summary>Runs an alias with explicit argument values.</summary>
    public async ValueTask<Flow> CallAliasAsync(Alias alias, IReadOnlyList<string> values, IReadOnlyList<string>? rest, ExecutionFrame caller)
    {
        var args = new List<string>(values.Count + 1) { rest is { Count: > 0 } ? rest[0] : string.Join(' ', values) };
        args.AddRange(values);
        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var parameters = VariableStore.DeclaredParameters(alias.Name);
        for (var i = 0; i < parameters.Count; i++) named[parameters[i]] = i < values.Count ? values[i] : "";

        var ctx = new ScriptContext { Args = args, Named = named, Line = caller.Line, Source = alias };
        if (alias.Language != ScriptLanguage.ZScript)
        {
            _engine.Host?.RunScript(alias.Script, alias.Language, ctx);
            return Flow.Normal;
        }
        var frame = new ExecutionFrame(ctx, caller, alias) { ExpandingAlias = alias, RestArgs = rest };
        var script = _engine.GetScript(alias.Script);
        _engine.ReportDiagnostics(script, alias);
        try
        {
            var flow = await RunBlockAsync(script.Root, frame);
            return flow == Flow.AbortAll ? Flow.AbortAll : Flow.Normal;
        }
        catch (ZScriptRuntimeException ex) when (ex.Setting is null)
        {
            ex.Setting = alias;
            throw;
        }
    }

    // ================================================================== assignment

    private void Assign(AssignmentStatement a, ExecutionFrame f)
    {
        var value = Ev.ArgExpr(a.Value, f);
        VariableType? type = a.Value.Form switch
        {
            ArgForm.Quoted => VariableType.String,
            ArgForm.Brace => InferBraceType(value),
            _ => null,
        };
        if (a.Value.Form == ArgForm.Brace && type is VariableType.StringList && value.Kind == ZValueKind.String)
            value = ZValue.FromList(ZFormat.ParseList(value.AsString()));
        else if (a.Value.Form == ArgForm.Brace && type is VariableType.Record && value.Kind == ZValueKind.String)
            value = ZValue.FromRecord(ZFormat.ParseRecord(value.AsString()));
        AssignTarget(a.Target, value, f, type);
    }

    /// <summary>A braced value becomes a list or record when it has that form (<c>{a|b}</c>, <c>{k=v}</c>).</summary>
    public static VariableType InferBraceType(ZValue value)
    {
        if (value.Kind == ZValueKind.List) return VariableType.StringList;
        if (value.Kind == ZValueKind.Record) return VariableType.Record;
        var s = value.AsString();
        if (ZFormat.LooksLikeRecord(s)) return VariableType.Record;
        if (ZFormat.HasTopLevelSeparator(s)) return VariableType.StringList;
        return VariableType.String;
    }

    /// <summary>
    /// Assigns to <c>$local</c>, a variable path, or a key path (<c>rec.key</c>, <c>//Pkg/cls/rec.key</c>,
    /// <c>list.2</c>, <c>rec.$k</c>).
    /// </summary>
    public void AssignTarget(string target, ZValue value, ExecutionFrame f, VariableType? type = null, string? className = null, bool forceCurrentClass = false)
    {
        var isLocal = target.StartsWith('$');
        var body = isLocal ? target[1..] : target;
        var (baseName, keys) = SplitKeys(body, f);
        if (isLocal)
        {
            if (keys.Count == 0)
            {
                f.SetLocal(baseName, value);
                return;
            }
            f.TryGetLocal(baseName, out var current);
            f.SetLocal(baseName, SetMember(current, keys, 0, value));
            return;
        }
        if (keys.Count == 0)
        {
            _engine.Variables.Set(baseName, value, f, type, className, forceCurrentClass);
            return;
        }
        var existing = _engine.Variables.Find(baseName, f);
        var currentValue = existing is null ? ZValue.Null : _engine.Variables.Read(existing);
        var updated = SetMember(currentValue, keys, 0, value);
        _engine.Variables.Set(baseName, updated, f, null, className, forceCurrentClass);
    }

    /// <summary>Splits <c>path/name.key1.key2</c> into the variable path and its keys (keys only after the last slash).</summary>
    public (string Base, List<string> Keys) SplitKeys(string path, ExecutionFrame f)
    {
        var slash = path.LastIndexOf('/');
        var dot = path.IndexOf('.', slash + 1);
        if (dot <= slash + 1) return (path, []);
        var keys = path[(dot + 1)..].Split('.').Where(k => k.Length > 0)
            .Select(k => k.StartsWith('$') ? Ev.ReadLocal(k[1..], f).AsString() : k).ToList();
        return (path[..dot], keys);
    }

    /// <summary>Returns a copy of <paramref name="container"/> with the member at the key path set to <paramref name="value"/>.</summary>
    public static ZValue SetMember(ZValue container, IReadOnlyList<string> keys, int index, ZValue value)
    {
        if (index >= keys.Count) return value;
        var key = keys[index];
        var isListIndex = int.TryParse(key, out var n) && n >= 1 && container.Kind != ZValueKind.Record && !container.LooksLikeRecord &&
                          (container.Kind == ZValueKind.List || container.LooksLikeList || container.IsEmpty);
        if (isListIndex)
        {
            var list = container.AsList().Clone();
            while (list.Count < n) list.Add(ZValue.Empty);
            list[n - 1] = SetMember(list[n - 1], keys, index + 1, value);
            return ZValue.FromList(list);
        }
        var rec = container.IsEmpty ? new ZRecord() : container.AsRecord().Clone();
        rec[key] = SetMember(rec[key], keys, index + 1, value);
        return ZValue.FromRecord(rec);
    }
}
