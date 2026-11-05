using System.Text;
using AzMud.Client.Tests.Support;
using AzMud.Core.Model;
using AzMud.ZScript;

namespace AzMud.Client.Tests.Session;

/// <summary>
/// cMUD never processes MUD text in the middle of a running script (help, "#PRIORITY command", KB 2627: "CMUD no longer
/// processes incoming MUD text while your script is executing"). azMUD's zScript interpreter yields to the script thread
/// during long scripts (UI, ESC); the session holds the network data meanwhile (<see cref="ClientSession.HoldIncomingData"/>).
/// Real waits (#WAIT, #WAITFOR: help, "Threads", KB 2892) let it through.
/// </summary>
public sealed class ScriptHoldTests
{
    private static byte[] B(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public async Task Data_arriving_while_held_is_processed_in_order_when_released()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { PromptTimeout = TimeSpan.Zero });
        await h.ConnectAsync();
        var hold = h.Session.HoldIncomingData();
        var inner = h.Session.HoldIncomingData();
        h.Transport.ServerSend(B("one\r\n"));
        await h.WaitUntilAsync(() => h.Session.HeldIncomingCount == 1, "the first line to be held");
        h.Transport.ServerSend(B("two\r\n"));
        await h.WaitUntilAsync(() => h.Session.HeldIncomingCount == 2, "the second line to be held");
        Assert.Empty(h.Texts);

        inner.Dispose();
        h.Run();
        Assert.Empty(h.Texts); // still held by the outer handle
        hold.Dispose();
        hold.Dispose(); // releasing twice is harmless
        h.Run();
        Assert.Equal(["one", "two"], h.Texts);
        Assert.False(h.Session.IsHoldingIncomingData);

