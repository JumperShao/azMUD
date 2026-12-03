using System.Text;
using System.Text.RegularExpressions;
using AzMud.Client.Ansi;
using AzMud.Client.Logging;
using AzMud.Client.Telnet;
using AzMud.Client.Tests.Support;
using AzMud.Client.Triggers;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Triggers;

/// <summary>Host-side trigger features of the Core model: variable captures and dependencies, positions, state
/// captures, #IGNORE/#GAG*, trigger types, flags and class scripts.</summary>
public class CoreModelTriggerTests
{
    private readonly SessionHarness _h = new(options: new ClientSessionOptions { PromptTimeout = TimeSpan.Zero });

    /// <summary>
    /// A pattern compiler that understands two zMUD-like tokens: <c>&amp;name</c> (a variable capture of a word) and
    /// <c>@name</c> (the current value of a variable, as a literal). Counts compilations.
    /// </summary>
    private sealed class TestCompiler(Profile profile) : IPatternCompiler
    {
        public int Compilations { get; private set; }

        public Regex Compile(string pattern, TriggerPatternType type, bool caseSensitive) =>
            CompilePattern(pattern, type, caseSensitive).Regex;

        public CompiledPattern CompilePattern(string pattern, TriggerPatternType type, bool caseSensitive)
        {
            Compilations++;
            var deps = new List<string>();
            var captures = new Dictionary<string, string>();
            var group = Regex.Matches(pattern, @"\((?!\?)").Count; // & captures are numbered after the plain groups
            var regex = Regex.Replace(pattern, @"([&@])([\w./]+)", m =>
            {
                var name = m.Groups[2].Value;
                if (m.Groups[1].Value == "@")
                {
                    deps.Add(name);
                    return Regex.Escape(profile.ResolveVariable(name)?.Value ?? "");
                }
                var groupName = "v" + ++group;
                captures[groupName] = name;
                return $"(?<{group}>(?<{groupName}>\\w+))";
            });
            return new CompiledPattern(new Regex(regex, RegexOptions.IgnoreCase))
            {
                VariableDependencies = deps,
                VariableCaptures = captures,
            };
        }
    }

    private TestCompiler UseTestCompiler()
    {
        var c = new TestCompiler(_h.Profile);
        _h.Session.PatternCompiler = c;
        return c;
    }

    // ------------------------------------------------------------------ 14: &var captures

    [Fact]
    public void Variable_captures_are_assigned_by_the_host_even_without_a_script()
    {
        UseTestCompiler();
        var combat = _h.Profile.Root.ResolveClass("Combat", create: true)!;
        _h.AddTrigger("^HP &hp SP &Stats/sp$", "", type: TriggerPatternType.ZMud, folder: combat);
        _h.Receive("HP 42 SP 7\n");

        Assert.Empty(_h.Engine.Executions); // no script, nothing to run
        Assert.Equal("42", combat.Children.OfType<Variable>().Single(v => v.Name == "hp").Value); // created in the trigger's class
        Assert.Equal("7", _h.Profile.Root.ResolveClass("Stats")!.Children.OfType<Variable>().Single().Value);
    }

    [Fact]
    public void Variable_captures_update_existing_variables_and_are_not_named_captures()
    {
        UseTestCompiler();
        var existing = _h.Profile.Root.Add(new Variable { Name = "target", Value = "none" });
        _h.AddTrigger("^(\\w+) attacks &target$", "fight", type: TriggerPatternType.ZMud);
        _h.Receive("orc attacks troll\n");

        var ctx = _h.Engine.Executions.Single().Context;
        Assert.Equal("troll", existing.Value);
        Assert.Equal("troll", ctx.Args[2]); // still counts as %2
        Assert.Empty(ctx.Named);
        Assert.Contains(existing, _h.Engine.SettingsChanges); // the host notified the change
    }

