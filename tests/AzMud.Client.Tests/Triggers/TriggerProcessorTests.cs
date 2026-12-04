using System.Text.RegularExpressions;
using AzMud.Client.Tests.Support;
using AzMud.Client.Triggers;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Triggers;

public class TriggerProcessorTests
{
    private readonly SessionHarness _h = new(options: new ClientSessionOptions { PromptTimeout = TimeSpan.Zero });

    private List<string> Fired => _h.Engine.Executed.ToList();

    [Fact]
    public void Regex_trigger_receives_numbered_and_named_captures()
    {
        _h.AddTrigger(@"^(\w+) tells you '(?<msg>.*)'$", "tell");
        _h.Receive("Bob tells you 'hello there'\r\n");

        var (code, ctx) = Assert.Single(_h.Engine.Executions);
        Assert.Equal("tell", code);
        Assert.Equal(["Bob tells you 'hello there'", "Bob"], ctx.Args);
        Assert.Equal("hello there", ctx.Named["msg"]);
        Assert.Equal("Bob tells you 'hello there'", ctx.Line!.Line.Text);
        Assert.IsType<Trigger>(ctx.Source);
        Assert.Equal(0, ctx.Line.MatchStart);
        Assert.Equal(27, ctx.Line.MatchLength);
    }

    [Fact]
    public void Unmatched_optional_group_is_empty()
    {
        _h.AddTrigger(@"^a(x)?(b)$", "s");
        _h.Receive("ab\n");
        Assert.Equal(["ab", "", "b"], _h.Engine.Executions.Single().Context.Args);
    }

    [Fact]
    public void Fallback_zmud_patterns_are_case_insensitive_literals_with_anchors()
    {
        _h.AddTrigger("hungry", "eat", type: TriggerPatternType.ZMud);
        _h.AddTrigger("^You are", "anchored", type: TriggerPatternType.ZMud);
        _h.AddTrigger("(a+b)", "literal-parens", type: TriggerPatternType.ZMud);
        _h.Receive("You are HUNGRY.\nNot: You are\n(a+b)\n");
        Assert.Equal(["eat", "anchored", "literal-parens"], Fired);
    }

    [Fact]
    public void Case_sensitive_flag()
    {
        _h.AddTrigger("Dragon", "cs", TriggerFlags.OnLine | TriggerFlags.CaseSensitive);
        _h.Receive("a dragon\nA Dragon\n");
        Assert.Single(Fired);
    }

    [Fact]
    public void Gagged_lines_are_not_displayed()
    {
        _h.Engine.On("gag", ctx => ctx.Line!.Gagged = true);
        _h.AddTrigger("^spam", "gag");
        _h.Receive("keep\nspam spam\nkeep too\n");
        Assert.Equal(["keep", "keep too"], _h.Texts);
    }

    [Fact]
    public void Triggers_can_modify_and_insert_lines()
    {
        _h.Engine.On("sub", ctx =>
        {
            var l = ctx.Line!;
            l.Line.Replace(l.MatchStart, l.MatchLength, "[REDACTED]");
            l.InsertAfter.Add(new StyledLine("inserted") { IsLocal = true });
        });
        _h.AddTrigger(@"\d{4}-\d{4}", "sub");
        _h.Receive("card 1234-5678 ok\n");
        Assert.Equal(["card [REDACTED] ok", "inserted"], _h.Texts);
    }

    [Fact]
    public void Priority_order_and_stop_further()
    {
        _h.AddTrigger("x", "third", priority: 30);
        _h.AddTrigger("x", "first", priority: 10);
        _h.AddTrigger("x", "second", priority: 20);
        _h.Receive("x\n");
        Assert.Equal(["first", "second", "third"], Fired);

        _h.Engine.Executions.Clear();
        _h.AddTrigger("stop", "stopper", TriggerFlags.OnLine | TriggerFlags.StopFurther, priority: 15);
        _h.AddTrigger("stop", "never", priority: 16);
        _h.Receive("x stop\n");
        Assert.Equal(["first", "stopper"], Fired);
    }

