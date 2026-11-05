using System.Globalization;
using AzMud.App.Services;
using AzMud.Core.Model;
using AzMud.Core.Text;

namespace AzMud.App.Preferences;

/// <summary>Where an effective value comes from.</summary>
public enum PreferenceSource
{
    /// <summary>The built-in default.</summary>
    Default,
    /// <summary>The application-wide ("All sessions") value.</summary>
    AllSessions,
    /// <summary>The session's own value.</summary>
    Session,
}

/// <summary>A change to one preference: the new value (null = back to the inherited value or the default).</summary>
/// <param name="Profile">The session whose value changes, or null for the application-wide value.</param>
public sealed record PreferenceEdit(PreferenceDefinition Definition, Profile? Profile, string? Value);

/// <summary>Raised after preferences changed.</summary>
public sealed class PreferencesChangedEventArgs(Profile? profile, IReadOnlyCollection<PreferenceDefinition> definitions) : EventArgs
{
    /// <summary>The session whose values changed, or null when application-wide values changed (every session without its own value).</summary>
    public Profile? Profile { get; } = profile;

    public IReadOnlyCollection<PreferenceDefinition> Definitions { get; } = definitions;

    /// <summary>The consumers concerned.</summary>
    public PreferenceTarget Targets { get; } = definitions.Aggregate(PreferenceTarget.None, (t, d) => t | d.Target);

    /// <summary>True when the change concerns <paramref name="profile"/> (its own values, or the application-wide ones).</summary>
    public bool Affects(Profile? profile) => Profile is null || ReferenceEquals(Profile, profile);

    public bool Contains(string id) => Definitions.Any(d => d.Answers(id));
}

/// <summary>
/// The preferences' values: the application-wide ones in <see cref="AppPreferences"/> and the per-session ones in each
/// profile, with the session's value falling back to the application's and then to the built-in default (cMUD's
/// global and inherited local preferences). Changes raise <see cref="Changed"/>, so every consumer applies them live;
/// <c>%pref</c> reads and writes them under cMUD's names (<see cref="Script"/>).
/// </summary>
public sealed class PreferenceService
{
    /// <summary>Profile option marking a profile whose options were brought up to the registry (<see cref="MigrateProfile"/>).</summary>
    public const string ProfileVersionKey = "azmud.prefs.version";

    /// <summary>
    /// The ids azMUD's UI handled before the registry. They were applied application-wide, but <c>%pref</c> also left a
    /// copy in the profile (<c>pref.&lt;id&gt;</c>); now that the key is a per-session value, those stale copies are removed.
    /// </summary>
    internal static readonly string[] LegacyAppWideScriptIds =
    [
        "OutputFontName", "FontName", "OutputFontSize", "FontSize", "ScrollBack", "ScrollbackLines", "BufferSize",
        "SplitScroll", "SplitScrollback", "KeepSelected", "KeepInput", "KeypadNav", "Keypad", "HistorySize", "CmdHistory",
        "ScrollOnInput", "ScrollOnEnter", "ScrollToEndOnInput",
    ];

    public PreferenceService(AppPreferences app, PreferenceCatalog? catalog = null)
    {
        App = app;
        Catalog = catalog ?? PreferenceCatalog.Default;
        ColorSchemes = new ColorSchemeLibrary(app, Catalog);
    }

    public PreferenceCatalog Catalog { get; }

    /// <summary>The colour schemes (built in and saved); setting <c>Scheme</c> applies one.</summary>
    public ColorSchemeLibrary ColorSchemes { get; }

    /// <summary>The application-wide values (the preferences file).</summary>
    public AppPreferences App { get; }

    /// <summary>Saves the application-wide values (set by the shell).</summary>
    public Action? SaveApp { get; set; }

    /// <summary>Saves a changed profile (set by the shell: the background save).</summary>
    public Action<Profile>? SaveProfile { get; set; }

    /// <summary>Raised after values changed (once per <see cref="Set"/> or <see cref="Apply"/> and profile).</summary>
    public event EventHandler<PreferencesChangedEventArgs>? Changed;

    // ------------------------------------------------------------------ reading

