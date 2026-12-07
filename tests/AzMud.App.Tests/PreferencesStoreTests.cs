using System.Reflection;
using System.Text.Json.Nodes;
using AzMud.App.Services;
using AzMud.App.Tests.Support;

namespace AzMud.App.Tests;

/// <summary>
/// <see cref="JsonPreferencesStore"/> serializes with the source-generated <c>PreferencesJsonContext</c> (the published
/// app is trimmed, so reflection-based System.Text.Json is switched off there).
/// </summary>
public class PreferencesStoreTests
{
    [Fact]
    public void RoundTrip_KeepsEveryProperty()
    {
        using var dir = new TempDir();
        var store = new JsonPreferencesStore(dir.File("preferences.json"));
        var prefs = new AppPreferences
        {
            FontFamily = "Menlo", FontSize = 15.5, ScrollbackLines = 1234, HistorySize = 42, KeepInputSelected = false,
            SplitScrollback = false, ScrollToEndOnInput = false, KeypadNavigation = false, WrapColumn = 80,
            ShowSessionsOnStartup = false, MapperDocked = true, MapperPanelWidth = 512.25,
            Values = { ["ForeCol4"] = "#FF0000", ["DoMXP"] = "0" },
            OpenSessions = ["Aardwolf", "Achaea\toffline"], ActiveSession = 1,
        };
        store.Save(prefs);
        var loaded = store.Load();
        static bool Same(object? a, object? b) =>
            a is System.Collections.IEnumerable x and not string && b is System.Collections.IEnumerable y
                ? x.Cast<object>().SequenceEqual(y.Cast<object>())
                : Equals(a, b);
        foreach (var p in typeof(AppPreferences).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.Name != nameof(AppPreferences.Values)))
            Assert.True(Same(p.GetValue(prefs), p.GetValue(loaded)), $"{p.Name}: saved {p.GetValue(prefs)}, loaded {p.GetValue(loaded)}");
        Assert.Equal(prefs.Values.OrderBy(kv => kv.Key), loaded.Values.OrderBy(kv => kv.Key));
        Assert.Equal("#FF0000", loaded.Values["forecol4"]); // case-insensitive, as %pref names are
    }

    [Fact]
    public void File_IsIndentedAndWritesDefaults()
    {
        using var dir = new TempDir();
        var path = dir.File("preferences.json");
        new JsonPreferencesStore(path).Save(new AppPreferences());
        var text = File.ReadAllText(path);
        Assert.Contains("\n  \"FontSize\": ", text.ReplaceLineEndings("\n"));
        var json = JsonNode.Parse(text)!.AsObject();
        // DefaultIgnoreCondition.Never: default values are written too.
        Assert.Equal(0, (int)json["WrapColumn"]!);
        Assert.False((bool)json["MapperDocked"]!);
        var names = typeof(AppPreferences).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).Order();
        Assert.Equal(names, json.Select(kv => kv.Key).Order());
    }

    [Fact]
    public void SkipDonatePrompt_is_a_json_boolean_defaulting_to_true()
    {
        using var dir = new TempDir();
        var path = dir.File("preferences.json");
        var store = new JsonPreferencesStore(path);
        Assert.True(store.Load().SkipDonatePrompt); // no file: the default

        File.WriteAllText(path, """{ "Version": 4, "SkipDonatePrompt": false }""");
        Assert.False(store.Load().SkipDonatePrompt); // explicitly asking for the splash

        File.WriteAllText(path, """{ "Version": 4 }""");
        Assert.True(store.Load().SkipDonatePrompt); // an older file without the key
    }

    [Fact]
    public void Load_PartialUnknownAndBrokenFiles()
    {
        using var dir = new TempDir();
        var path = dir.File("preferences.json");
        var store = new JsonPreferencesStore(path);
        Assert.Equal(new AppPreferences().HistorySize, store.Load().HistorySize); // no file

        File.WriteAllText(path, """{ "HistorySize": 7, "SomethingNew": [1, 2], "MapperDocked": true }""");
        var loaded = store.Load();
        Assert.Equal(7, loaded.HistorySize);
        Assert.True(loaded.MapperDocked);
        Assert.Equal(new AppPreferences().ScrollbackLines, loaded.ScrollbackLines); // missing: the default

        File.WriteAllText(path, "{ not json");
        Assert.Equal(new AppPreferences().HistorySize, store.Load().HistorySize);
    }
}