    [Fact]
    public void Repeat_matches_fires_for_each_match()
    {
        var starts = new List<int>();
        _h.Engine.On("coin", ctx => starts.Add(ctx.Line!.MatchStart));
        _h.AddTrigger(@"(\d+) gold", "coin", TriggerFlags.OnLine | TriggerFlags.RepeatMatches);
        _h.Receive("5 gold and 10 gold\n");
        Assert.Equal([0, 11], starts);
        Assert.Equal(["5", "10"], _h.Engine.Executions.Select(e => e.Context.Args[1]));
    }

    [Fact]
    public void Temporary_triggers_are_removed_after_firing()
    {
        var t = _h.AddTrigger("once", "temp", TriggerFlags.OnLine | TriggerFlags.Temporary);
        _h.Receive("once\nonce\n");
        Assert.Single(Fired);
        Assert.Null(t.Parent);
        Assert.DoesNotContain(t, _h.Profile.All<Trigger>());
    }

    [Fact]
    public void Disabled_triggers_and_classes_do_not_fire()
    {
        var cls = _h.Profile.Root.Add(new ClassFolder { Name = "Combat" });
        _h.AddTrigger("hit", "in-class", folder: cls);
        var disabled = _h.AddTrigger("hit", "disabled");
        disabled.Enabled = false;
        cls.SetEnabledTree(false); // folder toggle writes the whole subtree
        _h.Receive("hit\n");
        Assert.Empty(Fired);

        cls.SetEnabledTree(true); // enabled without notification: evaluated live
        _h.Receive("hit\n");
        Assert.Equal(["in-class"], Fired);
    }

    [Fact]
    public void New_triggers_take_effect_after_notify()
    {
        _h.Receive("warm up the trigger cache\n");
        _h.Profile.Root.Add(new Trigger { Pattern = "new", Script = "added", PatternType = TriggerPatternType.Regex });
        _h.Receive("new\n");
        Assert.Empty(Fired); // cached list
        _h.Session.NotifySettingsChanged();
        _h.Receive("new\n");
        Assert.Equal(["added"], Fired);
    }

    [Fact]
    public void Edited_pattern_is_recompiled()
    {
        var t = _h.AddTrigger("old", "s");
        t.Pattern = "new";
        _h.Session.NotifySettingsChanged(t);
        _h.Receive("old\nnew\n");
        Assert.Single(Fired);
    }

    [Fact]
    public void Invalid_regex_reports_one_error_and_other_triggers_still_run()
    {
        _h.AddTrigger("(unclosed", "bad");
        _h.AddTrigger("line", "good");
        _h.Receive("line one\nline two\n");
        Assert.Equal(["good", "good"], Fired);
        Assert.Single(_h.Texts, t => t.Contains("Invalid trigger pattern"));
    }

    [Fact]
    public void Throwing_script_is_isolated()
    {
        _h.Engine.On("throw", _ => throw new InvalidOperationException("kaboom"));
        _h.AddTrigger("x", "throw", priority: 1);
        _h.AddTrigger("x", "after", priority: 2);
        _h.Receive("x\n");
        Assert.Equal(["throw", "after"], Fired);
        Assert.Contains(_h.Texts, t => t.Contains("kaboom"));
        Assert.Contains("x", _h.Texts); // the line is still displayed
    }

    [Fact]
    public void Match_color_triggers_match_ansi_text()
    {
        _h.AddTrigger(@"\x1B\[1;31m(\w+)", "red-word", TriggerFlags.OnLine | TriggerFlags.MatchColor);
        _h.Receive("plain \x1B[1;31mdanger\x1B[0m zone\nplain danger\n");
        var (_, ctx) = Assert.Single(_h.Engine.Executions);
        Assert.Equal("danger", ctx.Args[1]); // group text is the plain text
        Assert.Equal(6, ctx.Line!.MatchStart); // mapped back to plain-text positions
        Assert.Equal(6, ctx.Line.MatchLength);
    }

