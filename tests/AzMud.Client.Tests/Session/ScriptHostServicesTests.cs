using System.Text;
using AzMud.Client.Mcp;
using AzMud.Client.Telnet;
using AzMud.Client.Tests.Support;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Session;

/// <summary>The <see cref="IClientHost"/> members added for zScript (#ECHOPROMPT, #SENDSB, #DEBUGFILE, %mcp...).</summary>
public class ScriptHostServicesTests
{
    private static IClientHost Host(SessionHarness h) => h.Session;

    [Fact]
    public void EchoPrompt_text_starts_the_next_line()
    {
        // cMUD #SAYP: "#SAYP test;#SAYP hello" prints "testhello" on one line.
        var h = new SessionHarness();
        Host(h).EchoPrompt(new StyledLine("test"));
        Host(h).EchoPrompt(new StyledLine("hello"));
        Assert.Equal("testhello", h.Prompts[^1]!.Text);
        Assert.Empty(h.Lines);
        h.Receive(" and the MUD\r\n");
        Assert.Equal(["testhello and the MUD"], h.Texts);
        Assert.Null(h.Prompts[^1]);
    }

    [Fact]
    public void ShowPrompt_fires_prompt_triggers_and_shows_a_prompt()
    {
        var h = new SessionHarness();
        h.AddTrigger("^<(\\d+)hp>", "prompt", TriggerFlags.OnPrompt);
        h.AddTrigger("^<(\\d+)hp>", "line", TriggerFlags.OnLine);
        Host(h).ShowPrompt("<55hp> ");
        Assert.Equal(["prompt"], h.Engine.Executed);
        Assert.Equal("<55hp> ", h.Prompts[^1]!.Text);
    }

    [Fact]
    public async Task SendSubnegotiation_wraps_the_data_in_IAC_SB_and_IAC_SE()
    {
        await using var h = new SessionHarness();
        Assert.False(Host(h).SendSubnegotiation(200, "test")); // not connected
        await h.ConnectAsync();
        Assert.True(Host(h).SendSubnegotiation(200, "test"));
        var expected = new byte[] { TelnetCommand.IAC, TelnetCommand.SB, 200, (byte)'t', (byte)'e', (byte)'s', (byte)'t', TelnetCommand.IAC, TelnetCommand.SE };
        await h.WaitForSentAsync(Encoding.Latin1.GetString(expected));
    }

