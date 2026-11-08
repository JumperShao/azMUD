using AzMud.App.Preferences;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;

namespace AzMud.App.Tests;

/// <summary>
/// The app icon someone picks (the <c>AppIcon</c> preference): the choices and their pictures, applying one (the windows'
/// icon resource and, on macOS, the Dock and the installed app), and the picker asked once at the first launch.
/// </summary>
public sealed class AppIconTests : IDisposable
{
    private readonly RecordingHost _host = new();

    public AppIconTests()
    {
        AppIcons.Host = _host;
        AppIcons.Apply(AppIcons.DefaultId, force: true);
        _host.Calls.Clear();
    }

    public void Dispose()
    {
        AppIcons.Host = null;
        AppIcons.Apply(AppIcons.DefaultId, force: true);
    }

    [AvaloniaFact]
    public void Every_choice_has_its_pictures()
    {
        Assert.Equal("classic", AppIcons.All[0].Id); // first in the picker; Soft Terminal stays the default
        Assert.Contains(AppIcons.All, c => c.Id == AppIcons.DefaultId);
        Assert.Equal(AppIcons.All.Count, AppIcons.All.Select(c => c.Id).Distinct().Count());
        foreach (var choice in AppIcons.All)
        {
            using var picture = AppIcons.Picture(choice.Id);
            Assert.NotNull(picture);
            Assert.Equal(new PixelSize(512, 512), picture!.PixelSize);
            Assert.NotNull(AppIcons.Png(choice.Id));
            Assert.NotNull(AppIcons.WindowIcon(choice.Id));
            // The Windows icon: every size drawn for itself (16-256 px).
            using var ico = AssetLoader.Open(new Uri($"avares://AzMud.App/Assets/AppIcons/{choice.Id}.ico"));
            var header = new byte[6];
            ico.ReadExactly(header);
            Assert.Equal(7, BitConverter.ToUInt16(header, 4));
        }
    }

    [AvaloniaFact]
    public async Task The_preference_offers_every_icon_and_defaults_to_Soft_Terminal()
    {
        await using var h = TransportHarness.Create();
        var prefs = h.ViewModel.Prefs;
        var definition = prefs.Definition(PreferenceCatalog.AppIconId);
        Assert.False(definition.Hidden);
        Assert.Equal(PreferenceKind.Choice, definition.Kind);
        Assert.Equal(AppIcons.All.Select(c => c.Id), definition.Choices.Select(c => c.Value));
        Assert.Equal(AppIcons.DefaultId, prefs.Get(PreferenceCatalog.AppIconId, null));
        Assert.True(prefs.Definition(PreferenceCatalog.AppIconChosenId).Hidden);
        Assert.False(prefs.GetBool(PreferenceCatalog.AppIconChosenId, null));
    }

    [AvaloniaFact]
    public void Applying_an_icon_sets_the_windows_the_Dock_and_the_installed_app()
    {
        var changed = 0;
        AppIcons.Changed += OnChanged;
        try
        {
            AppIcons.Apply("wave");
            Assert.Equal("wave", AppIcons.Current);
            Assert.True(Application.Current!.Resources.ContainsKey(AppIcons.WindowIconResource));
            Assert.Equal(["dock:png", "installed:png"], _host.Calls);
            Assert.Equal(1, changed);

            AppIcons.Apply("wave"); // in use already: nothing
            Assert.Equal(1, changed);

            _host.Calls.Clear();
            AppIcons.Apply(AppIcons.DefaultId); // back to the built-in icon: the custom one comes off the installed app
            Assert.Equal(["dock:png", "installed:none"], _host.Calls);

            _host.Calls.Clear();
            AppIcons.Apply("no such icon", force: true); // unknown: the default; at start-up a picked icon only goes back if missing
            Assert.Equal(AppIcons.DefaultId, AppIcons.Current);
            AppIcons.Apply("classic", force: true);
            Assert.Equal(["dock:png", "installed:none", "dock:png", "installed:png if missing"], _host.Calls);
        }
        finally
        {
            AppIcons.Changed -= OnChanged;
        }

        void OnChanged(object? sender, EventArgs e) => changed++;
    }

