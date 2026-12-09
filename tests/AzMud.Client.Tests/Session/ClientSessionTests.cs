using System.Text;
using AzMud.Client.Ansi;
using AzMud.Client.Logging;
using AzMud.Client.Mxp;
using AzMud.Client.Net;
using AzMud.Client.Telnet;
using AzMud.Client.Tests.Support;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;


namespace AzMud.Client.Tests.Session;

public class ClientSessionTests
{
    private const byte IAC = TelnetCommand.IAC, WILL = TelnetCommand.WILL, DO = TelnetCommand.DO, SB = TelnetCommand.SB,
        SE = TelnetCommand.SE, GA = TelnetCommand.GA, WONT = TelnetCommand.WONT;

    private static byte[] B(params object[] parts) => Telnet.TelnetProbe.Bytes(parts);

    [Fact]
    public void Received_lines_are_displayed()
    {
        var h = new SessionHarness();
        h.Receive("Hello\r\n\x1B[31mRed\x1B[0m\r\n");
        Assert.Equal(["Hello", "Red"], h.Texts);
        Assert.False(h.Lines[0].IsLocal);
        Assert.Equal(new DateTime(2026, 1, 1, 8, 0, 0), h.Lines[0].Timestamp); // from the injected clock
    }

    [Fact]
    public void Ga_marks_a_prompt_which_is_replaced_when_the_line_completes()
    {
        var h = new SessionHarness();
        h.Receive(B("<100hp> ", IAC, GA));
        Assert.Equal("<100hp> ", Assert.Single(h.Prompts)!.Text);
        Assert.Empty(h.Lines);
        Assert.Equal("<100hp> ", h.Session.CurrentPrompt!.Text);

        h.Receive("\r\nYou see nothing.\r\n");
        Assert.Null(h.Prompts[^1]); // prompt removed…
        Assert.Equal(["<100hp> ", "You see nothing."], h.Texts); // …and replaced by the completed line
        Assert.Null(h.Session.CurrentPrompt);
    }

    [Fact]
    public void Ga_raises_onGA_event_but_eor_does_not()
    {
        var h = new SessionHarness();
        h.Profile.Root.Add(new EventSetting { EventName = "onGA", Script = "ga" });
        var raised = new List<ScriptEventArgs>();
        h.Session.EventRaised += (_, e) => raised.Add(e);

        h.Receive(B("<100hp> ", IAC, GA));
        Assert.Equal("onGA", Assert.Single(raised).Name);
        Assert.Empty(raised[0].Args);
        Assert.Contains("ga", h.Engine.Executed);

        // A bare GA (no prompt text) still raises it.
        h.Receive(B(IAC, GA));
        Assert.Equal(2, raised.Count(e => e.Name == "onGA"));

        // EOR marks a prompt but is not a GA.
        h.Receive(B("<100hp> ", IAC, TelnetCommand.EOR));
        Assert.Equal(2, raised.Count(e => e.Name == "onGA"));
    }