    [Fact]
    public void Variable_capture_with_a_key_sets_a_record_key()
    {
        UseTestCompiler();
        var ch = _h.Profile.Root.Add(new Variable { Name = "char", Value = "name=Bob|gold=1", Type = VariableType.Record });
        _h.AddTrigger("^You have &char.gold coins$", "", type: TriggerPatternType.ZMud);
        _h.Receive("You have 250 coins\n");
        Assert.Equal("name=Bob|gold=250", ch.Value);

        Assert.Equal("a=1|b=\"x|y\"", VariableCaptureAssigner.SetKey("a=1", "b", "x|y"));
    }

    // ------------------------------------------------------------------ 15: @var dependencies

    [Fact]
    public void Patterns_embedding_a_variable_are_recompiled_when_it_changes()
    {
        var compiler = UseTestCompiler();
        var target = _h.Profile.Root.Add(new Variable { Name = "target", Value = "orc" });
        var other = _h.Profile.Root.Add(new Variable { Name = "other", Value = "x" });
        _h.AddTrigger("^@target arrives", "kill", type: TriggerPatternType.ZMud);
        _h.Receive("orc arrives\ntroll arrives\n");
        Assert.Single(_h.Engine.Executions);
        var compiled = compiler.Compilations;

        other.Value = "y";
        _h.Session.NotifySettingsChanged(other);
        _h.Receive("orc arrives\n");
        Assert.Equal(compiled, compiler.Compilations); // unrelated variable: cache kept
        Assert.True(_h.Session.Triggers.IsPatternVariable("target"));

        target.Value = "troll";
        _h.Session.NotifySettingsChanged(target);
        _h.Receive("troll arrives\norc arrives\n");
        Assert.Equal(compiled + 1, compiler.Compilations);
        Assert.Equal(3, _h.Engine.Executions.Count); // orc (before), orc (cache kept), troll (after)
    }

    [Fact]
    public void Engines_are_told_about_settings_changes()
    {
        var v = _h.Profile.Root.Add(new Variable { Name = "x" });
        _h.Session.NotifySettingsChanged(v);
        _h.Session.NotifySettingsChanged();
        Assert.Equal([v, null], _h.Engine.SettingsChanges);
    }

    // ------------------------------------------------------------------ 13 and 16: positions and state captures

    [Fact]
    public void Group_positions_are_set_on_the_line()
    {
        IReadOnlyList<MatchSpan>? spans = null;
        _h.Engine.On("pos", c => spans = c.Line!.GroupSpans);
        _h.AddTrigger(@"(\w+) tells you (x)?'(.*)'", "pos");
        _h.Receive("Bob tells you 'hi'\n");
        Assert.Equal([new MatchSpan(0, 18), new MatchSpan(0, 3), MatchSpan.None, new MatchSpan(15, 2)], spans);
    }

    [Fact]
    public void Group_positions_of_colour_triggers_are_plain_text_positions()
    {
        IReadOnlyList<MatchSpan>? spans = null;
        _h.Engine.On("pos", c => spans = c.Line!.GroupSpans);
        _h.AddTrigger("\x1B\\[[0-9;]*m(\\w+)", "pos", TriggerFlags.OnLine | TriggerFlags.MatchColor);
        _h.Receive("say \x1B[31mred\x1B[0m\n");
        Assert.Equal(new MatchSpan(4, 3), spans![1]);
    }

    [Fact]
    public void Multi_state_triggers_expose_the_captures_of_every_state()
    {
        var t = _h.AddTrigger(@"^(\w+) enters$", "s0");
        t.Conditions.Add(new TriggerCondition { Pattern = @"^(\w+) says (\w+)$", PatternType = TriggerPatternType.Regex, Script = "s1" });
        _h.Session.NotifySettingsChanged(t);
        _h.Receive("Bob enters\nBob says hi\nAl enters\n");

        var s1 = _h.Engine.Executions.Single(e => e.Code == "s1").Context;
        Assert.Equal(2, s1.StateCaptures.Count);
        Assert.Equal(["Bob enters", "Bob"], s1.StateCaptures[0]);
        Assert.Equal(["Bob says hi", "Bob", "hi"], s1.StateCaptures[1]);
        var again = _h.Engine.Executions.Last(e => e.Code == "s0").Context;
        Assert.Equal(["Al enters", "Al"], Assert.Single(again.StateCaptures)); // a new cycle starts empty
    }

