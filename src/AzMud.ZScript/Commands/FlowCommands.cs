using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Commands;

/// <summary>Conditionals, loops, flow control, threads and waits.</summary>
internal static partial class CommandRegistrations
{
    private static void RegisterFlow()
    {
        RegAsync("IF", If);
        Reg("ELSE", c =>
        {
            c.Error("#ELSE without a matching #IF");
            return Flow.Normal;
        });
        Reg("ELSEIF", c =>
        {
            c.Error("#ELSEIF without a matching #IF");
            return Flow.Normal;
        });
        RegAsync("CASE", Case);
        RegAsync("SWITCH", Switch).Shape = (tokens, _) => tokens.Select(t => t.Form == ArgForm.Paren ? ParamKind.Expression : ParamKind.Command).ToArray();
        RegAsync("WHILE", While);
        RegAsync("UNTIL", Until);
        RegAsync("LOOP", Loop);
        RegAsync("REPEAT", Repeat);
        RegAsync("FORALL", ForAll);
        RegAsync("LOOPDB", LoopDb);
        Reg("BREAK", _ => Flow.Break);
        Reg("CONTINUE", _ => Flow.Continue);
        Reg("EXIT", _ => Flow.Exit);
        Reg("ABORT", c => c.HasValue(0) && (string.Equals(c.Raw(0), "all", StringComparison.OrdinalIgnoreCase) || c.Expr(0).AsBool())
            ? Flow.AbortAll
            : Flow.Abort);
        Reg("RETURN", c =>
        {
            c.Frame.Result = c.Count > 0 ? c.Expr(0) : ZValue.Null;
            return Flow.Return;
        });
        Reg("RESULT", c =>
        {
            c.Frame.Result = c.Expr(0);
            return Flow.Normal;
        });
        Reg("NOOP", c =>
        {
            for (var i = 0; i < c.Count; i++) _ = c.Ev.Render(c.Args[i].Form == ArgForm.Brace ? c.Args[i].ContentTemplate : c.Args[i].Template, c.Frame);
            return Flow.Normal;
        });
        Reg("CALL", c =>
        {
            for (var i = 0; i < c.Count; i++) _ = c.Expr(i);
            return Flow.Normal;
        });
        RegAsync("EXECUTE", Execute);
        // cMUD ignores #PRIORITY's zMUD effect (blocking incoming text) too: it just runs its commands.
        RegAsync("PRIORITY", c => c.RunBlockAsync(0));
        RegAsync("SECTION", Section);
        RegAsync("THREAD", Thread);
        RegAsync("WAIT", Wait);
        Reg("UNWAIT", c =>
        {
            c.Engine.ThreadStopHandlers.StopAllDelays();
            return Flow.Normal;
        });
        RegAsync("WAITFOR", WaitFor);
        RegAsync("WAITSIGNAL", WaitSignal);
        RegAsync("WAITTHREAD", WaitThread);
        Reg("SIGNAL", Signal);
        Reg("SUSPEND", Suspend);
        Reg("RESUME", Resume);
        Reg("LOCAL", c =>
        {
            foreach (var name in LocalNames(c)) c.Frame.DeclareLocal(name, ZValue.Null);
            return Flow.Normal;
        });
        Reg("EVALUATE", c =>
        {
            c.Echo(string.Join(' ', Enumerable.Range(0, c.Count).Select(i => c.Expr(i).AsString())));
            return Flow.Normal;
        });
        Reg("EXPAND", c =>
        {
            c.Echo(c.TextFrom(0));
            return Flow.Normal;
        });
        Reg("DUMP", c =>
        {
            for (var i = 0; i < c.Count; i++) c.Echo($"{i + 1}: {c.Text(i)}");
            return Flow.Normal;
        });
    }

    private static IEnumerable<string> LocalNames(CommandContext c) =>
        c.Args.SelectMany(a => a.Raw.Split(',', StringSplitOptions.RemoveEmptyEntries))
            .Select(n => n.Trim().TrimStart('$')).Where(n => n.Length > 0);

