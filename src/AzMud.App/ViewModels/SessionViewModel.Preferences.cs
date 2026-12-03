using AzMud.App.Output;
using AzMud.App.Preferences;
using AzMud.App.Sound;
using AzMud.Client.Ansi;
using AzMud.Core.Model;
using AzMud.Core.Text;
using Avalonia.Media;

namespace AzMud.App.ViewModels;

/// <summary>
/// The preferences of a session tab: every consumer in the tab (the output, the command line, the client session's
/// telnet, ANSI and logging options, the script engine, the sounds and the mapper) reads its values from the registry
/// (<see cref="PreferenceService"/>) for the tab's profile, and applies them again when they change.
/// </summary>
public sealed partial class SessionViewModel
{
    private FontFamily? _preferredFont;
    private string? _preferredFontName;
    private double? _preferredFontSize;

    /// <summary>The profile the preferences are read for (null in an empty tab: the application's values).</summary>
    private Profile? PreferenceProfile => _session?.Profile;

    /// <summary>A preference changed: apply it when it concerns this tab (its profile's values, or the application's).</summary>
    internal void OnPreferencesChanged(PreferencesChangedEventArgs e)
    {
        if (_disposed || !e.Affects(PreferenceProfile)) return;
        ApplyPreferences(e);
    }

