using System.Text;
using AzMud.App.Services;
using AzMud.Client.Ansi;
using AzMud.Core.Model;
using AzMud.Core.Text;

namespace AzMud.App.Preferences;

/// <summary>
/// A named colour scheme (cMUD's Preferences › Colors › Schemes): values for the colour preferences
/// (<see cref="ColorSchemeLibrary.SchemeIds"/>). A value the scheme does not name keeps the preference's default.
/// </summary>
public sealed record ColorScheme(string Name, IReadOnlyDictionary<string, string> Values, bool IsBuiltIn, string Description = "")
{
    /// <summary>The scheme's value for <paramref name="d"/> (its default when the scheme does not name it).</summary>
    public string ValueFor(PreferenceDefinition d) => Values.TryGetValue(d.Id, out var v) ? v : d.Default;

    /// <summary>Schemes are identified by name (any case), so a list of them finds the one a value names.</summary>
    public bool Equals(ColorScheme? other) => other is not null && string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Name);
}

/// <summary>
/// The colour schemes a user can pick in Preferences › Styles › Schemes (or with <c>%pref(Scheme, name)</c>): the
/// built-in ones (<see cref="BuiltIn"/>) and the ones saved under a name, which are application-wide and kept in the
/// preferences file (<c>Values["ColorScheme:&lt;name&gt;"]</c>).
/// </summary>
/// <remarks>
/// cMUD offers VT100 (green on black), ANSI (silver on black, its default) and Windows (black on white), plus
/// "User-defined" once any colour is changed. Its exact VT100 green and its default message and echo colours are not
/// documented; the values here are the documented ones where there are any (silver on black, the Windows console
/// palette) and otherwise azMUD's.
/// </remarks>
public sealed class ColorSchemeLibrary(AppPreferences app, PreferenceCatalog catalog)
{
    /// <summary>The key prefix of saved schemes in <see cref="AppPreferences.Values"/>.</summary>
    public const string UserPrefix = "ColorScheme:";

    /// <summary>The scheme preference (cMUD's <c>Scheme</c>).</summary>
    public const string SchemeId = "Scheme";

    /// <summary>azMUD's default scheme: the dark theme's colours.</summary>
    public const string DefaultName = "azMUD Dark";

    /// <summary>cMUD's default scheme (its ANSI scheme).</summary>
    public const string CmudName = "cMUD default";

    /// <summary>The preferences a scheme sets.</summary>
    public static IReadOnlyList<string> SchemeIds { get; } =
    [
        "DefColor", "DefBackColor", "MessageColor", "CommandColor", "HighlightColor", "StatusColor", "StatusBackColor",
        .. Enumerable.Range(0, 16).Select(i => $"ForeCol{i}"),
        .. Enumerable.Range(0, 8).Select(i => $"BackCol{i}"),
    ];

    /// <summary>The built-in schemes: azMUD's dark theme, cMUD's default (ANSI), cMUD's VT100 and Windows schemes.</summary>
    public static IReadOnlyList<ColorScheme> BuiltIn { get; } =
    [
        new(DefaultName, new Dictionary<string, string>(), true,
            "azMUD's defaults: the theme's text and background, the zMUD palette, blue messages and a yellow echo."),
        new(CmudName, Palette(new Dictionary<string, string>
        {
            ["DefColor"] = "#C0C0C0", ["DefBackColor"] = "#000000", ["StatusColor"] = "#000000", ["StatusBackColor"] = "#C0C0C0",
        }), true, "cMUD's default (its ANSI scheme): silver on black, the Windows console palette."),
        new("VT100", Palette(new Dictionary<string, string>
        {
            ["DefColor"] = "#00C000", ["DefBackColor"] = "#000000", ["StatusColor"] = "#00C000", ["StatusBackColor"] = "#000000",
        }), true, "Green on black, as on a VT100 terminal."),
        new("Windows", Palette(new Dictionary<string, string>
        {
            ["DefColor"] = "#000000", ["DefBackColor"] = "#FFFFFF", ["MessageColor"] = "#0000FF", ["CommandColor"] = "#808000",
            ["StatusColor"] = "#000000", ["StatusBackColor"] = "#F0F0F0",
        }), true, "Black on white, as in Windows programs."),
    ];