    private static async ValueTask<Flow> If(CommandContext c)
    {
        if (c.Count == 0) return Flow.Normal;
        if (c.Condition(c.Args[0])) return await c.RunBlockAsync(1);
        if (c.Count >= 3) return await c.RunBlockAsync(2);
        foreach (var clause in c.Statement.ElseClauses)
            if (clause.Condition is null || c.Condition(clause.Condition))
                return await c.RunAsync(clause.Block.Block);
        return Flow.Normal;
    }

    private static async ValueTask<Flow> Case(CommandContext c)
    {
        var count = c.Count - 1;
        if (count <= 0) return Flow.Normal;
        var n = c.Expr(0).AsInteger();
        var index = (int)(((n - 1) % count + count) % count);
        return await c.RunBlockAsync(index + 1);
    }

    private static async ValueTask<Flow> Switch(CommandContext c)
    {
        var i = 0;
        ZValue? subject = null;
        if (c.Count >= 2 && c.Args[0].Form == ArgForm.Paren && c.Args[1].Form == ArgForm.Paren)
        {
            subject = c.Expr(0);
            i = 1;
        }
        while (i < c.Count)
        {
            if (i == c.Count - 1) return await c.RunBlockAsync(i); // else branch
            var matched = subject is { } s ? Evaluator.CompareOperands(s, c.Expr(i), c.Engine.Evaluator.RulesAt(c.Frame)) == 0 : c.Bool(i);
            if (matched) return await c.RunBlockAsync(i + 1);
            i += 2;
        }
        return Flow.Normal;
    }

    /// <summary>Runs one loop body; returns null to keep looping or the flow that ends the loop.</summary>
    private static Flow? LoopFlow(Flow flow) => flow switch
    {
        Flow.Normal or Flow.Continue => null,
        Flow.Break or Flow.Abort => Flow.Normal,
        _ => flow,
    };

    private static void CheckIterations(CommandContext c, long n)
    {
        if (n > c.Engine.Options.MaxLoopIterations)
            throw new ZScriptRuntimeException($"#{c.Statement.Command.Name} aborted after {c.Engine.Options.MaxLoopIterations} iterations");
    }

    private static async ValueTask<Flow> While(CommandContext c)
    {
        long n = 0;
        while (c.Condition(c.Args[0]))
        {
            CheckIterations(c, ++n);
            if (Aborted(c)) return Flow.AbortAll;
            if (LoopFlow(await c.RunLoopBodyAsync(c.Block(1))) is { } end) return end;
        }
        return Flow.Normal;
    }

    private static async ValueTask<Flow> Until(CommandContext c)
    {
        long n = 0;
        do
        {
            CheckIterations(c, ++n);
            if (Aborted(c)) return Flow.AbortAll;
            if (LoopFlow(await c.RunLoopBodyAsync(c.Block(1))) is { } end) return end;
        } while (!c.Condition(c.Args[0]));
        return Flow.Normal;
    }

    /// <summary>Runs <paramref name="body"/> once per value, with the value in %i.</summary>
    private static async ValueTask<Flow> Iterate(CommandContext c, IEnumerable<ZValue> values, ScriptBlock body, Action<LoopState, ZValue>? set = null)
    {
        var loop = new LoopState();
        c.Frame.Loops.Add(loop);
        try
        {
            foreach (var v in values)
            {
                if (set is null) loop.Value = v;
                else set(loop, v);
                if (LoopFlow(await c.RunLoopBodyAsync(body)) is { } end) return end;
            }
            return Flow.Normal;
        }
        finally
        {
            c.Frame.Loops.Remove(loop);
        }
    }

    private static IEnumerable<ZValue> Range(long from, long to)
    {
        if (from <= to)
            for (var i = from; i <= to; i++) yield return i;
        else
            for (var i = from; i >= to; i--) yield return i;
    }