    // ------------------------------------------------------------------ 12: #IGNORE, #GAGON, #GAGBLOCK, #GAGLOG

    [Fact]
    public void Ignore_suspends_all_trigger_processing()
    {
        _h.AddTrigger("x", "fired");
        ITriggerControl control = _h.Session.Triggers;
        control.IgnoreTriggers = true;
        _h.Receive("x\n");
        Assert.Empty(_h.Engine.Executions);
        Assert.Equal(["x"], _h.Texts);
        control.IgnoreTriggers = false;
        _h.Receive("x\n");
        Assert.Single(_h.Engine.Executions);
    }

    [Fact]
    public void Gag_level_gags_every_line_but_triggers_still_run()
    {
        _h.AddTrigger("x", "fired");
        ITriggerControl control = _h.Session.Triggers;
        control.GagLevel = 2;
        _h.Receive("x\ny\n");
        control.GagLevel--;
        _h.Receive("z\n");
        control.GagLevel = -5; // clamped
        _h.Receive("shown\n");
        Assert.Equal(["shown"], _h.Texts);
        Assert.Single(_h.Engine.Executions);
        Assert.Equal(0, control.GagLevel);
    }

    [Fact]
    public void Gag_block_gags_the_following_lines_until_a_blank_line()
    {
        _h.Engine.On("block", _ => _h.Session.Triggers.GagBlock = true);
        _h.AddTrigger("^Who list", "block");
        _h.Receive("Who list\nBob\nAl\n\nafter\n");
        Assert.Equal(["Who list", "", "after"], _h.Texts);
        Assert.False(_h.Session.Triggers.GagBlock);
    }

    [Fact]
    public void Exclude_from_log_keeps_the_line_out_of_the_log()
    {
        var writer = new StringWriter();
        _h.Session.Log = new LogWriter(writer, LogFormat.PlainText, ownsWriter: false);
        _h.Engine.On("nolog", c => c.Line!.ExcludeFromLog = true);
        _h.AddTrigger("^secret", "nolog");
        _h.Receive("a\nsecret\nb\n");
        Assert.Equal(["a", "secret", "b"], _h.Texts);
        Assert.Equal("a\nb\n", writer.ToString().ReplaceLineEndings("\n"));
    }

    // ------------------------------------------------------------------ trigger types and flags

    [Fact]
    public async Task Command_input_triggers_get_an_input_context_and_fire_only_on_input()
    {
        await _h.ConnectAsync();
        LineKind? kind = null;
        _h.Engine.On("input", c => kind = c.Line!.Kind);
        var t = _h.AddTrigger("^go$", "input", TriggerFlags.None);
        t.TriggerType = TriggerConditionType.CommandInput;
        _h.Session.NotifySettingsChanged(t);
        _h.Receive("go\n");
        Assert.Empty(_h.Engine.Executions);
        _h.Session.Send("go");
        Assert.Equal(LineKind.Input, kind);
        Assert.True(t.IsInputTrigger);
    }

    [Fact]
    public void Verbatim_patterns_match_literally()
    {
        _h.AddTrigger("a.b (c)", "v", TriggerFlags.OnLine | TriggerFlags.Verbatim);
        _h.Receive("axb c\nsay a.b (c)\n");
        Assert.Single(_h.Engine.Executions);
    }

