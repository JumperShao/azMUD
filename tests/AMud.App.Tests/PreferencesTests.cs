using AMud.App.Preferences;
using AMud.App.Services;
using AMud.App.Tests.Support;
using AMud.App.ViewModels;
using AMud.App.Views;
using AMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Logging;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace AMud.App.Tests;

/// <summary>
/// The preferences framework: the registry, the session → All sessions → default fallback, %pref under cMUD's names
/// (stored per cMUD's rules and applied again at the next start), the migration of the older preference files and
/// profile options, and the Preferences window (categories, search, scope, OK / Apply / Cancel, no binding errors).
/// </summary>
public class PreferencesTests
{
    private static PreferenceService Service(AppPreferences? app = null) => new(app ?? new AppPreferences());

    // ------------------------------------------------------------------ the registry

    [Fact]
    public void Registry_EveryDefinitionIsPlacedTypedAndStored()
    {
        var catalog = PreferenceCatalog.Default;
        Assert.True(catalog.Definitions.Count > 100);
        var pages = PreferenceCatalog.Layout.SelectMany(c => c.Pages.Select(p => (c.Category, p))).ToHashSet();
        foreach (var d in catalog.Definitions)
        {
            Assert.True(pages.Contains((d.Category, d.Page)), $"{d.Id}: {d.Category} › {d.Page} is not a page of the window");
            Assert.True(d.Label.Length > 0, d.Id);
            // The default is a valid, canonical value.
            Assert.Equal(d.Default, d.Normalize(d.Default));
            Assert.Null(d.Check(d.Default));
            if (d.HasAppValue) Assert.NotNull(d.AppStorage);
            if (d.HasProfileValue) Assert.NotNull(d.ProfileStorage);
            if (d.Kind == PreferenceKind.Choice) Assert.Contains(d.Choices, c => c.Value == d.Default);
            Assert.Same(d, catalog.Find(d.Id.ToUpperInvariant()));
            foreach (var alias in d.Aliases) Assert.Same(d, catalog.Find(alias));
        }
        // cMUD's %pref IDs are the names; aMUD's older ids still answer.
        Assert.Equal("MemMain", catalog.Find("scrollback")!.Id);
        Assert.Equal("HistoryNum", catalog.Find("historysize")!.Id);
        Assert.Equal(PreferenceScope.Profile, catalog["zMUDCompat"].Scope);
        Assert.Equal(PreferenceScope.App, catalog["HistoryNum"].Scope);
        Assert.Equal(PreferenceScope.ProfileWithAppDefault, catalog["ForeCol4"].Scope);
        Assert.Null(catalog.Find("AutoCorrect")); // not implemented: the engine keeps it as pref.AutoCorrect
    }

    [Fact]
    public void Values_AreNormalised_AndInvalidOnesRejected()
    {
        var c = PreferenceCatalog.Default;
        Assert.Equal("1", c["WordWrap"].Normalize("true"));
        Assert.Equal("1", c["WordWrap"].Normalize("-1")); // cMUD's true
        Assert.Equal("0", c["WordWrap"].Normalize("off"));
        Assert.Null(c["WordWrap"].Normalize("maybe"));
        Assert.Equal("1000000", c["MemMain"].Normalize("5000000")); // clamped to the range
        Assert.Null(c["MemMain"].Normalize("lots"));
        Assert.Equal("#FF0000", c["ForeCol4"].Normalize("red"));
        Assert.Equal("#FF0000", c["ForeCol4"].Normalize("255")); // cMUD's Delphi TColor ($00BBGGRR)
        Assert.Equal("#0000FF", c["ForeCol4"].Normalize("$FF0000"));
        Assert.Equal("#123456", c["ForeCol4"].Normalize("123456"));
        Assert.Equal("Light", c["ThemeName"].Normalize("light"));
        Assert.Equal("Light", c["ThemeName"].Normalize("1")); // a choice's index
        Assert.NotNull(c["iComChar"].Check("a")); // letters would break commands
        Assert.NotNull(c["MapExitPattern"].Check("(unclosed"));
        Assert.Equal("a\nb", c["MapFailures"].Normalize("a\r\n\r\nb  \n"));
    }

    // ------------------------------------------------------------------ fallback

