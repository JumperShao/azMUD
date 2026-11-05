using AzMud.Client.Gmcp;
using AzMud.Client.Mxp;
using AzMud.Client.Telnet;
using AzMud.Client.Tests.Support;
using AzMud.Client.Triggers;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using static AzMud.Client.Tests.Telnet.TelnetProbe;

namespace AzMud.Client.Tests.Session;

/// <summary>GMCP in a real session: the handshake, the merged data, cMUD's trigger phases and variables, the standard packages.</summary>
public class GmcpSessionTests
{
    private static byte[] B(params object[] parts) => Telnet.TelnetProbe.Bytes(parts);

    private static byte[] Gmcp(string message) => B(IAC, SB, TelnetOption.Gmcp, message, IAC, SE);

    private static async Task<SessionHarness> ConnectedWithGmcpAsync(Profile? profile = null)
    {
        var h = new SessionHarness(profile);
        await h.ConnectAsync();
        h.Receive(IAC, WILL, TelnetOption.Gmcp);
        await h.WaitForSentAsync("Core.Supports.Set");
        return h;
    }

    private static Trigger GmcpTrigger(SessionHarness h, string pattern, string script, TriggerFlags flags = TriggerFlags.OnLine)
    {
        var t = h.Profile.Root.Add(new Trigger
        {
            Pattern = pattern, Script = script, Flags = flags, TriggerType = TriggerConditionType.Gmcp,
            PatternType = TriggerPatternType.Regex,
        });
        h.Session.NotifySettingsChanged(t);
        return t;
    }

    [Fact]
    public async Task Handshake_sends_core_hello_then_the_profiles_modules()
    {
        var profile = new Profile { Name = "T", Host = "h", Port = 1 };
        new GmcpSettings { AddModules = ["IRE.Composer 1", "Char.Skills 2"], RemoveModules = ["Group"] }.Save(profile.Options);
        var h = await ConnectedWithGmcpAsync(profile);

        Assert.Contains($"Core.Hello {{\"client\":\"azMUD\",\"version\":\"{TelnetSessionOptions.DefaultClientVersion}\"}}", h.Sent);
        await h.WaitForSentAsync("\"IRE.Composer 1\"]");
        var set = h.Sent[h.Sent.IndexOf("Core.Supports.Set", StringComparison.Ordinal)..];
        Assert.Contains("\"Char.Skills 2\"", set);
        Assert.DoesNotContain("Group", set);
        Assert.Contains("IRE.Composer 1", h.Session.GmcpSupports);
        Assert.True(h.Session.IsGmcpActive);
    }

    [Fact]
    public async Task A_profile_can_refuse_gmcp()
    {
        var profile = new Profile { Name = "T", Host = "h", Port = 1 };
        new GmcpSettings { Enabled = false }.Save(profile.Options);
        var h = new SessionHarness(profile);
        await h.ConnectAsync();
        h.Receive(IAC, WILL, TelnetOption.Gmcp);
        await h.WaitForSentAsync("\xFF\xFE\xC9"); // IAC DONT GMCP
        Assert.DoesNotContain("Core.Hello", h.Sent);
        Assert.True(h.Session.Options.Telnet.EnableGmcp); // the shared options are untouched
    }

    [Fact]
    public async Task A_prompt_trigger_on_core_hello_replaces_the_handshake_as_in_cmud()
    {
        var h = new SessionHarness();
        GmcpTrigger(h, "^core\\.hello$", "custom", TriggerFlags.OnPrompt);
        h.Engine.On("custom", _ => h.Session.SendGmcp("core.hello", "{\"client\":\"Mine\",\"version\":\"1\"}"));
        await h.ConnectAsync();
        h.Receive(IAC, WILL, TelnetOption.Gmcp);
        await h.WaitForSentAsync("{\"client\":\"Mine\"");
        Assert.DoesNotContain("azMUD", h.Sent);
        Assert.DoesNotContain("Core.Supports.Set", h.Sent);
        Assert.Empty(h.Session.GmcpSupports);
    }

