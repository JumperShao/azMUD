using System.Text.RegularExpressions;
using AMud.Client.Ansi;
using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.Core.Text;

namespace AMud.Client.Triggers;

/// <summary>What kind of text is being matched against triggers.</summary>
public enum TriggerInputKind
{
    /// <summary>A complete line received from the MUD (triggers with <see cref="TriggerFlags.OnLine"/>).</summary>
    Line,
    /// <summary>A prompt / partial line (triggers with <see cref="TriggerFlags.OnPrompt"/>).</summary>
    Prompt,
    /// <summary>A command being sent to the MUD (triggers with <see cref="TriggerFlags.OnInput"/>).</summary>
    Input,
}

/// <summary>
/// Matches lines against the profile's triggers and runs their scripts, including cMUD multi-state triggers
/// (<see cref="Trigger.Conditions"/>). Must be used on the script thread.
/// </summary>
/// <remarks>
/// <para>Triggers are evaluated in priority order (<see cref="Profile.Active{T}"/> ordering). Only one state of a
/// trigger is active at a time: state 0 is the trigger's own pattern, state <c>k</c> is <c>Conditions[k-1]</c>.
/// When a state fires its script runs and the trigger advances, wrapping to state 0 after the last state
/// (a <see cref="TriggerFlags.Temporary"/> trigger is deleted at that point).</para>
/// <para>Condition types follow the cMUD help ("Multistate triggers", "Trigger Types"):
/// <b>Pattern</b> waits for a matching line. <b>WithinLines(N)</b> must match within the next N lines, otherwise
/// the trigger resets. <b>NextLine</b> is WithinLines(1). <b>Skip(N)</b> ignores the next N lines, then waits for the
/// pattern (an empty pattern matches any line). <b>Wait(ms)</b> ignores lines for ms, then waits for the pattern;
/// with an empty pattern it fires as soon as the time is up. <b>Duration(ms)</b> fires on every matching line for
/// ms, then (on the next line) moves to the next state without running its script. <b>LoopPattern(N)</b> fires on
/// the next N matching lines, then advances. <b>Reparse</b> re-tests the line that fired the previous state and
/// advances whether or not it matched (running its script only on a match). <b>Expression</b> fires when its
/// expression (evaluated by the condition's engine) is true: tested when the state becomes active, on each line and
/// on <see cref="CheckExpressions"/>. <b>Manual</b> only fires via <see cref="SetCondition"/> / <see cref="Fire"/>.
/// When a state resets, the same line is re-tested against state 0.</para>
/// </remarks>
public sealed class TriggerProcessor : ITriggerControl
{
    private readonly IClientHost _host;
    private readonly TimeProvider _time;
    private readonly AnsiEncoder _encoder;
    private readonly Dictionary<(string Pattern, TriggerPatternType Type, bool CaseSensitive), Regex?> _regexCache = new();
    private readonly Dictionary<Trigger, StateInfo> _states = new(ReferenceEqualityComparer.Instance);
    private IPatternCompiler _compiler;
    private List<Trigger>? _triggers;

    public TriggerProcessor(IClientHost host, TimeProvider? time = null, AnsiEncoder? encoder = null, IPatternCompiler? compiler = null)
    {
        _host = host;
        _time = time ?? TimeProvider.System;
        _encoder = encoder ?? new AnsiEncoder();
        _compiler = compiler ?? DefaultPatternCompiler.Instance;
    }

    /// <summary>The compiler for trigger patterns. Setting it clears the compiled-pattern cache.</summary>
    public IPatternCompiler PatternCompiler
    {
        get => _compiler;
        set
        {
            _compiler = value ?? DefaultPatternCompiler.Instance;
            _regexCache.Clear();
        }
    }

    /// <summary>The encoder used to build the ANSI text that <see cref="TriggerFlags.MatchColor"/> triggers match.</summary>
    public AnsiEncoder Encoder => _encoder;

    /// <summary>
    /// Drops cached trigger lists (call after the settings tree changes); with no item, also the compiled
    /// patterns. If <paramref name="item"/> is a trigger, its state machine is reset.
    /// </summary>
    public void Invalidate(SettingItem? item = null)
    {
        _triggers = null;
        if (item is null) _regexCache.Clear();
        if (item is Trigger t) Reset(t);
        foreach (var removed in _states.Keys.Where(k => k.Parent is null).ToList()) Reset(removed);
    }