    [Fact]
    public void StripGaPromptMarker_removes_the_marker_before_prompt_processing()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { Telnet = { StripGaPromptMarker = true } });
        h.Profile.Root.Add(new EventSetting { EventName = "onGA", Script = "ga" });
        h.AddTrigger("^<100hp> $", "seen", TriggerFlags.OnPrompt);

        h.Receive(B("<100hp> > ", IAC, GA));
        Assert.Equal("<100hp> ", h.Prompts.Single()!.Text);
        Assert.Contains("seen", h.Engine.Executed); // triggers see the stripped text too
        Assert.Contains("ga", h.Engine.Executed);

        h.Receive("\r\n");
        Assert.Equal(["<100hp> "], h.Texts);
    }

    [Fact]
    public void StripGaPromptMarker_handles_split_packets_and_a_bare_marker()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { Telnet = { StripGaPromptMarker = true } });
        h.Receive(B("<100hp> > "));
        h.Receive(B(IAC, GA));
        Assert.Equal("<100hp> ", h.Prompts.Single()!.Text);

        var bare = new SessionHarness(options: new ClientSessionOptions { Telnet = { StripGaPromptMarker = true } });
        bare.Receive(B("> ", IAC, GA));
        Assert.Empty(bare.Prompts);
        bare.Receive("\r\n");
        Assert.DoesNotContain("> ", bare.Texts);
    }

    [Fact]
    public void Prompt_triggers_fire_on_prompts_and_not_again_when_the_line_completes()
    {
        var h = new SessionHarness();
        h.AddTrigger("^<(\\d+)hp>", "prompt", TriggerFlags.OnPrompt | TriggerFlags.OnLine);
        h.AddTrigger("hp>", "line-only");
        h.Receive(B("<100hp> ", IAC, GA));
        Assert.Equal(["prompt"], h.Engine.Executed);
        h.Receive("\r\n");
        Assert.Equal(["prompt", "line-only"], h.Engine.Executed);

        // A prompt that is extended before completion is new text: every trigger runs on it.
        h.Engine.Executions.Clear();
        h.Receive(B("<50hp> ", IAC, GA, "more\r\n"));
        Assert.Equal(["prompt", "prompt", "line-only"], h.Engine.Executed);
    }

    [Fact]
    public void Gagged_prompt_is_not_shown()
    {
        var h = new SessionHarness();
        h.Engine.On("gag", c => c.Line!.Gagged = true);
        h.AddTrigger("^secret", "gag", TriggerFlags.OnPrompt);
        h.Receive(B("secret> ", IAC, GA));
        Assert.Empty(h.Prompts);
        h.Receive("\r\n");
        Assert.Empty(h.Lines); // stays gagged when completed unchanged
    }

    [Fact]
    public void Prompt_trigger_changes_are_kept_when_the_prompt_completes()
    {
        var h = new SessionHarness();
        h.Engine.On("sub", c => c.Line!.Line.Replace(0, 2, "HP"));
        h.AddTrigger("^hp:", "sub", TriggerFlags.OnPrompt);
        h.Receive(B("hp: 10 ", IAC, GA));
        Assert.Equal("HP: 10 ", h.Prompts.Single()!.Text);
        h.Receive("\r\n");
        Assert.Equal(["HP: 10 "], h.Texts);
    }

    [Fact]
    public void Partial_line_becomes_a_prompt_after_the_timeout()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { PromptTimeout = TimeSpan.FromMilliseconds(200) });
        h.AddTrigger("known\\?", "login", TriggerFlags.OnPrompt);
        h.Receive("By what name do you wish to be known? ");
        Assert.Empty(h.Prompts);
        h.AdvanceMs(150);
        h.Receive("");
        Assert.Empty(h.Prompts);
        h.AdvanceMs(200);
        Assert.Equal("By what name do you wish to be known? ", h.Prompts.Single()!.Text);
        Assert.Equal(["login"], h.Engine.Executed);
    }

    [Fact]
    public void Split_lines_do_not_become_prompts_before_the_timeout()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { PromptTimeout = TimeSpan.FromMilliseconds(200) });
        h.Receive("half a ");
        h.AdvanceMs(50);
        h.Receive("line\r\n");
        h.AdvanceMs(500);
        Assert.Empty(h.Prompts);
        Assert.Equal(["half a line"], h.Texts);
    }

    [Fact]
    public void Prompt_marker_can_end_the_line()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { PromptMarkerEndsLine = true });
        h.Receive(B("prompt> ", IAC, GA, "next\r\n"));
        Assert.Equal(["prompt> ", "next"], h.Texts);
    }

    [Fact]
    public void Show_runs_triggers_and_echo_does_not()
    {
        var h = new SessionHarness();
        h.AddTrigger("^magic", "fired");
        h.Session.Show("magic words");
        h.Session.Echo("magic \x1B[32mgreen");
        Assert.Equal(["fired"], h.Engine.Executed);
        Assert.Equal(["magic words", "magic green"], h.Texts);
        Assert.False(h.Lines[0].IsLocal);
        Assert.True(h.Lines[1].IsLocal);
        Assert.Equal(AnsiPalette.ZMud[2], h.Lines[1].StyleAt(7).Foreground);
    }

    [Fact]
    public void Show_loops_are_cut_off()
    {
        var h = new SessionHarness();
        h.Engine.On("again", _ => h.Session.Show("loop"));
        h.AddTrigger("^loop$", "again");
        h.Session.Show("loop");
        Assert.Contains(h.Texts, t => t.Contains("nested too deeply"));
    }

    [Fact]
    public void Error_is_prefixed_and_styled()
    {
        var h = new SessionHarness();
        h.Session.Error("oops");
        var line = h.Lines.Single();
        Assert.Equal("Error: oops", line.Text);
        Assert.True(line.IsLocal);
        Assert.Equal(h.Session.Options.ErrorStyle, line.Runs[0].Style);
    }

    [Fact]
    public void Send_when_disconnected_reports_an_error()
    {
        var h = new SessionHarness();
        h.Session.Send("look");
        Assert.Equal(["Error: Not connected."], h.Texts);
    }

    [Fact]
    public async Task Commands_are_sent_and_echoed()
    {
        var h = new SessionHarness();
        await h.ConnectAsync();
        h.Session.SubmitInput("look");
        await h.WaitForSentAsync("look\r\n");
        var echo = h.Lines.Single();
        Assert.Equal("look", echo.Text);
        Assert.True(echo.IsLocal);
        Assert.Equal(h.Session.Options.LocalEchoStyle, echo.Runs[0].Style);
    }

    [Fact]
    public async Task Command_is_appended_to_the_prompt_and_the_next_newline_absorbed()
    {
        var h = new SessionHarness();
        await h.ConnectAsync();
        h.Receive(B("<100hp> ", IAC, GA));
        h.Session.SubmitInput("north");
        await h.WaitForSentAsync("north\r\n");
        var line = h.Lines.Single();
        Assert.Equal("<100hp> north", line.Text);
        Assert.Equal(h.Session.Options.LocalEchoStyle, line.Runs[^1].Style);
        Assert.Null(h.Prompts[^1]);

        h.Receive("\r\nA room.\r\n");
        Assert.Equal(["<100hp> north", "A room."], h.Texts); // no blank line
    }

    [Fact]
    public async Task CommandEchoFormat_renders_the_echo_with_prefix_colours_and_time()
    {
        var h = new SessionHarness(options: new ClientSessionOptions
        {
            EchoOnPromptLine = false,
            CommandEchoFormat = "<cyan>></> %command <gray>[%time]</>",
            CommandEchoTimeFormatter = _ => "12:34:56",
        });
        await h.ConnectAsync();
        h.Session.SubmitInput("look");
        await h.WaitForSentAsync("look\r\n");
        var echo = h.Lines.Single();
        Assert.Equal("> look [12:34:56]", echo.Text);
        Assert.True(echo.IsLocal);
        Assert.Equal(RgbColor.FromHex("#008080"), echo.StyleAt(0).Foreground); // the "> " prefix
        Assert.Equal(RgbColor.FromHex("#C0C0C0"), echo.StyleAt(echo.Text.IndexOf('[')).Foreground); // time
    }

    [Fact]
    public async Task CommandEchoFormat_in_prompt_mode_appends_the_styled_echo_to_the_prompt()
    {
        var h = new SessionHarness(options: new ClientSessionOptions
        {
            EchoOnPromptLine = true,
            CommandEchoFormat = "<cyan>></> %command <gray>[%time]</>",
            CommandEchoTimeFormatter = _ => "12:34:56",
        });
        await h.ConnectAsync();
        h.Receive(B("<100hp> ", IAC, GA));
        h.Session.SubmitInput("north");
        await h.WaitForSentAsync("north\r\n");
        var line = h.Lines.Single();
        Assert.Equal("<100hp> > north [12:34:56]", line.Text);
        var echoStart = line.Text.IndexOf("<100hp> ", StringComparison.Ordinal) + "<100hp> ".Length;
        Assert.Equal(RgbColor.FromHex("#008080"), line.StyleAt(echoStart).Foreground); // the echo's "> " prefix
        Assert.Equal(RgbColor.FromHex("#C0C0C0"), line.StyleAt(line.Text.IndexOf('[')).Foreground);
    }

    [Fact]
    public async Task CommandEchoFormat_resolves_variables_on_each_echo()
    {
        var calls = new List<string>();
        var h = new SessionHarness(options: new ClientSessionOptions
        {
            EchoOnPromptLine = false,
            CommandEchoFormat = "<cyan>%char></> %command <gray>[%time @target %missing]</>",
            CommandEchoTimeFormatter = _ => "12:34:56",
            CommandEchoVariableResolver = token =>
            {
                calls.Add(token);
                return token switch { "%char" => "Zugg", "@target" => "mud.example.org", _ => null };
            },
        });
        await h.ConnectAsync();
        h.Session.SubmitInput("look");
        await h.WaitForSentAsync("look\r\n");
        Assert.Equal("Zugg> look [12:34:56 mud.example.org ]", h.Lines.Single().Text);
        Assert.Contains("%char", calls);
        Assert.Contains("@target", calls);
    }

    [Fact]
    public async Task Echo_is_suppressed_in_password_mode()
    {
        var h = new SessionHarness();
        var modes = new List<bool>();
        h.Session.EchoModeChanged += (_, m) => modes.Add(m);
        await h.ConnectAsync();
        h.Receive(B("Password: ", IAC, WILL, TelnetOption.Echo));
        Assert.True(h.Session.IsPasswordMode);
        h.Session.SubmitInput("hunter2");
        await h.WaitForSentAsync("hunter2\r\n");
        Assert.Equal(["Password: "], h.Texts); // prompt committed, password not shown
        h.Receive(B(IAC, TelnetCommand.WONT, TelnetOption.Echo));
        Assert.Equal([true, false], modes);
    }

    [Fact]
    public async Task Input_goes_through_the_command_processor()
    {
        var h = new SessionHarness();
        var processor = new RecordingCommandProcessor(input => h.Session.Send(input.ToUpperInvariant()));
        h.Session.CommandProcessor = processor;
        await h.ConnectAsync();
        h.Session.SubmitInput("say hi");
        await h.WaitForSentAsync("SAY HI\r\n");
        Assert.Equal(["say hi"], processor.Inputs);
    }

    [Fact]
    public void Engine_implementing_command_processor_is_adopted()
    {
        var h = new SessionHarness();
        var engine = new CommandEngine();
        h.Session.RegisterEngine(engine);
        Assert.Same(engine, h.Session.CommandProcessor);
        Assert.Same(engine, h.Session.GetEngine(ScriptLanguage.Lua));
        Assert.Same(h.Session, engine.Host);
    }

    private sealed class CommandEngine : IScriptEngine, ICommandProcessor
    {
        public ScriptLanguage Language => ScriptLanguage.Lua;
        public IClientHost? Host { get; private set; }
        public void Initialize(IClientHost host) => Host = host;
        public void Execute(string code, ScriptContext context) { }
        public string Evaluate(string expression, ScriptContext context) => "";
        public void ProcessInput(string input, ScriptContext? context = null) { }
    }

    [Fact]
    public void Missing_engine_and_throwing_processor_are_reported()
    {
        var h = new SessionHarness();
        h.Session.RunScript("print(1)", ScriptLanguage.Lua, ScriptContext.Empty);
        h.Session.CommandProcessor = new RecordingCommandProcessor(_ => throw new InvalidOperationException("parse error"));
        h.Session.ExecuteInput("#bad");
        Assert.Contains(h.Texts, t => t.Contains("No Lua script engine"));
        Assert.Contains(h.Texts, t => t.Contains("parse error"));
    }

    [Fact]
    public async Task Input_triggers_can_rewrite_or_block_commands()
    {
        // cMUD #NOINPUT (help: "#ONINPUT {^target (%w)} {#VAR target %1;#NOINPUT}" ... "prevent any command from being
        // sent to the MUD") sets LineContext.NoInput.
        var h = new SessionHarness();
        h.Engine.On("block", c => c.Line!.NoInput = true);
        h.Engine.On("rewrite", c => c.Line!.Line.Replace(0, c.Line.Line.Length, "look"));
        h.AddTrigger("^quit$", "block", TriggerFlags.OnInput);
        h.AddTrigger("^l$", "rewrite", TriggerFlags.OnInput);
        await h.ConnectAsync();
        h.Session.SubmitInput("quit");
        h.Session.SubmitInput("l");
        h.Session.SubmitInput("marker");
        await h.WaitForSentAsync("marker\r\n");
        Assert.Equal("look\r\nmarker\r\n", h.Sent);
        Assert.Equal(["look", "marker"], h.Texts);
    }

    [Fact]
    public async Task NoInput_flushes_say_lines_queued_by_input_triggers()
    {
        // print()/Lua say uses #SAY timing, which queues into the trigger line's InsertAfter. #NOINPUT
        // returns before Output() flushes it; without an explicit flush those lines are lost forever.
        var h = new SessionHarness();
        h.Engine.On("block-and-say", c =>
        {
            h.Engine.Host!.Say("SAY_AFTER_NOINPUT", c.Line);
            c.Line!.NoInput = true;
        });
        h.AddTrigger("^quit$", "block-and-say", TriggerFlags.OnInput);
        await h.ConnectAsync();
        h.Session.SubmitInput("quit");
        h.Run();
        Assert.DoesNotContain("quit\r\n", h.Sent); // command still blocked
        Assert.Contains("SAY_AFTER_NOINPUT", h.Texts); // but print output shown
    }

    [Fact]
    public async Task Gag_in_an_input_trigger_hides_the_echo_but_sends_the_command()
    {
        // cMUD (KB 2739): "In zMUD, using the #GAG command within an #ONINPUT trigger would prevent any command text from
        // being sent to the MUD. In CMUD ... The #GAG command now simply prevents the command from being echoed".
        var h = new SessionHarness();
        h.Engine.On("gag", c => c.Line!.Gagged = true);
        h.AddTrigger("^tell ", "gag", TriggerFlags.OnInput);
        await h.ConnectAsync();
        h.Session.SubmitInput("tell bob secret");
        h.Session.SubmitInput("look");
        await h.WaitForSentAsync("look\r\n");
        Assert.Equal("tell bob secret\r\nlook\r\n", h.Sent);
        Assert.Equal(["look"], h.Texts);
    }

    [Fact]
    public async Task Commands_sent_by_line_triggers_are_echoed_after_the_line()
    {
        var h = new SessionHarness();
        h.Engine.On("respond", _ => h.Session.Send("stand"));
        h.AddTrigger("^You fall", "respond");
        await h.ConnectAsync();
        h.Receive("You fall down.\r\n");
        await h.WaitForSentAsync("stand\r\n");
        Assert.Equal(["You fall down.", "stand"], h.Texts);
    }

    [Fact]
    public async Task Commands_sent_by_prompt_triggers_are_shown_on_the_prompt_line()
    {
        var h = new SessionHarness();
        h.Engine.On("login", _ => h.Session.Send("bob"));
        h.AddTrigger("^Name:", "login", TriggerFlags.OnPrompt);
        await h.ConnectAsync();
        h.Receive(B("Name: ", IAC, GA));
        await h.WaitForSentAsync("bob\r\n");
        Assert.Equal(["Name: bob"], h.Texts);
        Assert.DoesNotContain(h.Prompts, p => p is not null);
    }

    [Fact]
    public async Task Connect_and_disconnect_raise_events_and_script_handlers()
    {
        var h = new SessionHarness();
        h.Profile.Root.Add(new EventSetting { EventName = "OnConnect", Script = "hello" });
        h.Profile.Root.Add(new EventSetting { EventName = "onDisconnect", Script = "bye" });
        var events = new List<string>();
        h.Session.Connected += (_, _) => events.Add("connected");
        h.Session.Disconnected += (_, e) => events.Add("disconnected:" + e.Reason);
        h.Session.StatusChanged += (_, s) => events.Add("status:" + s);

        await h.ConnectAsync();
        Assert.Equal(["status:Connecting to mud.example:4000...", "status:Connected to mud.example:4000", "connected"], events);
        var ctx = h.Engine.Executions.Single(e => e.Code == "hello").Context;
        Assert.Equal(["Test mud.example 0", "Test", "mud.example", "0"], ctx.Args);

        h.Transport.ServerSend("bye!\r\npartial"u8);
        h.Transport.ServerClose();
        await h.WaitUntilAsync(() => events.Contains("disconnected:RemoteClosed"));
        Assert.Equal(["bye!", "partial"], h.Texts); // partial line flushed on disconnect
        Assert.Contains("bye", h.Engine.Executed);
        Assert.False(h.Session.IsConnected);
    }

    [Fact]
    public async Task Connect_failure_is_reported()
    {
        var h = new SessionHarness();
        h.NewTransport(new IOException("refused"));
        var disconnects = new List<DisconnectReason>();
        h.Session.Disconnected += (_, e) => disconnects.Add(e.Reason);
        await h.Session.ConnectAsync();
        h.Run();
        Assert.False(h.Session.IsConnected);
        Assert.Contains(h.Texts, t => t.Contains("Could not connect to mud.example:4000: refused"));
        Assert.Equal([DisconnectReason.ConnectFailed], disconnects);
    }

    [Fact]
    public async Task Reconnect_raises_on_connect_with_reconnect_flag()
    {
        var h = new SessionHarness();
        h.Profile.Root.Add(new EventSetting { EventName = "onConnect", Script = "hello" });
        await h.ConnectAsync();
        h.NewTransport();
        await h.Session.ReconnectAsync();
        await h.WaitUntilAsync(() => h.Engine.Executed.Count(e => e == "hello") == 2);
        Assert.Equal("1", h.Engine.Executions.Last(e => e.Code == "hello").Context.Args[^1]);
        Assert.True(h.Session.IsConnected);
    }

    [Fact]
    public async Task Class_connect_flags_are_applied()
    {
        var h = new SessionHarness();
        var on = h.Profile.Root.Add(new ClassFolder { Name = "Login", Enabled = false, Flags = ClassFlags.EnableOnConnect });
        var off = h.Profile.Root.Add(new ClassFolder { Name = "Offline", Flags = ClassFlags.DisableOnConnect });
        await h.ConnectAsync();
        Assert.True(on.Enabled);
        Assert.False(off.Enabled);
    }

    [Fact]
    public async Task Negotiation_replies_are_written_to_the_connection()
    {
        var h = new SessionHarness();
        h.Session.SetWindowSize(100, 40);
        await h.ConnectAsync();
        h.Receive(B(IAC, DO, TelnetOption.Naws));
        await h.WaitForSentAsync(Encoding.Latin1.GetString(B(IAC, SB, TelnetOption.Naws, 0, 100, 0, 40, IAC, SE)));
        h.Session.SetWindowSize(120, 40);
        await h.WaitForSentAsync(Encoding.Latin1.GetString(B(IAC, SB, TelnetOption.Naws, 0, 120, 0, 40, IAC, SE)));
    }

    [Fact]
    public async Task Gmcp_is_stored_raised_and_sendable()
    {
        var h = new SessionHarness();
        var handler = new EventSetting { EventName = "onGMCP", Script = "gmcp" };
        handler.Parameters.AddRange(["$package", "$data"]);
        h.Profile.Root.Add(handler);
        h.Profile.Root.Add(new EventSetting { EventName = "gmcp.Char.Vitals", Script = "vitals" });
        var received = new List<GmcpMessage>();
        h.Session.GmcpReceived += (_, m) => received.Add(m);
        await h.ConnectAsync();
        var raised = new List<string>();
        h.Session.EventRaised += (_, e) => raised.Add(e.Name);
        h.Receive(B(IAC, WILL, TelnetOption.Gmcp, IAC, SB, TelnetOption.Gmcp, "Char.Vitals {\"hp\":42}", IAC, SE));

        Assert.Equal("{\"hp\":42}", h.Session.GmcpData["char.vitals"]);
        Assert.Equal("Char.Vitals", received.Single().Package);
        Assert.Equal(["onGMCP", "gmcp.Char.Vitals"], raised);
        var ctx = h.Engine.Executions.Single(e => e.Code == "gmcp").Context;
        Assert.Equal("Char.Vitals", ctx.Named["package"]);
        Assert.Equal("{\"hp\":42}", ctx.Named["data"]);
        Assert.Equal("Char.Vitals", ctx.Args[1]);
        Assert.Contains("vitals", h.Engine.Executed);

        h.Session.SendGmcp("Char.Skills.Get");
        await h.WaitForSentAsync("Char.Skills.Get");
    }

    [Fact]
    public async Task Msdp_and_mssp_are_stored_and_raised()
    {
        var h = new SessionHarness();
        var raised = new List<ScriptEventArgs>();
        h.Session.EventRaised += (_, e) => raised.Add(e);
        await h.ConnectAsync();
        h.Receive(B(IAC, SB, TelnetOption.Msdp, MsdpCodec.Var, "HEALTH", MsdpCodec.Val, "90", IAC, SE));
        h.Receive(B(IAC, SB, TelnetOption.Mssp, 1, "NAME", 2, "Test", IAC, SE));
        Assert.Equal("90", h.Session.MsdpData["HEALTH"].String);
        Assert.Equal(["Test"], h.Session.MsspData["NAME"]);
        Assert.Equal(["HEALTH", "\"90\""], raised.Single(e => e.Name == "onMSDP").Args);
        Assert.Contains(raised, e => e.Name == "onMSSP");
    }

    [Fact]
    public async Task Charset_negotiation_switches_the_decoder()
    {
        var h = new SessionHarness(new Profile { Name = "x", Host = "h", Port = 1, Encoding = "latin1" });
        await h.ConnectAsync();
        h.Receive(new byte[] { 0xE9, (byte)'\n' });
        Assert.Equal("é", h.Texts[^1]);
        h.Receive(B(IAC, WILL, TelnetOption.Charset, IAC, SB, TelnetOption.Charset, 1, ";UTF-8", IAC, SE));
        h.Receive(new byte[] { 0xC3, 0xA9, (byte)'\n' });
        Assert.Equal("é", h.Texts[^1]);
        Assert.Equal(65001, h.Session.Encoding.CodePage);
    }

    [Fact]
    public void Event_handlers_follow_enabled_state_and_cache_invalidation()
    {
        var h = new SessionHarness();
        var handler = h.Profile.Root.Add(new EventSetting { EventName = "onTest", Script = "t" });
        h.Session.RaiseEvent("ONTEST", "a", "b");
        Assert.Equal(["a b", "a", "b"], h.Engine.Executions.Single().Context.Args);
        handler.Enabled = false;
        h.Session.RaiseEvent("onTest");
        Assert.Single(h.Engine.Executions);

        handler.Enabled = true;
        h.Profile.Root.Add(new EventSetting { EventName = "onTest", Script = "t2" });
        h.Session.NotifySettingsChanged();
        h.Session.RaiseEvent("onTest");
        Assert.Equal(["t", "t", "t2"], h.Engine.Executed);
    }

    [Fact]
    public void Schedule_runs_on_the_script_thread_after_the_delay_and_can_be_cancelled()
    {
        var h = new SessionHarness();
        var ran = new List<string>();
        h.Session.Schedule(TimeSpan.FromSeconds(1), () => ran.Add("a"));
        var cancel = h.Session.Schedule(TimeSpan.FromSeconds(1), () => ran.Add("b"));
        h.Session.Schedule(TimeSpan.FromSeconds(2), () => throw new InvalidOperationException("scheduled failure"));
        cancel.Dispose();
        h.AdvanceMs(999);
        Assert.Empty(ran);
        h.AdvanceMs(1);
        Assert.Equal(["a"], ran);
        h.AdvanceMs(1000);
        Assert.Contains(h.Texts, t => t.Contains("scheduled failure"));
    }

    [Fact]
    public void Status_sound_bell_and_clear_are_raised()
    {
        var h = new SessionHarness();
        var events = new List<string>();
        h.Session.StatusChanged += (_, s) => events.Add("status:" + s);
        h.Session.SoundRequested += (_, s) => events.Add("sound:" + (s ?? "beep"));
        h.Session.Bell += (_, _) => events.Add("bell");
        h.Session.Cleared += (_, _) => events.Add("clear");
        h.Session.SetStatus("hi");
        h.Session.PlaySound(null);
        h.Session.PlaySound("hit.wav");
        h.Receive("ding\a\r\n");
        h.Session.Clear();
        Assert.Equal(["status:hi", "sound:beep", "sound:hit.wav", "bell", "clear"], events);
        Assert.Equal("hi", h.Session.Status);
    }

    [Fact]
    public void Msp_triggers_are_removed_and_raised()
    {
        var h = new SessionHarness();
        var media = new List<MediaRequest>();
        h.Session.MediaRequested += (_, m) => media.Add(m);
        h.Receive("!!SOUND(hit.wav V=50 L=2 P=80 T=combat U=http://x/)\r\nYou hit! !!MUSIC(theme.mid C=0)\r\n");
        Assert.Equal(["You hit! "], h.Texts); // the sound-only line is gagged
        Assert.Equal(new MediaRequest(MediaKind.Sound, "hit.wav", 50, 2, 80, true, "combat", "http://x/"), media[0]);
        Assert.Equal(MediaKind.Music, media[1].Kind);
        Assert.False(media[1].Continue);
    }

    [Fact]
    public void Logging_writes_displayed_lines()
    {
        var h = new SessionHarness();
        var writer = new StringWriter();
        h.Session.Log = new LogWriter(writer, LogFormat.PlainText, ownsWriter: false);
        h.Engine.On("gag", c => c.Line!.Gagged = true);
        h.AddTrigger("^hidden", "gag");
        h.Receive("one\r\nhidden\r\ntwo\r\n");
        h.Session.Echo("local");
        Assert.Equal("one\ntwo\nlocal\n", writer.ToString().ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Mxp_variables_are_stored_in_the_profile()
    {
        var h = new SessionHarness();
        h.Session.SetMxpEnabled(true);
        h.Receive("\x1B[1z<VAR hp>100</VAR>\r\n");
        Assert.Equal("100", h.Profile.FindVariable("hp")!.Value);
        Assert.Equal(["100"], h.Texts);
    }

    [Fact]
    public async Task Mxp_is_activated_by_negotiation_and_replies_to_version()
    {
        var h = new SessionHarness();
        var states = new List<bool>();
        h.Session.MxpStateChanged += (_, s) => states.Add(s);
        await h.ConnectAsync();
        h.Receive("<b>not yet</b>\r\n");
        Assert.Equal("<b>not yet</b>", h.Texts[^1]);

        h.Receive(B(IAC, WILL, TelnetOption.Mxp));
        await h.WaitForSentAsync(Encoding.Latin1.GetString(B(IAC, DO, TelnetOption.Mxp)));
        Assert.Equal([true], states);
        Assert.NotNull(h.Session.Mxp);

        h.Receive("<b>bold</b>\r\n\x1B[1z<VERSION>\r\n");
        Assert.Equal("bold", h.Texts[^1]); // the markup-only VERSION line leaves no blank line
        Assert.True(h.Lines[^1].Runs[0].Style.Has(TextAttributes.Bold));
        await h.WaitForSentAsync($"\x1B[1z<VERSION MXP=1.0 CLIENT=azMUD VERSION={TelnetSessionOptions.DefaultClientVersion}>\r\n");

        h.Receive("\x1B[1z<MXP OFF>\r\n");
        Assert.Equal([true, false], states);
        Assert.Null(h.Session.Mxp);
    }

    [Fact]
    public async Task Mxp_user_tag_sends_the_character_name()
    {
        var h = new SessionHarness(new Profile { Name = "x", Host = "h", Port = 1, Character = "Gandalf" });
        await h.ConnectAsync();
        h.Session.SetMxpEnabled(true);
        h.Receive("\x1B[1z<USER>\r\n");
        await h.WaitForSentAsync("Gandalf\r\n");
    }

    [Fact]
    public void Dest_text_goes_to_the_window_or_falls_back_to_main_output()
    {
        var h = new SessionHarness();
        h.Session.SetMxpEnabled(true);
        h.Receive("\x1B[1z<DEST Chat>You hear a whisper</DEST>\r\n");
        Assert.Contains("You hear a whisper", h.Texts); // no window handler: not lost

        var windows = new List<WindowLineEventArgs>();
        h.Session.WindowLineAdded += (_, e) => windows.Add(e);
        h.Receive("\x1B[1zMain <DEST Chat>side</DEST> text\r\n");
        Assert.Equal("Chat", windows.Single().Window);
        Assert.Equal("side", windows.Single().Line.Text);
        Assert.Equal("Main  text", h.Texts[^1]);
    }

    [Fact]
    public async Task Dispose_stops_timers()
    {
        var h = new SessionHarness();
        var ran = false;
        h.Session.Schedule(TimeSpan.FromSeconds(1), () => ran = true);
        await h.DisposeAsync();
        h.AdvanceMs(2000);
        Assert.False(ran);
    }
}

public class LocalMxpTests
{
    [Fact]
    public void Echo_interprets_open_mxp_tags_like_cmud()
    {
        var h = new SessionHarness();
        h.Session.Echo("This is a <color red>test</color> <100hp> & <send>x</send>");
        var line = h.Lines.Single();
        Assert.Equal("This is a test <100hp> & <send>x</send>", line.Text);
        Assert.Equal(RgbColor.FromHex("#FF0000"), line.StyleAt(10).Foreground);
    }

    [Fact]
    public void Show_mxp_allows_secure_tags_and_triggers_fire()
    {
        var h = new SessionHarness();
        h.AddTrigger("^There is some bread", "seen");
        h.Session.ShowMxp("There is some <send 'buy bread|examine bread' 'buy|examine'>bread</send> here.");
        var line = h.Lines.Single();
        Assert.Equal("There is some bread here.", line.Text);
        Assert.Equal(["buy bread", "examine bread"], MxpLink.Parse(line.StyleAt(14).Link!).Commands);
        Assert.Equal(["seen"], h.Engine.Executed);
    }

    [Fact]
    public void Unterminated_markup_in_local_text_is_kept()
    {
        var h = new SessionHarness();
        h.Session.ShowMxp("go <send>north");
        h.Session.Echo("a <b");
        Assert.Equal(["go north", "a <b"], h.Texts);
        Assert.NotNull(h.Lines[0].StyleAt(3).Link);
    }

    [Fact]
    public void Mxp_can_be_disabled_for_local_text()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { EnableMxp = false });
        h.Session.Echo("<b>x</b>");
        Assert.Equal(["<b>x</b>"], h.Texts);
    }
}
