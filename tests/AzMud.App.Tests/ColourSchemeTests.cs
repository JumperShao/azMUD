using AzMud.App.Controls;
using AzMud.App.Preferences;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Client.Ansi;
using AzMud.Core.Model;
using AzMud.Import.Cmud;
using AzMud.Import.Package;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// The rest of cMUD's colour preferences: colour schemes (built in and saved), the ANSI attribute mapping, the selection
/// and status colours, the colours of an imported package's config rows, and timestamps in the named windows.
/// </summary>
public class ColourSchemeTests
{
    private static (MainWindowViewModel Vm, PreferenceService Prefs) Shell()
    {
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        return (vm, vm.Prefs);
    }

    [AvaloniaFact]
    public void Schemes_SetTheirColours_ForAllSessionsOrOneSession()
    {
        var (vm, p) = Shell();
        using var _ = vm;
        var names = p.ColorSchemes.All.Select(s => s.Name).ToList();
        Assert.Equal([ColorSchemeLibrary.DefaultName, ColorSchemeLibrary.CmudName, "VT100", "Windows"], names);
        Assert.Equal(ColorSchemeLibrary.DefaultName, p.Get("Scheme", null));

        // cMUD's default (its ANSI scheme): silver on black and the Windows console palette.
        Assert.True(p.Set("Scheme", null, "ANSI"));
        Assert.Equal(ColorSchemeLibrary.CmudName, p.Get("Scheme", null));
        Assert.Equal("#C0C0C0", p.Get("DefColor", null));
        Assert.Equal("#000000", p.Get("DefBackColor", null));
        Assert.Equal(AnsiPalette.ZMud[1].ToHex(), p.Get("ForeCol4", null)); // cMUD's colour 4 is ANSI red

        // A session's own scheme: only that session changes.
        var profile = new Profile { Name = "Win" };
        Assert.True(p.Set("Scheme", profile, "Windows"));
        Assert.Equal("#000000", p.Get("DefColor", profile));
        Assert.Equal("#FFFFFF", p.Get("DefBackColor", profile));
        Assert.Equal("#C0C0C0", p.Get("DefColor", null));

        // azMUD Dark: the theme's colours again.
        p.Set("Scheme", null, ColorSchemeLibrary.DefaultName);
        Assert.Equal("", p.Get("DefColor", null));
        Assert.Equal("#4F9DDE", p.Get("MessageColor", null));

        // %pref(Scheme, VT100) goes through the registry too.
        vm.ConnectTo(new Profile { Name = "Script" });
        Assert.Equal(ColorSchemeLibrary.DefaultName, vm.Active.Preference("Scheme", "VT100"));
        Assert.Equal("#00C000", p.Get("DefColor", vm.Active.Session!.Profile));
    }

