using System.Text.Json;
using System.Text.Json.Serialization;

namespace AMud.App.Services;

/// <summary>Application-wide UI preferences (per user, not per profile).</summary>
public sealed class AppPreferences
{
    /// <summary>Preferences file format version; <see cref="JsonPreferencesStore"/> migrates older files.</summary>
    public const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>"Dark" (default: most MUDs assume a black background), "Light", or "System" (follow the OS).</summary>
    public string Theme { get; set; } = "Dark";

    public string FontFamily { get; set; } = PlatformInfo.DefaultMonospaceFont;
    public double FontSize { get; set; } = PlatformInfo.DefaultFontSize;
    public int ScrollbackLines { get; set; } = 20_000;
    public int HistorySize { get; set; } = 500;

    /// <summary>
    /// zMUD behaviour: after Enter the command stays in the box, selected, so typing replaces it. Off by default:
    /// Enter clears the command line.
    /// </summary>
    public bool KeepInputSelected { get; set; }

    /// <summary>Show the live bottom of the output in a pane while scrolled back.</summary>
    public bool SplitScrollback { get; set; } = true;

    /// <summary>Jump to the bottom of the output when a command is sent.</summary>
    public bool ScrollToEndOnInput { get; set; } = true;

    /// <summary>
    /// Show a hint when typed text expands an <c>@variable</c> that does not exist (<c>someone@example.com</c> sends
    /// <c>amud.com</c>, as in cMUD; <c>~@</c> sends a literal @). Off by default, as cMUD says nothing.
    /// </summary>
    public bool WarnUndefinedVariables { get; set; }

    /// <summary>The package editor's "Hide wizard by default": the Script Text tab comes first, not the Pattern Wizard.</summary>
    public bool HideScriptWizard { get; set; }

    /// <summary>Numeric keypad walks (KEY_PAD8 = north...) unless a macro overrides the key.</summary>
    public bool KeypadNavigation { get; set; } = true;

    /// <summary>Wrap at this column instead of the window width (0 = window width).</summary>
    public int WrapColumn { get; set; }

    /// <summary>Show the sessions list when no session is open: at startup and when the last session tab is closed.</summary>
    public bool ShowSessionsOnStartup { get; set; } = true;

    /// <summary>
    /// The map panel was last shown (View › Mapper): a session without a saved layout starts with the map docked at the
    /// right. Each session's layout file remembers the rest.
    /// </summary>
    public bool MapperDocked { get; set; }

    /// <summary>No longer used (the dock layout keeps the map's size); kept so older preference files round-trip.</summary>
    public double MapperPanelWidth { get; set; } = 380;

    public AppPreferences Clone() => (AppPreferences)MemberwiseClone();
}

public interface IPreferencesStore
{
    AppPreferences Load();
    void Save(AppPreferences preferences);
}

public sealed class JsonPreferencesStore(string path) : IPreferencesStore
{
    public JsonPreferencesStore() : this(AppPaths.PreferencesFile) { }

    public AppPreferences Load()
    {
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var preferences = JsonSerializer.Deserialize(json, PreferencesJsonContext.Default.AppPreferences) ?? new AppPreferences();
                // Files without a version predate it; a missing "Version" deserializes to the new default, so check the text.
                if (!json.Contains("\"Version\"", StringComparison.Ordinal)) preferences.Version = 1;
                return Migrate(preferences);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"aMUD: could not read preferences: {ex.Message}");
        }
        return new AppPreferences();
    }

    /// <summary>Brings preferences saved by an older version up to date.</summary>
    internal static AppPreferences Migrate(AppPreferences preferences)
    {
        // v1 wrote every default, including KeepInputSelected = true, so the new default would never apply.
        if (preferences.Version < 2) preferences.KeepInputSelected = false;
        preferences.Version = AppPreferences.CurrentVersion;
        return preferences;
    }

    public void Save(AppPreferences preferences) =>
        AppPaths.WriteAllTextAtomic(path, JsonSerializer.Serialize(preferences, PreferencesJsonContext.Default.AppPreferences));
}

/// <summary>Source-generated serializer metadata for the preferences file (the published app is trimmed; reflection-based System.Text.Json is off).</summary>
[JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(AppPreferences))]
internal sealed partial class PreferencesJsonContext : JsonSerializerContext;