    [Fact]
    public void Trigger_enabled_from_a_script_starts_on_the_next_line()
    {
        Trigger? second = null;
        _h.Engine.On("first", _ =>
        {
            second!.Enabled = true;
            _h.Session.NotifySettingsChanged(second);
        });
        _h.AddTrigger("^start$", "first", TriggerFlags.OnLine | TriggerFlags.NoTriggerOnTrigger, priority: 0);
        second = _h.AddTrigger("^start$", "second", TriggerFlags.OnLine | TriggerFlags.NoTriggerOnTrigger, priority: 1);
        second.Enabled = false;
        _h.Session.NotifySettingsChanged(second);

        _h.Receive("start\n");
        Assert.Equal(["first"], _h.Engine.Executed);

        _h.Engine.Executions.Clear();
        _h.Receive("start\n");
        Assert.Equal(["first", "second"], _h.Engine.Executed);
    }

    [Fact]
    public void Trigger_created_from_a_script_starts_on_the_next_line()
    {
        var created = false;
        _h.Engine.On("first", _ =>
        {
            if (created) return;
            created = true;
            _h.AddTrigger("^start$", "second", TriggerFlags.OnLine | TriggerFlags.NoTriggerOnTrigger, priority: 1);
        });
        _h.AddTrigger("^start$", "first", TriggerFlags.OnLine | TriggerFlags.NoTriggerOnTrigger, priority: 0);

        _h.Receive("start\n");
        Assert.Equal(["first"], _h.Engine.Executed);

        _h.Engine.Executions.Clear();
        _h.Receive("start\n");
        Assert.Equal(["first", "second"], _h.Engine.Executed);
    }

    [Fact]
    public void Trigger_disabled_from_a_script_stops_on_the_same_line()
    {
        Trigger? second = null;
        _h.Engine.On("first", _ =>
        {
            second!.Enabled = false;
            _h.Session.NotifySettingsChanged(second);
        });
        _h.AddTrigger("^start$", "first", TriggerFlags.OnLine | TriggerFlags.NoTriggerOnTrigger, priority: 0);
        second = _h.AddTrigger("^start$", "second", TriggerFlags.OnLine | TriggerFlags.NoTriggerOnTrigger, priority: 1);

        _h.Receive("start\n");
        Assert.Equal(["first"], _h.Engine.Executed);
    }

    [Fact]
    public void No_trigger_on_trigger_stops_other_triggers_on_generated_text()
    {
        _h.Engine.On("show", _ => _h.Session.Show("echoed"));
        _h.AddTrigger("^start$", "show", TriggerFlags.OnLine | TriggerFlags.NoTriggerOnTrigger);
        _h.AddTrigger("^echoed$", "inner");
        _h.Receive("start\n");
        Assert.Equal(["show"], _h.Engine.Executed);
        Assert.Contains("echoed", _h.Texts);

        _h.Engine.Executions.Clear();
        _h.Session.Show("echoed");
        Assert.Equal(["inner"], _h.Engine.Executed); // only while the notrig trigger runs
    }

    [Fact]
    public void Line_color_requires_the_line_to_start_in_that_colour()
    {
        var t = _h.AddTrigger("tells you", "tell");
        t.LineColor = "high red";
        _h.Session.NotifySettingsChanged(t);
        _h.Receive("\x1B[31mBob tells you hi\x1B[0m\n\x1B[1;31mBob tells you hi\x1B[0m\nBob tells you\n");
        Assert.Single(_h.Engine.Executions);

        Assert.True(CmudColors.TryParse("4", AnsiPalette.ZMud, out var red)); // zMUD colour 4 = red
        Assert.Equal(AnsiPalette.ZMud[1], red);
        Assert.True(CmudColors.TryParse("#123456", AnsiPalette.ZMud, out var hex));
        Assert.Equal(RgbColor.FromHex("#123456"), hex);
    }

