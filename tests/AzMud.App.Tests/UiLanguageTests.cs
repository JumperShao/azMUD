using AzMud.App.Localization;
using AzMud.App.Preferences;

namespace AzMud.App.Tests;

/// <summary>
/// The interface language pack: the embedded Chinese dictionary loads, unknown strings fall back to English, and the
/// switch is an application-wide choice in the Preferences window.
/// </summary>
public class UiLanguageTests
{
    [Fact]
    public void ChinesePack_LoadsAndFallsBackToEnglish()
    {
        UiLanguage.Initialize(null); // loads the dictionary, keeps the default (English) language
        Assert.True(UiLanguage.TryChinese("File", out var file));
        Assert.Equal("文件", file);
        Assert.True(UiLanguage.TryChinese("OK", out var ok));
        Assert.Equal("确定", ok);
        Assert.False(UiLanguage.TryChinese("This string is not in the pack", out _));
        Assert.Equal("File", UiLanguage.T("File"));
    }

    [Fact]
    public void InterfaceLanguage_IsAnAppWideChoice()
    {
        var definition = PreferenceCatalog.Default[PreferenceCatalog.UiLanguageId];
        Assert.Equal(PreferenceKind.Choice, definition.Kind);
        Assert.Equal(PreferenceScope.App, definition.Scope);
        Assert.Equal(UiLanguage.English, definition.Default);
        Assert.Contains(definition.Choices, choice => choice.Value == UiLanguage.Chinese);
    }
}
