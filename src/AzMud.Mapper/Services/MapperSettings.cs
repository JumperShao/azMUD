using System.Globalization;
using System.Text.RegularExpressions;
using AzMud.Core.Text;
using AzMud.Mapper.Tracking;
using AzMud.Mapper.Walking;

namespace AzMud.Mapper.Services;

/// <summary>Where the mapper takes room data from.</summary>
public enum RoomCaptureMethod
{
    /// <summary>GMCP <c>Room.Info</c> when the MUD sends it, else MXP room tags, else the text capture (the default).</summary>
    Auto,

    /// <summary>GMCP <c>Room.Info</c> only.</summary>
    Gmcp,

    /// <summary>MXP room tags only (<c>&lt;RName&gt;</c>, <c>&lt;RDesc&gt;</c>, <c>&lt;RExits&gt;</c>, <c>&lt;RNum&gt;</c>).</summary>
    Mxp,

    /// <summary>Plain-text capture (cMUD's configured parser) only.</summary>
    Text,

    /// <summary>Only what scripts tag with <c>#TAG</c> (and <c>#OK</c>).</summary>
    Scripts,
}

/// <summary>
/// A profile's mapper settings: how rooms are captured (cMUD's mapper configuration: room name, description, exits and
/// prompt), the "you can't go that way" messages that cancel a move, the walk mode and the map colours. Stored in the
/// profile's options (<c>azmud.mapper.*</c> keys) with <see cref="Load"/> and <see cref="Save"/>.
/// </summary>
public sealed class MapperSettings
{
    /// <summary>Prefix of the profile option keys.</summary>
    public const string KeyPrefix = "azmud.mapper.";

    public RoomCaptureMethod CaptureMethod { get; set; } = RoomCaptureMethod.Auto;

    // ------------------------------------------------------------------ text capture (cMUD configuration pages)

    /// <summary>Room Name: the MUD shows room names.</summary>
    public bool CaptureName { get; set; } = true;

    /// <summary>Colour of the room-name line: <c>#RRGGBB</c> or a cMUD colour name (<c>bold yellow</c>, <c>high cyan</c>, <c>14</c>); empty = any.</summary>
    public string NameColor { get; set; } = "";

    /// <summary>Line of the room paragraph holding the name (0 = first), when no colour or pattern is set.</summary>
    public int NameLine { get; set; }

    /// <summary>Regular expression matching the name line (group 1 = the name); empty = none.</summary>
    public string NamePattern { get; set; } = "";

    /// <summary>Match room names at the end of the line (a prompt in front of the name is dropped).</summary>
    public bool NameAfterPrompt { get; set; } = true;

    public bool NameEndsWithPeriod { get; set; }
    public bool NameProperCase { get; set; }

    /// <summary>Parse vNUM: regular expression extracting the room number from the name line (group 1); empty = none.</summary>
    public string VnumPattern { get; set; } = "";

    /// <summary>Room Description: capture the description.</summary>
    public bool CaptureDescription { get; set; } = true;

    /// <summary>Exit line pattern (group 1 = the exit list).</summary>
    public string ExitPattern { get; set; } = TextCaptureOptions.DefaultExitPattern;

    public bool ExitsBeforeDescription { get; set; }

    /// <summary>cMUD's Multiline Exits: the exit list goes on over the lines after the exit line.</summary>
    public bool MultiLineExits { get; set; }

    /// <summary>cMUD's Exit in Prompt: the exits are in the MUD prompt that ends the room.</summary>
    public bool ExitsInPrompt { get; set; }

    /// <summary>cMUD's Exit in Room Name: the exits are at the end of the room name line.</summary>
    public bool ExitsInName { get; set; }

    /// <summary>Regular expression matching the MUD prompt; empty = automatic.</summary>
    public string PromptPattern { get; set; } = "";

    /// <summary>Prompt Char: a line starting with it is a prompt; empty = none.</summary>
    public string PromptChar { get; set; } = "";

    public bool AutoPromptDetect { get; set; } = true;
    public bool BlankLineEndsParagraph { get; set; } = true;

    // ------------------------------------------------------------------ failed moves

    /// <summary>Messages that mean a move failed (one regular expression each; plain text is matched literally).</summary>
    public List<string> FailurePatterns { get; set; } = MoveFailureDetector.DefaultPatterns.ToList();

    // ------------------------------------------------------------------ walking

    /// <summary>Walk mode for map walks; null = the map's <c>MapSpeed</c> preference (<c>%walkmode</c>).</summary>
    public WalkMode? WalkMode { get; set; }

    /// <summary>Slow walk: how long to wait for each step to be confirmed.</summary>
    public int SlowWalkTimeoutMs { get; set; } = 5000;