    [Fact]
    public void Expression_triggers_fire_when_the_expression_becomes_true()
    {
        var hp = _h.Profile.Root.Add(new Variable { Name = "hp", Value = "100" });
        _h.Engine.OnEvaluate("@hp < 50", _ => int.Parse(hp.Value) < 50 ? "1" : "0");
        var t = _h.AddTrigger("@hp < 50", "low");
        t.TriggerType = TriggerConditionType.Expression;
        _h.Session.NotifySettingsChanged(t);

        void Set(string value)
        {
            hp.Value = value;
            _h.Session.NotifySettingsChanged(hp);
        }

        _h.Receive("a line\n");
        Set("40");
        Set("30"); // still true: no second firing
        Set("80");
        Set("10");
        Assert.Equal(2, _h.Engine.Executions.Count(e => e.Code == "low"));
    }

    [Fact]
    public void Loop_lines_fires_on_matches_within_the_next_n_lines()
    {
        var t = _h.AddTrigger("^Inventory:$", "start");
        t.Conditions.Add(new TriggerCondition { Pattern = "^  (.*)$", PatternType = TriggerPatternType.Regex, ConditionType = TriggerConditionType.LoopLines, Param = 3, Script = "item" });
        _h.Session.NotifySettingsChanged(t);
        _h.Receive("Inventory:\n  sword\nnot an item\n  shield\n  ignored\n");
        Assert.Equal(["sword", "shield"], _h.Engine.Executions.Where(e => e.Code == "item").Select(e => e.Context.Args[1]));
        Assert.Equal(0, _h.Session.Triggers.GetState(t));
    }

    [Fact]
    public void Loop_expression_fires_per_line_while_true_and_advances_when_false()
    {
        var on = true;
        _h.Engine.OnEvaluate("@on", _ => on ? "1" : "0");
        var t = _h.AddTrigger("^go$", "start");
        t.Conditions.Add(new TriggerCondition { Pattern = "@on", ConditionType = TriggerConditionType.LoopExpression, Param = 5, Script = "loop" });
        _h.Session.NotifySettingsChanged(t);
        _h.Receive("go\n"); // fires once on activation
        _h.Receive("a\nb\n");
        on = false;
        _h.Receive("c\n");
        Assert.Equal(3, _h.Engine.Executions.Count(e => e.Code == "loop"));
        Assert.Equal(0, _h.Session.Triggers.GetState(t));
    }

    [Fact]
    public void Alarm_states_fire_when_their_time_pattern_is_due()
    {
        var t = _h.AddTrigger("^ready$", "start");
        t.Conditions.Add(new TriggerCondition { Pattern = "+2", ConditionType = TriggerConditionType.Alarm, Script = "timed" });
        _h.Session.NotifySettingsChanged(t);
        _h.Receive("ready\n");
        _h.AdvanceMs(1500);
        Assert.DoesNotContain("timed", _h.Engine.Executed);
        _h.AdvanceMs(600);
        Assert.Contains("timed", _h.Engine.Executed);
    }

    [Fact]
    public void Mxp_triggers_fire_on_closed_elements()
    {
        var t = _h.AddTrigger("^send (\\w+)", "mxp");
        t.TriggerType = TriggerConditionType.Mxp;
        _h.Session.NotifySettingsChanged(t);
        _h.Session.SetMxpEnabled(true);
        _h.Receive("\x1B[1z<send href=\"look\">the room</send>\n");
        var ctx = _h.Engine.Executions.Single().Context;
        Assert.Equal(["the room", "look"], ctx.Args);
        Assert.Equal(["the room"], _h.Texts); // not a line trigger
    }

