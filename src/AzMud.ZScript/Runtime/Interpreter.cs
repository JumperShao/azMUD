using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.ZScript.Commands;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Runtime;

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

    private int _statementsSinceCheck;
    private long _lastYield = System.Diagnostics.Stopwatch.GetTimestamp();

    /// <summary>Called when a top-level script starts: its time slice begins now.</summary>
    public void StartTimeSlice() => _lastYield = System.Diagnostics.Stopwatch.GetTimestamp();

    /// <summary>
    /// True when the running script has used up its time slice and may yield: not inside a function body or %exec
    /// (their callers need the result synchronously), and only when the host can schedule the continuation.
    /// </summary>
    private bool ShouldYield(ExecutionFrame f)
    {
        if (++_statementsSinceCheck < 64) return false;
        _statementsSinceCheck = 0;
        if (System.Diagnostics.Stopwatch.GetElapsedTime(_lastYield) < _engine.Options.YieldInterval || _engine.Host is null) return false;
        for (var x = f; x is not null; x = x.Caller)
            if (x.IsFunction || x.Capture is not null) return false;
        return true;
    }

    /// <summary>
    /// Lets the host's thread process pending work (input, ESC), then continues the script there. The script is still
    /// running, so incoming MUD data is held from here on (<see cref="IClientHost.HoldIncomingData"/>): cMUD never
    /// processes MUD text in the middle of a script ("#PRIORITY", KB 2627). The hold lasts until the script ends or
    /// reaches a real wait (#WAIT, #WAITFOR, #WAITSIGNAL, #WAITTHREAD, a busy #SECTION, a dialog: see
    /// <see cref="RunStatementAsync"/>), not just until this yield resumes: the continuation may take several hops through
    /// the host's queue, and the held data must not run between them.
    /// </summary>
    private async ValueTask YieldAsync(ExecutionFrame f)
    {
        var host = _engine.Host!;
        var slot = f.Hold;
        slot.Handle ??= host.HoldIncomingData();
        slot.InYield = true;
        try
        {
            var resume = new TaskCompletionSource();
            host.Schedule(TimeSpan.Zero, () => resume.TrySetResult());
            using (_engine.AbortToken.Register(() => resume.TrySetResult()))
                await resume.Task;
        }
        finally
        {
            slot.InYield = false;
        }
        StartTimeSlice();
    }

    /// <summary>
    /// A statement did not finish synchronously. Unless that is because the script is yielding (it still runs), it is
    /// waiting (#WAIT, #WAITFOR, a dialog...): as in cMUD, other work, including MUD text, may run meanwhile.
    /// </summary>
    private static void Suspended(ExecutionFrame f)
    {
        if (!f.Hold.InYield) f.Hold.Release();
    }

    /// <summary>Runs a block in a new local-variable scope.</summary>
    public async ValueTask<Flow> RunBlockAsync(ScriptBlock block, ExecutionFrame f)
    {
        f.PushScope();
        try
        {
            foreach (var stmt in block.Statements)
            {
                if (ShouldYield(f)) await YieldAsync(f);
                if (f.Thread is { Stopped: true } || f.AbortGeneration != _engine.AbortGeneration) return Flow.AbortAll;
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

    /// <summary>
    /// Runs one statement. A dialog function (<c>%prompt</c>...) whose dialog is still open suspends the statement:
    /// it runs again when the dialog has been answered, with the answers replayed (see <see cref="DialogReplay"/>).
    /// Statements of function bodies do not suspend themselves; the calling statement does.
    /// </summary>
    public ValueTask<Flow> RunStatementAsync(Statement stmt, ExecutionFrame f)
    {
        if (f.Depth > MaxDepth) throw new ZScriptRuntimeException("Script nesting too deep (recursive alias or function?)");
        StackGuard.Ensure();
        if (f.IsFunction) return RunStatementCore(stmt, f);
        var depth = f.EnterStatement();
        ValueTask<Flow> run;
        try
        {
            run = RunStatementCore(stmt, f);
        }
        catch (PendingDialogException pending)
        {
            f.Hold.Release(); // waiting for the user
            return ResumeAfterDialogAsync(stmt, f, depth, pending);
        }
        catch
        {
            f.ExitStatement(depth);
            throw;
        }
        if (run.IsCompletedSuccessfully)
        {
            f.ExitStatement(depth);
            return run;
        }
        Suspended(f);
        return AwaitStatementAsync(run, stmt, f, depth);
    }

    private async ValueTask<Flow> AwaitStatementAsync(ValueTask<Flow> run, Statement stmt, ExecutionFrame f, int depth)
    {
        Flow flow;
        try
        {
            flow = await run;
        }
        catch (PendingDialogException pending)
        {
            f.Hold.Release(); // waiting for the user
            return await ResumeAfterDialogAsync(stmt, f, depth, pending);
        }
        catch
        {
            f.ExitStatement(depth);
            throw;
        }
        f.ExitStatement(depth);
        return flow;
    }

    private async ValueTask<Flow> ResumeAfterDialogAsync(Statement stmt, ExecutionFrame f, int depth, PendingDialogException pending)
    {
        try
        {
            while (true)
            {
                var replay = f.ReplayAt(depth);
                var (answered, result) = await _engine.WaitForDialogAsync(pending.Task);
                if (!answered || f.AbortGeneration != _engine.AbortGeneration) return Flow.AbortAll;
                replay.Results.Add(result);
                replay.Next = 0;
                f.TruncateReplays(depth);
                try
                {
                    return await RunStatementCore(stmt, f);
                }
                catch (PendingDialogException next)
                {
                    pending = next;
                }
            }
        }
        finally
        {
            f.ExitStatement(depth);
        }
    }

    private ValueTask<Flow> RunSpeedwalkNow(SpeedwalkStatement s, ExecutionFrame f)
    {
        _engine.Speedwalk.Run(s.Path, s.Reverse, f);
        return new ValueTask<Flow>(Flow.Normal);
    }

    private async ValueTask<Flow> RunSpeedwalkAsync(SpeedwalkStatement s, ExecutionFrame f) =>
        await _engine.Speedwalk.RunAsync(s.Path, s.Reverse, f) ? Flow.Normal : Flow.AbortAll;

    private ValueTask<Flow> RunStatementCore(Statement stmt, ExecutionFrame f)
    {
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
                return _engine.SendDelay > 0 ? RunSpeedwalkAsync(s, f) : RunSpeedwalkNow(s, f);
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
        _engine.WarnOnce("cmd:" + info.Name, info.Status == ImplementationStatus.NotApplicable
            ? $"#{info.Name} is not supported on this platform: {info.Note}"
            : $"#{info.Name} is not implemented yet");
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
        // As in cMUD, an alias that uses its own name calls itself (#ALIAS kill {kill %1} loops until the nesting
        // limit reports an error); ~kill sends the word to the MUD. Conditional recursion works.
        if (t.FirstWord is { } word && _engine.FindAlias(word) is { } alias)
            return await CallAliasAsync(alias, t, f);

        var text = Ev.Render(t.Template, f, mud: true);
        if (text.Length == 0) return Flow.Normal;
        _engine.SendCommand(text, f);
        return Flow.Normal;
    }

    /// <summary>Runs an alias with the arguments of a text statement.</summary>
    public async ValueTask<Flow> CallAliasAsync(Alias alias, TextStatement t, ExecutionFrame f)
    {
        if (!alias.ParseArguments)
        {
            // cMUD "parse arguments" off: the whole argument text is %1.
            var whole = t.Args.Count == 0 ? "" : RenderRest(t, 0, f);
            string[] single = t.Args.Count == 0 ? [] : [whole];
            return await CallAliasAsync(alias, single, [whole, whole], f);
        }
        var values = t.Args.Select(a => AliasArg(a, f)).ToList();
        // %-n: cMUD evaluates arguments n..last and joins them with single spaces (quotes already stripped, so %-2 agrees
        // with %2 for one quoted word). %0 keeps the text as typed.
        var rest = new string[values.Count + 1];
        rest[0] = t.Args.Count == 0 ? "" : RenderRest(t, 0, f);
        for (var i = 0; i < t.Args.Count; i++) rest[i + 1] = string.Join(' ', values.Skip(i));
        return await CallAliasAsync(alias, values, rest, f);
    }

    /// <summary>
    /// One parsed alias argument. As in cMUD, an argument that starts with <c>(</c> is an expression that runs to the
    /// next unbracketed space and passes its value (<c>sh (@a+1)</c> gives 124); text that does not parse as an
    /// expression passes the text inside the parentheses. Other forms are expanded (<c>{..}</c>, <c>@var</c>) or literal
    /// (<c>"..."</c>).
    /// </summary>
    private string AliasArg(Arg a, ExecutionFrame f)
    {
        if (a.Form == ArgForm.Paren) return Ev.ArgExpr(a, f).AsString();
        if (a.Form is not (ArgForm.Value or ArgForm.Quoted or ArgForm.Brace) && a.Raw.StartsWith('(') && _engine.GetExpression(a.Raw) is { } e)
            return Ev.Eval(e, f).AsString();
        return Ev.ArgText(a, f);
    }

    /// <summary>
    /// The declared parameter names of a setting, without their <c>$</c>: <see cref="Alias.Parameters"/> and friends,
    /// or (for settings from old profiles) a <c>name($a,$b)</c> suffix of the setting name.
    /// </summary>
    public static List<string> ParameterNames(SettingItem? setting)
    {
        IReadOnlyList<string>? declared = setting switch
        {
            Alias a => a.Parameters,
            FunctionSetting fn => fn.Parameters,
            Variable v => v.Parameters,
            EventSetting e => e.Parameters,
            _ => null,
        };
        if (declared is { Count: > 0 })
            return declared.Select(p => p.Trim().TrimStart('$', '%', '@')).Where(p => p.Length > 0).ToList();
        return setting is null ? [] : VariableStore.DeclaredParameters(setting.Name);
    }

    /// <summary>
    /// For zMUD "Auto append" aliases: the index of the first argument the alias script does not use (arguments
    /// after the highest <c>%n</c> or named parameter it references), or -1 when it uses them all (<c>%-n</c>,
    /// <c>%params</c>, <c>%numparam</c>...).
    /// </summary>
    internal static int FirstUnusedArgument(string script, IReadOnlyList<string> parameters)
    {
        var highest = 0;
        for (var i = 0; i < script.Length; i++)
        {
            var c = script[i];
            if (c == '%' && i + 1 < script.Length)
            {
                var n = script[i + 1];
                if (n == '-' || n == '0') return -1;
                if (char.IsAsciiDigit(n))
                {
                    var j = i + 1;
                    var value = 0;
                    while (j < script.Length && j - i <= 2 && char.IsAsciiDigit(script[j])) value = value * 10 + (script[j++] - '0');
                    highest = Math.Max(highest, value);
                    continue;
                }
                if (string.Compare(script, i + 1, "param", 0, 5, StringComparison.OrdinalIgnoreCase) == 0 ||
                    string.Compare(script, i + 1, "numparam", 0, 8, StringComparison.OrdinalIgnoreCase) == 0) return -1;
            }
            else if (c == '$' && i + 1 < script.Length && Syntax.Scan.IsNameStart(script[i + 1]))
            {
                var j = i + 1;
                while (j < script.Length && Syntax.Scan.IsNameChar(script[j])) j++;
                var name = script[(i + 1)..j];
                var index = -1;
                for (var k = 0; k < parameters.Count; k++)
                    if (string.Equals(parameters[k], name, StringComparison.OrdinalIgnoreCase)) index = k;
                if (index >= 0) highest = Math.Max(highest, index + 1);
                i = j - 1;
            }
        }
        return highest;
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
        var parameters = ParameterNames(alias);
        for (var i = 0; i < parameters.Count; i++) named[parameters[i]] = i < values.Count ? values[i] : "";

        var ctx = new ScriptContext { Args = args, Named = named, Line = caller.Line, Source = alias };
        var code = alias.Script;
        if (alias.AutoAppend && values.Count > 0 && alias.Language == ScriptLanguage.ZScript)
        {
            // zMUD "Auto append": the arguments the alias does not use are appended to its text.
            var unused = FirstUnusedArgument(code, parameters);
            if (unused >= 0 && unused < values.Count)
                code = code.TrimEnd() + " %-" + (unused + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        if (alias.Language != ScriptLanguage.ZScript)
        {
            _engine.Host?.RunScript(alias.Script, alias.Language, ctx);
            return Flow.Normal;
        }
        var frame = new ExecutionFrame(ctx, caller, alias) { ExpandingAlias = alias, RestArgs = rest };
        var script = _engine.GetScript(code);
        var root = _engine.Runnable(script, alias);
        try
        {
            var flow = await RunBlockAsync(root, frame);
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
        var value = AssignedValue(a.Value, f);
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

    /// <summary>
    /// The value of <c>name = value</c>. As in cMUD 3.34, a value that starts with the speedwalk character is text as written
    /// (<c>zr = .5+.5</c> stores ".5+.5"). With cMUD's switch on, a value that is not an expression and holds a <c>|</c> loses
    /// the space before its first <c>|</c> (<c>zr = a b | c</c> stores "a b| c").
    /// </summary>
    private ZValue AssignedValue(Arg value, ExecutionFrame f)
    {
        if (value.Form == ArgForm.Bare && value.Raw.Length > 1 && value.Raw[0] == _engine.Profile.Syntax.SpeedwalkChar && !char.IsWhiteSpace(value.Raw[1]))
            return ZValue.FromString(value.Raw);
        var result = Ev.ReexpandStored(value, Ev.ArgExpr(value, f, commandArg: false), f);
        if (value.Form == ArgForm.Bare && value.Expression is null && result.Kind == ZValueKind.String
            && result.AsString() is var text && text.IndexOf('|') is var bar and > 0 && char.IsWhiteSpace(text[bar - 1])
            && ZFormat.HasTopLevelSeparator(value.Raw) && _engine.CmudBug(ZScriptEngine.CmudBugs.BarSpace, f))
        {
            var start = bar;
            while (start > 0 && char.IsWhiteSpace(text[start - 1])) start--;
            return ZValue.FromString(text[..start] + text[bar..]);
        }
        return result;
    }

    /// <summary>
    /// A braced value becomes a list or record when it has that form (<c>{a|b}</c>, <c>{k=v}</c>), and otherwise cMUD's
    /// String (expanded).
    /// </summary>
    public static VariableType InferBraceType(ZValue value)
    {
        if (value.Kind == ZValueKind.List) return VariableType.StringList;
        if (value.Kind == ZValueKind.Record) return VariableType.Record;
        var s = value.AsString();
        if (ZFormat.LooksLikeRecord(s)) return VariableType.Record;
        if (ZFormat.HasTopLevelSeparator(s)) return VariableType.StringList;
        // cMUD 3.34 (checked in cMUD itself, 2026-11-30): a braced value is "String (expanded)". It is expanded when
        // assigned, expanded again when read if it still holds @ or % (#VAR bt {%concat("@","zv")} reads as zv's
        // value), and never worked out as an expression (#VAR bs {5-3}, then @bs*2 is 0).
        return VariableType.ExpandedString;
    }

    /// <summary>
    /// Assigns to <c>$local</c>, a variable path, or a key path (<c>rec.key</c>, <c>//Pkg/cls/rec.key</c>,
    /// <c>list.2</c>, <c>rec.$k</c>).
    /// </summary>
    public void AssignTarget(string target, ZValue value, ExecutionFrame f, VariableType? type = null, string? className = null, bool forceCurrentClass = false)
    {
        // %mxp.fore = Blue: an argument of the MXP tag a "Prompt|NoCr" MXP trigger fired on, before the tag is acted on.
        if (target.StartsWith("%mxp.", StringComparison.OrdinalIgnoreCase))
        {
            PredefinedVariables.SetMxpAttribute(f, target[5..], value.AsString());
            return;
        }
        // A property of an object (row.Item("x") = 1, u.PostParams.name = zugg).
        if (ObjectPaths.TryAssign(_engine, target, value, f)) return;
        var isLocal = target.StartsWith('$');
        var body = isLocal ? target[1..] : target;
        var (baseName, keys) = SplitKeys(body, f);
        // A record of the database module (20.Hit = 2, #ADDKEY 20eq Name Zugg).
        if (!isLocal && baseName.Length > 0 && char.IsAsciiDigit(baseName[0]) && _engine.Variables.Find(baseName, f) is null &&
            ScriptServices.For(_engine).Database.TryAssign(baseName, keys, value)) return;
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