    /// <summary>Slow walk: a step that times out aborts (pauses) the walk; off = the step is confirmed (cMUD "Timeout aborts walk").</summary>
    public bool TimeoutAbortsWalk { get; set; } = true;

    /// <summary>
    /// cMUD's "Use vNum to match rooms" (Map Preferences › Speedwalking): the MUD's room numbers identify rooms (only those
    /// the MUD gave, <c>RoomFlags.RealVnum</c>, outright). Off, rooms are followed by the links walked and their names.
    /// </summary>
    public bool UseVnumMatching { get; set; } = true;

    /// <summary>
    /// cMUD's "Automatic step confirmation" (Map Preferences › Speedwalking; kept in cMUD's <c>.zfg</c>, so per session
    /// here): what confirms a step of a Safe or Slow walk (<see cref="TrackerOptions.StepConfirmation"/>).
    /// </summary>
    public StepConfirmation StepConfirmation { get; set; } = StepConfirmation.Name;

    /// <summary>Record the MUD's vnums while walking in Follow mode (<c>TrackerOptions.UpdateVnumsWhileFollowing</c>; off by default).</summary>
    public bool RecordVnumsWhileFollowing { get; set; }

    /// <summary>
    /// Safe walk: steps sent before waiting for their confirmation (0 = all at once; <see cref="MapWalker.SafeBurst"/>);
    /// null = the map's "Maximum steps in Safe mode" (<c>MaxSteps</c> in its <c>.ini</c>, <see cref="Model.MapPreferences.MaxSteps"/>).
    /// </summary>
    public int? SafeWalkBurst { get; set; }

    /// <summary>
    /// Where a walk stops at a maze (Maze rooms; <see cref="MapService.StopBeforeMaze"/>): false (the default) in the maze's
    /// first room, true before stepping into it.
    /// </summary>
    public bool StopBeforeMaze { get; set; }

    // ------------------------------------------------------------------ display

    /// <summary>Draw the map in cMUD's own colours (white background) instead of following the app theme.</summary>
    public bool UseCmudColors { get; set; }

    /// <summary>A copy.</summary>
    public MapperSettings Clone()
    {
        var c = (MapperSettings)MemberwiseClone();
        c.FailurePatterns = FailurePatterns.ToList();
        return c;
    }

    /// <summary>
    /// A copy with the text capture settings (cMUD's four Configuration pages: room name, description, exits, prompt) back
    /// to their defaults, and the rest kept (where rooms come from, the failure messages, walking, colours): the start
    /// of the configuration wizard's New Configuration.
    /// </summary>
    public MapperSettings WithDefaultTextCapture()
    {
        var d = new MapperSettings();
        var c = Clone();
        c.CaptureName = d.CaptureName;
        c.NameColor = d.NameColor;
        c.NameLine = d.NameLine;
        c.NamePattern = d.NamePattern;
        c.NameAfterPrompt = d.NameAfterPrompt;
        c.NameEndsWithPeriod = d.NameEndsWithPeriod;
        c.NameProperCase = d.NameProperCase;
        c.VnumPattern = d.VnumPattern;
        c.CaptureDescription = d.CaptureDescription;
        c.ExitPattern = d.ExitPattern;
        c.ExitsBeforeDescription = d.ExitsBeforeDescription;
        c.MultiLineExits = d.MultiLineExits;
        c.ExitsInPrompt = d.ExitsInPrompt;
        c.ExitsInName = d.ExitsInName;
        c.PromptPattern = d.PromptPattern;
        c.PromptChar = d.PromptChar;
        c.AutoPromptDetect = d.AutoPromptDetect;
        c.BlankLineEndsParagraph = d.BlankLineEndsParagraph;
        return c;
    }

    // ------------------------------------------------------------------ conversion

    /// <summary>
    /// The text capture configuration. <paramref name="resolveColor"/> turns <see cref="NameColor"/> into an RGB colour
    /// (the session's ANSI palette); without it only <c>#RRGGBB</c> is understood. Invalid patterns are ignored.
    /// </summary>
    public TextCaptureOptions ToTextCaptureOptions(Func<string, RgbColor?>? resolveColor = null) => new()
    {
        CaptureName = CaptureName,
        NameColor = NameColor.Trim().Length == 0 ? null : resolveColor?.Invoke(NameColor.Trim()) ?? ParseHex(NameColor),
        NameLineIndex = Math.Max(0, NameLine),
        NameLine = Regex(NamePattern),
        NameAfterPrompt = NameAfterPrompt,
        NameEndsWithPeriod = NameEndsWithPeriod,
        NameProperCase = NameProperCase,
        VnumInName = Regex(VnumPattern),
        CaptureDescription = CaptureDescription,
        ExitLine = Regex(ExitPattern) ?? Regex(TextCaptureOptions.DefaultExitPattern)!,
        ExitsBeforeDescription = ExitsBeforeDescription,
        MultiLineExits = MultiLineExits,
        ExitsInPrompt = ExitsInPrompt,
        ExitsInName = ExitsInName,
        Prompt = Regex(PromptPattern),
        PromptChar = PromptChar.Trim().Length > 0 ? PromptChar.Trim()[0] : null,
        AutoPromptDetect = AutoPromptDetect,
        BlankLineEndsParagraph = BlankLineEndsParagraph,
    };