    [Fact]
    public void Custom_pattern_compiler_is_used_and_cached()
    {
        var compiler = new CountingCompiler();
        _h.Session.PatternCompiler = compiler;
        _h.AddTrigger("zmud", "z", type: TriggerPatternType.ZMud);
        _h.Receive("zmud\nzmud\nzmud\n");
        Assert.Equal(3, Fired.Count);
        Assert.Equal(1, compiler.Calls);
        _h.Session.NotifySettingsChanged();
        _h.Receive("zmud\n");
        Assert.Equal(2, compiler.Calls);
    }

    private sealed class CountingCompiler : IPatternCompiler
    {
        public int Calls { get; private set; }

        public Regex Compile(string pattern, TriggerPatternType type, bool caseSensitive)
        {
            Calls++;
            return DefaultPatternCompiler.Instance.Compile(pattern, type, caseSensitive);
        }
    }

    [Fact]
    public void Input_triggers_fire_on_sent_commands_and_can_gag_them()
    {
        // Covered with a connection in ClientSessionTests; here the processor is exercised directly.
        _h.Engine.On("block", ctx => ctx.Line!.Gagged = true);
        _h.AddTrigger("^quit$", "block", TriggerFlags.OnInput);
        _h.AddTrigger("^quit$", "line-only");
        var ctx = new LineContext(new StyledLine("quit"));
        _h.Session.Triggers.ProcessInput(ctx);
        Assert.True(ctx.Gagged);
        Assert.Equal(["block"], Fired);
    }
}

public class MultiStateTriggerTests
{
    private readonly SessionHarness _h = new(options: new ClientSessionOptions { PromptTimeout = TimeSpan.Zero });

    private List<string> Fired => _h.Engine.Executed.ToList();

    private Trigger Add(string pattern, string script, params TriggerCondition[] conditions)
    {
        var t = new Trigger { Pattern = pattern, Script = script, PatternType = TriggerPatternType.Regex };
        t.Conditions.AddRange(conditions);
        _h.Profile.Root.Add(t);
        _h.Session.NotifySettingsChanged(t);
        return t;
    }

    private static TriggerCondition Cond(TriggerConditionType type, string pattern, string script, int param = 0) =>
        new() { ConditionType = type, Pattern = pattern, Script = script, Param = param, PatternType = TriggerPatternType.Regex };

    [Fact]
    public void Pattern_states_advance_then_reset()
    {
        var t = Add("^start", "s0", Cond(TriggerConditionType.Pattern, "^middle", "s1"), Cond(TriggerConditionType.Pattern, "^end", "s2"));
        _h.Receive("middle\nstart\nnoise\nmiddle\nstart\nend\n");
        Assert.Equal(["s0", "s1", "s2"], Fired);
        Assert.Equal(0, _h.Session.Triggers.GetState(t));
        _h.Receive("start\n");
        Assert.Equal(1, _h.Session.Triggers.GetState(t));
    }

    [Fact]
    public void Next_line_must_match_immediately()
    {
        Add("^a$", "a", Cond(TriggerConditionType.NextLine, "^b$", "b"));
        _h.Receive("a\nx\nb\n");  // x breaks the chain
        Assert.Equal(["a"], Fired);
        _h.Receive("a\nb\n");
        Assert.Equal(["a", "a", "b"], Fired);
    }

    [Fact]
    public void Failed_state_retests_the_line_against_state_zero()
    {
        Add("^a$", "a", Cond(TriggerConditionType.NextLine, "^b$", "b"));
        _h.Receive("a\na\nb\n");
        Assert.Equal(["a", "a", "b"], Fired);
    }

    [Fact]
    public void Within_lines_allows_a_window()
    {
        Add("^hp$", "hp", Cond(TriggerConditionType.WithinLines, "^mana$", "mana", 2));
        _h.Receive("hp\nx\nmana\n");
        Assert.Equal(["hp", "mana"], Fired);
        _h.Receive("hp\nx\ny\nmana\n");
        Assert.Equal(["hp", "mana", "hp"], Fired);
    }