    /// <summary>Processes a received line (or prompt, if <see cref="LineContext.IsPrompt"/>).</summary>
    /// <param name="line">The line; triggers may gag or modify it.</param>
    /// <param name="excludePromptTriggers">Skip triggers whose current state fires on prompts (used when a
    /// prompt that was already processed is completed by a newline without new text).</param>
    public void ProcessLine(LineContext line, bool excludePromptTriggers = false) =>
        Process(line, line.IsPrompt ? TriggerInputKind.Prompt : TriggerInputKind.Line, excludePromptTriggers);

    /// <summary>Processes a command about to be sent (OnInput / "command input" triggers). A gag cancels sending.</summary>
    public void ProcessInput(LineContext input) => Process(input, TriggerInputKind.Input, false);

    /// <summary>Re-tests triggers waiting in an Expression state (call when variables change).</summary>
    public void CheckExpressions()
    {
        foreach (var t in Triggers)
        {
            if (t.Parent is null || !t.IsEffectivelyEnabled || !_states.TryGetValue(t, out var st) || st.Index == 0) continue;
            if (st.Index > t.Conditions.Count || t.Conditions[st.Index - 1].ConditionType != TriggerConditionType.Expression) continue;
            Guard(t, () =>
            {
                if (EvaluateExpression(t.Conditions[st.Index - 1], null)) FireState(t, st, null, null, null, advance: true);
            });
        }
    }

    /// <summary>Current state index of <paramref name="trigger"/> (0 = waiting for its own pattern).</summary>
    public int GetState(Trigger trigger) => _states.TryGetValue(trigger, out var s) ? s.Index : 0;

    /// <summary>Makes <paramref name="state"/> the active state of <paramref name="trigger"/> (cMUD #STATE; 0 resets).</summary>
    public void SetState(Trigger trigger, int state)
    {
        var st = GetOrCreateState(trigger);
        state = Math.Clamp(state, 0, trigger.Conditions.Count);
        st.Flags.Remove(state);
        EnterState(trigger, st, state);
    }

    /// <summary>
    /// Sets the condition flag of a state (cMUD #SET, used by Manual states). Setting the active Manual state
    /// to true fires it; a flag set in advance fires the Manual state as soon as it becomes active.
    /// </summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="state">State index, or -1 for the current state.</param>
    /// <param name="value">True to satisfy the condition.</param>
    public void SetCondition(Trigger trigger, int state, bool value = true)
    {
        var st = GetOrCreateState(trigger);
        if (state < 0) state = st.Index;
        if (!value)
        {
            st.Flags.Remove(state);
            return;
        }
        if (state == st.Index) FireState(trigger, st, null, null, null, advance: true);
        else st.Flags.Add(state);
    }

    public void Reset(Trigger trigger)
    {
        if (_states.Remove(trigger, out var s)) s.Timer?.Dispose();
    }

    public void ResetAll()
    {
        foreach (var s in _states.Values) s.Timer?.Dispose();
        _states.Clear();
    }

    /// <summary>Fires the current state of <paramref name="trigger"/> regardless of its type and advances it.</summary>
    public void Fire(Trigger trigger, LineContext? line = null)
    {
        var st = GetOrCreateState(trigger);
        FireState(trigger, st, line, null, line is null ? null : new LineText(line.Line, _encoder), advance: true);
    }

    /// <summary>Pauses the clock of a trigger in a Wait/Duration state (cMUD #SUSPEND).</summary>
    public void Suspend(Trigger trigger)
    {
        var st = GetOrCreateState(trigger);
        if (st.SuspendedAt is not null) return;
        st.SuspendedAt = _time.GetTimestamp();
        st.Timer?.Dispose();
        st.Timer = null;
    }

    /// <summary>Resumes a suspended trigger (cMUD #RESUME).</summary>
    public void Resume(Trigger trigger)
    {
        if (!_states.TryGetValue(trigger, out var st) || st.SuspendedAt is not { } at) return;
        st.EnteredAt += _time.GetTimestamp() - at;
        st.SuspendedAt = null;
        ArmWait(trigger, st);
    }

    /// <summary>Compiles (or fetches from cache) a pattern; returns null and reports an error if it is invalid.</summary>
    public Regex? GetRegex(string pattern, TriggerPatternType type, bool caseSensitive)
    {
        var key = (pattern, type, caseSensitive);
        if (_regexCache.TryGetValue(key, out var cached)) return cached;
        Regex? regex;
        try
        {
            regex = _compiler.Compile(pattern, type, caseSensitive);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or NotSupportedException)
        {
            _host.Error($"Invalid trigger pattern \"{pattern}\": {ex.Message}");
            regex = null;
        }
        if (_regexCache.Count > 10_000) _regexCache.Clear();
        _regexCache[key] = regex;
        return regex;
    }

