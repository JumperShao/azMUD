using AzMud.App.Preferences;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;

namespace AzMud.App.Tests;

/// <summary>
/// The splash screen at startup: shown for <c>SplashSeconds</c> (a hidden preference, set in azMUD.json or with
/// <c>%pref</c>; 0 turns it off), or skipped altogether by the hidden <c>SkipDonatePrompt</c> preference. It closes by
/// a click, and has PayPal donation links for Zuggsoft and for azMUD.
/// </summary>
public class SplashWindowTests
{
    [AvaloniaFact]
    public async Task SplashSeconds_is_hidden_defaults_to_five_and_pref_sets_it()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var definition = vm.Prefs.Definition(PreferenceCatalog.SplashSecondsId);
        Assert.True(definition.Hidden); // no editor in the Preferences window
        Assert.Equal(PreferenceScope.App, definition.Scope);
        Assert.Equal(5, vm.Prefs.GetInt(PreferenceCatalog.SplashSecondsId, null));

        var tab = await h.ConnectAsync("Splash");
        tab.Input.Submit("#CALL %pref(SplashSeconds, 0)");
        Ui.Drain();
        Assert.Equal(0, vm.Prefs.GetInt(PreferenceCatalog.SplashSecondsId, null));
        tab.Input.Submit("#CALL %pref(SplashSeconds, 500)");
        Ui.Drain();
        Assert.Equal(120, vm.Prefs.GetInt(PreferenceCatalog.SplashSecondsId, null)); // clamped
    }

    [AvaloniaFact]
    public void SkipDonatePrompt_is_hidden_defaults_to_false_and_skips_the_splash()
    {
        var app = new AppPreferences();
        var prefs = new PreferenceService(app);
        var definition = prefs.Definition(PreferenceCatalog.SkipDonatePromptId);
        Assert.True(definition.Hidden); // no editor in the Preferences window
        Assert.Equal(PreferenceScope.App, definition.Scope);
        Assert.False(app.SkipDonatePrompt);
        Assert.False(prefs.GetBool(PreferenceCatalog.SkipDonatePromptId, null));

        var owner = new Window();
        owner.Show();
        var shown = SplashWindow.ShowFor(owner, prefs); // default: shown for SplashSeconds
        Assert.NotNull(shown);
        shown!.Close();

        Assert.True(prefs.Set(definition, null, "1"));
        Assert.True(app.SkipDonatePrompt);
        Assert.Null(SplashWindow.ShowFor(owner, prefs)); // true: not shown, however long SplashSeconds is

        Assert.True(prefs.Set(definition, null, "0"));
        Assert.False(app.SkipDonatePrompt);
        shown = SplashWindow.ShowFor(owner, prefs);
        Assert.NotNull(shown);
        shown!.Close();
        owner.Close();
    }

    [AvaloniaFact]
    public void Zero_seconds_shows_no_splash()
    {
        var owner = new Window();
        owner.Show();
        Assert.Null(SplashWindow.ShowFor(owner, 0));
        owner.Close();
    }

    [AvaloniaFact]
    public void The_splash_closes_by_itself_or_on_a_click()
    {
        var owner = new Window { Width = 900, Height = 600 };
        owner.Show();
        var splash = SplashWindow.ShowFor(owner, 5)!;
        Ui.Drain();
        Assert.True(splash.IsVisible);
        Assert.True(splash.ClosesByItself);
        using (var frame = splash.CaptureRenderedFrame()) TestShots.Save(frame!, "splash.png");

        var at = new Point(360, 200); // the scene, away from the buttons
        splash.MouseDown(at, MouseButton.Left);
        splash.MouseUp(at, MouseButton.Left);
        Ui.Drain();
        Assert.False(splash.IsVisible);
        owner.Close();
    }

    [AvaloniaFact]
    public void Hovering_a_donate_pane_keeps_the_splash_open()
    {
        var owner = new Window { Width = 900, Height = 600 };
        owner.Show();
        var splash = SplashWindow.ShowFor(owner, 5)!;
        Ui.Drain();
        Assert.True(splash.ClosesByItself);

        Assert.StartsWith("Closing in 5 s", splash.CountdownLine);

        splash.MouseMove(new Point(150, 380)); // over the Zuggsoft pane
        Ui.Drain();
        Assert.False(splash.ClosesByItself);
        Assert.StartsWith("Paused", splash.CountdownLine);
        splash.MouseMove(new Point(560, 380)); // straight onto the azMUD pane: still paused
        Ui.Drain();
        Assert.False(splash.ClosesByItself);

        splash.MouseMove(new Point(360, 200)); // off the panes: the rest of the time runs again
        Ui.Drain();
        Assert.True(splash.ClosesByItself);
        Assert.True(splash.IsVisible);
        Assert.StartsWith("Closing in ", splash.CountdownLine);
        splash.Close();
        owner.Close();
    }

    [Fact]
    public void The_countdown_says_how_long_is_left_or_that_it_is_paused()
    {
        Assert.Equal("Closing in 5 s · click anywhere to continue", SplashWindow.CountdownText(TimeSpan.FromSeconds(5), paused: false));
        Assert.Equal("Closing in 3 s · click anywhere to continue", SplashWindow.CountdownText(TimeSpan.FromSeconds(2.2), paused: false));
        Assert.Equal("Closing in 1 s · click anywhere to continue", SplashWindow.CountdownText(TimeSpan.FromMilliseconds(-50), paused: false));
        Assert.Equal("Paused · click anywhere to continue", SplashWindow.CountdownText(TimeSpan.FromSeconds(3), paused: true));
        Assert.Equal("Click anywhere to continue", SplashWindow.CountdownText(null, paused: false));
    }

    [AvaloniaFact]
    public void The_donate_buttons_link_to_PayPal()
    {
        Assert.Equal("https://www.paypal.com/donate/?hosted_button_id=QBEABP4SZEP78", SplashWindow.ZuggsoftDonateUrl);
        Assert.Equal("https://www.paypal.com/donate/?hosted_button_id=ZEEQ6V8UX7HW4", SplashWindow.AzMudDonateUrl);
        var splash = new SplashWindow(5);
        Assert.NotNull(splash.FindControl<Button>("ZuggsoftDonate"));
        Assert.NotNull(splash.FindControl<Button>("AzMudDonate"));
    }
}
