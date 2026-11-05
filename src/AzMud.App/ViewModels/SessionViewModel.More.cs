using AzMud.App.Preferences;
using AzMud.App.Session;
using AzMud.Client;
using AzMud.Client.Mxp;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AzMud.App.ViewModels;

/// <summary>
/// The preferences added with the sessions, logging, MXP and display work: the command-line and status fonts, line
/// spacing, wrap indent and link underlines; <c>LogAfterTrig</c>, the anti-spam and the MXP options for the client
/// session; and the MXP tags the UI acts on (<c>&lt;FRAME&gt;</c>, <c>&lt;RELOCATE&gt;</c>, <c>ExpandMXP</c>,
/// <c>MXPCommandMenu</c>, <c>DownloadImage</c>).
/// </summary>
public sealed partial class SessionViewModel
{
    private bool _moreHooked;
    private FontFamily? _inputFont;
    private string? _inputFontName;
    private double _inputFontSize;

    /// <summary>The command line's font: cMUD's <c>InputFontName</c>, else the output font.</summary>
    public FontFamily InputFont => _inputFont ?? OutputFont;

    /// <summary>The command line's font size: <c>InputFontSize</c>, else the output's.</summary>
    public double InputFontSize => _inputFontSize > 0 ? _inputFontSize : OutputFontSize;

    /// <summary>cMUD's <c>VerticalAdjust</c>: extra pixels between the output's lines.</summary>
    [ObservableProperty] public partial double LineSpacing { get; set; }

    /// <summary>cMUD's <c>WrapIndent</c>: the columns the wrapped part of a line is indented.</summary>
    [ObservableProperty] public partial int WrapIndent { get; set; }

    /// <summary>The session was opened offline (cMUD's "Open session offline") and has not connected since.</summary>
    [ObservableProperty] public partial bool IsOffline { get; private set; }

    /// <summary>cMUD's <c>MXPUnderline</c>: links in the output are underlined.</summary>
    [ObservableProperty] public partial bool UnderlineLinks { get; set; } = true;

