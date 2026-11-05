using System.Diagnostics;
using System.Globalization;
using System.Text;
using AzMud.Client.Telnet;
using AzMud.Client.Tests.Support;
using AzMud.Core.Model;
using AzMud.ZScript;
using Xunit.Abstractions;
using static AzMud.Client.Tests.Telnet.TelnetProbe;

namespace AzMud.Client.Tests.Performance;

/// <summary>
/// The cost of a received line and of a GMCP message on the script thread, with an Aardwolf-like set of cMUD settings:
/// about a hundred triggers of every common kind (zMUD patterns with <c>%w</c>/<c>%d</c>/<c>*</c>, <c>@var</c> lists,
/// regexes, anchored and not, conditions, priorities, a disabled class), scripts doing <c>#VAR</c>, <c>#ADDKEY</c>,
/// <c>#IF</c>, <c>#SUB</c>, <c>#GAG</c> and <c>%gmcp</c> reads, <c>onGMCP</c> and <c>gmcp.*</c> event handlers, and
/// combat text in ANSI colour interleaved with <c>char.vitals</c>, <c>room.info</c> and <c>comm.channel</c>.
/// </summary>
/// <remarks>The time budgets are generous (many times the measured cost on a laptop, as CI machines are slow and busy)
/// so that only large regressions fail; the allocation budgets, which do not depend on the machine, are tighter. The
/// numbers are written to the test output; set <c>AZMUD_PERF_LINES</c> to run a longer workload and
/// <c>AZMUD_PERF_ROUNDS</c> to repeat it (the fastest round is reported).</remarks>
public class TriggerPipelinePerformanceTests(ITestOutputHelper output)
{
    private static readonly string[] Mobs = ["a goblin warrior", "the cityguard", "a large rat", "Bob the baker", "a fierce dragon"];
    private static readonly string[] Players = ["Rhavage", "Sintuhl", "Aurra", "Odroerir", "Feihu", "Seris"];
    private static readonly string[] Channels = ["Newbie", "Gossip", "Question", "Auction"];
    private static readonly string[] Words =
    [
        "sanctuary", "haste", "giant", "strength", "invisibility", "flying", "shield", "armor", "bless", "frenzy",
        "stoneskin", "barkskin", "detect", "magic", "evil", "good", "hidden", "infravision", "pass", "door",
    ];

    private static int Lines => int.TryParse(Environment.GetEnvironmentVariable("AZMUD_PERF_LINES"), out var n) && n > 0 ? n : 10_000;

    /// <summary>Rounds measured (<c>AZMUD_PERF_ROUNDS</c>, default 1); the fastest one is reported.</summary>
    private static int Rounds => int.TryParse(Environment.GetEnvironmentVariable("AZMUD_PERF_ROUNDS"), out var n) && n > 0 ? n : 1;

    [Fact]
    public async Task Lines_through_a_hundred_triggers_with_gmcp_stay_fast()
    {
        await using var h = await SessionAsync();
        var (engine, _) = Configure(h);
        var data = Workload(Lines, gmcpEvery: 5);
        var warm = Workload(1000, gmcpEvery: 5);

        foreach (var chunk in warm) h.Receive(chunk);
        var (perLineUs, bytesPerLine) = Measure(h, data, Lines);
        output.WriteLine($"lines+gmcp: {perLineUs:F2} µs/line, {bytesPerLine:F0} B/line ({Lines} lines, {Lines / 5} GMCP messages)");

        // The triggers did their work.
        Assert.True(engine.GetVariable("xp").AsInteger() > 0);
        Assert.Equal("160", engine.GetVariable("hp").AsString());
        Assert.NotEqual("", engine.GetVariable("roomname").AsString());
        Assert.True(engine.GetVariable("gmcpcount").AsInteger() > 0);
        Assert.DoesNotContain(h.Texts, t => t.Contains("You feel less tired", StringComparison.Ordinal));
        Assert.Contains(h.Texts, t => t.Contains("<<DEVASTATES>>", StringComparison.Ordinal));
        Assert.Equal(0, engine.GetVariable("disabledhits").AsInteger());
        // Before the trigger processor's optimisations: ~110 µs and 24 KB per line (Release, loaded laptop).
        Assert.True(bytesPerLine < 10_000, $"{bytesPerLine:F0} bytes allocated per line");
        Assert.True(perLineUs < 2_000, $"{perLineUs:F1} µs per line");
    }

    [Fact]
    public async Task Gmcp_messages_with_handlers_stay_fast()
    {
        await using var h = await SessionAsync();
        var (engine, _) = Configure(h);
        var count = Lines;
        var data = new List<byte[]>();
        for (var i = 0; i < count; i++) data.Add(Gmcp("char.vitals", Vitals(i)));
        for (var i = 0; i < 500; i++) h.Receive(Gmcp("char.vitals", Vitals(i)));
        var (perMessageUs, bytesPerMessage) = Measure(h, data, count);
        output.WriteLine($"gmcp char.vitals: {perMessageUs:F2} µs/message, {bytesPerMessage:F0} B/message ({count} messages)");
        Assert.True(engine.GetVariable("gmcpcount").AsInteger() >= count);
        // Before: ~50 µs and 31 KB per message.
        Assert.True(bytesPerMessage < 12_000, $"{bytesPerMessage:F0} bytes allocated per message");
        Assert.True(perMessageUs < 1_000, $"{perMessageUs:F1} µs per message");
    }