    // ------------------------------------------------------------------ evaluation

    private List<Trigger> Triggers => _triggers ??= _host.Profile.All<Trigger>()
        .Select((t, i) => (t, i)).OrderBy(x => x.t.Priority).ThenBy(x => x.i).Select(x => x.t).ToList();

    private void Process(LineContext ctx, TriggerInputKind kind, bool excludePrompt)
    {
        var text = new LineText(ctx.Line, _encoder);
        foreach (var trigger in Triggers)
        {
            if (ctx.StopProcessing) break;
            if (trigger.Parent is null || !trigger.IsEffectivelyEnabled) continue;
            Guard(trigger, () =>
            {
                var st = GetOrCreateState(trigger);
                if (st.Index > trigger.Conditions.Count) EnterState(trigger, st, 0);
                if (kind == TriggerInputKind.Line && st.Index > 0) st.Lines++;
                Evaluate(trigger, st, ctx, kind, excludePrompt, text, retry: true);
            });
        }
    }

    private void Guard(Trigger trigger, Action action)
    {
        try
        {
            action();
        }
        catch (RegexMatchTimeoutException)
        {
            _host.Error($"Trigger \"{Describe(trigger)}\" timed out while matching; check its pattern.");
        }
        catch (Exception ex)
        {
            _host.Error($"Trigger \"{Describe(trigger)}\" failed: {ex.Message}");
        }
    }

    private void Evaluate(Trigger t, StateInfo st, LineContext ctx, TriggerInputKind kind, bool excludePrompt, LineText text, bool retry)
    {
        var cond = st.Index == 0 ? null : t.Conditions[st.Index - 1];
        var flags = cond?.Flags ?? t.Flags;
        if (!Applies(flags, kind) || (excludePrompt && (flags & TriggerFlags.OnPrompt) != 0)) return;

        var type = cond?.ConditionType ?? TriggerConditionType.Pattern;
        var param = cond?.Param ?? 0;
        var isLine = kind == TriggerInputKind.Line;
        switch (type)
        {
            case TriggerConditionType.Manual:
                return;
            case TriggerConditionType.Wait:
                if (cond!.Pattern.Length == 0 || Elapsed(st) < TimeSpan.FromMilliseconds(param)) return; // still waiting
                break;
            case TriggerConditionType.Skip:
                if (!isLine || st.Lines <= Math.Max(0, param)) return; // skipping
                break;
            case TriggerConditionType.Duration when Elapsed(st) > TimeSpan.FromMilliseconds(param):
                // Time is up: move on without running this state's script, and test the line against the next state.
                if (Advance(t, st) && retry) Evaluate(t, st, ctx, kind, excludePrompt, text, retry: false);
                return;
            case TriggerConditionType.Expression:
                if (EvaluateExpression(cond!, ctx)) FireState(t, st, ctx, null, text, advance: true);
                return;
            case TriggerConditionType.Reparse:
                // Reached on a later line (e.g. via #STATE): test this line, then advance regardless.
                FireOrAdvance(t, st, ctx, text, Match(t, cond, flags, text));
                return;
        }

        var matches = Match(t, cond, flags, text);
        if (matches is not null)
        {
            switch (type)
            {
                case TriggerConditionType.Duration:
                    FireState(t, st, ctx, matches, text, advance: false); // fires on every match within the time
                    break;
                case TriggerConditionType.LoopPattern:
                    var done = ++st.Count >= Math.Max(1, param);
                    FireState(t, st, ctx, matches, text, advance: done);
                    break;
                default:
                    FireState(t, st, ctx, matches, text, advance: true);
                    break;
            }
            return;
        }

        var limit = type == TriggerConditionType.NextLine ? 1 : Math.Max(1, param);
        if (isLine && type is TriggerConditionType.NextLine or TriggerConditionType.WithinLines && st.Lines >= limit)
        {
            EnterState(t, st, 0); // not matched within the window: reset and re-test this line
            if (retry) Evaluate(t, st, ctx, kind, excludePrompt, text, retry: false);
        }
    }

    private static bool Applies(TriggerFlags flags, TriggerInputKind kind)
    {
        const TriggerFlags kinds = TriggerFlags.OnLine | TriggerFlags.OnPrompt | TriggerFlags.OnInput;
        if ((flags & kinds) == 0) flags |= TriggerFlags.OnLine; // no kind selected: zMUD default
        return kind switch
        {
            TriggerInputKind.Line => (flags & TriggerFlags.OnLine) != 0,
            TriggerInputKind.Prompt => (flags & TriggerFlags.OnPrompt) != 0,
            _ => (flags & TriggerFlags.OnInput) != 0,
        };
    }