    /// <summary>Applies the preferences of this partial (called at the end of <see cref="ApplyPreferences"/>).</summary>
    private void ApplyMorePreferences(PreferenceService p, Profile? profile, PreferencesChangedEventArgs? changed, PreferenceTarget targets)
    {
        if (!_moreHooked)
        {
            _moreHooked = true;
            PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(IsConnected) && IsConnected) IsOffline = false;
                if (e.PropertyName == nameof(OutputFont) && _inputFont is null) OnPropertyChanged(nameof(InputFont));
                else if (e.PropertyName == nameof(OutputFontSize) && _inputFontSize <= 0) OnPropertyChanged(nameof(InputFontSize));
                else if (e.PropertyName is nameof(OutputFont) or nameof(OutputFontSize)) ApplyStatusFont(Shell.Prefs);
            };
        }

        if ((targets & PreferenceTarget.Output) != 0)
        {
            var name = p.Get("InputFontName", null);
            if (name != _inputFontName)
            {
                _inputFontName = name;
                _inputFont = name.Length > 0 ? new FontFamily(name) : null;
                OnPropertyChanged(nameof(InputFont));
            }
            var size = p.GetInt("InputFontSize", null);
            if (size != _inputFontSize)
            {
                _inputFontSize = size;
                OnPropertyChanged(nameof(InputFontSize));
            }
            LineSpacing = p.GetInt("VerticalAdjust", profile);
            WrapIndent = p.GetInt("WrapIndent", profile);
            UnderlineLinks = p.GetBool("MXPUnderline", profile);
        }

        if ((targets & PreferenceTarget.StatusBar) != 0) ApplyStatusFont(p);

        // cMUD's MSP Sounds list, kept in the profile.
        if (_sound is { } sound && profile is not null && !ReferenceEquals(sound.List?.Profile, profile))
        {
            var list = new AzMud.App.Sound.SoundList(profile);
            list.EntryAdded += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => Shell.Library.MarkDirty(profile));
            sound.List = list;
        }

        if ((targets & PreferenceTarget.CommandLine) != 0) ApplySpellingPreferences(p, profile);
        if ((targets & PreferenceTarget.App) != 0) AzMud.App.Spelling.ScriptSpellingRenderer.Enabled = p.GetBool("SpellCheckEditor", null);

        if (Client?.Client is { } client && (targets & (PreferenceTarget.Protocols | PreferenceTarget.Logging | PreferenceTarget.Output)) != 0)
        {
            var o = client.Options;
            o.LogAfterTriggers = p.GetBool("LogAfterTrig", profile);
            o.SpamLimit = p.GetInt("SpamLimit", profile);
            o.SpamMinLength = p.GetInt("SpamLen", profile);
            o.SpamCommand = p.Get("SpamCommand", profile);
            var mxp = o.Mxp;
            mxp.UnderlineLinks = p.GetBool("MXPUnderline", profile);
            mxp.ShowTags = p.GetBool("MXPDebug", profile);
            mxp.SetLineTags(PreferenceCatalog.MxpLineTagRows(p.Get("MXPTags", profile)).Rows);
            mxp.SetDisabled(p.Get("MXPDisabledElements", profile).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
    }

    // ------------------------------------------------------------------ spelling and colour syntax on paste

    /// <summary>The command line's spell checking (cMUD's Spelling page), or null while it is off.</summary>
    [ObservableProperty] public partial AzMud.App.Spelling.CommandLineSpelling? CommandLineSpelling { get; private set; }

    private void ApplySpellingPreferences(PreferenceService p, Profile? profile)
    {
        if (!p.GetBool("SpellCheck", null))
        {
            CommandLineSpelling = null;
            return;
        }
        var spelling = CommandLineSpelling;
        if (spelling is null)
        {
            spelling = new AzMud.App.Spelling.CommandLineSpelling(() => AzMud.App.Spelling.SpellCheckers.Default) { ProfileSource = () => _session?.Profile };
        }
        spelling.IgnoreFirst = p.GetBool("IgnoreFirst", null);
        spelling.CheckVariables = p.GetBool("SpellVars", null);
        spelling.CheckAliases = p.GetBool("SpellAliases", null);
        spelling.CheckCommands = p.GetBool("SpellCommands", null);
        spelling.CheckFunctions = p.GetBool("SpellFunctions", null);
        spelling.AutoCorrect = p.GetBool("AutoCorrect", null);
        spelling.AutoCorrections = AzMud.App.Spelling.AutoCorrectList.Parse(p.Get(PreferenceCatalog.AutoCorrectListId, null));
        spelling.AddAutoCorrection = (typo, correction) =>
        {
            // The new entry replaces one for the same typo; the rest of the list (and its comments) is kept as it is.
            var lines = p.Get(PreferenceCatalog.AutoCorrectListId, null).Split('\n')
                .Where(l => !AzMud.App.Spelling.AutoCorrectList.Parse(l).ContainsKey(typo)).ToList();
            lines.Add($"{typo}={correction}");
            p.Set(PreferenceCatalog.AutoCorrectListId, null, string.Join("\n", lines));
        };
        // A new object makes the command line check again with the new options.
        CommandLineSpelling = null;
        CommandLineSpelling = spelling;
    }

    /// <summary>
    /// The command line's paste (cMUD's colour syntax): text copied from the output, pasted while the session's colour
    /// syntax is on, gets the MUD's colour codes where its colours change (<see cref="ColorSyntaxPaste"/>). Shift with the
    /// paste (Ctrl+Shift+V, ⌘⇧V; Edit › Paste without Colour Codes) pastes the text as it is.
    /// </summary>
    public Func<string, string?> PasteTransform => ColorSyntaxPaste;

    /// <summary>
    /// The text to paste for <paramref name="clipboardText"/>: coloured output text in the MUD's colour syntax, else null
    /// (as it is). The colour the text starts in gets no code, so text copied in one colour pastes without codes.
    /// </summary>
    internal string? ColorSyntaxPaste(string clipboardText)
    {
        if (_session?.Profile is not { ColorCodes.Enabled: true } profile) return null;
        if (AzMud.App.Output.OutputClipboard.LinesFor(clipboardText) is not { } lines) return null;
        var palette = Client?.Client.Options.Ansi.Palette ?? AzMud.Client.Ansi.AnsiPalette.ZMud;
        int Dos(AzMud.Core.Text.RgbColor c) => palette.IndexOf(c) is var ansi and >= 0 ? PreferenceCatalog.DosOfAnsi(ansi) : -1;
        return string.Join("\n", AzMud.ZScript.Runtime.ColorSyntaxEncoder.EncodePasted(profile, lines, Dos));
    }

    private void ApplyStatusFont(PreferenceService p)
    {
        var window = StatusStrip.Window;
        var name = p.Get("StatusFontName", null);
        window.Font = name.Length > 0 ? new FontFamily(name) : OutputFont;
        var size = p.GetInt("StatusFontSize", null);
        window.FontSize = size > 0 ? size : OutputFontSize;
    }

    /// <summary>The MSP Sounds window's view model for this session (null without a session with sounds).</summary>
    internal SoundListViewModel? CreateSoundListViewModel() =>
        _sound?.List is { } list ? new SoundListViewModel(list, file => _sound?.PlayFile(file, ProfileDirectory)) : null;

    // ------------------------------------------------------------------ MXP: typed tags, link commands, images

    /// <summary>
    /// cMUD's <c>ExpandMXP</c>: a typed line that starts with an MXP tag is shown as <c>#MXP</c> would show it (secure
    /// tags allowed) instead of being sent. True when it was.
    /// </summary>
    private bool TryExpandMxp(string text)
    {
        if (Client?.Client is not { } client || !text.TrimStart().StartsWith('<')) return false;
        if (!Shell.Prefs.GetBool("ExpandMXP", client.Profile)) return false;
        client.ShowMxp(text);
        return true;
    }

    /// <summary>
    /// cMUD's <c>MXPCommandMenu</c> off: an MXP link's command goes to the MUD as it is (no #commands, aliases or
    /// separators). True when it was sent that way.
    /// </summary>
    private bool SendLinkVerbatim(string command)
    {
        if (Client?.Client is not { } client || Shell.Prefs.GetBool("MXPCommandMenu", client.Profile)) return false;
        if (client.IsConnected) client.Send(command);
        else LocalLine("Not connected.", error: true);
        return true;
    }

    private MxpTablesViewModel? _mxpTables;

    /// <summary>The script debugger's MXP tab (the tag table).</summary>
    public MxpTablesViewModel MxpTables => _mxpTables ??= new MxpTablesViewModel(this);

    /// <summary>cMUD's <c>DownloadImage</c>: images the MUD names by URL are downloaded.</summary>
    private bool ImageDownloadsAllowed => Shell.Prefs.GetBool("DownloadImage", _session?.Profile);

    // ------------------------------------------------------------------ MXP: <FRAME> and <RELOCATE>

    /// <summary>The frames the MUD opened with &lt;FRAME&gt; (their names; each is a named window).</summary>
    public IReadOnlyCollection<string> MxpFrames => _mxpFrames;

    private readonly HashSet<string> _mxpFrames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The MXP tags the window acts on: &lt;FRAME&gt; opens a frame as a named window (a dock tool: <c>Internal</c> frames
    /// dock at the right for <c>Align=left/right</c> or else at the bottom, the others float), closes it, and names it
    /// (<c>Title</c>); the text a REDIRECT sends there arrives as the window's lines. &lt;RELOCATE&gt; moves the connection to
    /// another server, asking first unless <c>ReportRelocate</c> is off.
    /// </summary>
    internal void OnMxpUiTag(MxpTagEventArgs tag)
    {
        switch (tag.Tag)
        {
            case "FRAME":
                OnMxpFrame(tag);
                break;
            case "RELOCATE":
                _ = RelocateAsync(tag);
                break;
        }
    }

    private void OnMxpFrame(MxpTagEventArgs tag)
    {
        var name = tag["name"]?.Trim();
        if (string.IsNullOrEmpty(name) || name.StartsWith('_')) return; // _top and _previous are the main output and the redirect stack
        var action = (tag["action"] ?? "open").Trim().ToLowerInvariant();
        switch (action)
        {
            case "close":
                _mxpFrames.Remove(name);
                CloseNamedWindow(name);
                return;
            case "redirect":
                if (FindNamedWindow(name) is not null) return;
                break; // redirecting to a frame that is not open yet opens it
            case not "open":
                return;
        }
        var isNew = FindNamedWindow(name) is null;
        EnsureNamedWindow(name);
        _mxpFrames.Add(name);
        if (FindNamedWindow(name) is not { } window || Layout.WindowTool(window) is not { } tool) return;
        if (tag["title"] is { Length: > 0 } title) tool.Title = title;
        if (!isNew) return;
        var options = AzMud.App.Docking.MakeWindowOptions.ParseFrame(tag.Attributes);
        if (options.Scrolling is { } scrolling) window.IsScrolling = scrolling;
        var font = Display.OutputFontSize > 0 ? Display.OutputFontSize : 13;
        var (charWidth, charHeight) = (font * 0.6, font * 1.3);
        if (options.Internal && !options.Floating)
        {
            // cMUD: INTERNAL docks it to the MUD window, at the edge Align names, its Width (beside) or Height (above, below).
            Layout.DockAt(tool, options.Align switch
            {
                AzMud.App.Docking.WindowAlign.Right => AzMud.App.Docking.DockIds.Right,
                AzMud.App.Docking.WindowAlign.Top => AzMud.App.Docking.DockIds.Top,
                _ => AzMud.App.Docking.DockIds.Bottom,
            });
            Layout.SizeDocked(tool, options.Width, options.Height, charWidth, charHeight);
        }
        else if (options.FloatsWindow && (options.Left ?? options.Top ?? options.Width ?? options.Height) is not null)
            Layout.ApplyWindowOptions(window, options with { Internal = false }, keepPlace: false, charWidth, charHeight); // at its Left/Top, Width × Height
        else Layout.Float(tool);
    }

    private async Task RelocateAsync(MxpTagEventArgs tag)
    {
        if (_session is not { } session) return;
        var host = (tag["hostname"] ?? tag["url"] ?? "").Trim();
        if (host.Length == 0 || !int.TryParse(tag["port"] ?? "23", out var port) || port is < 1 or > 65535) return;
        if (Shell.Prefs.GetBool("ReportRelocate", session.Profile))
        {
            if (Dialogs is not { } dialogs) return;
            var answer = await dialogs.YesNoAsync($"{session.Profile.Name} asks to move your connection to {host}:{port}. Connect there?",
                [new DialogButton("Connect", IsDefault: true), new DialogButton("Stay")]);
            if (answer != 0 || !ReferenceEquals(session, _session)) return;
        }
        _reconnect?.Cancel();
        LocalLine($"The MUD moved the connection to {host}:{port} (MXP <RELOCATE>).");
        BeginConnecting();
        session.Connect(host, port);
    }
}
