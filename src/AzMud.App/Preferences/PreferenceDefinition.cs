using System.Globalization;
using AzMud.App.Services;
using AzMud.Core.Model;
using AzMud.Core.Text;

namespace AzMud.App.Preferences;

/// <summary>Where a preference's value lives (cMUD's global and local preferences).</summary>
public enum PreferenceScope
{
    /// <summary>Application-wide only (cMUD's global INI preferences): the app preferences file.</summary>
    App,

    /// <summary>
    /// Per session with an application-wide default (cMUD's inherited local preferences): a session's value, when it
    /// has one, else the "All sessions" value, else the built-in default.
    /// </summary>
    ProfileWithAppDefault,

    /// <summary>Per session only (the session's own configuration, such as the mapper or the special characters).</summary>
    Profile,
}

/// <summary>The kind of value, which picks the editor in the Preferences window and how values are normalised.</summary>
public enum PreferenceKind
{
    Bool,
    Integer,
    Text,
    MultilineText,
    Choice,
    Color,
    Font,
    Char,
    /// <summary>A colour scheme's name (the Preferences window offers the built-in and saved schemes).</summary>
    Scheme,
}

/// <summary>Which consumers must re-apply the preferences when one changes.</summary>
[Flags]
public enum PreferenceTarget
{
    None = 0,
    /// <summary>The app theme.</summary>
    Theme = 1 << 0,
    /// <summary>The output's font, scrollback, wrapping and default colours.</summary>
    Output = 1 << 1,
    /// <summary>The ANSI palette and attribute mapping (the session's parser).</summary>
    Colors = 1 << 2,
    /// <summary>The command line (history, completion, keep selected).</summary>
    CommandLine = 1 << 3,
    /// <summary>The script engine (special characters, zMUD compatibility, tick timer, hints).</summary>
    Scripting = 1 << 4,
    /// <summary>The telnet and protocol options (most take effect on the next connection).</summary>
    Protocols = 1 << 5,
    /// <summary>GMCP (the profile's GMCP settings).</summary>
    Gmcp = 1 << 6,
    /// <summary>The mapper (room capture, walking, colours).</summary>
    Mapper = 1 << 7,
    /// <summary>Sounds and MSP.</summary>
    Sound = 1 << 8,
    /// <summary>Logging.</summary>
    Logging = 1 << 9,
    /// <summary>App behaviour read when needed (startup, the package editor).</summary>
    App = 1 << 10,
    /// <summary>The connection (auto-reconnect), read when the connection drops.</summary>
    Connection = 1 << 11,
    /// <summary>The status bar, status window and timers (MXP gauges and stats, the connection and tick timers, their colours).</summary>
    StatusBar = 1 << 12,
    /// <summary>The button bars (their edges, the default button size, docked or fixed).</summary>
    Buttons = 1 << 13,
    All = ~0,
}

/// <summary>When a changed value is seen.</summary>
public enum PreferenceTiming
{
    /// <summary>At once.</summary>
    Immediately,
    /// <summary>For text that arrives from now on (colours are resolved as text is received).</summary>
    NewText,
    /// <summary>On the next connection (telnet negotiation).</summary>
    NextConnection,
    /// <summary>When the thing it configures is next opened (a log, a window).</summary>
    NextUse,
}

/// <summary>One choice of a <see cref="PreferenceKind.Choice"/> preference: the stored value and its caption.</summary>
public sealed record PreferenceChoice(string Value, string Caption)
{
    public override string ToString() => Caption;
}

/// <summary>Reads and writes a preference's application-wide value in <see cref="AppPreferences"/>.</summary>
/// <param name="Get">The stored value, or null when there is none (the built-in default applies).</param>
/// <param name="Set">Stores a canonical value; null removes it (back to the built-in default).</param>
public sealed record AppSlot(Func<AppPreferences, string?> Get, Action<AppPreferences, string?> Set)
{
    /// <summary>A value in <see cref="AppPreferences.Values"/> under <paramref name="key"/>.</summary>
    public static AppSlot Value(string key) => new(
        p => p.Values.TryGetValue(key, out var v) ? v : null,
        (p, v) =>
        {
            if (v is null) p.Values.Remove(key);
            else p.Values[key] = v;
        });
}

/// <summary>Reads and writes a preference's per-session value in a <see cref="Profile"/>.</summary>
/// <param name="Get">The session's value, or null when it has none (it inherits).</param>
/// <param name="Set">Stores a canonical value; null removes it.</param>
public sealed record ProfileSlot(Func<Profile, string?> Get, Action<Profile, string?> Set)
{
    /// <summary>A value in <see cref="Profile.Options"/> under <paramref name="key"/>.</summary>
    public static ProfileSlot Option(string key) => new(
        p => p.Options.TryGetValue(key, out var v) ? v : null,
        (p, v) =>
        {
            if (v is null) p.Options.Remove(key);
            else p.Options[key] = v;
        });
}

