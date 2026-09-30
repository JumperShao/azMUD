using AMud.App.Services;
using AMud.Client.Mxp;
using AMud.Core.Model;
using static AMud.App.Preferences.PreferenceValues;

namespace AMud.App.Preferences;

/// <summary>
/// The preferences added with the sessions, logging, MXP, fonts, spelling and special-character work: restoring the
/// window and the open sessions, the command-line and status fonts, line spacing and wrap indent, <c>LogAfterTrig</c>,
/// cMUD's anti-spam, colour syntax, the MXP options and line tags, spelling and the special-character switches.
/// </summary>
public sealed partial class PreferenceCatalog
{
    /// <summary>The window position and size, as cMUD's <c>%pref</c> IDs (read back by scripts; not listed in the window).</summary>
    public static string[] WindowBoundsIds => ["WindowLeft", "WindowTop", "WindowWidth", "WindowHeight"];

    private static string PrefKey(string id) => "pref." + id;

    private static void More(List<PreferenceDefinition> l)
    {
        // ---------------------------------------------------------- General › Startup
        l.Add(new("RestoreWindow", "General", "Startup", "Restore the window's position and size", PreferenceKind.Bool, "1")
        {
            AppStorage = AppSlot.Value("RestoreWindow"),
            Target = PreferenceTarget.App,
            Help = "The main window opens where and as large as it was when aMUD last closed (cMUD's WindowTop, WindowLeft, WindowWidth and WindowHeight).",
            Keywords = "window position size bounds",
        });
        l.Add(new("RestoreSessions", "General", "Startup", "Reopen the sessions that were open when aMUD quit", PreferenceKind.Bool, "0")
        {
            AppStorage = AppSlot.Value("RestoreSessions"),
            Target = PreferenceTarget.App,
            Help = "Each tab opens again, in order: connected ones connect, the others open offline. The sessions list is then not shown.",
            Keywords = "tabs restore reopen startup",
        });
        l.Add(new("AutoSaveLayout", "General", "Startup", "Save each session's window layout when it closes", PreferenceKind.Bool, "1")
        {
            AppStorage = AppSlot.Value("AutoSaveLayout"),
            Target = PreferenceTarget.App,
            Help = "cMUD's Layout › Auto-save Layout: off, a session opens with the layout last saved by Layout › Save Session Layout.",
            Keywords = "layout dock panels save",
        });
        l.Add(new("Toolbar", "General", "Appearance", "Show the main toolbar (Sessions, Settings, Aliases…)", PreferenceKind.Bool, "1")
        {
            IsCmud = true,
            AppStorage = AppSlot.Value("Toolbar"),
            Target = PreferenceTarget.App,
            Help = "cMUD's main toolbar under the menu bar (on macOS in the title bar); Layout › Main Toolbar turns it on and off.",
            Keywords = "toolbar buttons icons",
        });
        l.Add(new("LockLayout", "General", "Startup", "Lock the window layout (panels cannot be moved)", PreferenceKind.Bool, "0")
        {
            AppStorage = AppSlot.Value("LockLayout"),
            Target = PreferenceTarget.App,
            Help = "cMUD's Layout › Lock Layout: the panels cannot be dragged, docked elsewhere or floated until it is unlocked.",
            Keywords = "layout dock panels lock",
        });
        foreach (var id in WindowBoundsIds)
            l.Add(new(id, "General", "Startup", id, PreferenceKind.Integer, "-1")
            {
                IsCmud = true,
                Hidden = true,
                AppStorage = AppSlot.Value(id),
                Target = PreferenceTarget.App,
                Help = "Where the main window was last (pixels); -1: not saved yet.",
            });

        l.Add(new("WindowMaximized", "General", "Startup", "WindowMaximized", PreferenceKind.Bool, "0")
        {
            Hidden = true,
            AppStorage = AppSlot.Value("WindowMaximized"),
            Target = PreferenceTarget.App,
            Help = "The main window was maximised (zoomed) when aMUD last closed.",
        });

        // ---------------------------------------------------------- Display › Fonts and Word wrap
        l.Add(new("InputFontName", "Display", "Fonts", "Command line font", PreferenceKind.Font, "")
        {
            IsCmud = true,
            AllowEmpty = true, Placeholder = "the output font",
            AppStorage = AppSlot.Value("InputFontName"),
            Target = PreferenceTarget.Output,
            Help = "cMUD's Command Input font. Empty: the output font.",
        });
        l.Add(new("InputFontSize", "Display", "Fonts", "Command line font size", PreferenceKind.Integer, "0")
        {
            IsCmud = true,
            Min = 0, Max = 48, Unit = "pt",
            AppStorage = AppSlot.Value("InputFontSize"),
            Target = PreferenceTarget.Output,
            Help = "0: the output font's size.",
        });
        l.Add(new("StatusFontName", "Display", "Fonts", "Status window font", PreferenceKind.Font, "")
        {
            IsCmud = true,
            AllowEmpty = true, Placeholder = "the output font",
            AppStorage = AppSlot.Value("StatusFontName"),
            Target = PreferenceTarget.StatusBar,
            Help = "The #STWIN status window. Empty: the output font.",
        });
        l.Add(new("StatusFontSize", "Display", "Fonts", "Status window font size", PreferenceKind.Integer, "0")
        {
            IsCmud = true,
            Min = 0, Max = 48, Unit = "pt",
            AppStorage = AppSlot.Value("StatusFontSize"),
            Target = PreferenceTarget.StatusBar,
            Help = "0: the output font's size.",
        });
        l.Add(new("VerticalAdjust", "Display", "Fonts", "Extra space between lines", PreferenceKind.Integer, "0")
        {
            IsCmud = true,
            Min = -8, Max = 24, Unit = "px",
            Scope = PreferenceScope.ProfileWithAppDefault,
            AppStorage = AppSlot.Value("VerticalAdjust"),
            ProfileStorage = ProfileSlot.Option(PrefKey("VerticalAdjust")),
            Target = PreferenceTarget.Output,
            Help = "cMUD's Vertical Space adjust: more (or, below 0, less) space between the lines of the output and the named windows.",
            Keywords = "line spacing height leading",
        });
        l.Add(new("WrapIndent", "Display", "Word wrap", "Indent of wrapped lines", PreferenceKind.Integer, "3")
        {
            IsCmud = true,
            Min = 0, Max = 40, Unit = "columns",
            Scope = PreferenceScope.ProfileWithAppDefault,
            AppStorage = AppSlot.Value("WrapIndent"),
            ProfileStorage = ProfileSlot.Option(PrefKey("WrapIndent")),
            Target = PreferenceTarget.Output,
            Help = "When a line is word-wrapped, the wrapped part starts this many columns in (cMUD's default is 3).",
            Keywords = "hanging indent wrap",
        });

        // ---------------------------------------------------------- Colours › Colour syntax
        l.Add(new("ColorSyntax", "Colours", "Colour syntax", "Colour syntax: paste coloured text as the MUD's colour codes", PreferenceKind.Bool, "0")
        {
            IsCmud = true,
            Scope = PreferenceScope.Profile,
            ProfileStorage = new(p => p.ColorCodes.Enabled ? "1" : null, (p, v) => p.ColorCodes.Enabled = v == "1"),
            Target = PreferenceTarget.CommandLine | PreferenceTarget.Colors,
            Help = "Text copied from the output keeps its colours when it is pasted into the command line, as the MUD's colour codes " +
                   "(Aardwolf's @R…). The MUD's codes also show as colours in the output. Imported with the package (cMUD's Syntax Enabled).",
            Keywords = "colour code paste %colorsyntax",
        });
        PreferenceDefinition SyntaxText(string id, string label, string help, string placeholder) =>
            new(id, "Colours", "Colour syntax", label, PreferenceKind.Text, "")
            {
                IsCmud = true,
                AllowEmpty = true, Placeholder = placeholder,
                Scope = PreferenceScope.Profile,
                ProfileStorage = ProfileSlot.Option(PrefKey(id)),
                Target = PreferenceTarget.CommandLine,
                Help = help,
                Keywords = "colour syntax command",
            };
        l.Add(SyntaxText("colsyxFore", "Foreground command", "F is the colour's code: {F makes {R for red.", "the code prefix and F"));
        l.Add(SyntaxText("colsyxBack", "Background command", "B is the colour's code. Empty: backgrounds are not converted.", "none"));
        l.Add(SyntaxText("colsyxBoth", "Both colours command", "F and B in one command (kept for cMUD; aMUD sends the two commands).", "none"));
        l.Add(SyntaxText("colsyxReset", "Reset command", "Sent where the text goes back to the default colour. Empty: nothing.", "none"));
        for (var dos = 0; dos < 16; dos++)
            l.Add(SyntaxText($"colstxFore{dos}", $"Code for {DosColorNames[dos]}", "The MUD's code for this text colour.", "the package's code"));
        for (var dos = 0; dos < 8; dos++)
            l.Add(SyntaxText($"colstxBack{dos}", $"Background code for {DosColorNames[dos]}", "The MUD's code for this background.", "none"));

        // ---------------------------------------------------------- Command line › Spelling
        l.Add(new("SpellCheck", "Command line", "Spelling", "Check spelling as you type", PreferenceKind.Bool, "1")
        {
            IsCmud = true,
            AppStorage = AppSlot.Value("SpellCheck"),
            Target = PreferenceTarget.CommandLine,
            Help = "Misspelled words on the command line are underlined; right-click one for suggestions. #commands, %functions, " +
                   "@variables, $locals and speedwalks are skipped.",
            Keywords = "spell spelling dictionary",
        });
        l.Add(new("IgnoreFirst", "Command line", "Spelling", "Skip the first word", PreferenceKind.Bool, "0")
        {
            IsCmud = true,
            AppStorage = AppSlot.Value("IgnoreFirst"),
            Target = PreferenceTarget.CommandLine,
            Help = "The first word is usually a MUD command (tell, say…), not a word to check.",
        });
        l.Add(new("SpellVars", "Command line", "Spelling", "Check that @variables exist", PreferenceKind.Bool, "0")
        {
            IsCmud = true,
            AppStorage = AppSlot.Value("SpellVars"),
            Target = PreferenceTarget.CommandLine,
            Help = "An @variable the session does not have is underlined.",
        });
        l.Add(new("SpellAliases", "Command line", "Spelling", "Check that the first word is an alias", PreferenceKind.Bool, "0")
        {
            IsCmud = true,
            AppStorage = AppSlot.Value("SpellAliases"),
            Target = PreferenceTarget.CommandLine,
            Help = "The first word is underlined when it is neither an alias nor a correctly spelled word.",
        });
        l.Add(new("SpellCommands", "Command line", "Spelling", "Check that #commands exist", PreferenceKind.Bool, "0")
        {
            IsCmud = true,
            AppStorage = AppSlot.Value("SpellCommands"),
            Target = PreferenceTarget.CommandLine,
            Help = "A #command aMUD does not know is underlined.",
        });
        l.Add(new("SpellFunctions", "Command line", "Spelling", "Check that %functions exist", PreferenceKind.Bool, "0")
        {
            IsCmud = true,
            AppStorage = AppSlot.Value("SpellFunctions"),
            Target = PreferenceTarget.CommandLine,
            Help = "A %function aMUD does not know is underlined.",
        });
        l.Add(new("SpellCheckEditor", "General", "Package editor", "Check spelling in the script editor", PreferenceKind.Bool, "0")
        {
            IsCmud = true,
            AppStorage = AppSlot.Value("SpellCheckEditor"),
            Target = PreferenceTarget.App,
            Help = "Misspelled words in quoted text and comments are underlined (the commands and names in scripts are not words to check).",
            Keywords = "spell spelling dictionary",
        });

        // ---------------------------------------------------------- Session › Anti-spam
        l.Add(new("SpamLimit", "Session", "Anti-spam", "Most repeats of the same command", PreferenceKind.Integer, "0")
        {
            IsCmud = true,
            Min = 0, Max = 1000,
            Scope = PreferenceScope.ProfileWithAppDefault,
            AppStorage = AppSlot.Value("SpamLimit"),
            ProfileStorage = ProfileSlot.Option(PrefKey("SpamLimit")),
            Target = PreferenceTarget.Protocols,
            Help = "cMUD's anti-spam: after this many identical commands in a row, the command below is sent in between so the MUD " +
                   "does not think you are spamming. 0: off.",
            Keywords = "spam repeat",
        });
        l.Add(new("SpamLen", "Session", "Anti-spam", "Ignore commands shorter than", PreferenceKind.Integer, "0")
        {
            IsCmud = true,
            Min = 0, Max = 1000, Unit = "characters",
            Scope = PreferenceScope.ProfileWithAppDefault,
            AppStorage = AppSlot.Value("SpamLen"),
            ProfileStorage = ProfileSlot.Option(PrefKey("SpamLen")),
            Target = PreferenceTarget.Protocols,
            Help = "Short commands (directions) are never counted.",
        });
        l.Add(new("SpamCommand", "Session", "Anti-spam", "Command that breaks the chain", PreferenceKind.Text, "")
        {
            IsCmud = true,
            AllowEmpty = true, Placeholder = "look",
            Scope = PreferenceScope.ProfileWithAppDefault,
            AppStorage = AppSlot.Value("SpamCommand"),
            ProfileStorage = ProfileSlot.Option(PrefKey("SpamCommand")),
            Target = PreferenceTarget.Protocols,
            Help = "A command that does nothing harmful on the MUD, such as look. Empty: the anti-spam is off.",
        });

        // ---------------------------------------------------------- Logging
        l.Add(new("LogAfterTrig", "Logging", "Logging", "Log lines after triggers change them", PreferenceKind.Bool, "1")
        {
            IsCmud = true,
            Scope = PreferenceScope.ProfileWithAppDefault,
            AppStorage = AppSlot.Value("LogAfterTrig"),
            ProfileStorage = ProfileSlot.Option(PrefKey("LogAfterTrig")),
            Target = PreferenceTarget.Logging,
            Help = "On: the log has what #SUB, #PSUB and the other triggers made of a line (and no gagged lines). Off: the lines as the " +
                   "MUD sent them, before any trigger ran (#GAGLOG still keeps a line out).",
            Keywords = "log before after triggers sub",
        });

        // ---------------------------------------------------------- Scripting › Special characters
        (string Id, string Label)[] switches =
        [
            ("ComCharEn", "Command character (#) on"), ("SepCharEn", "Separator (;) on"), ("VarCharEn", "Variable character (@) on"),
            ("ParamCharEn", "Parameter character (%) on"), ("FocusCharEn", "Focus character (:) on"), ("ClassCharEn", "Class character (/) on"),
            ("MoveCharEn", "Speedwalk character (.) on"), ("HistCharEn", "History character (!) on"), ("QuoteCharEn", "Quote character (~) on"),
            ("MapDirCharEn", "Map direction character (>) on"), ("DBCharEn", "Database character (&) on"),
        ];
        foreach (var (id, label) in switches)
            l.Add(new(id, "Scripting", "Special characters", label, PreferenceKind.Bool, "1")
            {
                IsCmud = true,
                Scope = PreferenceScope.Profile,
                ProfileStorage = new(p => p.Options.TryGetValue(PrefKey(id), out var v) ? v : null,
                    (p, v) =>
                    {
                        if (v is null or "1") p.Options.Remove(PrefKey(id));
                        else p.Options[PrefKey(id)] = v;
                    }),
                Target = PreferenceTarget.Scripting,
                Help = id is "ClassCharEn" or "DBCharEn"
                    ? "Kept for cMUD: aMUD's command line does not use this character on its own."
                    : "Off: typed on the command line, the character is plain text (stored scripts are not affected).",
                Keywords = "disable special character",
            });

        // ---------------------------------------------------------- Telnet and protocols › MXP
        PreferenceDefinition Mxp(string id, bool cmud, string label, bool def, string help, PreferenceTarget target = PreferenceTarget.Protocols) =>
            new(id, "Telnet and protocols", "MXP", label, PreferenceKind.Bool, Bool(def))
            {
                IsCmud = cmud,
                Scope = PreferenceScope.ProfileWithAppDefault,
                AppStorage = AppSlot.Value(id),
                ProfileStorage = ProfileSlot.Option(PrefKey(id)),
                Target = target,
                Timing = PreferenceTiming.NewText,
                Help = help,
            };
        l.Add(Mxp("MXPUnderline", true, "Underline MXP links", true, "<SEND> and <A> links are underlined; off, only their colour shows them.",
            PreferenceTarget.Protocols | PreferenceTarget.Output));
        l.Add(Mxp("ExpandMXP", true, "Expand MXP tags typed on the command line", false,
            "A typed line that starts with an MXP tag is shown as #MXP would show it instead of being sent. Normally #MXP is used for that."));
        l.Add(Mxp("ReportRelocate", true, "Ask before <RELOCATE> moves the connection", true,
            "The MUD can move you to another server. On, aMUD asks first; off, it reconnects there at once."));
        l.Add(Mxp("MXPCommandMenu", true, "Allow aMUD commands in MXP links", true,
            "Off: a <SEND> link's text goes to the MUD as it is, even when it starts with # or contains ;."));
        l.Add(Mxp("DownloadImage", true, "Download MXP images", true, "Images the MUD names by URL (<IMAGE>) are downloaded; off, only files on disk are shown."));
        l.Add(Mxp("MXPDebug", true, "Show the MXP tags in the output (debugging)", false, "Every tag is also shown where it was received, in grey italics."));
        l.Add(new("MXPTags", "Telnet and protocols", "MXP", "Line tags 20–99", PreferenceKind.MultilineText, "")
        {
            AllowEmpty = true,
            Placeholder = "20 gag\n21 fore=red back=navy\n22 window=Chat\n23 off",
            Scope = PreferenceScope.ProfileWithAppDefault,
            AppStorage = AppSlot.Value("MXPTags"),
            ProfileStorage = ProfileSlot.Option(PrefKey("MXPTags")),
            Target = PreferenceTarget.Protocols,
            Timing = PreferenceTiming.NewText,
            Validate = v => MxpLineTagRows(v).Error,
            Help = "cMUD's MXP Tags page: one line per tag the MUD puts on lines (ESC[20z…): gag, fore=colour, back=colour, window=name " +
                   "(as #CAPTURE), or off (the line is shown normally).",
            Keywords = "mxp tag line gag capture window",
        });
        l.Add(new("MXPDisabledElements", "Telnet and protocols", "MXP", "MXP elements switched off", PreferenceKind.MultilineText, "")
        {
            AllowEmpty = true,
            Placeholder = "one element name per line",
            Scope = PreferenceScope.ProfileWithAppDefault,
            AppStorage = AppSlot.Value("MXPDisabledElements"),
            ProfileStorage = ProfileSlot.Option(PrefKey("MXPDisabledElements")),
            Target = PreferenceTarget.Protocols,
            Timing = PreferenceTiming.NewText,
            Help = "cMUD's MXP Elements page: the tags of these elements are ignored and their text shown plainly. The script debugger's " +
                   "MXP tab lists every element with a switch.",
            Keywords = "mxp element disable",
        });
    }

    /// <summary>The rows of an <c>MXPTags</c> value, or the first row's error.</summary>
    internal static (IReadOnlyList<MxpLineTagOptions> Rows, string? Error) MxpLineTagRows(string value)
    {
        var rows = new List<MxpLineTagOptions>();
        foreach (var line in value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var row = MxpLineTagOptions.Parse(line, out var error);
            if (error is not null) return ([], error);
            if (row is not null) rows.Add(row);
        }
        return (rows, null);
    }
}
