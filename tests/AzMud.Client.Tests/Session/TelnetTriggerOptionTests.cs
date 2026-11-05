using System.Text;
using AzMud.Client.Telnet;
using AzMud.Client.Tests.Support;
using AzMud.Core.Model;
using AzMud.ZScript;

namespace AzMud.Client.Tests.Session;

/// <summary>
/// A Telnet trigger makes the session agree to its option, so the server's subnegotiations reach it (cMUD's ATCP
/// example: <c>#trig {Char.Name (%w)} {#var CharName %1} "" {telnet|param=200}</c>).
/// </summary>
public class TelnetTriggerOptionTests
{
    private const byte IAC = TelnetCommand.IAC, WILL = TelnetCommand.WILL, DO = TelnetCommand.DO, DONT = TelnetCommand.DONT,
        SB = TelnetCommand.SB, SE = TelnetCommand.SE, WONT = TelnetCommand.WONT;

    private static byte[] B(params object[] parts) => Telnet.TelnetProbe.Bytes(parts);

    private static string L(params object[] parts) => Encoding.Latin1.GetString(B(parts));

    private static Trigger AddTelnetTrigger(SessionHarness h, int option, bool enabled = true)
    {
        var t = h.AddTrigger(@"^Char\.Name (\w+)", "atcp"); // regex: the fake engine brings no zMUD pattern compiler
        t.TriggerType = TriggerConditionType.Telnet;
        t.Param = option;
        t.Enabled = enabled;
        h.Session.NotifySettingsChanged(t);
        return t;
    }

    [Fact]
    public async Task A_telnet_trigger_accepts_its_option_and_fires_on_the_subnegotiation()
    {
        var h = new SessionHarness();
        AddTelnetTrigger(h, 200);
        await h.ConnectAsync();

        h.Receive(IAC, WILL, 200);
        await h.WaitForSentAsync(L(IAC, DO, 200));
        h.Receive(B(IAC, SB, 200, "Char.Name Zugg", IAC, SE));

        var run = Assert.Single(h.Engine.Executions, e => e.Code == "atcp");
        Assert.Equal("Zugg", run.Context.Args[1]);
        Assert.Empty(h.Texts); // not shown as text
    }

    [Fact]
    public async Task Without_a_trigger_or_with_a_disabled_one_the_option_is_refused()
    {
        var h = new SessionHarness();
        AddTelnetTrigger(h, 200, enabled: false);
        AddTelnetTrigger(h, 150);
        await h.ConnectAsync();

        h.Receive(IAC, WILL, 200);
        await h.WaitForSentAsync(L(IAC, DONT, 200));
        h.Receive(IAC, WILL, 199); // nothing listens
        await h.WaitForSentAsync(L(IAC, DONT, 199));
        h.Receive(IAC, DO, 150); // a trigger on 150: agreed on our side as well
        await h.WaitForSentAsync(L(IAC, WILL, 150));
        Assert.DoesNotContain(L(IAC, WONT, 150), h.Sent);
    }

    [Fact]
    public async Task A_telnet_condition_in_a_later_state_also_accepts_its_option()
    {
        var h = new SessionHarness();
        var t = h.AddTrigger("^You feel the call$", "first");
        t.Conditions.Add(new TriggerCondition { ConditionType = TriggerConditionType.Telnet, Param = 210, Pattern = "go", Script = "second" });
        h.Session.NotifySettingsChanged(t);
        await h.ConnectAsync();

        h.Receive(IAC, WILL, 210);
        await h.WaitForSentAsync(L(IAC, DO, 210));
    }

    [Fact]
    public async Task Negotiation_off_ignores_telnet_triggers_for_negotiation_but_they_still_fire()
    {
        var options = new ClientSessionOptions();
        options.Telnet.EnableNegotiation = false;
        var h = new SessionHarness(options: options);
        AddTelnetTrigger(h, 200);
        await h.ConnectAsync();

        h.Receive(IAC, WILL, 200);
        h.Receive(B(IAC, SB, 200, "Char.Name Zugg", IAC, SE));
        Assert.Equal("", h.Sent);
        Assert.Equal("Zugg", Assert.Single(h.Engine.Executions, e => e.Code == "atcp").Context.Args[1]);
    }

    [Fact]
    public async Task The_cmud_atcp_example_works_with_the_real_zscript_engine()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { PromptTimeout = TimeSpan.Zero });
        var engine = new ZScriptEngine();
        h.Session.RegisterEngine(engine);
        await h.ConnectAsync();
        h.Session.ExecuteInput("#trig {Char.Name (%w)} {#var CharName %1} \"\" {telnet|param=200}");
        h.Run();

        h.Receive(IAC, WILL, 200);
        await h.WaitForSentAsync(L(IAC, DO, 200));
        h.Receive(B(IAC, SB, 200, "Char.Name Zugg", IAC, SE));
        h.Run();
        Assert.Equal("Zugg", engine.GetVariable("CharName").AsString());
    }
}