    [Fact]
    public async Task Lines_without_triggers_baseline()
    {
        await using var h = await SessionAsync();
        var data = Workload(Lines, gmcpEvery: 0);
        foreach (var chunk in Workload(1000, gmcpEvery: 0)) h.Receive(chunk);
        var (perLineUs, bytesPerLine) = Measure(h, data, Lines);
        output.WriteLine($"no triggers: {perLineUs:F2} µs/line, {bytesPerLine:F0} B/line");
        Assert.True(bytesPerLine < 2_000, $"{bytesPerLine:F0} bytes allocated per line");
        Assert.True(perLineUs < 1_000, $"{perLineUs:F1} µs per line");
    }

    /// <summary>Feeds the data <see cref="Rounds"/> times: the fastest round, and the bytes allocated per unit in it.</summary>
    private static (double Us, double Bytes) Measure(SessionHarness h, List<byte[]> data, int units)
    {
        (double Us, double Bytes) best = (double.MaxValue, 0);
        for (var round = 0; round < Rounds; round++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            foreach (var chunk in data) h.Receive(chunk);
            sw.Stop();
            var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
            var us = sw.Elapsed.TotalMicroseconds / units;
            if (us < best.Us) best = (us, (double)allocated / units);
        }
        return best;
    }

    private static async Task<SessionHarness> SessionAsync()
    {
        var h = new SessionHarness(options: new ClientSessionOptions { PromptTimeout = TimeSpan.Zero });
        await h.ConnectAsync();
        h.Receive(IAC, WILL, TelnetOption.Gmcp);
        h.Run();
        return h;
    }

    /// <summary>The settings: real triggers, filler triggers as packages have them, a disabled class, events.</summary>
    private static (ZScriptEngine Engine, int Triggers) Configure(SessionHarness h)
    {
        var engine = new ZScriptEngine();
        h.Session.RegisterEngine(engine);
        var root = h.Profile.Root;
        var count = 0;

        void Trig(ClassFolder folder, string pattern, string script, TriggerPatternType type = TriggerPatternType.ZMud,
            TriggerFlags flags = TriggerFlags.OnLine, int priority = 0)
        {
            folder.Add(new Trigger { Pattern = pattern, Script = script, PatternType = type, Flags = flags, Priority = priority });
            count++;
        }

        h.Session.ExecuteInput("#VAR enemies {Rhavage|Seris}");
        h.Session.ExecuteInput("#VAR xp 0;#VAR gmcpcount 0;#VAR disabledhits 0;#VAR fillerhits 0");

        var combat = root.Add(new ClassFolder { Name = "Combat" });
        Trig(combat, "^You receive (%d) experience points", "#ADD xp %1");
        Trig(combat, "^(%w) tells you '(*)'", "#VAR lasttell %1;#ADDKEY tells %1 {%2}");
        Trig(combat, "^({@enemies}) has arrived.", "#VAR target %1;#IF (@target = \"Rhavage\") {#ADD seen 1}");
        Trig(combat, @"^\[(\w+)\] (\w+): (.*)$", "#IF (%1 = \"Newbie\") {#ADD newbies 1} {#VAR lastchat %2}", TriggerPatternType.Regex);
        Trig(combat, "^~[(%d)/(%d)hp (%d)/(%d)mn (%d)/(%d)mv", "#VAR hp %1;#VAR maxhp %2;#VAR mn %3;#VAR maxmn %4;#VAR mv %5;#VAR maxmv %6",
            flags: TriggerFlags.OnLine | TriggerFlags.OnPrompt, priority: -10);
        Trig(combat, "*** DEVASTATES ***", "#SUB {<<DEVASTATES>>}");
        Trig(combat, "^You feel less tired", "#GAG");
        Trig(combat, "^(*) is DEAD!!", "#CW red;#ADD kills 1");
        Trig(combat, "hits you. ~[(%d)~]", "#IF (%1 > 20) {#VAR bighit %1}");
        Trig(combat, @"^\[ Exits: (.+) \]$", "#VAR exits {%1}", TriggerPatternType.Regex);
        Trig(combat, "^You are hungry", "#VAR hungry 1");
        Trig(combat, "^(%w) gossips '(*)'", "#VAR lastgossip {%2}");

        // Filler triggers, as large packages have them: most never match a given line.
        var spells = root.Add(new ClassFolder { Name = "Spells" });
        for (var i = 0; i < 40; i++)
        {
            var w = Words[i % Words.Length];
            Trig(spells, $"^Your {w} spell {(i < 20 ? "wears off" : "fades")}", $"#VAR spell{i} 0;#ADD fillerhits 1");
        }
        for (var i = 0; i < 15; i++)
            Trig(spells, $"{Words[i]} (%w) {Words[(i + 3) % Words.Length]}", "#ADD fillerhits 1");
        for (var i = 0; i < 10; i++)
            Trig(spells, $@"^(\w+) casts '{Words[i]}' at (.+)\.$", "#ADD fillerhits 1", TriggerPatternType.Regex);
        for (var i = 0; i < 5; i++)
            Trig(spells, $"*{Words[i + 5]} looks*", "#ADD fillerhits 1");

        var disabled = root.Add(new ClassFolder { Name = "Disabled", Enabled = false });
        for (var i = 0; i < 20; i++) Trig(disabled, $"^{Words[i]}*", "#ADD disabledhits 1");

        var events = root.Add(new ClassFolder { Name = "Events" });
        events.Add(new EventSetting { EventName = "onGMCP", Script = "#ADD gmcpcount 1" });
        events.Add(new EventSetting { EventName = "gmcp.room.info", Script = "#VAR roomname %gmcp.room.info.name;#ADDKEY rooms %gmcp.room.info.num %gmcp.room.info.name" });
        events.Add(new EventSetting { EventName = "gmcp.char.vitals", Script = "#IF (%gmcp.char.vitals.hp < 50) {#VAR low 1}" });
        events.Add(new Trigger
        {
            Pattern = @"^comm\.channel$", PatternType = TriggerPatternType.Regex, TriggerType = TriggerConditionType.Gmcp,
            Script = "#VAR lastchannel %gmcp.comm.channel.chan",
        });
        count++;
        h.Session.NotifySettingsChanged();
        h.Run();
        return (engine, count);
    }

