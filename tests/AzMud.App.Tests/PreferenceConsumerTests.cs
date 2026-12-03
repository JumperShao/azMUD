using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Client.Telnet;
using AzMud.Core.Text;
using Avalonia.Headless.XUnit;
using Avalonia.Media;

namespace AzMud.App.Tests;

/// <summary>
/// Each group of implemented preferences takes effect: a real client session (with the script engines) reads its
/// values from the registry when it opens, and applies a change at once (or, for telnet negotiation, on the next
/// connection).
/// </summary>
public class PreferenceConsumerTests
{
    private static List<StyledLine> Styled(SessionViewModel tab)
    {
        var lines = new List<StyledLine>();
        for (var i = tab.Output.FirstIndex; i < tab.Output.EndIndex; i++) lines.Add(tab.Output[i]);
        return lines;
    }

    private static async Task<StyledLine> Receive(TransportHarness h, SessionViewModel s, string text, string plain)
    {
        h.ServerSend(s, text + "\r\n");
        await Ui.WaitUntil(() => Styled(s).Any(l => l.Text == plain), what: plain);
        return Styled(s).Last(l => l.Text == plain);
    }

    [AvaloniaFact]
    public async Task Output_ScrollbackFontsWrapAndSchemeColours()
    {
        await using var h = TransportHarness.Create();
        var p = h.ViewModel.Prefs;
        var s = await h.ConnectAsync("Out");
        var other = await h.ConnectAsync("Other");
        var profile = s.Session!.Profile;

        p.Set("MemMain", profile, "3000");
        Assert.Equal(3000, s.Output.Capacity);
        Assert.Equal(20_000, other.Output.Capacity);
        s.Input.Submit("#WIN chat {hello}");
        Ui.Drain();
        Assert.Equal(5000, s.FindNamedWindow("chat")!.Output.Capacity);
        p.Set("MemChild", null, "1200");
        Assert.Equal(1200, s.FindNamedWindow("chat")!.Output.Capacity);

        p.Set("OutputFontName", profile, "Monaco");
        p.Set("OutputFontSize", profile, "17");
        Assert.Equal("Monaco", s.OutputFont.Name);
        Assert.Equal(17, s.OutputFontSize);
        Assert.NotEqual("Monaco", other.OutputFont.Name);
        p.Set("OutputFontSize", null, "15"); // the app-wide size: the session keeps its own
        Assert.Equal(17, s.OutputFontSize);
        Assert.Equal(15, other.OutputFontSize);
        Assert.Equal(15, h.ViewModel.Display.OutputFontSize);

        p.Set("WordWrap", profile, "0");
        Assert.False(s.WordWrap);
        p.Set("WordWrap", profile, "1");
        p.Set("AutoWrap", null, "0");
        p.Set("WrapCol", null, "72");
        Assert.Equal(72, s.WrapColumn);
        Assert.Equal(72, h.ViewModel.Display.WrapColumn);
        s.Input.Submit("#WRAP 90"); // a script's #WRAP holds for the session...
        Ui.Drain();
        Assert.Equal(90, s.WrapColumn);
        p.Set("WrapCol", profile, "64"); // ...until the preference changes
        Assert.Equal(64, s.WrapColumn);

        p.Set("DefColor", profile, "#00FF00");
        p.Set("DefBackColor", null, "#101820");
        Assert.Equal(Color.Parse("#00FF00"), ((ISolidColorBrush)s.OutputForeground!).Color);
        Assert.Equal(Color.Parse("#101820"), ((ISolidColorBrush)s.OutputBackground!).Color);
        p.Set("DefColor", profile, ""); // empty: the theme's
        Assert.Null(s.OutputForeground);
        p.Set("MessageColor", profile, "#AA00AA");
        Assert.Equal(RgbColor.FromHex("#AA00AA"), s.LocalStyle.Foreground);
        p.Set("CommandColor", profile, "#00FFFF");
        p.Set("CommandStyle", profile, "italic");
        var echo = s.Client!.Client.Options.LocalEchoStyle;
        Assert.Equal(RgbColor.FromHex("#00FFFF"), echo.Foreground);
        Assert.Equal(TextAttributes.Italic, echo.Attributes);
        s.Input.Submit("look");
        await h.WaitSent(s, "look");
        await Ui.WaitUntil(() => Styled(s).Any(l => l.Text.EndsWith("look", StringComparison.Ordinal)), what: "the echo");
        Assert.Equal(RgbColor.FromHex("#00FFFF"), Styled(s).Last(l => l.Text.EndsWith("look", StringComparison.Ordinal)).Runs[^1].Style.Foreground);
    }