    [AvaloniaFact]
    public void A_new_window_takes_the_picked_icon()
    {
        AppIcons.Apply("terminalz");
        var window = new Window();
        window.Show();
        Assert.Same(Application.Current!.Resources[AppIcons.WindowIconResource], window.Icon);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_picker_asks_once_and_Use_This_Icon_keeps_the_choice()
    {
        await using var h = TransportHarness.Create();
        var prefs = h.ViewModel.Prefs;
        var owner = new Window { Width = 900, Height = 600 };
        owner.Show();

        var picker = AppIconPickerWindow.ShowIfNotAnswered(owner, prefs)!;
        Assert.NotNull(picker);
        Ui.Drain();
        Assert.Equal(AppIcons.DefaultId, picker.Selected);
        using (var frame = picker.CaptureRenderedFrame()) TestShots.Save(frame!, "app-icon-picker.png");

        var choices = picker.FindControl<ListBox>("Choices")!;
        choices.SelectedIndex = AppIcons.All.ToList().FindIndex(c => c.Id == "wave");
        choices.SelectedIndex = AppIcons.All.ToList().FindIndex(c => c.Id == "prompt");
        Assert.Equal("prompt", AppIcons.Current); // tried at once
        Assert.Equal(["dock:png", "dock:png"], _host.Calls); // the installed app is left alone while trying
        Assert.Equal(AppIcons.DefaultId, prefs.Get(PreferenceCatalog.AppIconId, null)); // not kept yet

        picker.Answer(picker.Selected);
        Assert.Equal(["dock:png", "dock:png", "installed:png"], _host.Calls); // kept: on the installed app too
        Ui.Drain();
        Assert.False(picker.IsVisible);
        Assert.Equal("prompt", prefs.Get(PreferenceCatalog.AppIconId, null));
        Assert.True(prefs.GetBool(PreferenceCatalog.AppIconChosenId, null));
        Assert.Null(AppIconPickerWindow.ShowIfNotAnswered(owner, prefs)); // asked once
        owner.Close();
    }

    [AvaloniaFact]
    public async Task Not_Now_or_closing_the_picker_goes_back_and_does_not_ask_again()
    {
        await using var h = TransportHarness.Create();
        var prefs = h.ViewModel.Prefs;
        var owner = new Window();
        owner.Show();

        var picker = AppIconPickerWindow.ShowIfNotAnswered(owner, prefs)!;
        Ui.Drain();
        picker.FindControl<ListBox>("Choices")!.SelectedIndex = AppIcons.All.ToList().FindIndex(c => c.Id == "classic");
        Assert.Equal("classic", AppIcons.Current);
        _host.Calls.Clear();
        picker.Close(); // the window's close button: as Not Now
        Ui.Drain();
        Assert.Equal(["dock:png"], _host.Calls); // back to the default; the installed app never changed

        Assert.Equal(AppIcons.DefaultId, AppIcons.Current);
        Assert.Equal(AppIcons.DefaultId, prefs.Get(PreferenceCatalog.AppIconId, null));
        Assert.True(prefs.GetBool(PreferenceCatalog.AppIconChosenId, null));
        Assert.Null(AppIconPickerWindow.ShowIfNotAnswered(owner, prefs));
        owner.Close();
    }

    [AvaloniaFact]
    public async Task Preferences_shows_the_icon_and_Choose_Icon_opens_the_picker_and_OK_keeps_the_pick()
    {
        await using var h = TransportHarness.Create();
        var prefs = h.ViewModel.Prefs;
        string? asked = null;
        var context = new PreferencesContext(prefs, null, null)
        {
            PickAppIcon = current =>
            {
                asked = current;
                return Task.FromResult<string?>("wave");
            },
        };
        var window = new PreferencesViewModel(context, "User Interface/Window options");
        var row = Assert.IsType<AppIconPreferenceItem>(window.Item(PreferenceCatalog.AppIconId));
        Assert.Equal("Soft Terminal", row.Caption);
        Assert.NotNull(row.Picture);
        Assert.True(row.CanChoose);

        var shown = new PreferencesWindow { DataContext = window, Width = 1000, Height = 680 };
        shown.Show();
        Ui.Drain();
        using (var frame = shown.CaptureRenderedFrame()) TestShots.Save(frame!, "preferences-app-icon.png");

        await row.ChooseCommand.ExecuteAsync(null);
        Assert.Equal(AppIcons.DefaultId, asked); // the picker opens on the icon chosen
        Assert.Equal("azMUD Wave", row.Caption);
        Assert.True(row.IsDirty);
        Assert.Equal(AppIcons.DefaultId, prefs.Get(PreferenceCatalog.AppIconId, null)); // not kept before OK

        window.OkCommand.Execute(null);
        Assert.Equal("wave", prefs.Get(PreferenceCatalog.AppIconId, null));
        shown.Close();
    }

    [AvaloniaFact]
    public async Task Chosen_from_Preferences_the_picker_returns_the_pick_and_puts_the_icon_in_use_back()
    {
        var owner = new Window();
        owner.Show();

        var choose = AppIconPickerWindow.ChooseAsync(owner, "classic");
        Ui.Drain();
        var picker = owner.OwnedWindows.OfType<AppIconPickerWindow>().Single();
        Assert.Equal("classic", picker.Selected); // the icon chosen in Preferences, not the one in use
        Assert.Equal("Cancel", picker.FindControl<Button>("NotNowButton")!.Content);
        picker.FindControl<ListBox>("Choices")!.SelectedIndex = AppIcons.All.ToList().FindIndex(c => c.Id == "prompt");
        Assert.Equal("prompt", AppIcons.Current); // tried
        picker.Answer(picker.Selected);
        Assert.Equal("prompt", await choose);
        Assert.Equal(AppIcons.DefaultId, AppIcons.Current); // the tries end: OK in Preferences applies the pick
        Assert.DoesNotContain(_host.Calls, c => c.StartsWith("installed", StringComparison.Ordinal));

        var cancel = AppIconPickerWindow.ChooseAsync(owner, "classic");
        Ui.Drain();
        owner.OwnedWindows.OfType<AppIconPickerWindow>().Single().Answer(null);
        Assert.Null(await cancel);
        owner.Close();
    }

    /// <summary>Records what would go to the Dock and the installed app.</summary>
    private sealed class RecordingHost : IAppIconHost
    {
        public List<string> Calls { get; } = [];

        public void SetIcon(byte[]? png) => Calls.Add(png is null ? "dock:none" : "dock:png");

        public bool SetInstalledIcon(byte[]? png, bool ifMissing)
        {
            Calls.Add(png is null ? "installed:none" : ifMissing ? "installed:png if missing" : "installed:png");
            return true;
        }
    }
}