    /// <summary>
    /// Applies the preferences to this tab: all of them when <paramref name="changed"/> is null (a new tab, a session
    /// that is about to connect), else the ones that changed. Values a script can change for the session only (#WRAP,
    /// #STYLE, #TSET...) are re-applied only when the preference itself changed.
    /// </summary>
    internal void ApplyPreferences(PreferencesChangedEventArgs? changed = null)
    {
        var p = Shell.Prefs;
        var profile = PreferenceProfile;
        bool Changed(params string[] ids) => changed is null || ids.Any(changed.Contains);
        var targets = changed?.Targets ?? PreferenceTarget.All;
        var client = Client?.Client;
        var engine = Client?.Scripting?.ZScript;

        if ((targets & PreferenceTarget.Output) != 0)
        {
            Output.Capacity = p.GetInt("MemMain", profile);
            var child = p.GetInt("MemChild", profile);
            foreach (var window in NamedWindows) window.Output.Capacity = window.ScrollbackLines > 0 ? window.ScrollbackLines : child; // a window's own (Window Options)
            // Only a real change re-lays out the output.
            var fontName = p.Get("OutputFontName", profile);
            if (_preferredFontName != fontName)
            {
                _preferredFontName = fontName;
                _preferredFont = new FontFamily(fontName);
                OnPropertyChanged(nameof(OutputFont));
            }
            var fontSize = p.GetDouble("OutputFontSize", profile);
            if (_preferredFontSize != fontSize)
            {
                _preferredFontSize = fontSize;
                OnPropertyChanged(nameof(OutputFontSize));
            }
            ApplyOutputPreferences(p, profile);
            if (Changed("WordWrap", "AutoWrap", "WrapCol"))
            {
                WordWrap = p.GetBool("WordWrap", profile);
                WrapColumn = p.GetBool("AutoWrap", profile) ? 0 : p.GetInt("WrapCol", profile);
                engine?.SetWordWrapState(WordWrap, WrapColumn);
            }
            _windowTimestamps = p.Get("ShowTimeWindows", profile);
            SelectionBrush = Brush(p.GetColor("HighlightColor", profile));
            ApplyNamedWindowDisplay();
            if (Changed("DefColor")) OutputForeground = Brush(p.GetColor("DefColor", profile));
            if (Changed("DefBackColor")) OutputBackground = Brush(p.GetColor("DefBackColor", profile));
            if (Changed("MessageColor") && p.GetColor("MessageColor", profile) is { } info)
                LocalStyle = LocalStyle with { Foreground = info };
            if (client is not null && Changed("CommandColor", "CommandStyle"))
                client.Options.LocalEchoStyle = new TextStyle(p.GetColor("CommandColor", profile) ?? RgbColor.FromHex("#C0C000"), RgbColor.Default,
                    p.Get("CommandStyle", profile) switch
                    {
                        "bold" => TextAttributes.Bold,
                        "italic" => TextAttributes.Italic,
                        "underline" => TextAttributes.Underline,
                        _ => TextAttributes.None,
                    });
        }

        if (client is not null && (targets & PreferenceTarget.Colors) != 0) ApplyColorPreferences(client, p, profile);

        if ((targets & PreferenceTarget.StatusBar) != 0) ApplyStatusBarPreferences(p, profile);

        if ((targets & PreferenceTarget.Buttons) != 0) ApplyButtonPreferences(p, profile);

        if ((targets & PreferenceTarget.CommandLine) != 0)
        {
            Input.History.Capacity = p.GetInt("HistoryNum", null);
            Input.History.MinLength = p.GetInt("HistoryMinLength", null);
            Input.KeepSelected = !p.GetBool("AutoClear", null);
            Input.CompleteFromOutput = p.GetBool("TabOutputWords", profile);
            Input.LowerCaseOutputCompletions = p.GetBool("ForceLower", null);
            Input.PrefixRecall = p.GetBool("HistoryPrefix", null);
            Input.BellColumn = p.GetInt("BellColumn", profile);
            Input.ExpandAliases = p.GetBool("TabExpandAliases", profile);
            MacroHandler.AllowAnyKey = p.GetBool("AnyMacro", profile);
            CommandLineWrapping = p.GetBool("WrapCommand", null) ? TextWrapping.Wrap : TextWrapping.NoWrap;
            ApplyCommandLinePosition(p, profile); // SessionViewModel.SessionWindow.cs
            ApplyKeyboardPreferences(p, profile); // SessionViewModel.CharMode.cs
        }

        if ((targets & PreferenceTarget.Scripting) != 0)
        {
            if (client is not null) client.Options.LocalEcho = p.GetBool("EchoCom", profile);
            if (engine is not null && profile is not null)
            {
                engine.SmartCommandLine = p.GetBool("SmartCom", profile); // cMUD's Smart command line
                engine.SendDelay = p.GetInt("SendDelay", profile);
                engine.History.Capacity = p.GetInt("HistoryNum", null);
                char? Char(string id) => (changed is null ? p.Stored(p.Definition(id), profile) : changed.Contains(id) ? p.Get(id, profile) : null) is { Length: > 0 } c ? c[0] : null;
                if (Char("iHistChar") is { } hist) engine.HistoryChar = hist;
                if (Char("iFocusChar") is { } focus) engine.FocusChar = focus;
                ApplyCommandLineCharacters();
                if (Char("iMapDirChar") is { } mapDir) engine.MapDirChar = mapDir;
                string[] ticks = ["TickTime", "TickMargin", "TickMess", "TickCommand"];
                if (changed is null ? ticks.Any(t => p.Stored(p.Definition(t), profile) is not null) : ticks.Any(changed.Contains))
                    engine.ConfigureTicks(TimeSpan.FromSeconds(p.GetInt("TickTime", profile)), TimeSpan.FromSeconds(p.GetInt("TickMargin", profile)),
                        p.GetBool("TickMess", profile), p.Get("TickCommand", profile));
            }
        }

        if (client is not null && (targets & (PreferenceTarget.Protocols | PreferenceTarget.Logging)) != 0)
        {
            var o = client.Options;
            var telnet = o.Telnet;
            telnet.EnableNaws = p.GetBool("DoNAWS", profile);
            telnet.EnableEndOfRecord = p.GetBool("DoEOR", profile);
            telnet.EnableMccp2 = telnet.EnableMccp1 = p.GetBool("DoMCCP", profile);
            telnet.EnableCharset = p.GetBool("DoCharset", profile);
            telnet.EnableMsdp = p.GetBool("DoMSDP", profile);
            telnet.EnableMssp = p.GetBool("DoMSSP", profile);
            telnet.TerminalType = p.Get("TermType", profile);
            telnet.EnableNegotiation = p.GetBool("TelnetOptions", profile);
            telnet.ExtraOptions.Clear();
            telnet.ExtraOptions.UnionWith(PreferenceCatalog.TelnetOptionList(p.Get("TelnetExtraOptions", profile)).Options);
            o.ConnectTimeout = TimeSpan.FromSeconds(p.GetInt("ConnTimeout", profile));
            o.Proxy = ConnectionPreferences.ProxyFor(p, profile);
            telnet.EnableGmcp = p.GetBool("DoGMCP", profile);
            o.EnableMcp = p.GetBool("DoMCP", profile);
            o.EnablePueblo = p.GetBool("DoPueblo", profile);
            o.DetectPueblo = p.GetBool("PuebloDetect", profile);
            o.PuebloPopups = p.GetBool("PuebloPopup", profile);
            o.Ansi.Vt100 = p.GetBool("DoVT100", profile); // read by the parser as text arrives
            o.EnableMxp = telnet.EnableMxp = p.GetBool("DoMXP", profile);
            o.LooseMxp = p.GetBool("LooseMxp", profile);
            o.BypassPkuxkxMxpImage = p.GetBool("BypassPkuxkxMxpImage", profile);
            o.EnableMsp = telnet.EnableMsp = p.GetBool("DoMSP", profile);
            o.InlineMsp = p.GetBool("InlineMSP", profile);
            o.EchoMsp = p.GetBool("EchoMSP", profile);
            o.PromptTimeout = TimeSpan.FromMilliseconds(p.GetInt("PromptTimeout", profile));
            o.PromptMarkerEndsLine = p.GetBool("PromptMarkerEndsLine", profile);
            o.EchoOnPromptLine = p.GetBool("EchoOnPromptLine", profile);
            o.CommandEchoFormat = p.Get("CommandEchoFormat", profile);
            var echoTimeFormat = p.Get(PreferenceCatalog.TimestampFormatId, profile);
            o.CommandEchoTimeFormatter = t => OutputTimestamps.Format(t, echoTimeFormat);
            o.CommandEchoVariableResolver = ResolveEchoVariable;
            telnet.StripGaPromptMarker = p.GetBool("HidePromptMarker", profile);
            o.LogCommands = p.GetBool("LogCommands", profile);
            o.LogGaggedLines = p.GetBool("LogGagged", profile);
        }

        // Read by the client when a connection opens; after a change, the running session reads them again now.
        if (client is not null && changed is not null && (targets & PreferenceTarget.Gmcp) != 0) client.ReloadGmcpSettings();

        if (changed is not null && (targets & PreferenceTarget.Mapper) != 0 && _sessionMapper is { } mapper && ReferenceEquals(mapper.Profile, profile))
            mapper.ReloadSettings();

        if (_sound is { } sound && profile is not null && (targets & PreferenceTarget.Sound) != 0)
        {
            var wasMuted = sound.Muted;
            ApplySoundPreferences(sound, profile);
            if (sound.Muted && !wasMuted) sound.StopAll();
            OnPropertyChanged(nameof(SoundsOn));
        }

        ApplyMorePreferences(p, profile, changed, targets); // SessionViewModel.More.cs
    }