    [Fact]
    public void Skip_ignores_n_lines_then_waits_for_the_pattern()
    {
        var lines = new List<string>();
        _h.Engine.On("hello", ctx => lines.Add(ctx.Line!.Line.Text));
        // cMUD help example: #TRIGGER {Zugg} ; #COND {Hello} {...} {Skip|Param=5}
        Add("Zugg", "zugg", Cond(TriggerConditionType.Skip, "Hello", "hello", 5));
        _h.Receive("Zugg\nHello 1\nZugg\n3\n4\n5\nnot yet\nHello 7\nHello 8\n");
        Assert.Equal(["zugg", "hello"], Fired);
        Assert.Equal(["Hello 7"], lines);
    }

    [Fact]
    public void Skip_with_empty_pattern_fires_on_the_following_line()
    {
        var lines = new List<string>();
        _h.Engine.On("skipped", ctx => lines.Add(ctx.Line!.Line.Text));
        Add("^header$", "h", Cond(TriggerConditionType.Skip, "", "skipped", 2));
        _h.Receive("header\none\ntwo\nthree\nfour\n");
        Assert.Equal(["three"], lines);
    }

    [Fact]
    public void Wait_with_empty_pattern_fires_when_the_time_is_up()
    {
        var t = Add("^cast$", "cast", Cond(TriggerConditionType.Wait, "", "done", 1000));
        _h.Receive("cast\n");
        _h.AdvanceMs(999);
        Assert.Equal(["cast"], Fired);
        _h.AdvanceMs(1);
        Assert.Equal(["cast", "done"], Fired);
        Assert.Equal(0, _h.Session.Triggers.GetState(t));
    }

    [Fact]
    public void Wait_with_pattern_ignores_lines_until_the_time_is_up()
    {
        Add("Zugg", "zugg", Cond(TriggerConditionType.Wait, "Hello", "hello", 5000));
        _h.Receive("Zugg\n");
        _h.AdvanceMs(1000);
        _h.Receive("Hello (too early)\n");
        _h.AdvanceMs(4000);
        Assert.Equal(["zugg"], Fired);
        _h.Receive("something else\nHello\n");
        Assert.Equal(["zugg", "hello"], Fired);
    }

    [Fact]
    public void Wait_is_cancelled_when_state_changes()
    {
        var t = Add("^cast$", "cast", Cond(TriggerConditionType.Wait, "", "done", 1000));
        _h.Receive("cast\n");
        _h.Session.Triggers.SetState(t, 0);
        _h.AdvanceMs(2000);
        Assert.Equal(["cast"], Fired);
    }

    [Fact]
    public void Suspended_wait_resumes_with_the_remaining_time()
    {
        var t = Add("^cast$", "cast", Cond(TriggerConditionType.Wait, "", "done", 1000));
        _h.Receive("cast\n");
        _h.AdvanceMs(400);
        _h.Session.Triggers.Suspend(t);
        _h.AdvanceMs(5000);
        Assert.Equal(["cast"], Fired);
        _h.Session.Triggers.Resume(t);
        _h.AdvanceMs(599);
        Assert.Equal(["cast"], Fired);
        _h.AdvanceMs(1);
        Assert.Equal(["cast", "done"], Fired);
    }

    [Fact]
    public void Duration_fires_on_each_match_then_moves_on()
    {
        var t = Add("^go$", "go", Cond(TriggerConditionType.Duration, "^hello", "hello", 500), Cond(TriggerConditionType.Pattern, "^after", "after"));
        _h.Receive("go\n");
        _h.AdvanceMs(100);
        _h.Receive("hello 1\nnoise\n");
        _h.AdvanceMs(300);
        _h.Receive("hello 2\n");
        Assert.Equal(["go", "hello", "hello"], Fired);
        Assert.Equal(1, _h.Session.Triggers.GetState(t));

        _h.AdvanceMs(200); // time is up; the next line moves the trigger on and is tested against the next state
        _h.Receive("after\n");
        Assert.Equal(["go", "hello", "hello", "after"], Fired);
        Assert.Equal(0, _h.Session.Triggers.GetState(t));
    }