/// <summary>
/// A button next to a preference's editor that proposes a value (the mapper's "use the last room's colour"). The value
/// comes from whoever opens the Preferences window (<see cref="PreferencesContext.Suggestions"/>), since it depends on
/// the running session.
/// </summary>
public sealed record PreferenceSuggestion(string Caption);

/// <summary>
/// A page of the Preferences window whose options moved to Map Preferences: what it says, and the Map Preferences page
/// its button opens ("Category/Page"; null: the first).
/// </summary>
public sealed record PreferenceLink(string Text, string Caption, string? Target);

/// <summary>
/// One preference: its identity (the cMUD <c>%pref</c> ID where cMUD has one), where the Preferences window shows it,
/// its type and default, its scope and storage, and which consumers apply it.
/// </summary>
public sealed record PreferenceDefinition
{
    public PreferenceDefinition(string id, string category, string page, string label, PreferenceKind kind, string defaultValue)
    {
        Id = id;
        Category = category;
        Page = page;
        Label = label;
        Kind = kind;
        Default = defaultValue;
    }

    /// <summary>The registry id and <c>%pref</c> name (cMUD's ID when <see cref="IsCmud"/>).</summary>
    public string Id { get; }

    /// <summary>The id comes from cMUD's <c>%pref</c> list (otherwise it is azMUD's own).</summary>
    public bool IsCmud { get; init; }

    /// <summary>Other names <c>%pref</c> accepts (older azMUD ids, cMUD synonyms).</summary>
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /// <summary>Top-level category in the Preferences window's tree.</summary>
    public string Category { get; }

    /// <summary>Page under the category.</summary>
    public string Page { get; }

    public string Label { get; }

    /// <summary>What it does (shown under the editor, searched).</summary>
    public string Help { get; init; } = "";

    public PreferenceKind Kind { get; }

    /// <summary>The built-in default, canonical.</summary>
    public string Default { get; }

    /// <summary>Range of <see cref="PreferenceKind.Integer"/> values.</summary>
    public int Min { get; init; } = int.MinValue;

    public int Max { get; init; } = int.MaxValue;

    /// <summary>Spin-box step for integers.</summary>
    public int Step { get; init; } = 1;

    /// <summary>A unit shown after an integer editor ("ms", "lines").</summary>
    public string? Unit { get; init; }

    /// <summary>The choices of a <see cref="PreferenceKind.Choice"/> preference.</summary>
    public IReadOnlyList<PreferenceChoice> Choices { get; init; } = [];

    /// <summary>A colour or text preference may be empty (colours: "use the theme's").</summary>
    public bool AllowEmpty { get; init; }

    /// <summary>Placeholder text for an empty text or colour editor.</summary>
    public string? Placeholder { get; init; }

    public PreferenceScope Scope { get; init; } = PreferenceScope.App;

    public PreferenceTarget Target { get; init; }

    public PreferenceTiming Timing { get; init; } = PreferenceTiming.Immediately;

    /// <summary>Not listed in the Preferences window (an alias with other semantics, reachable through <c>%pref</c>).</summary>
    public bool Hidden { get; init; }

    /// <summary>
    /// Listed in the Preferences window only while this optional feature is there (<see cref="PreferenceCatalog.ClaudeFeature"/>:
    /// the Claude Code CLI); null for always. <c>%pref</c> reads and writes it either way.
    /// </summary>
    public string? Feature { get; init; }

    /// <summary>
    /// The mapper's: edited in Map Preferences (<see cref="Category"/> and <see cref="Page"/> are its tab, see
    /// <see cref="MapPreferenceCatalog"/>), not in the Preferences window. <c>%pref</c> reads and writes it as any other.
    /// </summary>
    public bool MapPreference { get; init; }

    /// <summary>The application-wide value (<see cref="PreferenceScope.App"/>, <see cref="PreferenceScope.ProfileWithAppDefault"/>).</summary>
    public AppSlot? AppStorage { get; init; }

    /// <summary>The per-session value (<see cref="PreferenceScope.ProfileWithAppDefault"/>, <see cref="PreferenceScope.Profile"/>).</summary>
    public ProfileSlot? ProfileStorage { get; init; }

    /// <summary>Extra validation of a normalised value: an error message, or null when it is fine.</summary>
    public Func<string, string?>? Validate { get; init; }

    /// <summary>A button proposing a value (see <see cref="PreferenceSuggestion"/>).</summary>
    public PreferenceSuggestion? Suggestion { get; init; }

    /// <summary>Extra words the search matches (synonyms, the storage key).</summary>
    public string Keywords { get; init; } = "";

    /// <summary>A password: masked in the Preferences window and kept in the credential store (<see cref="PreferenceSecrets"/>).</summary>
    public bool IsSecret { get; init; }

    public bool HasAppValue => Scope != PreferenceScope.Profile;

    public bool HasProfileValue => Scope != PreferenceScope.App;

    /// <summary>The name a script uses: <c>%pref(Id)</c>.</summary>
    public string ScriptName => Id;