    public PreferenceDefinition Definition(string id) => Catalog[id];

    /// <summary>The effective value for <paramref name="profile"/> (null: the application-wide value).</summary>
    public string Get(PreferenceDefinition d, Profile? profile) => Resolve(d, profile).Value;

    public string Get(string id, Profile? profile) => Get(Catalog[id], profile);

    /// <summary>The effective value and where it comes from.</summary>
    public (string Value, PreferenceSource Source) Resolve(PreferenceDefinition d, Profile? profile)
    {
        if (profile is not null && d.HasProfileValue && Stored(d, profile) is { } own) return (own, PreferenceSource.Session);
        if (d.HasAppValue && Stored(d, null) is { } app)
            return (app, string.Equals(app, d.Default, StringComparison.Ordinal) ? PreferenceSource.Default : PreferenceSource.AllSessions);
        return (d.Default, PreferenceSource.Default);
    }

    /// <summary>
    /// The value stored at one level (the session's when <paramref name="profile"/> is set, else the application's), or
    /// null when that level has none. Values that are not valid any more read as none.
    /// </summary>
    public string? Stored(PreferenceDefinition d, Profile? profile)
    {
        string? raw;
        if (profile is not null) raw = d.HasProfileValue ? d.ProfileStorage?.Get(profile) : null;
        else raw = d.HasAppValue ? d.AppStorage?.Get(App) : null;
        return raw is null ? null : d.Normalize(raw);
    }

    /// <summary>What the session inherits: the application-wide value (or the default for session-only preferences).</summary>
    public string Inherited(PreferenceDefinition d) => d.HasAppValue && Stored(d, null) is { } app ? app : d.Default;

    public bool GetBool(string id, Profile? profile) => Get(id, profile) == "1";