    /// <summary>The failure message detector.</summary>
    public MoveFailureDetector ToFailureDetector() => new(FailurePatterns);

    /// <summary>Null when <paramref name="pattern"/> is empty or a valid regular expression, else the error.</summary>
    public static string? ValidatePattern(string pattern)
    {
        if (pattern.Trim().Length == 0) return null;
        try
        {
            _ = new Regex(pattern);
            return null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }

    private static Regex? Regex(string pattern)
    {
        if (pattern.Trim().Length == 0 || ValidatePattern(pattern) is not null) return null;
        return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    /// <summary>Parses <c>#RRGGBB</c> (or <c>RRGGBB</c>).</summary>
    public static RgbColor? ParseHex(string text)
    {
        var s = text.Trim().TrimStart('#');
        if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return null;
        return new RgbColor((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    // ------------------------------------------------------------------ configuration text (Config › Export / Import)

    /// <summary>Section of <see cref="ToConfigText"/>.</summary>
    public const string ConfigSection = "Mapper";

    /// <summary>
    /// The mapper configuration as text for Config › Export config (cMUD's own export format is not documented, so this
    /// is azMUD's): an INI <c>[Mapper]</c> section with the <see cref="Save"/> keys without their <c>azmud.mapper.</c>
    /// prefix, one <c>failure=</c> line per failure message. <see cref="FromConfigText"/> reads it back.
    /// </summary>
    public string ToConfigText()
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        Save(options);
        var text = new System.Text.StringBuilder();
        text.Append("; azMUD mapper configuration: room capture, failed moves, walking\r\n");
        text.Append('[').Append(ConfigSection).Append("]\r\n");
        foreach (var (key, value) in options)
        {
            var name = key[KeyPrefix.Length..];
            if (name == "failures")
                foreach (var failure in FailurePatterns.Where(p => p.Trim().Length > 0)) text.Append("failure=").Append(failure).Append("\r\n");
            else text.Append(name).Append('=').Append(value).Append("\r\n");
        }
        return text.ToString();
    }

    /// <summary>
    /// Reads a mapper configuration (<see cref="ToConfigText"/>'s <c>[Mapper]</c> section; <c>azmud.mapper.*</c> keys are
    /// accepted in any section) over <paramref name="baseline"/>: keys that are present override it. Returns null when the
    /// text has no mapper keys.
    /// </summary>
    public static MapperSettings? FromConfigText(string text, MapperSettings? baseline = null)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        (baseline ?? new MapperSettings()).Save(options);
        var section = "";
        var found = 0;
        List<string>? failures = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';') continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                section = line[1..^1].Trim();
                continue;
            }
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (key.StartsWith(KeyPrefix, StringComparison.OrdinalIgnoreCase)) key = key[KeyPrefix.Length..];
            else if (!string.Equals(section, ConfigSection, StringComparison.OrdinalIgnoreCase)) continue;
            key = key.ToLowerInvariant();
            found++;
            if (key == "failure") (failures ??= []).Add(value);
            else options[KeyPrefix + key] = value;
        }
        if (found == 0) return null;
        if (failures is not null) options[KeyPrefix + "failures"] = string.Join("\n", failures);
        return Load(options);
    }

    // ------------------------------------------------------------------ persistence