    private static ValueTask<Flow> Loop(CommandContext c)
    {
        if (c.Count < 2) return new ValueTask<Flow>(Flow.Normal);
        var (from, to, ok) = ParseRange(c, c.Args[0]);
        if (!ok) return new ValueTask<Flow>(Flow.Normal);
        CheckIterations(c, Math.Abs(to - from));
        return Iterate(c, Range(from, to), c.Block(1));
    }

    /// <summary>Parses a #LOOP range: <c>min,max</c>, or <c>n</c> (1..n; -n counts -1 down to -n).</summary>
    private static (long From, long To, bool Ok) ParseRange(CommandContext c, Arg arg)
    {
        var raw = Evaluator.ArgRaw(arg);
        var parts = Scan.SplitTopLevel(raw, 0, raw.Length, ',', '~');
        long Value(int i)
        {
            var (s, e) = Scan.Trim(raw, parts[i].Start, parts[i].End);
            var text = raw[s..e];
            var expr = c.Engine.GetExpression(text);
            var v = expr is not null ? c.Ev.Eval(expr, c.Frame) : ZValue.FromString(c.RenderText(text));
            return v.AsInteger();
        }
        if (parts.Count >= 2) return (Value(0), Value(1), true);
        var n = Value(0);
        if (n == 0) return (0, 0, false);
        return n > 0 ? (1, n, true) : (-1, n, true);
    }

    private static ValueTask<Flow> Repeat(CommandContext c)
    {
        if (c.Count < 2) return new ValueTask<Flow>(Flow.Normal);
        var n = c.Expr(0).AsInteger();
        CheckIterations(c, n);
        return n <= 0 ? new ValueTask<Flow>(Flow.Normal) : Iterate(c, Range(1, n), c.Block(1));
    }

    private static ValueTask<Flow> ForAll(CommandContext c)
    {
        if (c.Count < 2) return new ValueTask<Flow>(Flow.Normal);
        var list = c.TextValue(0).AsList().ToList();
        // A list of database records with their database code (%find, %query: "8eq|20eq"): each record is the current
        // record in turn, so &Field reads it ("#FORALL %find(Blue,Potions) {#SHOW &Name}").
        var db = ScriptServices.For(c.Engine).Database;
        if (list.Count > 0 && list.All(v => System.Text.RegularExpressions.Regex.IsMatch(v.AsString(), @"^\s*\d+[A-Za-z]") && db.TryParseRef(v.AsString(), out _, out _)))
            return ForAllRecords(c, db, list);
        return Iterate(c, list, c.Block(1));
    }

    private static async ValueTask<Flow> ForAllRecords(CommandContext c, RecordDatabaseModule db, List<ZValue> records)
    {
        var previousDb = db.CurrentDb;
        var previous = previousDb?.Current;
        try
        {
            return await Iterate(c, records, c.Block(1), (loop, value) =>
            {
                loop.Value = value;
                if (db.TryParseRef(value.AsString(), out var rdb, out var num)) db.SetCurrent(rdb, num);
            });
        }
        finally
        {
            if (previousDb is not null) db.SetCurrent(previousDb, previous);
        }
    }

    private static ValueTask<Flow> LoopDb(CommandContext c)
    {
        if (c.Count < 2) return new ValueTask<Flow>(Flow.Normal);
        var rec = c.TextValue(0).AsRecord();
        var pairs = rec.Select(kv => ZValue.FromList(new ZList([ZValue.FromString(kv.Key), kv.Value]))).ToList();
        return Iterate(c, pairs, c.Block(1), (loop, pair) =>
        {
            var p = pair.AsList();
            loop.Key = p[0];
            loop.Val = p[1];
            loop.Value = p[1];
        });
    }

    private static async ValueTask<Flow> Execute(CommandContext c)
    {
        // A {braced} command is expanded keeping its inner braces and quotes (cMUD 3.34: #EXEC {#WRITE 1 {two words}}
        // writes "two words").
        var text = c.Count == 1 && c.Args[0].Form == ArgForm.Brace ? c.Ev.Render(c.Args[0].ContentTemplate, c.Frame, mud: true)
            : c.Count == 1 ? c.Text(0) : c.TextFrom(0);
        if (text.Trim().Length == 0) return Flow.Normal;
        var script = c.Engine.GetScript(text);
        return await c.RunAsync(c.Engine.Runnable(script, null));
    }

