using System.Text.RegularExpressions;
using AzMud.Client.Tests.Support;
using AzMud.Client.Triggers;
using AzMud.Core.Model;
using AzMud.ZScript;

namespace AzMud.Client.Tests.Triggers;

/// <summary>
/// What the trigger processor does to keep a line cheap (the text search before the regex, regexes compiled to IL once
/// they run often, trigger states remembered by position) must not change which triggers fire.
/// </summary>
public class TriggerMatchingCostTests
{
    private readonly SessionHarness _h = new(options: new ClientSessionOptions { PromptTimeout = TimeSpan.Zero });

    private List<string> Fired => _h.Engine.Executed.ToList();

    [Fact]
    public void A_trigger_that_runs_often_gets_a_compiled_regex_and_keeps_firing()
    {
        _h.AddTrigger(@"^(\w+) hits you\.$", "hit");
        for (var i = 0; i < 20; i++) _h.Receive($"Rat{i} hits you.\r\nnothing here\r\n");
        Assert.Equal(20, Fired.Count(f => f == "hit"));
        Assert.Equal("Rat19", _h.Engine.Executions[^1].Context.Args[1]);
        var regex = _h.Session.Triggers.GetRegex(@"^(\w+) hits you\.$", TriggerPatternType.Regex, caseSensitive: false)!;
        Assert.True((regex.Options & RegexOptions.Compiled) != 0);
    }

    [Fact]
    public void A_trigger_its_text_search_rules_out_is_not_compiled()
    {
        _h.AddTrigger(@"^You are hungry\.$", "eat");
        for (var i = 0; i < 20; i++) _h.Receive("You are thirsty.\r\n");
        var regex = _h.Session.Triggers.GetRegex(@"^You are hungry\.$", TriggerPatternType.Regex, caseSensitive: false)!;
        Assert.Equal(RegexOptions.None, regex.Options & RegexOptions.Compiled);
        _h.Receive("YOU ARE HUNGRY.\r\n"); // the text search ignores case as the regex does
        Assert.Equal(["eat"], Fired);
    }

    [Fact]
    public async Task Sessions_share_compiled_regexes()
    {
        await using var other = new SessionHarness(options: new ClientSessionOptions { PromptTimeout = TimeSpan.Zero });
        const string pattern = @"^(\w+) shares a regex with (\w+)$";
        _h.AddTrigger(pattern, "a");
        other.AddTrigger(pattern, "b");
        for (var i = 0; i < 10; i++)
        {
            _h.Receive("Bob shares a regex with Alice\r\n");
            other.Receive("Bob shares a regex with Alice\r\n");
        }
        Assert.Same(_h.Session.Triggers.GetRegex(pattern, TriggerPatternType.Regex, false),
            other.Session.Triggers.GetRegex(pattern, TriggerPatternType.Regex, false));
    }

    [Fact]
    public void A_pattern_embedding_a_variable_is_not_compiled_and_follows_the_variable()
    {
        var engine = new ZScriptEngine();
        _h.Session.RegisterEngine(engine);
        _h.Session.ExecuteInput("#VAR enemies {Rat|Bat}");
        _h.Session.ExecuteInput("#TRIGGER {^({@enemies}) arrives} {#ADD seen 1}");
        _h.Run();
        for (var i = 0; i < 12; i++) _h.Receive("Rat arrives\r\n");
        _h.Session.ExecuteInput("#VAR enemies {Cat}");
        _h.Run();
        _h.Receive("Rat arrives\r\nCat arrives\r\n");
        Assert.Equal(13, engine.GetVariable("seen").AsInteger());
        var regex = _h.Session.Triggers.GetRegex("^({@enemies}) arrives", TriggerPatternType.ZMud, false)!;
        Assert.Equal(RegexOptions.None, regex.Options & RegexOptions.Compiled);
    }

    [Fact]
    public void A_state_reset_by_an_earlier_trigger_on_the_same_line_is_seen()
    {
        var b = new Trigger { Pattern = "b0", Script = "b0", PatternType = TriggerPatternType.Regex, Priority = 2 };
        b.Conditions.Add(new TriggerCondition { Pattern = "b1", Script = "b1", PatternType = TriggerPatternType.Regex });
        _h.Profile.Root.Add(b);
        _h.AddTrigger("reset", "reset", priority: 1);
        _h.Engine.On("reset", _ => _h.Session.Triggers.Reset(b));
        _h.Receive("b0\r\n"); // b waits for b1 now
        Assert.Equal(1, _h.Session.Triggers.GetState(b));
        _h.Receive("reset b0\r\n"); // reset first: b tests its first pattern again, on this line
        Assert.Equal(["b0", "reset", "b0"], Fired);
    }

    [Fact]
    public void Prefiltered_triggers_still_fire_on_non_ascii_lines()
    {
        // Ignoring case, the regex equates the Kelvin sign with k: the text search must not rule the line out.
        _h.AddTrigger("^kobold", "kobold");
        _h.Receive(((char)0x212A) + "obold attacks\r\nKOBOLD attacks\r\n");
        Assert.Equal(["kobold", "kobold"], Fired);
    }
}