    /// <summary>Returns the matches for the state's pattern (all of them with RepeatMatches), or null if none.</summary>
    private List<Match>? Match(Trigger t, TriggerCondition? cond, TriggerFlags flags, LineText text)
    {
        var pattern = cond?.Pattern ?? t.Pattern;
        if (pattern.Length == 0)
        {
            // A trigger needs a pattern; an empty condition pattern matches any line.
            return cond is null ? null : [System.Text.RegularExpressions.Match.Empty];
        }

        var regex = GetRegex(pattern, cond?.PatternType ?? t.PatternType, (flags & TriggerFlags.CaseSensitive) != 0);
        if (regex is null) return null;

        var input = (flags & TriggerFlags.MatchColor) != 0 ? text.Encoded : text.Plain;
        if ((flags & TriggerFlags.RepeatMatches) == 0)
        {
            var m = regex.Match(input);
            return m.Success ? [m] : null;
        }
        var all = regex.Matches(input).ToList();
        return all.Count > 0 ? all : null;
    }

    private void FireOrAdvance(Trigger t, StateInfo st, LineContext ctx, LineText text, List<Match>? matches)
    {
        if (matches is not null) FireState(t, st, ctx, matches, text, advance: true);
        else if (Advance(t, st)) OnStateEntered(t, st, ctx, text);
    }

    private void FireState(Trigger t, StateInfo st, LineContext? ctx, List<Match>? matches, LineText? text, bool advance)
    {
        var index = st.Index;
        var cond = index == 0 ? null : t.Conditions[index - 1];
        var flags = cond?.Flags ?? t.Flags;
        var script = cond?.Script ?? t.Script;
        var language = cond?.Language ?? t.Language;

        // Advance before running the script so that a script calling #STATE wins.
        var stillActive = !advance || Advance(t, st);
        var entered = st.Generation;

        var colored = (flags & TriggerFlags.MatchColor) != 0;
        foreach (var match in (IEnumerable<Match?>?)matches ?? [null])
        {
            if (ctx is not null && match is not null && text is not null)
            {
                var (start, length) = PlainSpan(match.Index, match.Length, colored, text);
                ctx.MatchStart = start;
                ctx.MatchLength = length;
            }
            var context = BuildContext(t, ctx, match, colored, text);
            if (script.Length > 0) _host.RunScript(script, language, context);
            text?.Invalidate(); // the script may have changed the line
        }

        if (ctx is not null && ((flags | t.Flags) & TriggerFlags.StopFurther) != 0) ctx.StopProcessing = true;

        // States that act as soon as they become active (Reparse, Expression, pre-set Manual).
        if (advance && stillActive && st.Generation == entered) OnStateEntered(t, st, ctx, text);
    }

    /// <summary>Moves to the next state (wrapping to 0). Returns false if the trigger was deleted (temporary).</summary>
    private bool Advance(Trigger t, StateInfo st)
    {
        var wrapped = st.Index >= t.Conditions.Count;
        EnterState(t, st, wrapped ? 0 : st.Index + 1);
        if (!wrapped || !t.Has(TriggerFlags.Temporary)) return true;
        t.Parent?.Remove(t);
        Reset(t);
        _host.NotifySettingsChanged(t);
        return false;
    }

    private void OnStateEntered(Trigger t, StateInfo st, LineContext? ctx, LineText? text)
    {
        if (st.Index == 0) return;
        var cond = t.Conditions[st.Index - 1];
        switch (cond.ConditionType)
        {
            case TriggerConditionType.Reparse when ctx is not null && text is not null:
                FireOrAdvance(t, st, ctx, text, Match(t, cond, cond.Flags, text));
                break;
            case TriggerConditionType.Expression when EvaluateExpression(cond, ctx):
                FireState(t, st, ctx, null, text, advance: true);
                break;
            case TriggerConditionType.Manual when st.Flags.Remove(st.Index):
                FireState(t, st, ctx, null, text, advance: true);
                break;
        }
    }

    private static (int Start, int Length) PlainSpan(int index, int length, bool colored, LineText text)
    {
        if (!colored) return (index, length);
        var map = text.Map;
        var start = map[Math.Min(index, map.Length - 1)];
        var end = map[Math.Min(index + length, map.Length - 1)];
        return (start, end - start);
    }

