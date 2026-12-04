using AzMud.App.Preferences;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Logging;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// The preferences framework: the registry, the session → All sessions → default fallback, %pref under cMUD's names
/// (stored per cMUD's rules and applied again at the next start), the migration of the older preference files and
/// profile options, and the Preferences window (cMUD's categories and tabs, search, scope, Set as Default / Reset / OK /
/// Apply / Cancel / Help, the older page names, no binding errors).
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
        var mapPages = MapPreferenceCatalog.Layout.SelectMany(c => c.Pages.Select(p => (c.Category, p))).ToHashSet();
        foreach (var d in catalog.Definitions)
        {
            // The mapper's are on a tab of Map Preferences (and listed there), the others on a page of the Preferences window.
            Assert.True((d.MapPreference ? mapPages : pages).Contains((d.Category, d.Page)), $"{d.Id}: {d.Category} › {d.Page} is not a page of its window");
            if (d.MapPreference) Assert.NotNull(MapPreferenceCatalog.TabOf(d.Id));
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
        // cMUD's %pref IDs are the names; azMUD's older ids still answer.
        Assert.Equal("MemMain", catalog.Find("scrollback")!.Id);
        Assert.Equal("HistoryNum", catalog.Find("historysize")!.Id);
        Assert.Equal(PreferenceScope.Profile, catalog["zMUDCompat"].Scope);
        Assert.Equal(PreferenceScope.App, catalog["HistoryNum"].Scope);
        Assert.Equal(PreferenceScope.ProfileWithAppDefault, catalog["ForeCol4"].Scope);
        Assert.Null(catalog.Find("JScript")); // not implemented: the engine keeps it as pref.JScript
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
            Assert.Equal("5000", profile.FindVariable("was")!.Value); // cMUD 3.34: %pref returns the value after the call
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
            Assert.Equal("1", profile.FindVariable("compat")!.Value); // the value after the call
            Assert.True(AzMud.ZScript.ZScriptEngine.IsZMudCompatible(profile));
            // An id the registry does not know is kept by the engine, as before.
            s.Input.Submit("#CALL %pref(JScript, 0);#VAR clock %pref(JScript)");
            Ui.Drain();
            Assert.Equal("0", profile.Options["pref.JScript"]);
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
        var path = dir.File("azMUD.json");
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
        // (WarnUndefinedVariables in the file is the retired hint's: it still loads, and does nothing.)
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
        profile.Options["azmud.mapper.capture"] = "Text";
        profile.Options["azmud.mapper.walk.timeout"] = "2500";
        profile.Options["azmud.mapper.walk.timeoutaborts"] = "0";
        profile.Options["azmud.gmcp.enabled"] = "0";
        profile.Options["azmud.gmcp.modules.add"] = "IRE.Composer 1";
        profile.Options["azmud.gmcp.room.package"] = "Char.Room";
        profile.Options["pref.zMUDCompat"] = "1";
        profile.Options["azmud.sounds"] = "0";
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
        Assert.Equal(4000, AzMud.Mapper.Services.MapperSettings.Load(profile.Options).SlowWalkTimeoutMs);
        p.Set("DoGMCP", profile, "1");
        Assert.True(AzMud.Client.Gmcp.GmcpSettings.Load(profile.Options).Enabled);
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
    public void Window_CategoryNavigation_ShowsTheTabs()
    {
        var (vm, _, _) = Shell();
        using var _ = vm;
        var prefs = vm.CreatePreferencesViewModel();
        Assert.Equal("User Interface", prefs.SelectedCategory!.Category);
        Assert.Equal("Command line", prefs.SelectedNode!.Page);
        Assert.Equal("User Interface › Command line", prefs.Heading);
        // cMUD's categories, in its order, without those azMUD has nothing for (SSH), then azMUD's Application and Mapper.
        Assert.Equal(["User Interface", "Session", "Scripting", "Network", "Styles", "ANSI Colors", "Sounds", "MSP", "MXP", "Protocols", "Application", "Mapper"],
            prefs.Nodes.Select(n => n.Category));

        // Choosing a category shows its first tab; the tabs are its pages.
        prefs.SelectedCategory = prefs.Nodes.Single(n => n.Category == "ANSI Colors");
        Assert.Equal("Attributes", prefs.SelectedNode!.Page);
        Assert.Equal(["Attributes", "Foreground Colors", "Background Colors", "Color Syntax"], prefs.Pages.Select(p => p.Page));
        Assert.True(prefs.ShowTabs);
        prefs.SelectedNode = prefs.Pages[1];
        Assert.Equal("ANSI Colors › Foreground Colors", prefs.Heading);
        Assert.Equal(Enumerable.Range(0, 16).Select(n => $"ForeCol{n}"), prefs.VisibleItems.Select(i => i.Definition.Id)); // cMUD's 0 to 15
        Assert.Single(prefs.Groups); // one page at a time, as cMUD's tabs

        // A page of another category selects that category.
        var protocols = prefs.Nodes.Single(n => n.Category == "Protocols");
        prefs.SelectedNode = protocols.Children.Single(c => c.Page == "GMCP");
        Assert.Same(protocols, prefs.SelectedCategory);
        Assert.Equal("Protocols › GMCP", prefs.Heading);

        // The Mapper category (and GMCP room data) moved to Map Preferences: one page with a link to it, no options.
        var mapper = prefs.Nodes.Single(n => n.Category == "Mapper");
        prefs.SelectedCategory = mapper;
        Assert.Equal(["Map Preferences"], mapper.Children.Select(c => c.Page));
        Assert.False(prefs.ShowTabs);
        Assert.Empty(prefs.VisibleItems);
        Assert.True(prefs.HasLink);
        Assert.True(prefs.SelectedNode!.IsAzMud);
        prefs.ShowPage("Protocols/GMCP room data");
        Assert.Empty(prefs.VisibleItems);
        Assert.Equal(MapPreferenceCatalog.RoomDataPath, prefs.Link!.Target);

        // Sounds has one page, so no tabs (cMUD's has none).
        prefs.SelectedCategory = prefs.Nodes.Single(n => n.Category == "Sounds");
        Assert.False(prefs.ShowTabs);
        Assert.Equal(["Sound", "BeepSound", "StartupSound", "ConnectSound", "DisconnectSound", "SoundDir"], prefs.VisibleItems.Select(i => i.Definition.Id));

        // Opened at a page (the mapper toolbar's ⚙ opens "Mapper").
        Assert.True(vm.CreatePreferencesViewModel("Protocols/GMCP").SelectedNode is { Page: "GMCP" });
        Assert.Equal("Map Preferences", vm.CreatePreferencesViewModel("mapper").SelectedNode!.Title);
        Assert.Equal("Map Preferences", vm.CreatePreferencesViewModel("Mapper/Room capture").SelectedNode!.Title); // the page before
    }

    /// <summary>cMUD 3.34's categories and tabs, as docs/reference/cmud-preferences-ui.md transcribes them.</summary>
    private static readonly (string Category, string[] Tabs)[] CmudLayout =
    [
        ("User Interface", ["Command line", "Spelling", "Window options", "Backups", "Buttons"]),
        ("Session", ["Emulation", "Keyboard", "Scrollback", "Logging", "Word wrap", "Prompt", "Anti spam"]),
        ("Scripting", ["General Scripting", "Special Characters", "Slow walking", "Packages"]),
        ("Network", ["Proxy server", "Connection", "DNS Lookup"]),
        ("Styles", ["General", "Session", "Syntax Editor"]),
        ("ANSI Colors", ["Attributes", "Foreground Colors", "Background Colors", "Color Syntax"]),
        ("Sounds", ["Sounds"]),
        ("MSP", ["Sound Protocol (MSP) Options", "MSP Sounds"]),
        ("MXP", ["MXP/HTML Options", "MXP Elements", "MXP Entities", "MXP Tags"]),
        ("Protocols", ["GMCP", "General GSL", "GSL Colors", "GSL Variables", "GSL Values"]),
        ("SSH", ["General", "Algorithms", "Terminal", "Environment"]),
    ];

    [Fact]
    public void Layout_FollowsCmudsCategoriesAndTabs_WithAzMudsOwnPagesLast()
    {
        var layout = PreferenceCatalog.Layout;
        // Without azMUD's own pages, the layout is cMUD's, in cMUD's order.
        var cmud = layout.Where(c => !PreferenceCatalog.AzMudPages.Contains(c.Category))
            .Select(c => (c.Category, Tabs: c.Pages.Where(p => !PreferenceCatalog.AzMudPages.Contains($"{c.Category}/{p}")).ToArray()))
            .ToList();
        Assert.Equal(CmudLayout.Select(c => c.Category), cmud.Select(c => c.Category));
        foreach (var (category, tabs) in CmudLayout)
            Assert.Equal(tabs, cmud.Single(c => c.Category == category).Tabs);
        // azMUD's pages come after cMUD's in their category; azMUD's Mapper category is last.
        foreach (var (category, pages) in layout)
        {
            var own = pages.Select(p => PreferenceCatalog.AzMudPages.Contains($"{category}/{p}")).ToList();
            Assert.True(own.SkipWhile(o => !o).All(o => o), $"{category}: azMUD's pages must follow cMUD's");
            Assert.Equal(pages.Length, pages.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
        Assert.Equal("Mapper", layout[^1].Category);
        Assert.Equal(layout.Count, layout.Select(c => c.Category).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        // Every azMUD page named is in the layout.
        var paths = layout.SelectMany(c => c.Pages.Select(p => $"{c.Category}/{p}").Prepend(c.Category)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.All(PreferenceCatalog.AzMudPages, p => Assert.Contains(p, paths));
    }

    [AvaloniaFact]
    public void Window_ListsEveryPreference_OnExactlyOnePage_InCmudsOrder()
    {
        var (vm, _, _) = Shell();
        using var _ = vm;
        vm.Claude = new FakeClaudeRunner().Integration(); // the Agents page is listed only while Claude Code is installed
        var prefs = vm.CreatePreferencesViewModel();
        var shown = new List<string>();
        foreach (var page in prefs.Nodes.SelectMany(n => n.Children))
        {
            prefs.SelectedNode = page;
            shown.AddRange(prefs.VisibleItems.Select(i => i.Definition.Id));
        }
        // Each visible preference on one page, and none left out (the hidden ones are only for scripts).
        Assert.Equal(shown.Count, shown.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(PreferenceCatalog.Default.Definitions.Where(d => !d.Hidden && !d.MapPreference).Select(d => d.Id).Order(), shown.Order());
        // The catalog lists them in the window's order.
        Assert.Equal(PreferenceCatalog.Default.Definitions.Where(d => !d.Hidden && !d.MapPreference).Select(d => d.Id), shown);
        Assert.DoesNotContain("MapCapture", shown); // the mapper's are in Map Preferences
        Assert.DoesNotContain("GmcpRoomPackage", shown);
        Assert.Contains("WalkTimeout", shown); // cMUD's Slow walking stays where cMUD has it (and is in Map Preferences too)

        // cMUD's order of the options on a tab, azMUD's own after them.
        List<string> Ids(string page)
        {
            Assert.True(prefs.ShowPage(page), page);
            return prefs.VisibleItems.Select(i => i.Definition.Id).ToList();
        }
        Assert.Equal(["SmartCom", "AutoClear", "WrapCommand", "MacroOverride", "CtrlAlt", "Clock", "TwentyFourhr", "ShowTickTimer", "AnyMacro", "CharMacros",
            "TabExpandAliases", "TabOutputWords", "ForceLower", "HistoryNum", "HistoryMinLength", "BellColumn", "ColumnNum",
            "ScrollOnInput", "HistoryPrefix", "CommandLinePosition"], Ids("User Interface/Command line"));
        Assert.Equal(["CharMode", "LocalEcho", "KeypadNav"], Ids("Session/Keyboard"));
        Assert.Equal(["DoVT100", "DoMCP", "DoPueblo", "TelnetOptions", "DoMXP", "DoMCCP", "DoNAWS", "DoEOR", "TermType"], Ids("Session/Emulation").Take(9));
        Assert.Equal(["SpellCheck", "AutoCorrect", "SpellCommands", "SpellFunctions", "SpellVars", "SpellAliases", "IgnoreFirst", "SpellCheckEditor", "AutoCorrectList"],
            Ids("User Interface/Spelling"));
        Assert.Equal(["Toolbar1", "Toolbar2", "Toolbar3", "Toolbar4", "DefButtonWidth", "DefButtonHeight", "ButtonBarStyle"], Ids("User Interface/Buttons"));
        Assert.Equal(["LogCommands", "LogAfterTrig", "LogANSI", "LogTimestamps", "SaveScrollback", "LogGagged"], Ids("Session/Logging"));
        Assert.Equal(["WordWrap", "AutoWrap", "WrapCol", "WrapIndent"], Ids("Session/Word wrap"));
        Assert.Equal(["SpamLimit", "SpamLen", "SpamCommand"], Ids("Session/Anti spam"));
        Assert.Equal(["AbortWalk", "WalkTimeout"], Ids("Scripting/Slow walking"));
        Assert.Equal(["AutoConnect", "ConnTime", "ConnTime2", "ConnTimeout", "ConnTimer"], Ids("Network/Connection").Take(5));
        Assert.Equal(["ANSIBold", "ANSIUnderline", "ANSIBlink", "ANSIReverse", "ANSIStrike"], Ids("ANSI Colors/Attributes"));
        Assert.Equal(["DoMSP", "EchoMSP", "InlineMSP", "DownloadSound", "DownloadPlay", "SoundURL"], Ids("MSP/Sound Protocol (MSP) Options"));
        Assert.Equal(["ReportRelocate", "PuebloDetect", "PuebloPopup", "MXPCommandMenu", "MXPStatus", "DownloadImage", "MXPGauges", "MXPStatbar", "MXPDebug"],
            Ids("MXP/MXP/HTML Options").Take(9));
        Assert.Equal(["iComChar", "ComCharEn", "iSepChar", "SepCharEn"], Ids("Scripting/Special Characters").Take(4));
        Assert.Equal(["iLineQuoteChar", "LineQuoteCharEn", "iHistChar"], Ids("Scripting/Special Characters").SkipWhile(id => id != "iLineQuoteChar").Take(3));
        // azMUD's Agents page: the Claude assistant's model, effort, scrollback sharing and timeout.
        Assert.Equal(["ClaudeModel", "ClaudeModelOther", "ClaudeEffort", "ClaudeLanguage", "ClaudeScrollback", "ClaudeTimeout"], Ids("Agents/Claude"));
        // cMUD's pretty printing after the syntax editor colours, in %pref's order.
        Assert.Equal(["ppSpaceBefore", "ppCapCom", "ppExpandCom", "ppLowerFunc", "ppAlignBlock", "ppSingleBlock", "ppIndent"],
            Ids("Styles/Syntax Editor").SkipWhile(id => id.StartsWith("stx", StringComparison.Ordinal)));
        // cMUD's labels where azMUD has the same option.
        Assert.Equal("Auto-clear command line", prefs.Item("AutoClear")!.Label);
        Assert.Equal("Maximum lines to save in scrollback window", prefs.Item("MemMain")!.Label);
        Assert.Equal("Enable Sound Protocol (MSP)", prefs.Item("DoMSP")!.Label);
        Assert.Equal("VT102 emulation", prefs.Item("DoVT100")!.Label);
    }

    [AvaloniaFact]
    public void Window_OlderPageNames_StillOpenTheRightTab()
    {
        var (vm, _, _) = Shell();
        using var _ = vm;
        foreach (var (old, now) in new[]
                 {
                     ("General", "User Interface/Command line"), ("Display/Fonts", "Styles/Session"), ("Display/Scrollback", "Session/Scrollback"),
                     ("Display/Timestamps", "Session/Scrollback"), ("Colours", "ANSI Colors/Attributes"), ("Colours/Foreground", "ANSI Colors/Foreground Colors"),
                     ("Colours/Schemes", "Styles/Schemes"), ("General/Editor colours", "Styles/Syntax Editor"), ("Command line/Spelling", "User Interface/Spelling"),
                     ("Keyboard", "Session/Keyboard"), ("Session/Proxy", "Network/Proxy server"), ("Session/Connection", "Network/Connection"),
                     ("Session/Anti-spam", "Session/Anti spam"), ("Telnet and protocols/GMCP", "Protocols/GMCP"), ("Telnet and protocols/MXP", "MXP/MXP/HTML Options"),
                     ("Logging", "Session/Logging"), ("Sounds/Downloads", "MSP/Sound Protocol (MSP) Options"), ("scripting/special characters", "Scripting/Special Characters"),
                     ("Scripting/Tick timer", "Scripting/Tick timer"), ("Display/No such page", "Styles/Session"), ("Mapper/Walking and display", "Mapper/Map Preferences"),
                 })
            Assert.Equal(now, vm.CreatePreferencesViewModel(old).SelectedNode!.Path);
        Assert.Equal("Network/Proxy server", PreferenceCatalog.ResolvePage("Session / Proxy"));
        Assert.Equal("Session/Emulation", PreferenceCatalog.ResolvePage("Session/Emulation")); // today's names are kept
        // An unknown name opens the first page.
        Assert.Equal("User Interface/Command line", vm.CreatePreferencesViewModel("Nowhere").SelectedNode!.Path);
        Assert.False(vm.CreatePreferencesViewModel().ShowPage("Nowhere"));
    }

    [AvaloniaFact]
    public void SetAsDefault_MakesTheSessionsOwnValuesTheAllSessionsValues_OnOkOrApply()
    {
        var (vm, _, profile) = Shell();
        using var _ = vm;
        vm.Prefs.Set("MemMain", profile, "7000");  // the session's own values
        vm.Prefs.Set("WordWrap", profile, "0");
        vm.Prefs.Set("iComChar", profile, "/");    // session-only: there is no All sessions value to set
        var prefs = vm.CreatePreferencesViewModel("Session/Scrollback", sessionScope: true);
        Assert.Equal("Preferences for Aardwolf", prefs.WindowTitle);
        ((BoolPreferenceItem)prefs.Item("ShowTime")!).IsChecked = true; // an edit not stored yet counts too
        Assert.True(prefs.SetAsDefaultCommand.CanExecute(null));
        prefs.SetAsDefaultCommand.Execute(null);
        // Drafts only: nothing is stored before OK or Apply.
        Assert.Equal("7000", profile.Options["pref.MemMain"]);
        Assert.Equal(20_000, vm.Prefs.GetInt("MemMain", null));
        var mem = (IntegerPreferenceItem)prefs.Item("MemMain")!;
        Assert.Equal(7000, mem.Number);
        Assert.False(mem.IsChanged); // inherited now (from the pending All sessions value)
        Assert.Contains("Inherited from All sessions: 7000", mem.SourceText);

        prefs.ApplyCommand.Execute(null);
        Assert.Equal(7000, vm.Prefs.GetInt("MemMain", null));
        Assert.False(vm.Prefs.GetBool("WordWrap", null));
        Assert.True(vm.Prefs.GetBool("ShowTime", null));
        Assert.False(profile.Options.ContainsKey("pref.MemMain")); // the session inherits them
        Assert.False(profile.Options.ContainsKey("pref.WordWrap"));
        Assert.False(profile.Options.ContainsKey("pref.ShowTime"));
        Assert.Equal('/', profile.Syntax.CommandChar); // untouched
        var other = new Profile { Name = "Other" };
        Assert.Equal(7000, vm.Prefs.GetInt("MemMain", other));

        // Only in the session scope.
        prefs.IsAllSessionsScope = true;
        Assert.Equal("Preferences for All sessions", prefs.WindowTitle);
        Assert.False(prefs.SetAsDefaultCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void Reset_PutsTheTabShownBackToWhatItInherits_AsDrafts()
    {
        var (vm, _, profile) = Shell();
        using var _ = vm;
        vm.Prefs.Set("WordWrap", null, "0");
        vm.Prefs.Set("WrapCol", profile, "100");
        vm.Prefs.Set("MemMain", profile, "7000");
        var prefs = vm.CreatePreferencesViewModel("Session/Word wrap", sessionScope: true);
        prefs.ResetShownCommand.Execute(null);
        // The session's own values on this tab go; other tabs are untouched.
        Assert.Equal(1, prefs.ChangeCount);
        Assert.Equal(80, ((IntegerPreferenceItem)prefs.Item("WrapCol")!).Number);
        prefs.OkCommand.Execute(null);
        Assert.True(prefs.Accepted);
        Assert.False(profile.Options.ContainsKey("pref.WrapCol"));
        Assert.Equal("7000", profile.Options["pref.MemMain"]);
        Assert.False(vm.Prefs.GetBool("WordWrap", profile)); // still the All sessions value

        // Under All sessions, back to the defaults.
        prefs = vm.CreatePreferencesViewModel("Session/Word wrap");
        prefs.ResetShownCommand.Execute(null);
        prefs.ApplyCommand.Execute(null);
        Assert.True(vm.Prefs.GetBool("WordWrap", null));
    }

    [AvaloniaFact]
    public void Help_OpensCmudsKnowledgeBasePage_ForTheTabShown()
    {
        var (vm, windows, _) = Shell();
        using var _ = vm;
        var prefs = vm.CreatePreferencesViewModel("Session/Anti spam");
        prefs.HelpCommand.Execute(null);
        Assert.Equal("https://forums.zuggsoft.com/modules/mx_kb/kb.php?page=3&mode=doc&k=2812", windows.OpenedUris[^1].ToString());
        prefs.ShowPage("Mapper");
        Assert.EndsWith("k=2791", prefs.HelpUri.ToString(), StringComparison.Ordinal); // no topic of its own: Preferences
        prefs.ShowPage("Styles/Session");
        Assert.EndsWith("k=2802", prefs.HelpUri.ToString(), StringComparison.Ordinal); // the category's (Fonts)
    }

    [AvaloniaFact]
    public void Window_Search_FiltersAcrossAllCategories()
    {
        var (vm, _, _) = Shell();
        using var _ = vm;
        var prefs = vm.CreatePreferencesViewModel();
        prefs.SearchText = "scrollback";
        Assert.False(prefs.ShowTabs);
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
        Assert.Equal("User Interface › Command line", prefs.Heading);
        Assert.True(prefs.ShowTabs);
        // Choosing a page ends the search.
        prefs.SearchText = "font";
        prefs.SelectedNode = prefs.Nodes.Single(n => n.Category == "Session");
        Assert.Equal("", prefs.SearchText);
        Assert.Equal("Session › Emulation", prefs.Heading);
    }

    [AvaloniaFact]
    public void Window_ScopeSwitch_ShowsInheritedValues_SessionOverrides_AndResets()
    {
        var (vm, _, profile) = Shell();
        using var _ = vm;
        vm.Prefs.Set("MemMain", null, "30000");
        var prefs = vm.CreatePreferencesViewModel("Session/Scrollback");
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
        var prefs = vm.CreatePreferencesViewModel("Session/Scrollback", sessionScope: true);
        ((IntegerPreferenceItem)prefs.Item("MemMain")!).Number = 9000;
        Assert.True(prefs.ApplyCommand.CanExecute(null));
        prefs.CancelCommand.Execute(null);
        Assert.False(prefs.Accepted);
        Assert.False(profile.Options.ContainsKey("pref.MemMain"));
        Assert.Equal(20_000, tab.Output.Capacity);

        // Apply: stored and applied, the window stays open with no pending changes.
        prefs = vm.CreatePreferencesViewModel("Session/Scrollback", sessionScope: true);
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
        prefs = vm.CreatePreferencesViewModel("ANSI Colors/Foreground Colors", sessionScope: true);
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
        var prefs = vm.CreatePreferencesViewModel("Scripting/Special Characters", sessionScope: true);
        Assert.False(prefs.HasSession);
        Assert.False(prefs.IsSessionScope);
        prefs.IsSessionScope = true;
        Assert.False(prefs.IsSessionScope);
        Assert.NotEmpty(prefs.VisibleItems);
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
            Assert.Equal("Preferences for Aardwolf", window.Title);
            Shot(window, "01-user-interface.png");
            foreach (var node in prefs.Nodes.Concat(prefs.Nodes.SelectMany(n => n.Children)))
            {
                prefs.SelectedNode = node;
                Ui.Drain();
                if (prefs.IsDataDirectoryPage)
                    Assert.True(window.GetVisualDescendants().OfType<TextBlock>()
                        .Any(t => t.Text == prefs.DataDirectory.CurrentCaption && t.IsEffectivelyVisible), node.Path);
                else if (prefs.HasLink) Assert.True(window.FindControl<Avalonia.Controls.Button>("LinkButton")!.IsEffectivelyVisible, node.Path);
                else Assert.Contains(window.GetVisualDescendants().OfType<ContentControl>(), c => c.Content is PreferenceItemViewModel);
            }
            // Screenshots of a few pages, the search, and both scopes.
            prefs.ShowPage("ANSI Colors/Foreground Colors");
            ((ColorPreferenceItem)prefs.Item("ForeCol4")!).Text = "#FF5050";
            Ui.Drain();
            Shot(window, "02-colours-foreground.png");
            prefs.ShowPage("Protocols/GMCP");
            Ui.Drain();
            Shot(window, "03-gmcp.png");
            prefs.ShowPage("Mapper");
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
            prefs.ShowPage("Session/Scrollback");
            ((IntegerPreferenceItem)prefs.Item("MemMain")!).Number = 5000;
            Ui.Drain();
            Shot(window, "07-scrollback-session.png");
            prefs.ShowPage("Sounds");
            Ui.Drain();
            Shot(window, "08-sounds.png");
            prefs.ShowPage("Session/Keyboard");
            Ui.Drain();
            Shot(window, "10-keyboard.png");
            prefs.ShowPage("Styles/Session");
            Ui.Drain();
            Shot(window, "09-styles.png");

            // The category list, the tabs (hidden for Sounds) and the search box are there; the window is dark by default.
            var categories = window.FindControl<ListBox>("Categories")!;
            var tabs = window.FindControl<ListBox>("Tabs")!;
            Assert.Same(prefs.SelectedCategory, categories.SelectedItem);
            Assert.Same(prefs.SelectedNode, tabs.SelectedItem);
            Assert.Equal(["General", "Session", "Syntax Editor", "Schemes"], tabs.Items.Cast<PreferencePageNode>().Select(p => p.Page));
            // Choosing a category in the list shows its first tab in the strip.
            categories.SelectedItem = prefs.Nodes.Single(n => n.Category == "Network");
            Ui.Drain();
            Assert.Equal("Network › Proxy server", prefs.Heading);
            Assert.Same(prefs.SelectedNode, tabs.SelectedItem);
            tabs.SelectedIndex = 1;
            Ui.Drain();
            Assert.Equal("Network › Connection", prefs.Heading);
            Assert.NotNull(window.FindControl<TextBox>("SearchBox"));
            prefs.IsAllSessionsScope = true;
            Assert.Equal("Preferences for All sessions", window.Title);
            Assert.Equal("Dark", PreferenceCatalog.Default["ThemeName"].Default);
            window.Close();
        }
        finally
        {
            Logger.Sink = previous;
        }
        Assert.Empty(sink.Errors);
    }

    [AvaloniaFact]
    public void Window_Renders_InBothThemes_WideAndNarrow_WithoutBindingErrors()
    {
        var (vm, _, _) = Shell();
        using var _ = vm;
        using var errors = new BindingErrors();
        var prefs = vm.CreatePreferencesViewModel(sessionScope: true);
        var window = new PreferencesWindow { DataContext = prefs, Width = 1000, Height = 680 };
        window.Show();
        // On macOS there is no separate title bar (the header is it, as in the main window); elsewhere the system's.
        Assert.Equal(PlatformInfo.IsMacOS, window.ExtendClientAreaToDecorationsHint);
        Assert.Equal(PlatformInfo.IsMacOS, window.Classes.Contains("mac"));
        // Renders the page shown; bold labels are the changed rows' (cMUD's "bold changed options"), also in reused rows.
        void Look(string file)
        {
            Ui.Drain();
            var labels = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("prefLabel")).ToList();
            if (!prefs.HasLink) Assert.NotEmpty(labels);
            Assert.All(labels, t => Assert.Equal(((PreferenceItemViewModel)t.DataContext!).LabelWeight, t.FontWeight));
            Shot(window, file);
        }
        try
        {
            foreach (var (theme, name) in new[] { (Avalonia.Styling.ThemeVariant.Dark, "dark"), (Avalonia.Styling.ThemeVariant.Light, "light") })
            {
                window.RequestedThemeVariant = theme;
                foreach (var width in new[] { 1000, 760 })
                {
                    window.Width = width;
                    prefs.IsSessionScope = true;
                    prefs.ShowPage("User Interface/Command line");
                    ((BoolPreferenceItem)prefs.Item("TabOutputWords")!).IsChecked = false; // a session's own value (bold, marked)
                    Look($"look-{name}-{width}-command-line.png");
                    Assert.Equal(width < PreferencesWindow.NarrowWidth, window.Classes.Contains("narrow")); // larger editors under their label
                    prefs.ShowPage("Network/Proxy server");
                    Look($"look-{name}-{width}-proxy.png");
                    prefs.ShowPage("Styles/Session");
                    Look($"look-{name}-{width}-styles.png");
                    prefs.ShowPage("Mapper");
                    Look($"look-{name}-{width}-mapper.png");
                    prefs.ShowPage("Scripting/Special Characters");
                    Look($"look-{name}-{width}-special-characters.png");
                    ((BoolPreferenceItem)prefs.Item("TabOutputWords")!).ResetCommand.Execute(null);
                    prefs.IsAllSessionsScope = true;
                    prefs.ShowPage("Session/Scrollback");
                    Look($"look-{name}-{width}-scrollback-all.png");
                    prefs.SearchText = "echo";
                    Look($"look-{name}-{width}-search.png");
                    prefs.SearchText = "";
                }
            }
            Ui.Drain();

            // The categories have icons of their own (the default one only for a category without one).
            var icons = prefs.Nodes.Select(n => AzMud.App.Styles.PreferenceIcons.ForCategory(n.Category)).ToList();
            Assert.All(icons, Assert.NotNull);
            Assert.DoesNotContain(AzMud.App.Styles.PreferenceIcons.ForCategory("No such category"), icons);
            Assert.Equal(icons.Count, icons.Distinct().Count());
            // The rows keep the changed mark and the scope switch is a pair of segments.
            Assert.Equal(2, window.GetVisualDescendants().OfType<RadioButton>().Count(r => r.Classes.Contains("segment")));
            Assert.Contains(window.GetVisualDescendants().OfType<ToggleSwitch>(), t => t.DataContext is BoolPreferenceItem);
        }
        finally
        {
            window.Close();
        }
        Assert.Empty(errors.Errors);

        // A sheet of the icons, large, to look at.
        var sheet = new WrapPanel { Margin = new Avalonia.Thickness(12) };
        foreach (var node in prefs.Nodes)
            sheet.Children.Add(new StackPanel
            {
                Width = 110, Margin = new Avalonia.Thickness(6), Spacing = 6,
                Children =
                {
                    new PathIcon { Data = AzMud.App.Styles.PreferenceIcons.ForCategory(node.Category), Width = 64, Height = 64 },
                    new TextBlock { Text = node.Category, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center },
                },
            });
        var icons2 = new AzMud.App.Styles.PreferenceIcons();
        foreach (var key in new[] { "PrefIconSearch", "PrefIconReset", "PrefIconAllSessions", "PrefIconTiming" })
            sheet.Children.Add(new StackPanel
            {
                Width = 110, Margin = new Avalonia.Thickness(6), Spacing = 6,
                Children =
                {
                    new PathIcon { Data = (Avalonia.Media.Geometry)icons2[key]!, Width = 64, Height = 64 },
                    new TextBlock { Text = key[8..], HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center },
                },
            });
        var iconWindow = new Window { Content = sheet, Width = 760, Height = 420 };
        iconWindow.Show();
        Ui.Drain();
        Shot(iconWindow, "look-icons.png");
        iconWindow.Close();
    }

    [AvaloniaFact]
    public void Pages_FallIntoCmudsGroups()
    {
        using var vm = Shell().Vm;
        var prefs = vm.CreatePreferencesViewModel("Network/Proxy server");
        Assert.Equal(["", "SOCKS", "Telnet"], prefs.Groups.Select(g => g.Title));
        Assert.Equal(["ProxyType"], prefs.Groups[0].Items.Select(i => i.Definition.Id));
        Assert.Equal("TelnetHost", prefs.Groups[2].Items[0].Definition.Id);
        // Every group start names an option of its page, and a page's groups hold all of its options in order.
        foreach (var (path, starts) in PreferenceCatalog.PageGroups)
        {
            Assert.True(prefs.ShowPage(path), path);
            Assert.All(starts, s => Assert.Contains(prefs.Groups.Skip(1), g => g.Items[0].Definition.Id == s.FirstId));
            Assert.Equal(starts.Length + 1, prefs.Groups.Count);
            Assert.Equal(prefs.Items.Where(i => $"{i.Definition.Category}/{i.Definition.Page}" == path).Select(i => i.Definition.Id),
                prefs.VisibleItems.Select(i => i.Definition.Id));
        }
    }

    /// <summary>Saves a render when AZMUD_PREFS_SHOTS (a folder) or AZMUD_TEST_SHOTS is set.</summary>
    private static void Shot(Window window, string name)
    {
        using var frame = window.CaptureRenderedFrame()!;
        if (Environment.GetEnvironmentVariable("AZMUD_PREFS_SHOTS") is { Length: > 0 } dir)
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