    [Fact]
    public void SessionValues_FallBackToTheAllSessionsValue_ThenToTheDefault()
    {
        var p = Service();
        var one = new Profile { Name = "One" };
        var two = new Profile { Name = "Two" };
        Assert.Equal(("20000", PreferenceSource.Default), p.Resolve(p.Definition("MemMain"), one));

        Assert.True(p.Set("MemMain", null, "30000"));
        Assert.Equal(30_000, p.App.ScrollbackLines); // the older typed property keeps holding it
        Assert.Equal(("30000", PreferenceSource.AllSessions), p.Resolve(p.Definition("MemMain"), one));

        Assert.True(p.Set("MemMain", one, "5000"));
        Assert.Equal("5000", one.Options["pref.MemMain"]);
        Assert.Equal(("5000", PreferenceSource.Session), p.Resolve(p.Definition("MemMain"), one));
        Assert.Equal(30_000, p.GetInt("MemMain", two)); // the other session still inherits

        p.Set("MemMain", one, null); // back to the inherited value
        Assert.False(one.Options.ContainsKey("pref.MemMain"));
        Assert.Equal(30_000, p.GetInt("MemMain", one));

        // Application-wide preferences ignore the session; session-only ones need one.
        p.Set("HistoryNum", one, "77");
        Assert.Equal(77, p.App.HistorySize);
        Assert.False(p.Set("zMUDCompat", null, "1"));
        Assert.True(p.Set("zMUDCompat", one, "1"));
        Assert.Equal("1", one.Options["pref.zMUDCompat"]);
        Assert.False(p.GetBool("zMUDCompat", two));
        Assert.False(p.Set("MemMain", null, "lots")); // invalid values change nothing
        Assert.Equal(30_000, p.App.ScrollbackLines);
    }

    [Fact]
    public void Changes_AreNotified_PerLevel_AndSaved()
    {
        var p = Service();
        var one = new Profile { Name = "One" };
        var saves = 0;
        var saved = new List<Profile>();
        p.SaveApp = () => saves++;
        p.SaveProfile = saved.Add;
        var events = new List<PreferencesChangedEventArgs>();
        p.Changed += (_, e) => events.Add(e);

        p.Apply([new PreferenceEdit(p.Definition("MemMain"), null, "40000"), new PreferenceEdit(p.Definition("ForeCol4"), one, "#FF00FF"),
            new PreferenceEdit(p.Definition("DoMXP"), one, "0")]);
        Assert.Equal(2, events.Count);
        Assert.Null(events[0].Profile);
        Assert.True(events[0].Contains("MemMain"));
        Assert.True(events[0].Affects(one) && events[0].Affects(null));
        Assert.Same(one, events[1].Profile);
        Assert.Equal(PreferenceTarget.Colors | PreferenceTarget.Protocols, events[1].Targets);
        Assert.False(events[1].Affects(new Profile()));
        Assert.Equal(1, saves);
        Assert.Equal([one], saved);

        events.Clear();
        p.Set("MemMain", null, "40000"); // no change: nothing raised
        Assert.Empty(events);
    }

    // ------------------------------------------------------------------ %pref