    /// <summary>Adds the Windows console palette (cMUD's ANSI colours) to a scheme's values.</summary>
    private static Dictionary<string, string> Palette(Dictionary<string, string> values)
    {
        for (var ansi = 0; ansi < 16; ansi++) values[$"ForeCol{PreferenceCatalog.DosOfAnsi(ansi)}"] = AnsiPalette.ZMud[ansi].ToHex();
        for (var ansi = 0; ansi < 8; ansi++) values[$"BackCol{PreferenceCatalog.DosOfAnsi(ansi)}"] = AnsiPalette.ZMud[ansi].ToHex();
        return values;
    }

    /// <summary>Every scheme: the built-in ones, then the saved ones by name.</summary>
    public IReadOnlyList<ColorScheme> All =>
        [.. BuiltIn, .. app.Values.Where(kv => kv.Key.StartsWith(UserPrefix, StringComparison.Ordinal))
            .Select(kv => new ColorScheme(kv.Key[UserPrefix.Length..], Decode(kv.Value), false))
            .Where(s => BuiltIn.All(b => !string.Equals(b.Name, s.Name, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>The scheme called <paramref name="name"/> (any case; "ANSI" is cMUD's default), or null.</summary>
    public ColorScheme? Find(string? name)
    {
        var n = name?.Trim() ?? "";
        if (n.Length == 0) return null;
        if (string.Equals(n, "ANSI", StringComparison.OrdinalIgnoreCase) || string.Equals(n, "cMUD", StringComparison.OrdinalIgnoreCase)) n = CmudName;
        if (string.Equals(n, "azMUD", StringComparison.OrdinalIgnoreCase)) n = DefaultName;
        return All.FirstOrDefault(s => string.Equals(s.Name, n, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Saves the colours <paramref name="value"/> gives (the effective ones, usually) as a scheme called
    /// <paramref name="name"/>, replacing a saved scheme of that name. Built-in names cannot be reused. Null when the name
    /// is empty or built in.
    /// </summary>
    public ColorScheme? Save(string name, Func<PreferenceDefinition, string> value)
    {
        name = name.Trim();
        if (name.Length == 0 || name.Contains(';') || BuiltIn.Any(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase))) return null;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var id in SchemeIds)
            if (catalog.Find(id) is { } d) values[id] = value(d);
        foreach (var key in app.Values.Keys.Where(k => string.Equals(k, UserPrefix + name, StringComparison.OrdinalIgnoreCase)).ToList())
            app.Values.Remove(key);
        app.Values[UserPrefix + name] = Encode(values);
        return new ColorScheme(name, values, false);
    }

    /// <summary>Deletes a saved scheme; built-in ones stay.</summary>
    public bool Delete(string name)
    {
        var key = app.Values.Keys.FirstOrDefault(k => string.Equals(k, UserPrefix + name.Trim(), StringComparison.OrdinalIgnoreCase));
        return key is not null && app.Values.Remove(key);
    }

    /// <summary>The edits that apply <paramref name="scheme"/> to a session (or to All sessions when null).</summary>
    public IEnumerable<PreferenceEdit> Edits(ColorScheme scheme, Profile? profile)
    {
        foreach (var id in SchemeIds)
            if (catalog.Find(id) is { } d) yield return new PreferenceEdit(d, profile, scheme.ValueFor(d));
    }

    private static string Encode(IReadOnlyDictionary<string, string> values)
    {
        var sb = new StringBuilder();
        foreach (var (id, value) in values)
        {
            if (sb.Length > 0) sb.Append(';');
            sb.Append(id).Append('=').Append(value);
        }
        return sb.ToString();
    }

    private static Dictionary<string, string> Decode(string text)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq > 0) values[part[..eq]] = part[(eq + 1)..];
        }
        return values;
    }

    /// <summary>A colour value of a scheme as a colour, or null for "the theme's".</summary>
    public static RgbColor? Color(string value) => PreferenceValues.ParseColor(value);
}