    /// <summary>
    /// #SECTION name {commands}: only one thread at a time runs a section of that name; others wait (in order) until
    /// it is free. The thread already inside may enter it again (nested sections of the same name).
    /// </summary>
    private static async ValueTask<Flow> Section(CommandContext c)
    {
        var name = c.Text(0);
        var sections = c.Engine.State.Sections;
        var thread = CurrentThread(c);
        if (!sections.TryGetValue(name, out var section)) sections[name] = section = new SectionState();
        if ((section.Depth > 0 || section.Reserved) && section.Owner != thread.Id)
        {
            var tcs = new TaskCompletionSource<bool>();
            var entry = (thread.Id, tcs);
            section.Waiting.Enqueue(entry);
            c.Engine.ThreadStopHandlers[thread.Id] = () => tcs.TrySetResult(false);
            bool entered;
            using (c.Engine.AbortToken.Register(() => tcs.TrySetResult(false)))
                entered = await tcs.Task;
            c.Engine.ThreadStopHandlers.Remove(thread.Id);
            if (!entered)
            {
                var rest = section.Waiting.Where(w => w != entry).ToList();
                section.Waiting.Clear();
                foreach (var w in rest) section.Waiting.Enqueue(w);
                return Flow.AbortAll;
            }
            section.Reserved = false;
        }
        section.Owner = thread.Id;
        section.Depth++;
        try
        {
            return await c.RunBlockAsync(1);
        }
        finally
        {
            if (--section.Depth == 0)
            {
                // Hand the section to the next waiting thread, or forget it.
                while (section.Waiting.TryDequeue(out var next))
                {
                    section.Owner = next.Thread;
                    section.Reserved = true;
                    if (next.Signal.TrySetResult(true)) break;
                    section.Reserved = false;
                }
                if (section.Depth == 0 && !section.Reserved && section.Waiting.Count == 0) sections.Remove(name);
            }
        }
    }

    private static ScriptThread CurrentThread(CommandContext c)
    {
        if (c.Frame.Thread is { } t) return t;
        t = new ScriptThread("") { Origin = ZScriptEngine.Origin(c.Frame.Source) };
        for (var f = c.Frame; f is not null; f = f.Caller) f.Thread ??= t;
        c.Engine.Threads[t.Id] = t;
        return t;
    }

    private static ValueTask<Flow> Thread(CommandContext c)
    {
        if (c.Count == 0)
        {
            var list = c.Engine.Threads.Values.Where(t => !t.Stopped).ToList();
            c.Echo(list.Count == 0 ? "No threads are running." : string.Join("\n", list.Select(t => $"{t.Id}: {t.Name}{(t.Suspended ? " (suspended)" : "")}")));
            return new ValueTask<Flow>(Flow.Normal);
        }
        var name = c.Text(0);
        if (c.Count < 2)
        {
            CurrentThread(c).Name = name;
            return new ValueTask<Flow>(Flow.Normal);
        }
        var thread = new ScriptThread(name) { Origin = ZScriptEngine.Origin(c.Frame.Source) };
        c.Engine.Threads[thread.Id] = thread;
        var frame = new ExecutionFrame(c.Script, c.Frame) { Hold = new IncomingHold() };
        frame.Thread = thread;
        var block = c.Block(1);
        c.Host.Schedule(TimeSpan.Zero, () => c.Engine.Track(RunThread(c.Engine, block, frame, thread)));
        return new ValueTask<Flow>(Flow.Normal);
    }

