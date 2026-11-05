using AzMud.Client.Logging;
using AzMud.Client.Tests.Support;

namespace AzMud.Client.Tests.Session;

/// <summary>cMUD's <c>LogAfterTrig</c> (the log gets the line before or after triggers change it) and the anti-spam.</summary>
public class LogAfterTriggerAndAntiSpamTests
{
    private static (SessionHarness H, StringWriter Log) Logged(bool afterTriggers)
    {
        var h = new SessionHarness(options: new ClientSessionOptions { LogAfterTriggers = afterTriggers });
        var writer = new StringWriter();
        h.Session.Log = new LogWriter(writer, LogFormat.PlainText, ownsWriter: false);
        h.Engine.On("sub", c => c.Line!.Line.Replace(0, c.Line.Line.Text.Length, "CHANGED"));
        h.Engine.On("gag", c => c.Line!.Gagged = true);
        h.Engine.On("gaglog", c => c.Line!.ExcludeFromLog = true);
        h.AddTrigger("^change", "sub");
        h.AddTrigger("^hidden", "gag");
        h.AddTrigger("^secret", "gaglog");
        return (h, writer);
    }

    private static string Text(StringWriter w) => w.ToString().ReplaceLineEndings("\n");

    [Fact]
    public void After_triggers_the_log_has_the_changed_line_and_no_gagged_line()
    {
        var (h, log) = Logged(afterTriggers: true);
        h.Receive("change me\r\nhidden\r\nsecret\r\nplain\r\n");
        Assert.Equal(["CHANGED", "secret", "plain"], h.Texts);
        Assert.Equal("CHANGED\nplain\n", Text(log));
    }

    [Fact]
    public void Before_triggers_the_log_has_the_line_as_received()
    {
        var (h, log) = Logged(afterTriggers: false);
        h.Receive("change me\r\nhidden\r\nsecret\r\nplain\r\n");
        // The window shows what the triggers made of the lines; the log what the MUD sent (#GAG does not keep a line
        // out of it, #GAGLOG does).
        Assert.Equal(["CHANGED", "secret", "plain"], h.Texts);
        Assert.Equal("change me\nhidden\nplain\n", Text(log));
    }

    [Fact]
    public async Task Before_triggers_a_prompt_is_logged_as_received_with_the_command()
    {
        var (h, log) = Logged(afterTriggers: false);
        h.Engine.On("psub", c => c.Line!.Line.Replace(0, 1, "#"));
        h.AddTrigger("^<", "psub", Core.Model.TriggerFlags.OnPrompt);
        await h.ConnectAsync();
        h.Receive("<100hp> ");
        h.AdvanceMs(300); // the prompt timeout: prompt triggers run
        h.Session.Send("look");
        h.Run();
        Assert.Contains("#100hp> look", h.Texts);
        Assert.Equal("<100hp> look\n", Text(log));
    }

    [Fact]
    public async Task Anti_spam_sends_the_command_after_the_limit_of_repeats()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { SpamLimit = 3, SpamMinLength = 2, SpamCommand = "look" });
        await h.ConnectAsync();
        for (var i = 0; i < 7; i++) h.Session.Send("kill rat");
        h.Session.Send("n"); // shorter than SpamLen: never counted
        for (var i = 0; i < 5; i++) h.Session.Send("n");
        await h.WaitUntilAsync(() => h.Sent.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length >= 15, "15 commands");
        var sent = h.Sent.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["kill rat", "kill rat", "kill rat", "look", "kill rat", "kill rat", "kill rat", "look", "kill rat", "n", "n", "n", "n", "n", "n"], sent);
        Assert.Contains("look", h.Texts); // the anti-spam command is echoed like any other
    }

    [Fact]
    public async Task Anti_spam_is_off_without_a_limit_or_a_command()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { SpamLimit = 2, SpamCommand = "" });
        await h.ConnectAsync();
        for (var i = 0; i < 5; i++) h.Session.Send("kill rat");
        await h.WaitUntilAsync(() => h.Sent.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length >= 5, "5 commands");
        Assert.Equal(5, h.Sent.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
    }
}
