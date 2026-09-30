using System.Text.Json;
using System.Text.Json.Serialization;

namespace AMud.App.Services;

/// <summary>Application-wide UI preferences (per user, not per profile).</summary>
public sealed class AppPreferences
{
    public string FontFamily { get; set; } = PlatformInfo.DefaultMonospaceFont;
    public double FontSize { get; set; } = PlatformInfo.DefaultFontSize;
    public int ScrollbackLines { get; set; } = 20_000;
    public int HistorySize { get; set; } = 500;

    /// <summary>zMUD behaviour: after Enter the command stays in the box, selected, so typing replaces it.</summary>
    public bool KeepInputSelected { get; set; } = true;

    /// <summary>Show the live bottom of the output in a pane while scrolled back.</summary>
    public bool SplitScrollback { get; set; } = true;

    /// <summary>Jump to the bottom of the output when a command is sent.</summary>
    public bool ScrollToEndOnInput { get; set; } = true;

    /// <summary>Numeric keypad walks (KEY_PAD8 = north...) unless a macro overrides the key.</summary>
    public bool KeypadNavigation { get; set; } = true;

    /// <summary>Wrap at this column instead of the window width (0 = window width).</summary>
    public int WrapColumn { get; set; }

    public bool ShowSessionsOnStartup { get; set; } = true;

    /// <summary>Show the mapper as a side panel of the main window (View › Mapper Panel).</summary>
    public bool MapperDocked { get; set; }

    /// <summary>Width of the docked mapper panel, in pixels.</summary>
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
                return JsonSerializer.Deserialize(File.ReadAllText(path), PreferencesJsonContext.Default.AppPreferences) ?? new AppPreferences();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"aMUD: could not read preferences: {ex.Message}");
        }
        return new AppPreferences();
    }

    public void Save(AppPreferences preferences) =>
        AppPaths.WriteAllTextAtomic(path, JsonSerializer.Serialize(preferences, PreferencesJsonContext.Default.AppPreferences));
}

/// <summary>Source-generated serializer metadata for the preferences file (the published app is trimmed; reflection-based System.Text.Json is off).</summary>
[JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(AppPreferences))]
internal sealed partial class PreferencesJsonContext : JsonSerializerContext;