    private static async Task RunThread(ZScriptEngine engine, ScriptBlock block, ExecutionFrame frame, ScriptThread thread)
    {
        engine.TraceThread(ScriptTraceKind.ThreadStart, thread, "started");
        try
        {
            await engine.Interpreter.RunNestedAsync(block, frame);
        }
        catch (ZScriptRuntimeException ex)
        {
            engine.ReportError($"Thread \"{thread.Name}\": {ex.Message}");
        }
        finally
        {
            frame.Hold.Release();
            thread.Stopped = true;
            engine.Threads.Remove(thread.Id);
            engine.OnThreadFinished(thread);
            engine.TraceThread(ScriptTraceKind.ThreadEnd, thread, "ended");
        }
    }

    /// <summary>Suspends the current script for <paramref name="delay"/>; returns false if the thread was stopped meanwhile.</summary>
    internal static async ValueTask<bool> Delay(CommandContext c, TimeSpan delay)
    {
        var thread = CurrentThread(c);
        var tcs = new TaskCompletionSource<bool>();
        var timer = c.Host.Schedule(delay, () => tcs.TrySetResult(true));
        thread.ResumeAction = () => tcs.TrySetResult(true);
        void OnStop() => tcs.TrySetResult(false);
        c.Engine.ThreadStopHandlers[thread.Id] = OnStop;
        c.Engine.ThreadStopHandlers.MarkDelay(thread.Id);
        var abort = c.Engine.AbortToken.Register(OnStop);
        try
        {
            var ok = await tcs.Task;
            while (ok && thread.Suspended && !Aborted(c))
            {
                var resumed = new TaskCompletionSource<bool>();
                thread.ResumeAction = () => resumed.TrySetResult(true);
                c.Engine.ThreadStopHandlers[thread.Id] = () => resumed.TrySetResult(false);
                using var abortResume = c.Engine.AbortToken.Register(() => resumed.TrySetResult(false));
                ok = await resumed.Task;
            }
            return ok && !thread.Stopped && !Aborted(c);
        }
        finally
        {
            abort.Dispose();
            timer.Dispose();
            thread.ResumeAction = null;
            c.Engine.ThreadStopHandlers.Remove(thread.Id);
        }
    }

    /// <summary>True when <see cref="ZScriptEngine.Abort"/> was called after the running script started.</summary>
    private static bool Aborted(CommandContext c) => c.Frame.AbortGeneration != c.Engine.AbortGeneration;

    private static async ValueTask<Flow> Wait(CommandContext c)
    {
        var ms = c.HasValue(0) ? Math.Max(0, c.Expr(0).AsInteger()) : 0;
        return await Delay(c, TimeSpan.FromMilliseconds(ms)) ? Flow.Normal : Flow.AbortAll;
    }

    /// <summary>
    /// #WAITFOR {pattern} [timeout] [{match-commands}] [{timeout-commands}]: waits for a line matching the pattern (a
    /// temporary trigger). After the match, <c>%pat(n)</c> gives the pattern's captures, named groups are <c>$locals</c>,
    /// <c>&amp;var</c> captures are assigned by the host, and <c>%line</c>/<c>#SAY</c> refer to the matched line.
    /// </summary>
    private static async ValueTask<Flow> WaitFor(CommandContext c)
    {
        var pattern = c.Engine.SubstitutePattern(c.Raw(0), c.Frame);
        var timeout = c.HasValue(1) ? c.Expr(1).AsInteger() : 0;
        var thread = CurrentThread(c);
        var tcs = new TaskCompletionSource<bool>();
        ScriptContext? match = null;
        var trigger = new Trigger
        {
            Name = Trigger.WaitForPrefix + thread.Id,
            Pattern = pattern,
            Script = "#RESUME " + Trigger.WaitForPrefix + thread.Id,
            Flags = TriggerFlags.OnLine | TriggerFlags.OnPrompt | TriggerFlags.Temporary,
            Transient = true,
        };
        c.Engine.Waiters[trigger.Name] = ctx =>
        {
            match = ctx;
            tcs.TrySetResult(true);
        };
        using var abort = c.Engine.AbortToken.Register(() => tcs.TrySetResult(false));
        c.Profile.Root.Add(trigger);
        c.Engine.OnSettingsChanged(trigger);
        IDisposable? timer = timeout > 0 ? c.Host.Schedule(TimeSpan.FromMilliseconds(timeout), () => tcs.TrySetResult(false)) : null;
        c.Engine.ThreadStopHandlers[thread.Id] = () => tcs.TrySetResult(false);
        bool matched;
        try
        {
            matched = await tcs.Task;
        }
        finally
        {
            timer?.Dispose();
            c.Engine.Waiters.Remove(trigger.Name);
            c.Engine.ThreadStopHandlers.Remove(thread.Id);
            if (trigger.Parent is { } parent)
            {
                parent.Remove(trigger);
                c.Engine.OnSettingsChanged(trigger);
            }
        }
        if (thread.Stopped || Aborted(c)) return Flow.AbortAll;
        if (matched)
        {
            if (match is not null)
            {
                c.Frame.PatCaptures = match.Args;
                c.Frame.LineOverride = match.Line;
                foreach (var (name, value) in match.Named) c.Frame.SetLocal(name, value);
            }
            return c.Count > 2 ? await c.RunBlockAsync(2) : Flow.Normal;
        }
        return c.Count > 3 ? await c.RunBlockAsync(3) : Flow.AbortAll;
    }