    /// <summary>Reads the settings from profile options (missing keys keep the defaults).</summary>
    public static MapperSettings Load(IReadOnlyDictionary<string, string> options)
    {
        var s = new MapperSettings();
        string? Get(string key) => options.TryGetValue(KeyPrefix + key, out var v) ? v : null;
        bool B(string key, bool d) => Get(key) is { } v ? v is "1" or "true" or "True" : d;
        int I(string key, int d) => int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : d;
        string S(string key, string d) => Get(key) ?? d;

        if (Enum.TryParse<RoomCaptureMethod>(Get("capture"), true, out var method)) s.CaptureMethod = method;
        s.CaptureName = B("capture.name", s.CaptureName);
        s.NameColor = S("capture.name.color", s.NameColor);
        s.NameLine = I("capture.name.line", s.NameLine);
        s.NamePattern = S("capture.name.pattern", s.NamePattern);
        s.NameAfterPrompt = B("capture.name.afterprompt", s.NameAfterPrompt);
        s.NameEndsWithPeriod = B("capture.name.period", s.NameEndsWithPeriod);
        s.NameProperCase = B("capture.name.propercase", s.NameProperCase);
        s.VnumPattern = S("capture.vnum.pattern", s.VnumPattern);
        s.CaptureDescription = B("capture.desc", s.CaptureDescription);
        s.ExitPattern = S("capture.exits.pattern", s.ExitPattern);
        s.ExitsBeforeDescription = B("capture.exits.first", s.ExitsBeforeDescription);
        s.MultiLineExits = B("capture.exits.multiline", s.MultiLineExits);
        s.ExitsInPrompt = B("capture.exits.prompt", s.ExitsInPrompt);
        s.ExitsInName = B("capture.exits.name", s.ExitsInName);
        s.PromptPattern = S("capture.prompt.pattern", s.PromptPattern);
        s.PromptChar = S("capture.prompt.char", s.PromptChar);
        s.AutoPromptDetect = B("capture.prompt.auto", s.AutoPromptDetect);
        s.BlankLineEndsParagraph = B("capture.prompt.blank", s.BlankLineEndsParagraph);
        if (Get("failures") is { } failures)
            s.FailurePatterns = failures.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (Enum.TryParse<WalkMode>(Get("walk"), true, out var walk)) s.WalkMode = walk;
        s.SlowWalkTimeoutMs = Math.Clamp(I("walk.timeout", s.SlowWalkTimeoutMs), 100, 600_000);
        s.TimeoutAbortsWalk = B("walk.timeoutaborts", s.TimeoutAbortsWalk);
        if (int.TryParse(Get("walk.burst"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var burst)) s.SafeWalkBurst = Math.Clamp(burst, 0, 1000);
        s.StopBeforeMaze = string.Equals(Get("walk.maze"), "Before", StringComparison.OrdinalIgnoreCase);
        s.UseVnumMatching = B("vnummatch", s.UseVnumMatching);
        if (Enum.TryParse<StepConfirmation>(Get("walk.confirm"), true, out var confirm) && Enum.IsDefined(confirm)) s.StepConfirmation = confirm;
        s.RecordVnumsWhileFollowing = B("vnumrecord", s.RecordVnumsWhileFollowing);
        s.UseCmudColors = B("cmudcolors", s.UseCmudColors);
        return s;
    }

    /// <summary>Writes the settings into profile options (every key, so edits survive a reload).</summary>
    public void Save(IDictionary<string, string> options)
    {
        void Put(string key, string value) => options[KeyPrefix + key] = value;
        string B(bool b) => b ? "1" : "0";
        string I(int n) => n.ToString(CultureInfo.InvariantCulture);
        Put("capture", CaptureMethod.ToString());
        Put("capture.name", B(CaptureName));
        Put("capture.name.color", NameColor);
        Put("capture.name.line", I(NameLine));
        Put("capture.name.pattern", NamePattern);
        Put("capture.name.afterprompt", B(NameAfterPrompt));
        Put("capture.name.period", B(NameEndsWithPeriod));
        Put("capture.name.propercase", B(NameProperCase));
        Put("capture.vnum.pattern", VnumPattern);
        Put("capture.desc", B(CaptureDescription));
        Put("capture.exits.pattern", ExitPattern);
        Put("capture.exits.first", B(ExitsBeforeDescription));
        Put("capture.exits.multiline", B(MultiLineExits));
        Put("capture.exits.prompt", B(ExitsInPrompt));
        Put("capture.exits.name", B(ExitsInName));
        Put("capture.prompt.pattern", PromptPattern);
        Put("capture.prompt.char", PromptChar);
        Put("capture.prompt.auto", B(AutoPromptDetect));
        Put("capture.prompt.blank", B(BlankLineEndsParagraph));
        Put("failures", string.Join("\n", FailurePatterns.Where(p => p.Trim().Length > 0)));
        if (WalkMode is { } w) Put("walk", w.ToString());
        else options.Remove(KeyPrefix + "walk");
        Put("walk.timeout", I(SlowWalkTimeoutMs));
        Put("walk.timeoutaborts", B(TimeoutAbortsWalk));
        if (SafeWalkBurst is { } burst) Put("walk.burst", I(burst));
        else options.Remove(KeyPrefix + "walk.burst");
        Put("walk.maze", StopBeforeMaze ? "Before" : "Inside");
        Put("vnummatch", B(UseVnumMatching));
        Put("walk.confirm", StepConfirmation.ToString());
        Put("vnumrecord", B(RecordVnumsWhileFollowing));
        Put("cmudcolors", B(UseCmudColors));
    }
}