    [Fact]
    public async Task A_newline_trigger_on_core_hello_runs_after_the_handshake()
    {
        var h = new SessionHarness();
        GmcpTrigger(h, "core.hello", "after"); // e.g. a MUD-specific request such as Aardwolf's "request room"
        h.Engine.On("after", _ => h.Session.SendGmcp("request room"));
        await h.ConnectAsync();
        h.Receive(IAC, WILL, TelnetOption.Gmcp);
        await h.WaitForSentAsync("request room");
        Assert.True(h.Sent.IndexOf("Core.Supports.Set", StringComparison.Ordinal) < h.Sent.IndexOf("request room", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Data_is_merged_case_insensitively_and_cleared_on_reconnect()
    {
        var h = await ConnectedWithGmcpAsync();
        h.Receive(Gmcp("char.vitals {\"hp\":100,\"mana\":50}"));
        h.Receive(Gmcp("Char.Vitals {\"hp\":90}"));
        Assert.Equal("{\"hp\":90,\"mana\":50}", h.Session.GmcpData["CHAR.VITALS"]);
        Assert.Equal(["char.vitals"], h.Session.GmcpData.Keys);
        Assert.Equal(50, h.Session.Gmcp.GetNumber("Char.Vitals.mana"));

        await h.Session.DisconnectAsync();
        h.Run();
        h.NewTransport();
        await h.ConnectAsync();
        Assert.Empty(h.Session.GmcpData);
    }

    [Fact]
    public async Task Prompt_triggers_fire_before_the_client_and_newline_triggers_after()
    {
        var h = await ConnectedWithGmcpAsync();
        var order = new List<string>();
        GmcpTrigger(h, "^room\\.info$", "before", TriggerFlags.OnPrompt);
        GmcpTrigger(h, "^room\\.info$", "after");
        h.Profile.Root.Add(new EventSetting { EventName = "gmcp.Room.Info", Script = "event" });
        h.Session.NotifySettingsChanged();
        h.Engine.On("before", _ => order.Add("before"));
        h.Engine.On("after", _ => order.Add("after"));
        h.Engine.On("event", _ => order.Add("event"));
        h.Session.GmcpReceived += (_, _) => order.Add("mapper");

        h.Receive(Gmcp("Room.Info {\"num\":1}"));
        Assert.Equal(["before", "mapper", "event", "after"], order);
    }

    [Fact]
    public async Task Gmcp_triggers_get_cmuds_variables()
    {
        var h = await ConnectedWithGmcpAsync();
        GmcpTrigger(h, "^Char\\.Items", "items");
        h.Receive(Gmcp("Char.Items.List {\"location\":\"inv\",\"items\":[]}"));
        h.Receive(Gmcp("Char.Items.List {\"items\":[{\"id\":\"1\"}]}"));

        var ctx = h.Engine.Executions.Last(e => e.Code == "items").Context;
        Assert.Equal("{\"items\":[{\"id\":\"1\"}]}", ctx.Args[0]); // %0: the raw payload
        var info = Assert.IsAssignableFrom<IReadOnlyDictionary<string, string>>(ctx.Locals["%gmcp"]);
        Assert.Equal("Char", info["module"]);
        Assert.Equal("Items", info["package"]);
        Assert.Equal("List", info["message"]);
        Assert.Equal("{\"location\":\"inv\",\"items\":[{\"id\":\"1\"}]}", info["data"]); // after the merge
        Assert.Equal("{\"location\":\"inv\",\"items\":[]}", info["olddata"]);
    }

    [Fact]
    public async Task Supports_can_be_changed_at_runtime_and_bare_names_become_arrays()
    {
        var h = await ConnectedWithGmcpAsync();
        h.Session.SendGmcp("Core.Supports.Add", "\"IRE.Rift 1\""); // #SENDGMCP Core.Supports.Add {IRE.Rift 1}
        await h.WaitForSentAsync("Core.Supports.Add [\"IRE.Rift 1\"]");
        h.Session.SendGmcp("Core.Supports.Add", "External.Discord 1"); // a Lua string, as written
        await h.WaitForSentAsync("Core.Supports.Add [\"External.Discord 1\"]");
        h.Session.RemoveGmcpSupports("Group 1");
        await h.WaitForSentAsync("Core.Supports.Remove [\"Group\"]");
        h.Session.AddGmcpSupports("char.login");
        await h.WaitForSentAsync("Core.Supports.Add [\"char.login 1\"]");

        Assert.Contains("IRE.Rift 1", h.Session.GmcpSupports);
        Assert.Contains("External.Discord 1", h.Session.GmcpSupports);
        Assert.Contains("char.login 1", h.Session.GmcpSupports);
        Assert.DoesNotContain(h.Session.GmcpSupports, m => m.StartsWith("Group", StringComparison.Ordinal));

        h.Session.SendGmcp("Core.Supports.Set", "[\"Room 1\"]");
        await h.WaitForSentAsync("Core.Supports.Set [\"Room 1\"]");
        Assert.Equal(["Room 1"], h.Session.GmcpSupports);
    }

    [Fact]
    public async Task Core_ping_measures_the_round_trip_and_reports_it_in_the_next_ping()
    {
        var profile = new Profile { Name = "T", Host = "h", Port = 1 };
        new GmcpSettings { PingSeconds = 30 }.Save(profile.Options);
        var h = await ConnectedWithGmcpAsync(profile);
        Assert.DoesNotContain("Core.Ping", h.Sent);

        h.Advance(TimeSpan.FromSeconds(30));
        await h.WaitForSentAsync("Core.Ping\xFF\xF0"); // the first ping has no body
        h.Time.Advance(TimeSpan.FromMilliseconds(120));
        h.Receive(Gmcp("Core.Ping"));
        Assert.Equal(120, h.Session.GmcpPingMs);

        h.Advance(TimeSpan.FromSeconds(30));
        await h.WaitForSentAsync("Core.Ping 120");
    }

    [Fact]
    public async Task A_ping_from_the_server_is_not_answered()
    {
        var h = await ConnectedWithGmcpAsync();
        var before = h.Sent.Length;
        h.Receive(Gmcp("Core.Ping"));
        h.Run();
        Assert.DoesNotContain("Core.Ping", h.Sent[before..]); // replying could loop with a server that answers pings
        Assert.Null(h.Session.GmcpPingMs);
    }

    [Fact]
    public async Task Core_goodbye_is_shown_to_the_user()
    {
        var h = await ConnectedWithGmcpAsync();
        h.Receive(Gmcp("Core.Goodbye \"Goodbye, adventurer\""));
        Assert.Equal("Goodbye, adventurer", h.Texts[^1]);
        Assert.True(h.Lines[^1].IsLocal);
    }

    [Fact]
    public async Task Client_media_plays_through_the_sound_system()
    {
        var h = await ConnectedWithGmcpAsync();
        var media = new List<MediaRequest>();
        h.Session.MediaRequested += (_, r) => media.Add(r);
        h.Receive(Gmcp("Client.Media.Default {\"url\":\"https://example.com/media/\"}"));
        h.Receive(Gmcp("Client.Media.Play {\"name\":\"rain.mp3\",\"type\":\"music\",\"volume\":30}"));
        h.Receive(Gmcp("Client.Media.Stop {}"));
        Assert.Equal(new MediaRequest(MediaKind.Music, "rain.mp3", 30, 1, 50, true, null, "https://example.com/media/"), media[0]);
        Assert.Equal(3, media.Count);
        Assert.True(media[1].IsStop && media[2].IsStop);
        Assert.Equal("{\"name\":\"rain.mp3\",\"type\":\"music\",\"volume\":30}", h.Session.GmcpData["Client.Media.Play"]);
    }

    [Fact]
    public async Task Client_media_can_be_switched_off()
    {
        var profile = new Profile { Name = "T", Host = "h", Port = 1 };
        new GmcpSettings { Media = false }.Save(profile.Options);
        var h = await ConnectedWithGmcpAsync(profile);
        var media = new List<MediaRequest>();
        h.Session.MediaRequested += (_, r) => media.Add(r);
        h.Receive(Gmcp("Client.Media.Play {\"name\":\"rain.mp3\"}"));
        Assert.Empty(media);
    }

    [Fact]
    public async Task Channel_text_goes_to_a_window_only_when_the_profile_asks()
    {
        var h = await ConnectedWithGmcpAsync();
        var windows = new List<(string Window, string Text)>();
        h.Session.WindowLineAdded += (_, e) => windows.Add((e.Window, e.Line.Text));
        const string tell = "Comm.Channel.Text {\"channel\":\"tell Jeremy\",\"talker\":\"Olad\",\"text\":\"\\u001b[0;1;33mYou tell Jeremy, \\\"Hi.\\\"\\u001b[0;37m\"}";
        h.Receive(Gmcp(tell));
        Assert.Empty(windows); // off by default

        new GmcpSettings { ChannelWindow = "Comm {channel}" }.Save(h.Profile.Options);
        h.Session.ReloadGmcpSettings();
        h.Receive(Gmcp(tell));
        var (window, text) = Assert.Single(windows);
        Assert.Equal("Comm tell Jeremy", window);
        Assert.Equal("You tell Jeremy, \"Hi.\"", text);
    }

    [Fact]
    public async Task Vitals_and_bound_gauges_update_when_opted_in()
    {
        var profile = new Profile { Name = "T", Host = "h", Port = 1 };
        var h = await ConnectedWithGmcpAsync(profile);
        var ui = new GaugeUi();
        h.Session.Ui = ui;
        h.Receive(Gmcp("Char.Vitals {\"hp\":\"350\",\"maxhp\":\"400\"}"));
        Assert.Empty(ui.Gauges); // off by default

        new GmcpSettings
        {
            VitalsGauges = true,
            Gauges = [new GmcpGaugeBinding("Moves", "char.vitals.moves", "char.maxstats.maxmoves")],
        }.Save(h.Profile.Options);
        h.Session.ReloadGmcpSettings();
        h.Receive(Gmcp("Char.Vitals {\"hp\":\"300\",\"mp\":\"10\",\"maxmp\":\"20\",\"moves\":5}"));
        Assert.Equal((300, 400), ui.Gauges["gmcp:Char.Vitals.hp"]);
        Assert.Equal((10, 20), ui.Gauges["gmcp:Char.Vitals.mp"]);
        Assert.False(ui.Gauges.ContainsKey("gmcp:Moves")); // no maximum known yet: max 0
        h.Receive(Gmcp("char.maxstats {\"maxmoves\":50}"));
        Assert.Equal((5, 50), ui.Gauges["gmcp:Moves"]);
    }

    private sealed class GaugeUi : IClientUi
    {
        public Dictionary<string, (double Value, double Max)> Gauges { get; } = new();

        public void UpdateGauge(string id, string caption, double value, double max, string? color)
        {
            if (max > 0) Gauges[id] = (value, max);
        }
    }
}
