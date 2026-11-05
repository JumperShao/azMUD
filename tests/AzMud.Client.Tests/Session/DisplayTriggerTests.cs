using AzMud.Client.Tests.Support;
using AzMud.Core.Model;
using AzMud.Core.Text;
using AzMud.ZScript;

namespace AzMud.Client.Tests.Session;

/// <summary>
/// What triggers see of local text and of each other's changes, in a session with zScript (cMUD's "Display Text Output":
/// #SAY and #ECHO text "is still triggerable", #PRINT's "is above what triggers look at"; #SUBSTITUTE: "Substituted
/// strings are not processed by further triggers"; #MXPTRIG's "Prompt|NoCr" form fires on the opening tag).
/// </summary>
public sealed class DisplayTriggerTests
{
    private static (SessionHarness Harness, ZScriptEngine Engine) Create()
    {
        var h = new SessionHarness();
        var engine = new ZScriptEngine();
        h.Session.RegisterEngine(engine);
        return (h, engine);
    }

    private static void Run(SessionHarness h, string script)
    {
        h.Session.ExecuteInput(script);
        h.Run();
    }

    [Fact]
    public void Say_and_echo_text_fires_triggers_but_print_text_does_not()
    {
        var (h, engine) = Create();
        Run(h, "#TRIGGER {^SANC IS OUT} {#ADD seen 1;#COLOR red}");
        Run(h, "#SAY SANC IS OUT!");
        Run(h, "#ECHO SANC IS OUT again");
        Run(h, "#PRINT SANC IS OUT, printed");
        Assert.Equal("2", engine.GetVariable("seen").AsString());
        Assert.Equal(["SANC IS OUT!", "SANC IS OUT again", "SANC IS OUT, printed"], h.Texts);
        Assert.Equal(new RgbColor(128, 0, 0), h.Lines[0].StyleAt(0).Foreground);
        Assert.True(h.Lines[2].StyleAt(0).Foreground.IsDefault);
    }

    [Fact]
    public void A_say_in_a_trigger_is_tested_after_the_triggering_line()
    {
        var (h, engine) = Create();
        Run(h, "#TRIGGER {^aura fades$} {#SAY SANC IS OUT}");
        Run(h, "#TRIGGER {^SANC IS OUT$} {#VAR warned 1;#GAG}");
        h.Receive("aura fades\r\nnext\r\n");
        Assert.Equal("1", engine.GetVariable("warned").AsString());
        Assert.Equal(["aura fades", "next"], h.Texts); // the #SAY line was gagged by the trigger it fired
    }

    [Fact]
    public void A_say_that_fires_its_own_trigger_is_stopped()
    {
        var (h, _) = Create();
        Run(h, "#TRIGGER {^loop} {#SAY loop}");
        Run(h, "#SAY loop");
        Assert.Contains(h.Texts, t => t.Contains("nested too deeply", StringComparison.Ordinal));
    }

    [Fact]
    public void Later_triggers_do_not_see_a_substitution()
    {
        var (h, engine) = Create();
        Run(h, "#TRIGGER {Zugg} {#SUB {Darker}}");
        Run(h, "#TRIGGER {Darker} {#VAR sawnew 1}");
        Run(h, "#TRIGGER {(%w) tells you} {#VAR teller %1;#CW red}");
        h.Receive("Zugg tells you hi\r\n");
        Assert.Equal("", engine.GetVariable("sawnew").AsString());
        Assert.Equal("Zugg", engine.GetVariable("teller").AsString());
        var line = Assert.Single(h.Lines);
        Assert.Equal("Darker tells you hi", line.Text);
        // The #CW of the later trigger colours its match in the line as it is now ("Darker tells you").
        Assert.Equal(new RgbColor(128, 0, 0), line.StyleAt(0).Foreground);
        Assert.Equal(new RgbColor(128, 0, 0), line.StyleAt("Darker tells you".Length - 1).Foreground);
        Assert.True(line.StyleAt("Darker tells you ".Length).Foreground.IsDefault);
    }

    [Fact]
    public void An_mxp_trigger_with_prompt_nocr_fires_on_the_opening_tag_and_changes_its_arguments()
    {
        var (h, _) = Create();
        Run(h, "#MXPTRIG {color red} {%mxp.fore=Blue} \"\" \"Prompt|NoCr\"");
        Run(h, "#MXPTRIG {color} {#VAR closed %0}");
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["fore"] = "red" };
        h.Session.Triggers.ProcessMxpOpening("COLOR", attributes);
        h.Run();
        Assert.Equal("Blue", attributes["fore"]);
        Assert.DoesNotContain(h.Profile.Root.Children.OfType<Variable>(), v => v.Name == "closed"); // the closing-tag trigger waits
        h.Session.Triggers.ProcessMxp("COLOR", attributes, "text");
        h.Run();
        Assert.Equal("text", h.Profile.Root.Children.OfType<Variable>().Single(v => v.Name == "closed").Value);
    }
}