    [AvaloniaFact]
    public void Schemes_CanBeSavedUnderAName_AndPickedInThePreferencesWindow()
    {
        var (vm, p) = Shell();
        using var _ = vm;
        var prefs = vm.CreatePreferencesViewModel();
        var scheme = Assert.IsType<SchemePreferenceItem>(prefs.Item("Scheme"));
        // Picking a scheme sets the drafts of its colours (shown before OK).
        scheme.Selected = scheme.Schemes.Single(s => s.Name == "VT100");
        Assert.Equal("#00C000", prefs.Item("DefColor")!.Value);
        Assert.True(prefs.HasChanges);
        Assert.Equal("", p.Get("DefColor", null)); // nothing stored yet

        // Edit a colour, then save the colours shown as "Mine".
        ((ColorPreferenceItem)prefs.Item("ForeCol4")!).Text = "#FF5050";
        scheme.NewName = "Mine";
        scheme.SaveAsCommand.Execute(null);
        Assert.Contains(scheme.Schemes, s => s.Name == "Mine" && !s.IsBuiltIn);
        Assert.Equal("Mine", scheme.Value);
        Assert.True(scheme.CanDelete);
        prefs.OkCommand.Execute(null);
        Assert.Equal("#00C000", p.Get("DefColor", null));
        Assert.Equal("#FF5050", p.Get("ForeCol4", null));
        Assert.Equal("Mine", p.Get("Scheme", null));

        // The saved scheme is in the preferences file, and applies like a built-in one.
        Assert.True(vm.Preferences.Values.ContainsKey(ColorSchemeLibrary.UserPrefix + "Mine"));
        p.Set("Scheme", null, "Windows");
        p.Set("Scheme", null, "mine");
        Assert.Equal("#FF5050", p.Get("ForeCol4", null));
        Assert.Equal("#00C000", p.Get("DefColor", null));
        Assert.Null(p.ColorSchemes.Save("VT100", _ => "")); // built-in names are taken

        // The editor renders (a screenshot of the Schemes page).
        var window = new PreferencesWindow { DataContext = vm.CreatePreferencesViewModel("Styles/Schemes"), Width = 960, Height = 720 };
        window.Show();
        Ui.Drain();
        Assert.Contains(window.GetVisualDescendants().OfType<Avalonia.Controls.ComboBox>(), c => c.SelectedItem is ColorScheme { Name: "Mine" });
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "colour-schemes.png");
        window.Close();
    }

    [AvaloniaFact]
    public void AnsiAttributeMapping_FollowsThePreferences()
    {
        var (vm, p) = Shell();
        using var _ = vm;
        var profile = new Profile();
        var map = SessionViewModel.AttributeMap(p, profile);
        Assert.True(map.IsIdentity);
        Assert.Equal(AnsiAttributeAction.HighlightAndBold, map.Bold);
        p.Set("ANSIBold", profile, "bright");
        p.Set("ANSIUnderline", profile, "italic");
        p.Set("ANSIBlink", profile, "disable");
        p.Set("ANSIReverse", profile, "toggle");
        p.Set("ANSIStrike", profile, "bold");
        map = SessionViewModel.AttributeMap(p, profile);
        Assert.Equal(new AnsiAttributeMap(AnsiAttributeAction.Highlight, AnsiAttributeAction.Italic, AnsiAttributeAction.Disable,
            AnsiAttributeAction.ToggleBrightDim, AnsiAttributeAction.Bold), map);
        Assert.False(map.IsIdentity);
        Assert.True(map.BoldBrightens);
        Assert.Contains(p.Catalog["ANSIUnderline"].Choices, c => c.Value == "strike");
    }

    [AvaloniaFact]
    public async Task AttributeMapping_ReachesTheSessionsParser()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Attributes");
        h.ViewModel.Prefs.Set("ANSIUnderline", tab.Session!.Profile, "italic");
        var options = tab.Client!.Client.Options.Ansi;
        Assert.Equal(AnsiAttributeAction.Italic, options.AttributeMap!.Underline);
        h.ServerSend(tab, "\e[4munder\e[0m done\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Any(l => l.Contains("under done")), what: "the line");
        var line = tab.Output[tab.Output.EndIndex - 1];
        Assert.True(line.Runs[0].Style.Has(AzMud.Core.Text.TextAttributes.Italic));
        Assert.False(line.Runs[0].Style.Has(AzMud.Core.Text.TextAttributes.Underline));
    }

    [AvaloniaFact]
    public void SelectionColour_IsTheOutputsAndTheNamedWindows()
    {
        var (vm, p) = Shell();
        using var _ = vm;
        var tab = vm.ConnectTo(new Profile { Name = "Select" });
        tab.WindowText("chat", new AzMud.Core.Text.StyledLine("hi"));
        p.Set("HighlightColor", null, "#224466");
        Assert.Equal(Color.Parse("#224466"), ((ISolidColorBrush)tab.SelectionBrush!).Color);
        Assert.Same(tab.SelectionBrush, tab.NamedWindows[0].SelectionBrush);
        var window = new MainWindow { DataContext = vm, Width = 900, Height = 500 };
        window.Show();
        Ui.Drain();
        var main = window.ActiveView!.Document!.Output.Main;
        Assert.Equal(Color.Parse("#224466"), ((ISolidColorBrush)main.SelectionBrush!).Color);
        p.Set("HighlightColor", null, null); // back to the theme's
        Ui.Drain();
        Assert.NotEqual(Color.Parse("#224466"), ((ISolidColorBrush)main.SelectionBrush!).Color);
        window.Close();
    }

    [AvaloniaFact]
    public void NamedWindows_ShowTimestamps_AsTheMainOutput_OrPerShowTimeWindows()
    {
        var (vm, p) = Shell();
        using var _ = vm;
        var tab = vm.ConnectTo(new Profile { Name = "Stamps" });
        tab.WindowText("tells", new AzMud.Core.Text.StyledLine("Bob tells you: hi"));
        var tells = tab.NamedWindows.Single();
        Assert.False(tells.ShowTimestamps);
        p.Set("ShowTime", tab.Session!.Profile, "1");
        p.Set("DeltaTime", tab.Session!.Profile, "1");
        Assert.True(tells.ShowTimestamps);
        Assert.True(tells.DeltaTimestamps);
        tab.WindowText("chat", null); // a new window starts the same way
        Assert.True(tab.NamedWindows.Single(w => w.Name == "chat").ShowTimestamps);
        p.Set("ShowTimeWindows", tab.Session!.Profile, "0");
        Assert.All(tab.NamedWindows, w => Assert.False(w.ShowTimestamps));
        Assert.True(tab.ShowTimestamps);
        p.Set("ShowTime", tab.Session!.Profile, "0");
        p.Set("ShowTimeWindows", tab.Session!.Profile, "1");
        Assert.All(tab.NamedWindows, w => Assert.True(w.ShowTimestamps));

        // The window's view draws the column.
        var view = new NamedWindowView { DataContext = tells };
        var window = new Avalonia.Controls.Window { Content = view, Width = 500, Height = 200 };
        window.Show();
        Ui.Drain();
        Assert.True(view.Output.Main.ShowTimestamps);
        Assert.True(view.Output.Main.DeltaTimestamps);
        window.Close();
    }

    [AvaloniaFact]
    public void ConfigRows_GiveTheSessionAndItsWindowsTheirColours()
    {
        var profile = new Profile { Name = "Imported" };
        var chat = profile.Root.Add(new ClassFolder { Name = "Chat", ObjectType = ClassObjectType.Window });
        var data = profile.GetCmudData();
        data.For(chat).PackageRow = new CmudRow { Id = 9 };
        data.Config.Add(new CmudConfigEntry { PreferenceId = CmudInt.Of(350), Parent = CmudInt.Of(0), ValStr = "fore:clSilver,back:clBlack,size:17,font:Courier" });
        data.Config.Add(new CmudConfigEntry { PreferenceId = CmudInt.Of(376), Parent = CmudInt.Of(9), ValStr = "fore:#80A0A0,back:#203040,font:Tahoma" });
        Assert.True(CmudConfigColors.Apply(profile));
        Assert.Equal("#C0C0C0", profile.Options["pref.DefColor"]);
        Assert.Equal("#000000", profile.Options["pref.DefBackColor"]);
        Assert.Equal("#80A0A0", profile.Options[CmudConfigColors.WindowForeKey("chat")]);
        Assert.Equal("#203040", profile.Options[CmudConfigColors.WindowBackKey("Chat")]);
        Assert.False(CmudConfigColors.Apply(profile)); // once

        // The session and its window use them.
        var (vm, p) = Shell();
        using var _ = vm;
        var tab = vm.ConnectTo(profile);
        Assert.Equal("#C0C0C0", p.Get("DefColor", profile));
        tab.WindowText("Chat", new AzMud.Core.Text.StyledLine("hello"));
        Assert.Equal(Color.Parse("#203040"), ((ISolidColorBrush)tab.NamedWindows.Single().WindowBackground!).Color);
    }

    [AvaloniaFact]
    public void ConfigRows_OfTheSampleAardwolfPackage_ColourItsCaptureWindows()
    {
        string? file = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null && file is null; d = d.Parent)
            if (Path.Combine(d.FullName, "testData", "aardwolf", "aardwolf.pkg") is var candidate && File.Exists(candidate)) file = candidate;
        Assert.SkipWhen(file is null, "testData/aardwolf/aardwolf.pkg is not present");
        var profile = CmudPackageReader.Read(file!).Profile;
        Assert.True(CmudConfigColors.Apply(profile));
        foreach (var window in new[] { "Ftalk", "Clan", "Group", "Helper", "Personal" })
        {
            Assert.Equal("#80A0A0", profile.Options[CmudConfigColors.WindowForeKey(window)]);
            Assert.Equal("#203040", profile.Options[CmudConfigColors.WindowBackKey(window)]);
        }
        Assert.False(profile.Options.ContainsKey("pref.DefColor")); // this package has no row 350
    }
}