    private static string Vitals(int i) =>
        string.Create(CultureInfo.InvariantCulture, $"{{\"hp\":{100 + i % 60},\"mana\":{150 - i % 30},\"moves\":500}}");

    private static byte[] Gmcp(string package, string json) => Bytes(IAC, SB, TelnetOption.Gmcp, package + " " + json, IAC, SE);

    /// <summary>Aardwolf-like text in chunks of a few lines, with GMCP between them.</summary>
    private static List<byte[]> Workload(int lines, int gmcpEvery)
    {
        var random = new Random(42);
        var chunks = new List<byte[]>();
        var sb = new StringBuilder();
        var room = 0;
        for (var i = 0; i < lines; i++)
        {
            var mob = Mobs[random.Next(Mobs.Length)];
            var player = Players[random.Next(Players.Length)];
            var line = random.Next(16) switch
            {
                0 => $"\e[1;31mYour slash *** DEVASTATES *** {mob}! [{random.Next(100)}]\e[0m",
                1 => $"\e[0;33m{Capital(mob)}'s pierce hits you. [{random.Next(40)}]\e[0m",
                2 => $"\e[1;35m[{Channels[random.Next(Channels.Length)]}] {player}: anyone selling a portal?\e[0m",
                3 => $"You receive {random.Next(300)} experience points.",
                4 => $"\e[1;32m{player} tells you 'meet me at the recall'\e[0m",
                5 => $"{player} has arrived.",
                6 => "[160/160hp 150/150mn 500/500mv 0qt 1000tnl] >",
                7 => "You feel less tired.",
                8 => $"\e[1;36m[ Exits: north east south ]\e[0m",
                9 => $"{Capital(mob)} is DEAD!!",
                10 => "\e[0;37mThe narrow street winds between tall stone houses, their shutters closed against the wind.\e[0m",
                11 => $"\e[1;33m{player} gossips 'who wants to group for the {Words[random.Next(Words.Length)]} quest?'\e[0m",
                12 => $"\e[0;32mYou parry {mob}'s attack.\e[0m",
                13 => $"\e[1;31m{Capital(mob)} misses you.\e[0m [{random.Next(9)}]",
                14 => "",
                _ => $"\e[0;36m{Capital(mob)} is here, looking for trouble.\e[0m",
            };
            sb.Append(line).Append("\r\n");
            if (i % 4 == 3)
            {
                var chunk = new List<byte>(Encoding.Latin1.GetBytes(sb.ToString()));
                sb.Clear();
                if (gmcpEvery > 0 && i % gmcpEvery < 4)
                {
                    chunk.AddRange(Gmcp("char.vitals", Vitals(i)));
                    if (i % 50 == 3)
                    {
                        room++;
                        chunk.AddRange(Gmcp("room.info", $"{{\"num\":{room % 40},\"name\":\"The Grand City of Aylor {room % 40}\",\"zone\":\"aylor\",\"terrain\":\"city\",\"details\":\"\",\"exits\":{{\"n\":{room + 1},\"s\":{room - 1}}},\"coord\":{{\"id\":0,\"x\":{room % 7},\"y\":{room % 5},\"cont\":0}}}}"));
                    }
                    if (i % 30 == 7)
                        chunk.AddRange(Gmcp("comm.channel", $"{{\"chan\":\"gossip\",\"msg\":\"\\u001b[1;33m{player} gossips 'hi'\",\"player\":\"{player}\"}}"));
                }
                chunks.Add(chunk.ToArray());
            }
        }
        if (sb.Length > 0) chunks.Add(Encoding.Latin1.GetBytes(sb.ToString()));
        return chunks;
    }

    private static string Capital(string s) => char.ToUpperInvariant(s[0]) + s[1..];
}