    /// <summary>
    /// Resolves a <c>%name</c> (cMUD predefined) or <c>@name</c> (user variable) token in the command-echo template,
    /// on every echo. Called on the script thread (the echo happens there), so reading the engines is safe. No engine
    /// attached, or a missing variable, renders as an empty string.
    /// </summary>
    private string? ResolveEchoVariable(string token)
    {
        var z = Client?.Scripting?.ZScript;
        if (z is null) return "";
        try
        {
            return token[0] == '%' ? z.GetPredefined(token).AsString() : z.GetVariable(token).AsString();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return "";
        }
    }

    /// <summary>The ANSI palette (<c>ForeCol*</c>, <c>BackCol*</c>), bold (<c>ANSIBold</c>) and <c>LockBack</c>, for the parser and the colour triggers.</summary>
    private static void ApplyColorPreferences(AzMud.Client.ClientSession client, PreferenceService p, Profile? profile)
    {
        var fore = new RgbColor[16];
        for (var ansi = 0; ansi < 16; ansi++)
            fore[ansi] = p.GetColor($"ForeCol{PreferenceCatalog.DosOfAnsi(ansi)}", profile) ?? AnsiPalette.ZMud[ansi];
        var back = (RgbColor[])fore.Clone();
        var backDiffers = false;
        for (var ansi = 0; ansi < 8; ansi++)
        {
            back[ansi] = p.GetColor($"BackCol{PreferenceCatalog.DosOfAnsi(ansi)}", profile) ?? AnsiPalette.ZMud[ansi];
            backDiffers |= back[ansi] != fore[ansi];
        }
        var palette = new AnsiPalette(fore);
        var backPalette = backDiffers ? new AnsiPalette(back) : null;
        var map = AttributeMap(p, profile);
        var boldAsBright = map.BoldBrightens;
        var ansiOptions = client.Options.Ansi;
        ansiOptions.Palette = palette;
        ansiOptions.BackgroundPalette = backPalette;
        ansiOptions.BoldAsBright = boldAsBright;
        ansiOptions.AttributeMap = map.IsIdentity ? null : map;
        ansiOptions.IgnoreBackground = p.GetBool("LockBack", profile);
        // Colour triggers encode the lines back to ANSI with the same palette, so they keep matching.
        var encoder = client.Triggers.Encoder;
        encoder.Palette = palette;
        encoder.BackgroundPalette = backPalette;
        encoder.BoldAsBright = boldAsBright;
    }