    [AvaloniaFact]
    public async Task Colours_ThePaletteBoldAndLockedBackground_ColourNewText()
    {
        await using var h = TransportHarness.Create();
        var p = h.ViewModel.Prefs;
        var s = await h.ConnectAsync("Colours");
        var profile = s.Session!.Profile;

        var before = await Receive(h, s, "\x1b[31mred\x1b[0m", "red");
        Assert.Equal(RgbColor.FromHex("#800000"), before.Runs[0].Style.Foreground);

        // ForeCol4 is cMUD's colour 4 (red), ANSI 31; BackCol1 is blue, ANSI 44.
        p.Set("ForeCol4", profile, "#FF00FF");
        p.Set("BackCol1", null, "#112233");
        var red = await Receive(h, s, "\x1b[31;44mpink\x1b[0m", "pink");
        Assert.Equal(RgbColor.FromHex("#FF00FF"), red.Runs[0].Style.Foreground);
        Assert.Equal(RgbColor.FromHex("#112233"), red.Runs[0].Style.Background);
        Assert.Equal(RgbColor.FromHex("#FF00FF"), s.Client!.Client.Triggers.Encoder.Palette[1]); // colour triggers follow

        // Bold is the bright colour by default (ForeCol12); "bold font only" keeps the colour.
        p.Set("ForeCol12", profile, "#FFA0A0");
        Assert.Equal(RgbColor.FromHex("#FFA0A0"), (await Receive(h, s, "\x1b[1;31mbright\x1b[0m", "bright")).Runs[0].Style.Foreground);
        p.Set("ANSIBold", profile, "bold");
        var bold = await Receive(h, s, "\x1b[1;31mbold\x1b[0m", "bold");
        Assert.Equal(RgbColor.FromHex("#FF00FF"), bold.Runs[0].Style.Foreground);
        Assert.True(bold.Runs[0].Style.Has(TextAttributes.Bold));

        p.Set("LockBack", profile, "1");
        Assert.True((await Receive(h, s, "\x1b[44mlocked\x1b[0m", "locked")).Runs[0].Style.Background.IsDefault);
    }

    [AvaloniaFact]
    public async Task CommandLine_HistoryAutoClearAndCompletion()
    {
        await using var h = TransportHarness.Create();
        var p = h.ViewModel.Prefs;
        var s = await h.ConnectAsync("Keys");
        var engine = s.Client!.Scripting!.ZScript;

        p.Set("HistoryNum", null, "33");
        Assert.Equal(33, s.Input.History.Capacity);
        Assert.Equal(33, engine.History.Capacity);

        // cMUD's default: the command stays, selected.
        Assert.Equal(new AzMud.App.Input.SubmitResult("north", true), s.Input.Submit("north"));
        p.Set("AutoClear", null, "1"); // cleared after sending
        Assert.Equal("", s.Input.Submit("south").Text);
        Assert.False(h.ViewModel.Preferences.KeepInputSelected);

        s.Input.Words.AddText("Zugg arrives from the north.");
        Assert.Equal("Zugg ", s.Input.Complete("Zu ", 2, outputOnly: false)?.Text);
        p.Set("TabOutputWords", s.Session!.Profile, "0");
        s.Input.TextEdited();
        Assert.Null(s.Input.Complete("Zu", 2, outputOnly: false)); // only the tab words now
        Assert.Equal("Zugg", s.Input.Complete("Zu", 2, outputOnly: true)?.Text); // Shift+Tab still completes from the output
        p.Set("ForceLower", null, "1");
        s.Input.TextEdited();
        Assert.Equal("zugg", s.Input.Complete("zu", 2, outputOnly: true)?.Text);

        p.Set("KeypadNav", null, "0");
        Assert.False(h.ViewModel.Preferences.KeypadNavigation); // what the macro handler reads
    }