    private static async ValueTask<Flow> WaitSignal(CommandContext c)
    {
        var name = c.Text(0);
        var timeout = c.HasValue(1) ? c.Expr(1).AsInteger() : 0;
        var engine = c.Engine;
        bool ok;
        if (engine.Signals.GetValueOrDefault(name)) ok = true;
        else
        {
            var thread = CurrentThread(c);
            var tcs = new TaskCompletionSource<bool>();
            Action release = () => tcs.TrySetResult(true);
            if (!engine.SignalWaiters.TryGetValue(name, out var list)) engine.SignalWaiters[name] = list = new List<Action>();
            list.Add(release);
            engine.ThreadStopHandlers[thread.Id] = () => tcs.TrySetResult(false);
            var timer = timeout > 0 ? c.Host.Schedule(TimeSpan.FromMilliseconds(timeout), () => tcs.TrySetResult(false)) : null;
            var abort = engine.AbortToken.Register(() => tcs.TrySetResult(false));
            try
            {
                ok = await tcs.Task;
            }
            finally
            {
                abort.Dispose();
                timer?.Dispose();
                list.Remove(release);
                engine.ThreadStopHandlers.Remove(thread.Id);
            }
            if (thread.Stopped || Aborted(c)) return Flow.AbortAll;
        }
        if (ok) return c.Count > 2 ? await c.RunBlockAsync(2) : Flow.Normal;
        return c.Count > 3 ? await c.RunBlockAsync(3) : Flow.AbortAll;
    }

    private static Flow Signal(CommandContext c)
    {
        var engine = c.Engine;
        if (c.Count == 0)
        {
            c.Echo(engine.Signals.Count == 0 ? "No signals." : string.Join("\n", engine.Signals.Select(s => $"{s.Key}: {(s.Value ? 1 : 0)}")));
            return Flow.Normal;
        }
        var name = c.Text(0);
        var set = !c.HasValue(1) || c.Expr(1).AsBool();
        engine.Signals[name] = set;
        if (set && engine.SignalWaiters.TryGetValue(name, out var waiters))
            foreach (var w in waiters.ToList()) w();
        return Flow.Normal;
    }