    /// <summary>cMUD's ANSI attribute mapping (<c>ANSIBold</c>, <c>ANSIUnderline</c>, <c>ANSIBlink</c>, <c>ANSIReverse</c>, <c>ANSIStrike</c>).</summary>
    internal static AnsiAttributeMap AttributeMap(PreferenceService p, Profile? profile)
    {
        static AnsiAttributeAction Action(string value, bool bold) => value switch
        {
            "highlight" => bold ? AnsiAttributeAction.HighlightAndBold : AnsiAttributeAction.Highlight,
            "bright" => AnsiAttributeAction.Highlight,
            "disable" => AnsiAttributeAction.Disable,
            "toggle" => AnsiAttributeAction.ToggleBrightDim,
            "bold" => AnsiAttributeAction.Bold,
            "underline" => AnsiAttributeAction.Underline,
            "blink" => AnsiAttributeAction.Blink,
            "reverse" => AnsiAttributeAction.Reverse,
            "italic" => AnsiAttributeAction.Italic,
            "strike" => AnsiAttributeAction.Strikeout,
            _ => AnsiAttributeAction.Disable,
        };
        return new AnsiAttributeMap(Action(p.Get("ANSIBold", profile), true), Action(p.Get("ANSIUnderline", profile), false),
            Action(p.Get("ANSIBlink", profile), false), Action(p.Get("ANSIReverse", profile), false), Action(p.Get("ANSIStrike", profile), false));
    }

    private void ApplySoundPreferences(SoundManager sound, Profile profile)
    {
        var p = Shell.Prefs;
        sound.Muted = !p.GetBool("Sound", profile);
        sound.ExtraDirectory = p.Get("SoundDir", null) is { Length: > 0 } dir ? dir : null;
        sound.BeepFile = p.Get("BeepSound", null) is { Length: > 0 } beep ? beep : null;
        sound.AllowDownloads = p.GetBool("DownloadSound", profile);
        sound.PlayAfterDownload = p.GetBool("DownloadPlay", profile);
        sound.PreferredUrl = p.Get("SoundURL", profile) is { Length: > 0 } url ? url : null;
    }

    /// <summary>Plays the file of a sound preference (<c>ConnectSound</c>, <c>DisconnectSound</c>) through the session's sounds.</summary>
    private void PlayPreferenceSound(string id)
    {
        if (_sound is { } sound && Shell.Prefs.Get(id, null) is { Length: > 0 } file) sound.PlayFile(file, ProfileDirectory);
    }

    /// <summary>What the Preferences window's suggestion buttons offer for this session (the mapper's last room-name colour).</summary>
    internal IReadOnlyDictionary<string, Func<string?>> PreferenceSuggestions() => new Dictionary<string, Func<string?>>
    {
        ["MapNameColor"] = () => _sessionMapper?.TextCapture?.LastNameColor is { } c ? c.ToHex() : null,
    };

    private static IBrush? Brush(RgbColor? color) => color is { } c ? new SolidColorBrush(Avalonia.Media.Color.FromRgb(c.R, c.G, c.B)) : null;
}