    [Fact]
    public void Reparse_tests_the_same_line_and_always_advances()
    {
        // cMUD help example: count Zugg / Darker mentions in tells.
        Add(@"(\w+) tells you", "tell",
            Cond(TriggerConditionType.Reparse, "Zugg", "zugg"),
            Cond(TriggerConditionType.Reparse, "Darker", "darker"));
        _h.Receive("Bob tells you Zugg and Darker rock\n");
        Assert.Equal(["tell", "zugg", "darker"], Fired);

        _h.Engine.Executions.Clear();
        _h.Receive("Ann tells you Darker only\nZugg\n");
        Assert.Equal(["tell", "darker"], Fired); // the unmatched Zugg state still advanced
    }

    [Fact]
    public void Loop_pattern_fires_on_the_next_n_matches()
    {
        Add("Zugg", "zugg", Cond(TriggerConditionType.LoopPattern, "Hello", "hello", 2));
        _h.Receive("Zugg\nHello\nnoise\nHello\nHello\n");
        Assert.Equal(["zugg", "hello", "hello"], Fired);
    }

    [Fact]
    public void Manual_state_advances_via_set_condition_or_fire()
    {
        var t = Add("^a$", "a", new TriggerCondition { ConditionType = TriggerConditionType.Manual, Script = "manual" });
        _h.Receive("a\nanything\n");
        Assert.Equal(["a"], Fired);
        Assert.Equal(1, _h.Session.Triggers.GetState(t));
        _h.Session.Triggers.SetCondition(t, -1);
        Assert.Equal(["a", "manual"], Fired);
        Assert.Equal(0, _h.Session.Triggers.GetState(t));

        _h.Session.Triggers.SetCondition(t, 1); // set in advance: fires as soon as the state is reached
        _h.Receive("a\n");
        Assert.Equal(["a", "manual", "a", "manual"], Fired);

        _h.Receive("a\n");
        _h.Session.Triggers.Fire(t);
        Assert.Equal(6, Fired.Count);
    }

    [Fact]
    public void Expression_condition_is_tested_on_entry_lines_and_variable_changes()
    {
        var hp = 50;
        _h.Engine.OnEvaluate("@hp < 20", _ => hp < 20 ? "1" : "0");
        var t = Add("^tick$", "tick", new TriggerCondition { ConditionType = TriggerConditionType.Expression, Pattern = "@hp < 20", Script = "flee" });
        _h.Receive("tick\nx\n");
        Assert.Equal(["tick"], Fired);

        hp = 10;
        _h.Session.NotifySettingsChanged(_h.Profile.GetOrCreateVariable("hp")); // variable changed
        Assert.Equal(["tick", "flee"], Fired);

        _h.Receive("tick\n"); // true on entry: fires immediately
        Assert.Equal(["tick", "flee", "tick", "flee"], Fired);
        Assert.Equal(0, _h.Session.Triggers.GetState(t));
    }

    [Fact]
    public void Script_can_override_the_next_state()
    {
        Trigger? t = null;
        _h.Engine.On("s0", _ => _h.Session.Triggers.SetState(t!, 2));
        t = Add("^a", "s0", Cond(TriggerConditionType.Pattern, "^b", "s1"), Cond(TriggerConditionType.Pattern, "^c", "s2"));
        _h.Receive("a\nb\nc\n");
        Assert.Equal(["s0", "s2"], Fired);
    }

    [Fact]
    public void Temporary_multistate_trigger_is_removed_after_last_state()
    {
        var t = Add("^a", "s0", Cond(TriggerConditionType.Pattern, "^b", "s1"));
        t.Flags |= TriggerFlags.Temporary;
        _h.Receive("a\n");
        Assert.NotNull(t.Parent);
        _h.Receive("b\n");
        Assert.Null(t.Parent);
    }

    [Fact]
    public void Conditions_removed_while_in_a_later_state_reset_the_trigger()
    {
        var t = Add("^a", "s0", Cond(TriggerConditionType.Pattern, "^b", "s1"));
        _h.Receive("a\n");
        t.Conditions.Clear();
        _h.Receive("a\n");
        Assert.Equal(["s0", "s0"], Fired);
    }
}