    [AvaloniaFact]
    public async Task CmudCompatibility_PageSwitchesTurnOnCmudsBugs()
    {
        await using var h = TransportHarness.Create();
        var p = h.ViewModel.Prefs;
        var s = await h.ConnectAsync("Compat");
        var profile = s.Session!.Profile;
        Assert.Equal(AzMud.ZScript.ZScriptEngine.CmudBugs.All.Order(), AzMud.App.Preferences.PreferenceCatalog.Default.Definitions
            .Where(d => d.Category == "Scripting" && d.Page == "cMUD Compatibility").Select(d => d.Id).Order());

        s.Input.Submit("#IF (4294967296) {#VAR r yes} {#VAR r no}");
        Ui.Drain();
        Assert.Equal("yes", profile.FindVariable("r")!.Value); // off by default: any number that is not 0 is true
        p.Set(AzMud.ZScript.ZScriptEngine.CmudBugs.Truth32, profile, "1");
        s.Input.Submit("#IF (4294967296) {#VAR r yes} {#VAR r no}");
        Ui.Drain();
        Assert.Equal("no", profile.FindVariable("r")!.Value); // cMUD 3.34 tests the low 32 bits
    }

    [AvaloniaFact]
    public async Task Scripting_CompatibilityHintsSpecialCharactersAndTickTimer()
    {
        await using var h = TransportHarness.Create();
        var p = h.ViewModel.Prefs;
        var s = await h.ConnectAsync("Script");
        var profile = s.Session!.Profile;
        var engine = s.Client!.Scripting!.ZScript;

        // cMUD 3.34: a single & is AND in a condition (zMUD's operator) but text elsewhere.
        s.Input.Submit("#IF (1 & 0) {#VAR r yes} {#VAR r no};t = 1 & 0");
        Ui.Drain();
        Assert.Equal("no", profile.FindVariable("r")!.Value);
        Assert.Equal("1 & 0", profile.FindVariable("t")!.Value);
        p.Set("zMUDCompat", profile, "1");
        s.Input.Submit("#IF (1 & 0) {#VAR r yes} {#VAR r no}");
        Ui.Drain();
        Assert.Equal("no", profile.FindVariable("r")!.Value); // zMUD's & is AND

        Assert.True(engine.SmartCommandLine); // cMUD's Smart command line, on by default, per session
        p.Set("SmartCom", profile, "0");
        Assert.False(engine.SmartCommandLine);
        p.Set("SmartCom", profile, null);
        Assert.True(engine.SmartCommandLine);

        p.Set("iComChar", profile, "/");
        Assert.Equal('/', profile.Syntax.CommandChar);
        s.Input.Submit("/VAR slash 1");
        Ui.Drain();
        Assert.Equal("1", profile.FindVariable("slash")!.Value);
        p.Set("iComChar", profile, null);
        Assert.Equal('#', profile.Syntax.CommandChar);

        p.Set("iHistChar", profile, "$");
        Assert.Equal('$', engine.HistoryChar);
        p.Set("EchoCom", profile, "0");
        Assert.False(s.Client.Client.Options.LocalEcho);

        p.Set("TickTime", profile, "42");
        p.Set("TickCommand", profile, "stand");
        var ticks = typeof(AzMud.ZScript.ZScriptEngine).GetProperty("Ticks", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(engine)!;
        Assert.Equal(TimeSpan.FromSeconds(42), ticks.GetType().GetProperty("Interval")!.GetValue(ticks));
        Assert.Equal("stand", ticks.GetType().GetProperty("WarningCommand")!.GetValue(ticks));
    }

    [AvaloniaFact]
    public async Task Telnet_TheOptionsNegotiatedOnTheNextConnection()
    {
        await using var h = TransportHarness.Create();
        var p = h.ViewModel.Prefs;
        p.Set("DoGMCP", null, "0");
        var s = await h.ConnectAsync("Telnet", profile =>
        {
            profile.Options["pref.DoNAWS"] = "0";
            profile.Options["pref.TermType"] = "ANSI";
        });
        var telnet = s.Client!.Client.Options.Telnet;
        Assert.False(telnet.EnableNaws);
        Assert.False(telnet.EnableGmcp);
        Assert.Equal("ANSI", telnet.TerminalType);
        h.ServerSend(s, [TelnetCommand.IAC, TelnetCommand.DO, TelnetOption.Naws, TelnetCommand.IAC, TelnetCommand.WILL, TelnetOption.Gmcp]);
        await h.WaitSent(s, "\xFF\xFC\x1F"); // WONT NAWS
        await h.WaitSent(s, "\xFF\xFE\xC9"); // DONT GMCP

        p.Set("DoMXP", s.Session!.Profile, "0");
        Assert.False(s.Client.Client.Options.EnableMxp);
        Assert.False(telnet.EnableMxp);
        p.Set("BypassPkuxkxMxpImage", s.Session.Profile, "1");
        Assert.True(s.Client.Client.Options.BypassPkuxkxMxpImage);
        p.Set("DoMCP", null, "0");
        Assert.False(s.Client.Client.Options.EnableMcp);
        Assert.True(s.Client.Client.Options.EnablePueblo && s.Client.Client.Options.DetectPueblo && s.Client.Client.Options.PuebloPopups);
        p.Set("DoPueblo", null, "0");
        p.Set("PuebloDetect", null, "0");
        p.Set("PuebloPopup", s.Session!.Profile, "0");
        Assert.False(s.Client.Client.Options.EnablePueblo);
        Assert.False(s.Client.Client.Options.DetectPueblo);
        Assert.False(s.Client.Client.Options.PuebloPopups);
        p.Set("PromptTimeout", null, "600");
        Assert.Equal(TimeSpan.FromMilliseconds(600), s.Client.Client.Options.PromptTimeout);
        Assert.False(telnet.StripGaPromptMarker); // default
        p.Set("HidePromptMarker", null, "1");
        Assert.True(telnet.StripGaPromptMarker);
        Assert.Equal("", s.Client.Client.Options.CommandEchoFormat); // default
        p.Set("CommandEchoFormat", null, "<red>%command</>");
        Assert.Equal("<red>%command</>", s.Client.Client.Options.CommandEchoFormat);
        Assert.NotNull(s.Client.Client.Options.CommandEchoTimeFormatter); // uses the TimeFormat preference
        Assert.NotNull(s.Client.Client.Options.CommandEchoVariableResolver); // resolves %predefined / @user variables
    }

    [AvaloniaFact]
    public async Task Gmcp_SettingsAreReadAgainWhenTheyChange()
    {
        await using var h = TransportHarness.Create();
        var p = h.ViewModel.Prefs;
        var s = await h.ConnectAsync("Gmcp");
        var client = s.Client!.Client;
        Assert.True(client.GmcpSettings.Merge);
        p.Set("GmcpMerge", s.Session!.Profile, "0");
        Assert.False(client.GmcpSettings.Merge);
        Assert.Equal("0", s.Session.Profile.Options["azmud.gmcp.merge"]); // the key the client and the docs use
        p.Set("GmcpVitalsGauges", s.Session.Profile, "1");
        Assert.True(client.GmcpSettings.VitalsGauges);
    }

    [AvaloniaFact]
    public async Task Sounds_MspInlineEchoMuteBeepAndConnectSounds()
    {
        await using var h = TransportHarness.Create();
        var p = h.ViewModel.Prefs;
        var extra = h.Dir.File("extra-sounds");
        Directory.CreateDirectory(extra);
        File.WriteAllBytes(Path.Combine(extra, "hello.wav"), [1]);
        File.WriteAllBytes(Path.Combine(extra, "beep.wav"), [1]);
        p.Set("SoundDir", null, extra);
        p.Set("ConnectSound", null, "hello.wav");
        var s = await h.ConnectAsync("Sounds");
        await Ui.WaitUntil(() => h.Sound.Played.Any(x => x.Path.EndsWith("hello.wav", StringComparison.Ordinal)), what: "the connect sound");
        foreach (var x in h.Sound.Played) x.Finish();
        var sounds = new AzMud.App.Services.SessionPaths(s.ProfileDirectory).Sounds;
        Directory.CreateDirectory(sounds);
        File.WriteAllBytes(Path.Combine(sounds, "hit.wav"), [1]);

        // Inline MSP off: a trigger inside a line (chat) is text.
        p.Set("InlineMSP", s.Session!.Profile, "0");
        await Receive(h, s, "Bob says: !!SOUND(hit)", "Bob says: !!SOUND(hit)");
        Assert.DoesNotContain(h.Sound.Played, x => x.Path.EndsWith("hit.wav", StringComparison.Ordinal));
        // On its own line it plays; EchoMSP leaves it visible.
        p.Set("EchoMSP", null, "1");
        await Receive(h, s, "!!SOUND(hit)", "!!SOUND(hit)");
        await Ui.WaitUntil(() => h.Sound.Played.Any(x => x.Path.EndsWith("hit.wav", StringComparison.Ordinal)), what: "the MSP sound");

        // #BEEP plays the beep sound (found in the extra folder); sounds off mutes the session.
        p.Set("BeepSound", null, "beep.wav");
        s.Input.Submit("#BEEP");
        await Ui.WaitUntil(() => h.Sound.Played.Any(x => x.Path.EndsWith("beep.wav", StringComparison.Ordinal)), what: "the beep sound");
        p.Set("Sound", s.Session.Profile, "0");
        Assert.True(s.Sound!.Muted);
        Assert.False(s.SoundsOn);
        s.ToggleSoundsCommand.Execute(null); // View › Sounds sets the session's value
        Assert.Equal("1", s.Session.Profile.Options["azmud.sounds"]);
        Assert.False(s.Sound.Muted);
        p.Set("DownloadSound", null, "0");
        Assert.False(s.Sound.AllowDownloads);
    }

    [AvaloniaFact]
    public async Task Logging_FormatTimestampsCommandsAndScrollback()
    {
        await using var h = TransportHarness.Create();
        var p = h.ViewModel.Prefs;
        var s = await h.ConnectAsync("Logs");
        await Receive(h, s, "\x1b[32mbefore the log\x1b[0m", "before the log");
        p.Set("LogANSI", null, "1");
        p.Set("LogTimestamps", null, "1");
        p.Set("SaveScrollback", null, "1");
        p.Set("LogCommands", s.Session!.Profile, "0");
        var path = h.Dir.File("session.log");
        Assert.True(s.StartLog(path));
        s.Input.Submit("secretcommand");
        await h.WaitSent(s, "secretcommand");
        await Receive(h, s, "\x1b[31mafter\x1b[0m", "after");
        s.StopLog();
        var log = File.ReadAllText(path);
        Assert.Contains("before the log", log); // the scrollback, written when the log opened
        Assert.True(log.Contains("\x1b[31mafter", StringComparison.Ordinal), "ANSI colours in a .log"); // ordinal: ICU ignores control characters
        Assert.Matches(@"\[\d\d:\d\d:\d\d\] ", log);
        Assert.False(log.Contains("secretcommand", StringComparison.Ordinal), log);

        p.Set("LogCommands", s.Session.Profile, "1");
        p.Set("LogANSI", null, "0");
        var plain = h.Dir.File("plain.txt");
        Assert.True(s.StartLog(plain));
        s.Input.Submit("visiblecommand");
        await h.WaitSent(s, "visiblecommand");
        await Receive(h, s, "\x1b[31mred\x1b[0m", "red");
        s.StopLog();
        var text = File.ReadAllText(plain);
        Assert.Contains("visiblecommand", text);
        Assert.False(text.Contains('\x1b'), "no ANSI codes in a plain log");
    }

    [AvaloniaFact]
    public async Task Mapper_SettingsFollowThePreferences_AndPref()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Map");
        var mapper = s.SessionMapper!;
        s.Input.Submit("#CALL %pref(WalkTimeout, 1500);#CALL %pref(AbortWalk, 0)");
        Ui.Drain();
        Assert.Equal(1500, mapper.Settings.SlowWalkTimeoutMs);
        Assert.False(mapper.Settings.TimeoutAbortsWalk);
        Assert.Equal("1500", s.Session!.Profile.Options["azmud.mapper.walk.timeout"]);
        h.ViewModel.Prefs.Set("MapCapture", s.Session.Profile, "Text");
        Assert.Equal(AzMud.Mapper.Services.RoomCaptureMethod.Text, mapper.Settings.CaptureMethod);
        h.ViewModel.Prefs.Set("MapFailures", s.Session.Profile, "^You bump\n^Nope");
        Assert.Equal(["^You bump", "^Nope"], mapper.Settings.FailurePatterns);
    }
}