    [Fact]
    public void RecentLines_keeps_the_displayed_lines()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { RecentLineCount = 3 });
        h.Receive("one\r\ntwo\r\nthree\r\nfour\r\n");
        Assert.Equal(["two", "three", "four"], Host(h).RecentLines.Select(l => l.Text));
    }

    [Fact]
    public void GagNextLines_and_GagBlankLines_gag_the_following_lines()
    {
        var h = new SessionHarness();
        h.Engine.On("gag2", ctx =>
        {
            ctx.Line!.Gagged = true;
            h.Session.Triggers.GagNextLines = 1;
        });
        h.Engine.On("gagspace", ctx =>
        {
            ctx.Line!.Gagged = true;
            h.Session.Triggers.GagBlankLines = true;
        });
        h.AddTrigger("^chat", "gag2");
        h.AddTrigger("^space", "gagspace");
        h.Receive("chat: hi\r\nsecond\r\nthird\r\nspace\r\n\r\n  \r\nshown\r\n\r\n");
        Assert.Equal(["third", "shown", ""], h.Texts);
    }

    [Fact]
    public void ProcessLine_runs_the_triggers_without_displaying()
    {
        var h = new SessionHarness();
        h.AddTrigger("^Hp: (\\d+)", "hp");
        Assert.True(((ITriggerControl)h.Session.Triggers).ProcessLine(new LineContext(new StyledLine("Hp: 100"))));
        Assert.Equal(["hp"], h.Engine.Executed);
        Assert.Equal("100", h.Engine.Executions[0].Context.Args[1]);
        Assert.Empty(h.Lines);
    }

    [Fact]
    public void DebugFiles_record_the_raw_and_readable_data_and_can_be_replayed()
    {
        var dir = Directory.CreateTempSubdirectory("azmud-debug").FullName;
        try
        {
            var raw = Path.Combine(dir, "raw.txt");
            var readable = Path.Combine(dir, "readable.txt");
            var h = new SessionHarness();
            Assert.True(Host(h).SetDebugFiles(raw, readable));
            h.Receive(new byte[] { (byte)'h', (byte)'i', 13, 10, TelnetCommand.IAC, TelnetCommand.GA });
            Assert.True(Host(h).SetDebugFiles(null, null));
            Assert.Equal(new byte[] { (byte)'h', (byte)'i', 13, 10, TelnetCommand.IAC, TelnetCommand.GA }, File.ReadAllBytes(raw));
            Assert.Contains("<- hi<CR><LF>", File.ReadAllText(readable));
            Assert.Contains("<IAC><GA>", File.ReadAllText(readable));

            var replay = new SessionHarness();
            Assert.True(Host(replay).ReplayData(File.ReadAllBytes(raw)));
            replay.Run();
            Assert.Equal(["hi"], replay.Texts);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ControlMedia_raises_MediaCommand()
    {
        var h = new SessionHarness();
        var commands = new List<string>();
        h.Session.MediaCommand += (_, c) => commands.Add(c);
        Host(h).ControlMedia("next");
        Assert.Equal(["next"], commands);
    }

    [Fact]
    public async Task ConnectedAt_is_set_while_connected()
    {
        await using var h = new SessionHarness();
        Assert.Null(Host(h).ConnectedAt);
        await h.ConnectAsync();
        Assert.Equal(h.Time.GetUtcNow(), Host(h).ConnectedAt);
    }

    [Fact]
    public void Mxp_triggers_pass_the_tag_attributes_to_the_script()
    {
        var h = new SessionHarness();
        var t = h.Profile.Root.Add(new Trigger { Pattern = "^color", TriggerType = TriggerConditionType.Mxp, Script = "mxp" });
        h.Session.NotifySettingsChanged(t);
        h.Session.Triggers.ProcessMxp("color", new Dictionary<string, string> { ["fore"] = "red" }, "text");
        var ctx = Assert.Single(h.Engine.Executions).Context;
        var attributes = Assert.IsAssignableFrom<IReadOnlyDictionary<string, string>>(ctx.Locals["%mxp"]);
        Assert.Equal("red", attributes["fore"]);
    }

    [Fact]
    public async Task Mcp_handshake_and_messages()
    {
        await using var h = new SessionHarness();
        await h.ConnectAsync();
        h.Receive("#$#mcp version: 2.1 to: 2.1\r\n");
        await h.WaitForSentAsync("#$#mcp-negotiate-end");
        var sent = h.Sent;
        var key = System.Text.RegularExpressions.Regex.Match(sent, @"#\$#mcp authentication-key: (\S+) version: 2\.1 to: 2\.1").Groups[1].Value;
        Assert.NotEmpty(key);
        Assert.Contains($"#$#mcp-negotiate-can {key} package: mcp-negotiate min-version: 1.0 max-version: 2.0", sent);

        h.Receive($"#$#mcp-negotiate-can {key} package: dns-org-mud-moo-simpleedit min-version: 1.0 max-version: 1.0\r\n" +
                  $"#$#dns-org-mud-moo-simpleedit-content {key} reference: #123 name: \"My note\" type: string-list content*: \"\" _data-tag: 42\r\n" +
                  "#$#* 42 content: first line\r\n#$#* 42 content: second line\r\n#$#: 42\r\n" +
                  "#$\"#$# quoted text\r\nnormal\r\n");
        Assert.Equal(["#$# quoted text", "normal"], h.Texts);
        var data = Host(h).McpData;
        Assert.Equal("dns-org-mud-moo-simpleedit", data["mcp-negotiate"]["list"]);
        var edit = data["dns-org-mud-moo-simpleedit-content"];
        Assert.Equal("My note", edit["name"]);
        Assert.Equal("first line\nsecond line", edit["content"]);
    }

    [Fact]
    public async Task Mcp_simpleedit_asks_for_an_editor_and_sends_the_text_back_with_set()
    {
        await using var h = new SessionHarness();
        await h.ConnectAsync();
        var requests = new List<McpEditRequest>();
        h.Session.McpEditRequested += (_, r) => requests.Add(r);
        h.Receive("#$#mcp version: 2.1 to: 2.1\r\n");
        await h.WaitForSentAsync("#$#mcp-negotiate-end");
        var key = System.Text.RegularExpressions.Regex.Match(h.Sent, @"authentication-key: (\S+)").Groups[1].Value;
        // The client says it supports simpleedit 1.0.
        Assert.Contains($"#$#mcp-negotiate-can {key} package: dns-org-mud-moo-simpleedit min-version: 1.0 max-version: 1.0", h.Sent);

        h.Receive($"#$#dns-org-mud-moo-simpleedit-content {key} reference: #123.description name: \"Room description\" type: string-list content*: \"\" _data-tag: 7\r\n" +
                  "#$#* 7 content: A small room.\r\n#$#* 7 content: It is dark.\r\n#$#: 7\r\n");
        var request = Assert.Single(requests);
        Assert.Equal(new McpEditRequest("#123.description", "Room description", "string-list", "A small room.\nIt is dark."), request);
        Assert.Empty(h.Texts); // out of band

        h.Session.SendMcpEdit(request, "A small room.\nIt is \"very\" dark.\nThe end.");
        await h.WaitForSentAsync("#$#: ");
        var set = h.Sent[h.Sent.IndexOf("#$#dns-org-mud-moo-simpleedit-set", StringComparison.Ordinal)..];
        var tag = System.Text.RegularExpressions.Regex.Match(set, @"_data-tag: (\S+)").Groups[1].Value;
        Assert.Equal(
            $"#$#dns-org-mud-moo-simpleedit-set {key} reference: #123.description type: string-list content*: \"\" _data-tag: {tag}\r\n" +
            $"#$#* {tag} content: A small room.\r\n#$#* {tag} content: It is \"very\" dark.\r\n#$#* {tag} content: The end.\r\n#$#: {tag}\r\n", set);
    }

    [Fact]
    public void Mcp_simpleedit_strings_are_one_line_and_values_are_quoted()
    {
        var sent = new List<string>();
        var mcp = new McpSession(sent.Add, "k");
        McpEditRequest? request = null;
        mcp.EditRequested += r => request = r;
        mcp.Process("#$#mcp version: 2.1 to: 2.1");
        mcp.Process("#$#dns-org-mud-moo-simpleedit-content k reference: \"#5.name x\" name: Name type: string content*: \"\" _data-tag: 1");
        mcp.Process("#$#* 1 content: The Box");
        mcp.Process("#$#: 1");
        Assert.True(request!.IsSingleLine);
        sent.Clear();
        mcp.SendSimpleEdit(request, "The\nBig Box");
        Assert.Equal("#$#dns-org-mud-moo-simpleedit-set k reference: \"#5.name x\" type: string content*: \"\" _data-tag: " + sent[0].Split("_data-tag: ")[1], sent[0]);
        Assert.Equal(3, sent.Count);
        Assert.EndsWith(" content: The Big Box", sent[1]);
    }

    [Fact]
    public void Mcp_messages_with_a_wrong_key_are_ignored()
    {
        var sent = new List<string>();
        var mcp = new McpSession(sent.Add, "abc");
        Assert.Equal(McpLineResult.Text, mcp.Process("#$#foo abc x: 1")); // before the handshake: shown
        Assert.Equal(McpLineResult.Consumed, mcp.Process("#$#mcp version: 1.0 to: 2.1"));
        Assert.True(mcp.IsActive);
        Assert.Equal(McpLineResult.Consumed, mcp.Process("#$#foo wrong x: 1"));
        Assert.False(mcp.Data.ContainsKey("foo"));
        mcp.Process("#$#foo abc x: \"a \\\"b\\\"\"");
        Assert.Equal("a \"b\"", mcp.Data["foo"]["x"]);
    }
}