    [AvaloniaFact]
    public async Task Pref_ReadsAndWritesTheRegistry_PerCmudRules_AndIsAppliedAgainAtTheNextStart()
    {
        var store = new MemoryPreferencesStore();
        var profile = new Profile { Name = "Pref", Host = "pref.invalid", Port = 4000 };
        await using (var h = TransportHarness.Create())
        {
            var s = await h.ConnectAsync(profile);
            // A per-session (local) preference: the session's value, saved in its profile.
            s.Input.Submit("#VAR was %pref(MemMain, 5000)");
            Ui.Drain();
            Assert.Equal("20000", profile.FindVariable("was")!.Value);
            Assert.Equal("5000", profile.Options["pref.MemMain"]);
            Assert.Equal(5000, s.Output.Capacity);
            // An application-wide (global) one: the app's value, saved in the preferences file.
            s.Input.Submit("#CALL %pref(HistoryNum, 42)");
            Ui.Drain();
            Assert.Equal(42, h.ViewModel.Preferences.HistorySize);
            Assert.Equal(42, s.Input.History.Capacity);
            // Reads, and cMUD's names in any case.
            s.Input.Submit("#VAR mem %pref(memmain);#VAR compat %pref(zMUDCompat, 1)");
            Ui.Drain();
            Assert.Equal("5000", profile.FindVariable("mem")!.Value);
            Assert.Equal("0", profile.FindVariable("compat")!.Value);
            Assert.True(AMud.ZScript.ZScriptEngine.IsZMudCompatible(profile));
            // An id the registry does not know is kept by the engine, as before.
            s.Input.Submit("#CALL %pref(AutoCorrect, 0);#VAR clock %pref(AutoCorrect)");
            Ui.Drain();
            Assert.Equal("0", profile.Options["pref.AutoCorrect"]);
            Assert.Equal("0", profile.FindVariable("clock")!.Value);
            store.Save(h.ViewModel.Preferences);
        }

        // The next start: the saved values are applied again.
        var next = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)), preferences: store);
        try
        {
            var tab = next.ConnectTo(profile);
            Assert.Equal(5000, tab.Output.Capacity);
            Assert.Equal(42, tab.Input.History.Capacity);
            Assert.True(next.Prefs.GetBool("zMUDCompat", profile));
        }
        finally
        {
            next.Dispose();
        }
    }

    // ------------------------------------------------------------------ migration

    [Fact]
    public void Migration_OlderPreferenceFiles_KeepTheirValues()
    {
        using var dir = new TempDir();
        var path = dir.File("aMUD.json");
        File.WriteAllText(path, """
            { "Version": 2, "Theme": "Light", "FontFamily": "Monaco", "FontSize": 15, "ScrollbackLines": 12345,
              "HistorySize": 64, "KeepInputSelected": true, "WrapColumn": 100, "WarnUndefinedVariables": true,
              "KeypadNavigation": false, "MapperDocked": true }
            """);
        var app = new JsonPreferencesStore(path).Load();
        Assert.Equal(AppPreferences.CurrentVersion, app.Version);
        var p = Service(app);
        Assert.Equal("Light", p.Get("ThemeName", null));
        Assert.Equal("Monaco", p.Get("OutputFontName", null));
        Assert.Equal(15, p.GetInt("OutputFontSize", null));
        Assert.Equal(12_345, p.GetInt("MemMain", null));
        Assert.Equal(64, p.GetInt("HistoryNum", null));
        Assert.False(p.GetBool("AutoClear", null)); // KeepInputSelected is AutoClear's inverse
        Assert.True(p.GetBool("WarnUndefinedVars", null));
        Assert.False(p.GetBool("KeypadNav", null));
        // The v2 wrap column is cMUD's AutoWrap off + WrapCol.
        Assert.False(p.GetBool("AutoWrap", null));
        Assert.Equal(100, p.GetInt("WrapCol", null));
        Assert.True(app.MapperDocked);

        // Saved and loaded again: the same.
        new JsonPreferencesStore(path).Save(app);
        var again = Service(new JsonPreferencesStore(path).Load());
        Assert.Equal(100, again.GetInt("WrapCol", null));
        Assert.False(again.GetBool("AutoWrap", null));
    }

    [Fact]
    public void Migration_ExistingProfileOptions_AreReadWhereTheyAre()
    {
        var profile = new Profile { Name = "Old" };
        profile.Options["amud.mapper.capture"] = "Text";
        profile.Options["amud.mapper.walk.timeout"] = "2500";
        profile.Options["amud.mapper.walk.timeoutaborts"] = "0";
        profile.Options["amud.gmcp.enabled"] = "0";
        profile.Options["amud.gmcp.modules.add"] = "IRE.Composer 1";
        profile.Options["amud.gmcp.room.package"] = "Char.Room";
        profile.Options["pref.zMUDCompat"] = "1";
        profile.Options["amud.sounds"] = "0";
        profile.Options["pref.MemChild"] = "777"; // left by %pref before the registry: now the session's value
        profile.Options["pref.outputfontsize"] = "22"; // the UI applied this one app-wide; %pref's copy is stale
        profile.Syntax.CommandChar = '/';
        var p = Service();

        Assert.True(PreferenceService.MigrateProfile(profile));
        Assert.False(profile.Options.ContainsKey("pref.OutputFontSize"));
        Assert.False(PreferenceService.MigrateProfile(profile)); // once
        profile.Options["pref.OutputFontSize"] = "22";
        Assert.False(PreferenceService.MigrateProfile(profile));
        Assert.Equal("22", profile.Options["pref.OutputFontSize"]); // a later session value stays

        Assert.Equal("Text", p.Get("MapCapture", profile));
        Assert.Equal(2500, p.GetInt("WalkTimeout", profile));
        Assert.False(p.GetBool("AbortWalk", profile));
        Assert.False(p.GetBool("DoGMCP", profile));
        Assert.Equal("IRE.Composer 1", p.Get("GmcpModulesAdd", profile));
        Assert.Equal("Char.Room", p.Get("GmcpRoomPackage", profile));
        Assert.True(p.GetBool("zMUDCompat", profile));
        Assert.False(p.GetBool("Sound", profile));
        Assert.Equal(777, p.GetInt("MemChild", profile));
        Assert.Equal("/", p.Get("iComChar", profile));

        // Writing through the registry keeps the keys, so the mapper, GMCP and the engine read them as before.
        p.Set("iComChar", profile, "#");
        Assert.Equal('#', profile.Syntax.CommandChar);
        p.Set("WalkTimeout", profile, "4000");
        Assert.Equal(4000, AMud.Mapper.Services.MapperSettings.Load(profile.Options).SlowWalkTimeoutMs);
        p.Set("DoGMCP", profile, "1");
        Assert.True(AMud.Client.Gmcp.GmcpSettings.Load(profile.Options).Enabled);
    }

    // ------------------------------------------------------------------ the window

    private static (MainWindowViewModel Vm, FakeWindowService Windows, Profile Profile) Shell(bool connect = true)
    {
        var windows = new FakeWindowService();
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)), windows);
        var profile = new Profile { Name = "Aardwolf", Host = "aard.invalid", Port = 4000 };
        if (connect) vm.ConnectTo(profile);
        return (vm, windows, profile);
    }

    [AvaloniaFact]
    public void Window_CategoryNavigation_ShowsThePages()
    {
        var (vm, _, _) = Shell();
        using var _ = vm;
        var prefs = vm.CreatePreferencesViewModel();
        Assert.Equal("General", prefs.SelectedNode!.Category);
        Assert.Equal(PreferenceCatalog.Layout.Select(l => l.Category), prefs.Nodes.Select(n => n.Category));

        // A category shows all its pages; a page only itself.
        prefs.SelectedNode = prefs.Nodes.Single(n => n.Category == "Colours");
        Assert.Equal(["Schemes", "ANSI attributes", "Foreground", "Background", "Colour syntax"], prefs.Groups.Select(g => g.Title));
        Assert.Equal(16, prefs.Groups.Single(g => g.Title == "Foreground").Items.Count);
        var mapper = prefs.Nodes.Single(n => n.Category == "Mapper");
        prefs.SelectedNode = mapper.Children.Single(c => c.Page == "Failed moves");
        Assert.Equal("Mapper › Failed moves", prefs.Heading);
        Assert.Equal(["MapFailures"], prefs.VisibleItems.Select(i => i.Definition.Id));

        // Opened at a page (the mapper toolbar's ⚙ opens "Mapper").
        Assert.True(vm.CreatePreferencesViewModel("Telnet and protocols/GMCP").SelectedNode is { Page: "GMCP" });
        Assert.Equal("Mapper", vm.CreatePreferencesViewModel("mapper").SelectedNode!.Title);
    }

    [AvaloniaFact]
    public void Window_Search_FiltersAcrossAllCategories()
    {
        var (vm, _, _) = Shell();
        using var _ = vm;
        var prefs = vm.CreatePreferencesViewModel();
        prefs.SearchText = "scrollback";
        var found = prefs.VisibleItems.Select(i => i.Definition.Id).ToList();
        Assert.Contains("MemMain", found);
        Assert.Contains("SaveScrollback", found); // Logging
        Assert.True(prefs.Groups.Select(g => g.Title).Distinct().Count() >= 2);
        prefs.SearchText = "memmain"; // by %pref ID
        Assert.Equal(["MemMain"], prefs.VisibleItems.Select(i => i.Definition.Id));
        prefs.SearchText = "gmcp gauges"; // every word must match
        Assert.All(prefs.VisibleItems, i => Assert.StartsWith("Gmcp", i.Definition.Id));
        prefs.SearchText = "no such preference at all";
        Assert.True(prefs.HasNoResults);
        Assert.Empty(prefs.VisibleItems);
        prefs.SearchText = "";
        Assert.Equal("General", prefs.Heading);
        // Choosing a page ends the search.
        prefs.SearchText = "font";
        prefs.SelectedNode = prefs.Nodes.Single(n => n.Category == "Keyboard");
        Assert.Equal("", prefs.SearchText);
        Assert.Equal("Keyboard", prefs.Heading);
    }

    [AvaloniaFact]
    public void Window_ScopeSwitch_ShowsInheritedValues_SessionOverrides_AndResets()
    {
        var (vm, _, profile) = Shell();
        using var _ = vm;
        vm.Prefs.Set("MemMain", null, "30000");
        var prefs = vm.CreatePreferencesViewModel("Display/Scrollback");
        var mem = (IntegerPreferenceItem)prefs.Item("MemMain")!;
        Assert.False(prefs.IsSessionScope);
        Assert.Equal(30_000, mem.Number);
        Assert.True(mem.IsChanged); // changed from the default
        Assert.True(mem.CanReset);

        prefs.IsSessionScope = true;
        Assert.Equal("This session: Aardwolf", prefs.SessionScopeCaption);
        Assert.Equal(30_000, mem.Number);
        Assert.False(mem.IsChanged); // inherited, not the session's own
        Assert.Contains("Inherited from All sessions: 30000", mem.SourceText);
        mem.Number = 8000;
        Assert.True(mem.IsChanged);
        Assert.Equal("Set for this session.", mem.SourceText);
        Assert.Equal(1, prefs.ChangeCount);
        Assert.False(profile.Options.ContainsKey("pref.MemMain")); // nothing stored before OK / Apply

        // The All sessions scope still shows its own value; a session-only preference is read-only there.
        prefs.IsAllSessionsScope = true;
        Assert.Equal(30_000, mem.Number);
        var compat = prefs.Item("zMUDCompat")!;
        Assert.True(compat.IsReadOnly);

        prefs.IsSessionScope = true;
        Assert.Equal(8000, mem.Number);
        mem.ResetCommand.Execute(null); // back to the inherited value
        Assert.Equal(30_000, mem.Number);
        Assert.False(mem.IsDirty);
        mem.Number = 30_000; // equal to the inherited value: no value of its own
        Assert.False(mem.IsDirty);

        // Reset in the All sessions scope goes back to the default.
        prefs.IsAllSessionsScope = true;
        mem.ResetCommand.Execute(null);
        Assert.Equal(20_000, mem.Number);
        prefs.IsSessionScope = true;
        Assert.Equal(20_000, mem.Number); // the session sees the pending All sessions edit
    }

    [AvaloniaFact]
    public void Window_OkApplyAndCancel()
    {
        var (vm, windows, profile) = Shell();
        using var _ = vm;
        var tab = vm.Active;

        // Cancel: nothing changes.
        var prefs = vm.CreatePreferencesViewModel("Display", sessionScope: true);
        ((IntegerPreferenceItem)prefs.Item("MemMain")!).Number = 9000;
        Assert.True(prefs.ApplyCommand.CanExecute(null));
        prefs.CancelCommand.Execute(null);
        Assert.False(prefs.Accepted);
        Assert.False(profile.Options.ContainsKey("pref.MemMain"));
        Assert.Equal(20_000, tab.Output.Capacity);

        // Apply: stored and applied, the window stays open with no pending changes.
        prefs = vm.CreatePreferencesViewModel("Display", sessionScope: true);
        ((IntegerPreferenceItem)prefs.Item("MemMain")!).Number = 9000;
        prefs.IsAllSessionsScope = true;
        ((BoolPreferenceItem)prefs.Item("SplitScroll")!).IsChecked = false;
        Assert.Equal(2, prefs.ChangeCount);
        prefs.ApplyCommand.Execute(null);
        Assert.Equal("9000", profile.Options["pref.MemMain"]);
        Assert.Equal(9000, tab.Output.Capacity);
        Assert.False(vm.Preferences.SplitScrollback);
        Assert.False(vm.Display.SplitScrollback);
        Assert.False(prefs.HasChanges);
        Assert.False(prefs.ApplyCommand.CanExecute(null));

        // OK through the window service (Preferences… in the menu).
        windows.EditPreferences = p => ((ChoicePreferenceItem)p.Item("ThemeName")!).Selected = p.Item("ThemeName")!.Definition.Choices.Single(c => c.Value == "Light");
        vm.ShowPreferencesCommand.Execute(null);
        Assert.True(windows.PreferencesShown[^1].Accepted);
        Assert.Equal("Light", vm.Preferences.Theme);
        Assert.Equal(Avalonia.Styling.ThemeVariant.Light, Avalonia.Application.Current!.RequestedThemeVariant);
        vm.Prefs.Set("ThemeName", null, "Dark");
        Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, Avalonia.Application.Current!.RequestedThemeVariant);

        // An invalid value keeps OK from closing and Apply from storing.
        prefs = vm.CreatePreferencesViewModel("Colours/Foreground", sessionScope: true);
        var red = (ColorPreferenceItem)prefs.Item("ForeCol4")!;
        red.Text = "not a colour";
        Assert.True(red.HasError);
        Assert.False(prefs.ApplyCommand.CanExecute(null));
        prefs.OkCommand.Execute(null);
        Assert.False(prefs.Accepted);
        red.PickCommand.Execute(red.Swatches.Single(s => s.Name == "Light magenta"));
        Assert.False(red.HasError);
        prefs.OkCommand.Execute(null);
        Assert.True(prefs.Accepted);
        Assert.Equal("#FF00FF", profile.Options["pref.ForeCol4"]);
    }

    [AvaloniaFact]
    public void Window_WithoutASession_EditsTheAllSessionsValuesOnly()
    {
        var (vm, _, _) = Shell(connect: false);
        using var _ = vm;
        var prefs = vm.CreatePreferencesViewModel("Mapper", sessionScope: true);
        Assert.False(prefs.HasSession);
        Assert.False(prefs.IsSessionScope);
        prefs.IsSessionScope = true;
        Assert.False(prefs.IsSessionScope);
        Assert.All(prefs.VisibleItems, i => Assert.True(i.IsReadOnly));
    }

    [AvaloniaFact]
    public void Window_Renders_EveryPage_WithoutBindingErrors()
    {
        var (vm, _, _) = Shell();
        using var _ = vm;
        var sink = new BindingErrorSink();
        var previous = Logger.Sink;
        Logger.Sink = sink;
        try
        {
            var prefs = vm.CreatePreferencesViewModel(sessionScope: true);
            var window = new PreferencesWindow { DataContext = prefs, Width = 960, Height = 720 };
            window.Show();
            Ui.Drain();
            Shot(window, "01-general.png");
            foreach (var node in prefs.Nodes.Concat(prefs.Nodes.SelectMany(n => n.Children)))
            {
                prefs.SelectedNode = node;
                Ui.Drain();
                Assert.Contains(window.GetVisualDescendants().OfType<ContentControl>(), c => c.Content is PreferenceItemViewModel);
            }
            // Screenshots of a few pages, the search, and both scopes.
            prefs.ShowPage("Colours/Foreground");
            ((ColorPreferenceItem)prefs.Item("ForeCol4")!).Text = "#FF5050";
            Ui.Drain();
            Shot(window, "02-colours-foreground.png");
            prefs.ShowPage("Telnet and protocols/GMCP");
            Ui.Drain();
            Shot(window, "03-gmcp.png");
            prefs.ShowPage("Mapper/Room capture");
            Ui.Drain();
            Shot(window, "04-mapper.png");
            prefs.IsAllSessionsScope = true;
            prefs.ShowPage("Scripting");
            Ui.Drain();
            Shot(window, "05-scripting-all-sessions.png");
            prefs.SearchText = "echo";
            Ui.Drain();
            Shot(window, "06-search-echo.png");
            prefs.SearchText = "";
            prefs.IsSessionScope = true;
            prefs.ShowPage("Display");
            ((IntegerPreferenceItem)prefs.Item("MemMain")!).Number = 5000;
            Ui.Drain();
            Shot(window, "07-display-session.png");

            // The tree and the search box are there; the window is dark by default.
            Assert.NotNull(window.FindControl<TreeView>("Tree"));
            Assert.NotNull(window.FindControl<TextBox>("SearchBox"));
            Assert.Equal("Dark", PreferenceCatalog.Default["ThemeName"].Default);
            window.Close();
        }
        finally
        {
            Logger.Sink = previous;
        }
        Assert.Empty(sink.Errors);
    }

    /// <summary>Saves a render when AMUD_PREFS_SHOTS (a folder) or AMUD_TEST_SHOTS is set.</summary>
    private static void Shot(Window window, string name)
    {
        using var frame = window.CaptureRenderedFrame()!;
        if (Environment.GetEnvironmentVariable("AMUD_PREFS_SHOTS") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            frame.Save(Path.Combine(dir, name), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
        TestShots.Save(frame, "preferences-" + name);
    }

    private sealed class BindingErrorSink : ILogSink
    {
        public List<string> Errors { get; } = [];

        public bool IsEnabled(LogEventLevel level, string area) =>
            level >= LogEventLevel.Warning && area is LogArea.Binding or LogArea.Property;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
            Log(level, area, source, messageTemplate, []);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            if (IsEnabled(level, area))
                lock (Errors) Errors.Add($"[{area}] {messageTemplate} ({string.Join(", ", propertyValues)}) on {source}");
        }
    }
}