    public int GetInt(string id, Profile? profile) =>
        int.TryParse(Get(id, profile), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : int.Parse(Catalog[id].Default, CultureInfo.InvariantCulture);

    public double GetDouble(string id, Profile? profile) =>
        double.TryParse(Get(id, profile), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0;

    /// <summary>A colour preference, or null when it is empty (the theme's).</summary>
    public RgbColor? GetColor(string id, Profile? profile) => PreferenceValues.ParseColor(Get(id, profile));

    // ------------------------------------------------------------------ writing

    /// <summary>
    /// Sets one value: the session's (<paramref name="profile"/>) or the application-wide one (null). A null
    /// <paramref name="value"/> removes it, so the session inherits again (or the application value is the default).
    /// Application-wide preferences ignore the profile; session-only ones need it. Returns false for an invalid value.
    /// </summary>
    public bool Set(PreferenceDefinition d, Profile? profile, string? value) => Apply([new PreferenceEdit(d, profile, value)]);

    public bool Set(string id, Profile? profile, string? value) => Set(Catalog[id], profile, value);

    /// <summary>Applies several edits, then saves and raises <see cref="Changed"/> once per level. False if any value was invalid (the valid ones apply).</summary>
    public bool Apply(IEnumerable<PreferenceEdit> edits)
    {
        edits = ExpandSchemes(edits);
        var ok = true;
        var changed = new Dictionary<Profile, List<PreferenceDefinition>>(ReferenceEqualityComparer.Instance);
        var appChanged = new List<PreferenceDefinition>();
        foreach (var edit in edits)
        {
            var d = edit.Definition;
            var profile = d.Scope == PreferenceScope.App ? null : edit.Profile;
            if (profile is null && d.Scope == PreferenceScope.Profile) { ok = false; continue; }
            string? value = null;
            if (edit.Value is not null)
            {
                if (d.Check(edit.Value) is not null) { ok = false; continue; }
                value = d.Normalize(edit.Value);
            }
            // Session-only values at their default are removed (nothing inherits them); so are application values at the default.
            if (value is not null && string.Equals(value, d.Default, StringComparison.Ordinal) && (profile is null || d.Scope == PreferenceScope.Profile))
                value = null;
            var before = Stored(d, profile);
            if (profile is null)
            {
                d.AppStorage?.Set(App, value);
                if (!string.Equals(before, Stored(d, null), StringComparison.Ordinal) && !appChanged.Contains(d)) appChanged.Add(d);
            }
            else
            {
                d.ProfileStorage?.Set(profile, value);
                if (!string.Equals(before, Stored(d, profile), StringComparison.Ordinal))
                {
                    if (!changed.TryGetValue(profile, out var list)) changed[profile] = list = [];
                    if (!list.Contains(d)) list.Add(d);
                }
            }
        }
        if (appChanged.Count > 0)
        {
            SaveApp?.Invoke();
            Changed?.Invoke(this, new PreferencesChangedEventArgs(null, appChanged));
        }
        foreach (var (profile, list) in changed)
        {
            SaveProfile?.Invoke(profile);
            Changed?.Invoke(this, new PreferencesChangedEventArgs(profile, list));
        }
        return ok;
    }

    /// <summary>
    /// A <c>Scheme</c> edit naming a known scheme brings the scheme's colours with it (at the same level, before it), as
    /// choosing a scheme in cMUD sets its colours. An unknown name is stored as it is and changes no colour.
    /// </summary>
    private IEnumerable<PreferenceEdit> ExpandSchemes(IEnumerable<PreferenceEdit> edits)
    {
        foreach (var edit in edits)
        {
            if (edit.Definition.Id == ColorSchemeLibrary.SchemeId && edit.Value is { } name && ColorSchemes.Find(name) is { } scheme)
            {
                foreach (var colour in ColorSchemes.Edits(scheme, edit.Profile)) yield return colour;
                yield return edit with { Value = scheme.Name };
            }
            else yield return edit;
        }
    }

    /// <summary>
    /// Raises <see cref="Changed"/> for values changed behind the registry's back (View › Sounds, the font size keys,
    /// #DEFAULT): consumers re-apply them.
    /// </summary>
    public void NotifyChanged(Profile? profile, params string[] ids) =>
        Changed?.Invoke(this, new PreferencesChangedEventArgs(profile, ids.Select(i => Catalog[i]).ToList()));

    // ------------------------------------------------------------------ %pref

    /// <summary>
    /// <c>%pref(name[, value])</c> for the session <paramref name="profile"/>: the value before the change, or null when
    /// no preference has that name (the script engine then handles it). A new value goes where cMUD puts it: an
    /// application-wide preference's to the application, any other to the session (cMUD's current window), so it is
    /// saved with the session and applied again when it opens. An invalid value changes nothing.
    /// </summary>
    public string? Script(Profile? profile, string name, string? value)
    {
        if (Catalog.Find(name) is not { } d) return null;
        var previous = Get(d, profile);
        if (d.Kind == PreferenceKind.Char)
        {
            // Scripts see a character preference as its character code, as cMUD 3.34 does (%pref(iComChar) is 35);
            // a value that is not a code leaves it as it is.
            previous = previous is { Length: > 0 } p ? ((int)p[0]).ToString(System.Globalization.CultureInfo.InvariantCulture) : previous;
            value = int.TryParse(value, out var code) && code is > 0 and <= char.MaxValue ? ((char)code).ToString() : null;
        }
        if (value is not null)
        {
            var target = d.Scope == PreferenceScope.App ? null : profile;
            if (target is not null || d.Scope != PreferenceScope.Profile) Set(d, target, value);
        }
        return previous;
    }

    // ------------------------------------------------------------------ migration

    /// <summary>
    /// Brings a profile's options up to the registry (once; returns true when something changed): the copies
    /// <c>%pref</c> left of the preferences the UI used to apply application-wide are removed, since the key now holds a
    /// per-session value. Every other stored value (<c>pref.*</c>, <c>azmud.mapper.*</c>, <c>azmud.gmcp.*</c>,
    /// <c>azmud.sounds</c>, <see cref="Profile.Syntax"/>) is already where the registry reads it.
    /// </summary>
    public static bool MigrateProfile(Profile profile)
    {
        if (profile.Options.ContainsKey(ProfileVersionKey)) return false;
        foreach (var id in LegacyAppWideScriptIds) profile.Options.Remove("pref." + id);
        profile.Options[ProfileVersionKey] = "1";
        return true;
    }
}