    /// <summary>True when <paramref name="name"/> is <see cref="Id"/> or one of the <see cref="Aliases"/> (case-insensitive).</summary>
    public bool Answers(string name) =>
        string.Equals(Id, name, StringComparison.OrdinalIgnoreCase) || Aliases.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The canonical form of <paramref name="raw"/> (booleans <c>1</c>/<c>0</c>, integers clamped to the range, colours
    /// <c>#RRGGBB</c>, the choice's stored value), or null when it is not a valid value.
    /// </summary>
    public string? Normalize(string? raw)
    {
        if (raw is null) return null;
        var text = Kind is PreferenceKind.MultilineText or PreferenceKind.Text ? raw : raw.Trim();
        switch (Kind)
        {
            case PreferenceKind.Bool:
                return PreferenceValues.ParseBool(text) is { } b ? (b ? "1" : "0") : null;
            case PreferenceKind.Integer:
                if (text.Length == 0) return AllowEmpty ? "" : null; // empty: "not set" (e.g. the map's own value applies)
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || double.IsNaN(d)) return null;
                var n = (long)Math.Round(d);
                return Math.Clamp(n, Min, Max).ToString(CultureInfo.InvariantCulture);
            case PreferenceKind.Choice:
                var choice = Choices.FirstOrDefault(c => string.Equals(c.Value, text, StringComparison.OrdinalIgnoreCase))
                             ?? Choices.FirstOrDefault(c => string.Equals(c.Caption, text, StringComparison.OrdinalIgnoreCase));
                if (choice is null && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < Choices.Count)
                    choice = Choices[index];
                return choice?.Value;
            case PreferenceKind.Color:
                if (text.Length == 0) return AllowEmpty ? "" : null;
                return PreferenceValues.ParseColor(text) is { } c ? c.ToHex() : null;
            case PreferenceKind.Char:
                if (text.Length == 0) return AllowEmpty ? "" : null;
                return text[..1];
            case PreferenceKind.Font:
                return text.Length == 0 ? (AllowEmpty ? "" : null) : text;
            case PreferenceKind.Text or PreferenceKind.Scheme:
                var trimmed = text.Trim();
                return trimmed.Length == 0 && !AllowEmpty ? null : trimmed;
            case PreferenceKind.MultilineText:
                return string.Join("\n", text.ReplaceLineEndings("\n").Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0));
            default:
                return text;
        }
    }

    /// <summary>An error for <paramref name="raw"/> (not a valid value, or <see cref="Validate"/>'s message), or null.</summary>
    public string? Check(string? raw)
    {
        var value = Normalize(raw);
        if (value is null)
            return Kind switch
            {
                PreferenceKind.Integer => $"Enter a whole number from {Min} to {Max}.",
                PreferenceKind.Color => "Enter a colour: #RRGGBB or a colour name.",
                PreferenceKind.Bool => "Enter 1 or 0.",
                PreferenceKind.Choice => "Pick one of the choices.",
                _ => "A value is required.",
            };
        return Validate?.Invoke(value);
    }

    public override string ToString() => $"{Id} ({Category} › {Page})";

    // Identity: a definition is one preference (the record form is for `with` in the catalog).
    public bool Equals(PreferenceDefinition? other) => ReferenceEquals(this, other);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Id);
}

/// <summary>Parsing and formatting of preference values.</summary>
public static class PreferenceValues
{
    /// <summary>1/0, true/false, yes/no, on/off; cMUD's -1 is true. Null when it is none of those.</summary>
    public static bool? ParseBool(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "1" or "-1" or "true" or "yes" or "on" => true,
        "0" or "false" or "no" or "off" or "" => false,
        _ => null,
    };

    /// <summary>
    /// <c>#RRGGBB</c>, <c>#RGB</c>, <c>RRGGBB</c>, a colour name (<c>red</c>, <c>silver</c>) or a number: cMUD's
    /// Delphi <c>TColor</c> (<c>$00BBGGRR</c>). Null when it is none of those.
    /// </summary>
    public static RgbColor? ParseColor(string? text)
    {
        var s = text?.Trim() ?? "";
        if (s.Length == 0) return null;
        if (s.StartsWith('#')) return s.Length is 4 or 7 && s[1..].All(Uri.IsHexDigit) ? RgbColor.FromHex(s) : null;
        if (s.Length == 6 && s.All(Uri.IsHexDigit)) return RgbColor.FromHex(s);
        if (s.StartsWith('$') && int.TryParse(s[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var delphi))
            return FromTColor(delphi);
        if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number >= 0)
            return FromTColor(number);
        if (Avalonia.Media.Color.TryParse(s, out var named)) return new RgbColor(named.R, named.G, named.B);
        return null;
    }

    private static RgbColor FromTColor(int value) => new((byte)(value & 0xFF), (byte)((value >> 8) & 0xFF), (byte)((value >> 16) & 0xFF));

    public static string Bool(bool value) => value ? "1" : "0";

    public static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