        // Not held: processed at once again.
        h.Transport.ServerSend(B("three\r\n"));
        await h.WaitUntilAsync(() => h.Texts.Count == 3, "the third line");
    }

    [Fact]
    public async Task A_disconnect_waits_behind_held_data()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { PromptTimeout = TimeSpan.Zero });
        await h.ConnectAsync();
        var hold = h.Session.HoldIncomingData();
        h.Transport.ServerSend(B("last words\r\n"));
        await h.WaitUntilAsync(() => h.Session.HeldIncomingCount == 1, "the line to be held");
        h.Transport.ServerClose();
        await h.WaitUntilAsync(() => h.Session.HeldIncomingCount == 2, "the disconnect to be held");
        Assert.True(h.Session.IsConnected);
        hold.Dispose();
        h.Run();
        Assert.Equal("last words", h.Texts[0]);
        Assert.False(h.Session.IsConnected);
    }

    private static async Task<(SessionHarness Harness, ZScriptEngine Engine)> ZScriptSessionAsync()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { PromptTimeout = TimeSpan.Zero });
        // Yield at every check (every 64 statements), as a long script would after 50 ms.
        var engine = new ZScriptEngine(new ZScriptOptions { YieldInterval = TimeSpan.Zero });
        h.Session.RegisterEngine(engine);
        await h.ConnectAsync();
        return (h, engine);
    }

    private static void RunScripts(SessionHarness h, ZScriptEngine engine)
    {
        for (var i = 0; i < 10_000 && engine.PendingScripts > 0; i++) h.Advance(TimeSpan.Zero);
        h.Run();
    }

    [Fact]
    public async Task A_long_script_finishes_its_variable_updates_before_a_trigger_on_queued_text_fires()
    {
        var (h, engine) = await ZScriptSessionAsync();
        h.Session.ExecuteInput("#TRIGGER {^start$} {#LOOP 1000 {#ADD count 1};done = 1}");
        h.Session.ExecuteInput("#TRIGGER {^check$} {seen = @count;#VAR sawdone @done}");
        h.Run();

        h.Transport.ServerSend(B("start\r\n"));
        await h.WaitUntilAsync(() => h.Session.IsHoldingIncomingData, "the script to yield");
        Assert.True(engine.PendingScripts > 0);
        // The MUD sends more text while the loop is still running: it waits.
        h.Transport.ServerSend(B("check\r\n"));
        await h.WaitUntilAsync(() => h.Session.HeldIncomingCount > 0, "the line to be held");
        Assert.Equal("", engine.GetVariable("seen").AsString());

        RunScripts(h, engine);
        Assert.Equal(0, engine.PendingScripts);
        Assert.Equal("1000", engine.GetVariable("count").AsString());
        Assert.Equal("1000", engine.GetVariable("seen").AsString());
        Assert.Equal("1", engine.GetVariable("sawdone").AsString());
        Assert.Equal(["start", "check"], h.Texts);
    }

    [Fact]
    public async Task A_wait_lets_mud_text_through()
    {
        // help, "#WAIT": "Suspends the current thread and waits": other work (MUD text) runs meanwhile.
        var (h, engine) = await ZScriptSessionAsync();
        h.Session.ExecuteInput("#TRIGGER {^start$} {phase = 1;#WAIT 1000;phase = 2}");
        h.Session.ExecuteInput("#TRIGGER {^check$} {seen = @phase}");
        h.Run();

        h.Transport.ServerSend(B("start\r\n"));
        await h.WaitUntilAsync(() => engine.GetVariable("phase").AsString() == "1", "the script to start");
        Assert.False(h.Session.IsHoldingIncomingData);
        h.Transport.ServerSend(B("check\r\n"));
        await h.WaitUntilAsync(() => engine.GetVariable("seen").AsString() == "1", "the trigger to fire during the wait");
        h.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("2", engine.GetVariable("phase").AsString());
    }

    [Fact]
    public async Task WaitFor_receives_the_line_it_waits_for()
    {
        // help, "#WAITFOR": "Suspends the current thread and waits for a line from the server that matches".
        var (h, engine) = await ZScriptSessionAsync();
        h.Session.ExecuteInput("#TRIGGER {^start$} {#WAITFOR {^Password:} 1000 {got = 1} {got = 0}}");
        h.Run();
        h.Transport.ServerSend(B("start\r\n"));
        await h.WaitUntilAsync(() => h.Texts.Contains("start"), "the first line");
        Assert.False(h.Session.IsHoldingIncomingData);
        h.Transport.ServerSend(B("Password:\r\n"));
        await h.WaitUntilAsync(() => engine.GetVariable("got").AsString() == "1", "#WAITFOR to match");
    }

    [Fact]
    public async Task A_notrig_trigger_keeps_other_triggers_off_through_its_wait()
    {
        // help, "#WAIT": "other triggers stay disabled during the wait while MUD text still arrives".
        var (h, engine) = await ZScriptSessionAsync();
        h.Session.ExecuteInput("#TRIGGER {^start$} {phase = 1;#WAIT 1000;phase = 2} \"\" {notrig}");
        h.Session.ExecuteInput("#TRIGGER {^check$} {#ADD seen 1}");
        h.Run();

        h.Transport.ServerSend(B("start\r\n"));
        await h.WaitUntilAsync(() => engine.GetVariable("phase").AsString() == "1", "the script to start");
        h.Transport.ServerSend(B("check\r\n"));
        await h.WaitUntilAsync(() => h.Texts.Contains("check"), "the text to arrive");
        Assert.Equal("", engine.GetVariable("seen").AsString());
        h.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("2", engine.GetVariable("phase").AsString());
        h.Transport.ServerSend(B("check\r\n"));
        await h.WaitUntilAsync(() => engine.GetVariable("seen").AsString() == "1", "the trigger to fire after the script");
    }

    [Fact]
    public async Task A_notrig_trigger_can_still_waitfor()
    {
        var (h, engine) = await ZScriptSessionAsync();
        h.Session.ExecuteInput("#TRIGGER {^start$} {#WAITFOR {^ready$};got = 1} \"\" {notrig}");
        h.Session.ExecuteInput("#TRIGGER {^check$} {#ADD seen 1}");
        h.Run();

        h.Transport.ServerSend(B("start\r\ncheck\r\nready\r\n"));
        await h.WaitUntilAsync(() => engine.GetVariable("got").AsString() == "1", "#WAITFOR to match");
        Assert.Equal("", engine.GetVariable("seen").AsString());
        h.Transport.ServerSend(B("check\r\n"));
        await h.WaitUntilAsync(() => engine.GetVariable("seen").AsString() == "1", "the trigger to fire after the script");
    }

    [Fact]
    public async Task Esc_still_aborts_a_long_script_and_releases_the_data()
    {
        var (h, engine) = await ZScriptSessionAsync();
        h.Session.ExecuteInput("#TRIGGER {^start$} {#LOOP 100000 {#ADD count 1};done = 1}");
        h.Run();
        h.Transport.ServerSend(B("start\r\n"));
        await h.WaitUntilAsync(() => h.Session.IsHoldingIncomingData, "the script to yield");
        h.Transport.ServerSend(B("after\r\n"));
        await h.WaitUntilAsync(() => h.Session.HeldIncomingCount > 0, "the line to be held");

        h.Session.AbortScripts(); // ESC
        RunScripts(h, engine);
        Assert.Equal(0, engine.PendingScripts);
        Assert.Equal("", engine.GetVariable("done").AsString());
        Assert.False(h.Session.IsHoldingIncomingData);
        Assert.Equal(["start", "after"], h.Texts);
    }
}