    [Fact]
    public async Task Gmcp_and_telnet_triggers_fire_on_protocol_messages()
    {
        var gmcp = _h.AddTrigger("^Char\\.(\\w+)$", "gmcp");
        gmcp.TriggerType = TriggerConditionType.Gmcp;
        var telnet = _h.AddTrigger("Name (\\w+)", "telnet");
        telnet.TriggerType = TriggerConditionType.Telnet;
        telnet.Param = 200;
        _h.Session.NotifySettingsChanged();
        await _h.ConnectAsync();
        byte iac = TelnetCommand.IAC, sb = TelnetCommand.SB, se = TelnetCommand.SE;
        _h.Receive(Telnet.TelnetProbe.Bytes(iac, TelnetCommand.WILL, TelnetOption.Gmcp, iac, sb, TelnetOption.Gmcp, "Char.Vitals {\"hp\":1}", iac, se));
        _h.Receive(Telnet.TelnetProbe.Bytes(iac, sb, (byte)200, "Char.Name Bob", iac, se));
        var g = _h.Engine.Executions.Single(e => e.Code == "gmcp").Context;
        Assert.Equal(["{\"hp\":1}", "Vitals"], g.Args);
        Assert.Equal("Bob", _h.Engine.Executions.Single(e => e.Code == "telnet").Context.Args[1]);
    }

    // ------------------------------------------------------------------ classes, UI, abort, colour codes

    [Fact]
    public void Class_enable_and_disable_scripts_run_on_transitions()
    {
        var cls = _h.Profile.Root.Add(new ClassFolder { Name = "Combat", OnEnableScript = "on", OnDisableScript = "off" });
        _h.Session.NotifySettingsChanged(cls); // first sight: recorded, nothing runs
        cls.Enabled = false;
        _h.Session.NotifySettingsChanged(cls);
        _h.Session.NotifySettingsChanged(); // no change
        cls.Enabled = true;
        _h.Session.NotifySettingsChanged();
        Assert.Equal(["off", "on"], _h.Engine.Executed);
        Assert.Same(cls, _h.Engine.Executions[0].Context.Source);
    }

    private sealed class RecordingUi : IClientUi
    {
        public List<(string Window, string? Text)> Windows { get; } = new();
        public void WindowText(string window, StyledLine? line) => Windows.Add((window, line?.Text));
    }

    [Fact]
    public void Dest_text_goes_to_the_ui_when_there_is_one()
    {
        var ui = new RecordingUi();
        _h.Session.Ui = ui;
        var events = 0;
        _h.Session.WindowLineAdded += (_, _) => events++;
        _h.Session.SetMxpEnabled(true);
        _h.Receive("\x1B[1z<DEST Chat>psst</DEST>\n");
        Assert.Equal([("Chat", (string?)"psst")], ui.Windows);
        Assert.Equal(0, events);
        Assert.Same(ui, ((IClientHost)_h.Session).Ui);
    }

    [Fact]
    public void Abort_is_passed_to_every_engine()
    {
        _h.Session.AbortScripts();
        Assert.Equal(1, _h.Engine.Aborts);
    }

    [Fact]
    public void Colour_codes_are_translated_when_enabled()
    {
        var profile = new Profile { Name = "Aard", ColorCodes = { Enabled = true, Prefix = "@F" } };
        var h = new SessionHarness(profile);
        h.Receive("@Rred@w and @x033cube@@home\n");
        var line = h.Lines.Single();
        Assert.Equal("red and cube@home", line.Text);
        Assert.Equal(AnsiPalette.ZMud[9], line.StyleAt(0).Foreground); // @R = bright red
        Assert.Equal(AnsiPalette.ZMud[7], line.StyleAt(4).Foreground); // @w = white (grey)
        Assert.Equal(new AnsiPalette(Enumerable.Range(0, 16).Select(i => AnsiPalette.ZMud[i]).ToList()).Get256(33), line.StyleAt(8).Foreground);

        var plain = new SessionHarness();
        plain.Receive("@Rnot translated\n");
        Assert.Equal("@Rnot translated", plain.Texts.Single());
    }

    [Fact]
    public void Colour_codes_split_across_chunks_are_completed()
    {
        var t = new ColorCodeTranslator(new ColorCodeOptions { Enabled = true });
        var text = t.Translate("a@") + t.Translate("Gb@x1") + t.Translate("2c@@") + t.Translate("d");
        Assert.Equal("a\x1B[38;5;10mb\x1B[38;5;12mc@d", text);
        Assert.Equal("", t.Flush());
    }
}