    private static ScriptContext BuildContext(Trigger t, LineContext? ctx, Match? match, bool colored, LineText? text)
    {
        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (match is null || !match.Success)
        {
            var whole = ctx?.Line.Text ?? "";
            return new ScriptContext { Args = [whole], Named = named, Line = ctx, Source = t };
        }

        var args = new List<string>();
        foreach (Group g in match.Groups)
        {
            var value = g.Success ? GroupText(g, colored, text) : "";
            if (int.TryParse(g.Name, out var number))
            {
                while (args.Count <= number) args.Add("");
                args[number] = value;
            }
            else
            {
                named[g.Name] = value;
            }
        }
        return new ScriptContext { Args = args, Named = named, Line = ctx, Source = t };
    }

    /// <summary>Group text; for colour matches, the plain text the group covers (escape codes stripped).</summary>
    private static string GroupText(Group g, bool colored, LineText? text)
    {
        if (!colored || text is null) return g.Value;
        var (start, length) = PlainSpan(g.Index, g.Length, colored: true, text);
        var plain = text.Plain;
        return plain.Substring(Math.Min(start, plain.Length), Math.Min(length, Math.Max(0, plain.Length - start)));
    }

    private bool EvaluateExpression(TriggerCondition cond, LineContext? ctx)
    {
        var engine = _host.GetEngine(cond.Language);
        if (engine is null || cond.Pattern.Length == 0) return false;
        var result = engine.Evaluate(cond.Pattern, new ScriptContext { Line = ctx, Args = [ctx?.Line.Text ?? ""] }).Trim();
        return result.Length > 0 && result != "0" && !result.Equals("false", StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ state

    private StateInfo GetOrCreateState(Trigger t)
    {
        if (!_states.TryGetValue(t, out var st))
        {
            st = new StateInfo { EnteredAt = _time.GetTimestamp() };
            _states[t] = st;
        }
        return st;
    }

    private TimeSpan Elapsed(StateInfo st) =>
        TimeSpan.FromSeconds((double)((st.SuspendedAt ?? _time.GetTimestamp()) - st.EnteredAt) / _time.TimestampFrequency);

    private void EnterState(Trigger t, StateInfo st, int index)
    {
        st.Timer?.Dispose();
        st.Timer = null;
        st.Index = index;
        st.Lines = 0;
        st.Count = 0;
        st.EnteredAt = _time.GetTimestamp();
        st.SuspendedAt = null;
        st.Generation++;
        ArmWait(t, st);
    }

    /// <summary>A Wait state with an empty pattern fires by itself when its time is up.</summary>
    private void ArmWait(Trigger t, StateInfo st)
    {
        if (st.Index == 0 || st.Index > t.Conditions.Count) return;
        if (t.Conditions[st.Index - 1] is not { ConditionType: TriggerConditionType.Wait, Pattern.Length: 0 } wait) return;
        var generation = st.Generation;
        var remaining = TimeSpan.FromMilliseconds(Math.Max(0, wait.Param)) - Elapsed(st);
        st.Timer = _host.Schedule(remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining, () =>
        {
            if (st.Generation != generation || st.SuspendedAt is not null || t.Parent is null || !t.IsEffectivelyEnabled) return;
            Guard(t, () => FireState(t, st, null, null, null, advance: true));
        });
    }

    private static string Describe(Trigger t) => t.Name.Length > 0 ? t.Name : t.Pattern;

    private sealed class StateInfo
    {
        public int Index;
        /// <summary>Lines received since the state became active.</summary>
        public int Lines;
        /// <summary>Matches so far (LoopPattern).</summary>
        public int Count;
        public long EnteredAt;
        public long? SuspendedAt;
        public int Generation;
        public IDisposable? Timer;
        /// <summary>Manual-state condition flags set in advance with <see cref="SetCondition"/>.</summary>
        public readonly HashSet<int> Flags = new();
    }

    /// <summary>Lazily computed plain and ANSI-encoded text of a line, invalidated when a script runs.</summary>
    private sealed class LineText(StyledLine line, AnsiEncoder encoder)
    {
        private string? _plain;
        private string? _encoded;
        private int[]? _map;

        public string Plain => _plain ??= line.Text;

        public string Encoded
        {
            get
            {
                if (_encoded is null) _encoded = encoder.Encode(line, out _map);
                return _encoded;
            }
        }

        public int[] Map
        {
            get
            {
                _ = Encoded;
                return _map!;
            }
        }

        public void Invalidate()
        {
            _plain = null;
            _encoded = null;
            _map = null;
        }
    }
}