    /// <summary>
    /// #WAITTHREAD id [flag] [timeout]: waits until the thread has finished, or with the flag "suspend" until it is
    /// suspended (#SUSPEND) or waiting. A timeout aborts the rest of the script.
    /// </summary>
    private static async ValueTask<Flow> WaitThread(CommandContext c)
    {
        var id = c.Text(0);
        var target = c.Engine.FindThread(id);
        if (target is null || target.Stopped) return Flow.Normal;
        var untilSuspended = c.HasValue(1) && c.Text(1).Trim().Equals("suspend", StringComparison.OrdinalIgnoreCase);
        if (untilSuspended && c.Engine.IsThreadSuspended(target)) return Flow.Normal;
        var timeout = c.HasValue(2) ? c.Expr(2).AsInteger() : 0;
        var tcs = new TaskCompletionSource<bool>();
        void Done(ScriptThread t)
        {
            if (ReferenceEquals(t, target)) tcs.TrySetResult(true);
        }
        void Waiting(int threadId)
        {
            if (threadId == target.Id) tcs.TrySetResult(true);
        }
        c.Engine.ThreadFinished += Done;
        if (untilSuspended)
        {
            c.Engine.ThreadSuspended += Done;
            c.Engine.ThreadStopHandlers.Waiting += Waiting;
        }
        var timer = timeout > 0 ? c.Host.Schedule(TimeSpan.FromMilliseconds(timeout), () => tcs.TrySetResult(false)) : null;
        var abort = c.Engine.AbortToken.Register(() => tcs.TrySetResult(false));
        try
        {
            return await tcs.Task && !Aborted(c) ? Flow.Normal : Flow.AbortAll;
        }
        finally
        {
            abort.Dispose();
            timer?.Dispose();
            c.Engine.ThreadFinished -= Done;
            c.Engine.ThreadSuspended -= Done;
            c.Engine.ThreadStopHandlers.Waiting -= Waiting;
        }
    }

    private static Flow Suspend(CommandContext c)
    {
        var id = c.Count > 0 ? c.Text(0) : "";
        var engine = c.Engine;
        if (engine.FindThread(id) is { } thread)
        {
            thread.Suspended = true;
            engine.OnThreadSuspended(thread);
            engine.TraceThread(ScriptTraceKind.ThreadEnd, thread, "suspended");
            return Flow.Normal;
        }
        var setting = id.Length == 0 ? (SettingItem?)engine.LastTrigger : FindTimed(c, id);
        switch (setting)
        {
            case Alarm alarm when c.Host.AlarmControl is { } ac:
                ac.Suspend(alarm);
                break;
            case Alarm alarm:
                alarm.Enabled = false;
                engine.OnSettingsChanged(alarm);
                break;
            case Trigger t when c.Host.TriggerControl is { } tc:
                tc.Suspend(t);
                break;
            case null:
                c.Warn($"no alarm, trigger or thread named \"{id}\"");
                break;
        }
        engine.LastSuspended = setting;
        return Flow.Normal;
    }

    private static Flow Resume(CommandContext c)
    {
        var id = c.Count > 0 ? c.Text(0) : "";
        var engine = c.Engine;
        if (engine.Waiters.Remove(id, out var waiter))
        {
            waiter(c.Script);
            return Flow.Normal;
        }
        if (engine.FindThread(id) is { } thread)
        {
            thread.Suspended = false;
            engine.TraceThread(ScriptTraceKind.ThreadResume, thread, "resumed");
            thread.ResumeAction?.Invoke();
            return Flow.Normal;
        }
        var setting = id.Length == 0 ? engine.LastSuspended : FindTimed(c, id);
        switch (setting)
        {
            case Alarm alarm when c.Host.AlarmControl is { } ac:
                ac.Resume(alarm);
                break;
            case Alarm alarm:
                alarm.Enabled = true;
                engine.OnSettingsChanged(alarm);
                break;
            case Trigger t when c.Host.TriggerControl is { } tc:
                tc.Resume(t);
                break;
        }
        return Flow.Normal;
    }

    private static SettingItem? FindTimed(CommandContext c, string id) =>
        c.Profile.All<Alarm>().FirstOrDefault(a => string.Equals(a.Name, id, StringComparison.OrdinalIgnoreCase) || a.TimeSpec == id)
        ?? (SettingItem?)c.Profile.All<Trigger>().FirstOrDefault(t => string.Equals(t.Name, id, StringComparison.OrdinalIgnoreCase) || t.Pattern == id);
}
