using System.Text;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Import;
using AzMud.Import.Package;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;

namespace AzMud.App.Tests;

/// <summary>
/// File › Export Settings: the session and its loaded packages written as a cMUD package (.pkg) or cMUD XML with
/// AzMud.Import's lossless writers, a package round trip (import → load into a session → export → import) row for row,
/// and reordering the session's packages in the package editor.
/// </summary>
public class ExportSettingsTests
{
    /// <summary>A package with every kind of setting, the shape of cMUD's samples (classes, multi-state triggers, lists).</summary>
    private static Profile SamplePackage(string name)
    {
        var p = new Profile { Name = name };
        var combat = p.Root.Add(new ClassFolder { Name = "Combat", OnEnableScript = "#echo combat on" });
        combat.Add(new Alias { Name = "kk", Script = "kill %1", Parameters = { "target" } });
        var trigger = combat.Add(new Trigger { Pattern = "^You are hungry", PatternType = TriggerPatternType.Regex, Script = "eat bread" });
        trigger.Conditions.Add(new TriggerCondition { Pattern = "You eat", Script = "#echo fed", ConditionType = TriggerConditionType.WithinLines, Param = 2 });
        combat.Add(new Macro { Key = "F5", Script = "look", Options = MacroOptions.Send });
        var data = p.Root.Add(new ClassFolder { Name = "Data", Enabled = false });
        data.Add(new Variable { Name = "friends", Value = "zugg|bob", Type = VariableType.StringList, Sorted = true });
        data.Add(new Variable { Name = "hp", Value = "100", DefaultValue = "0" });
        p.Root.Add(new Alarm { TimeSpec = "*30", Script = "save" });
        p.Root.Add(new AzMud.Core.Model.Button { Caption = "Look", Script = "look", ToolTip = "Look around" });
        p.Root.Add(new EventSetting { EventName = "onConnect", Script = "#echo hello" });
        p.Root.Add(new FunctionSetting { Name = "double", Script = "#return %1*2" });
        p.Root.Add(new AzMud.Core.Model.MenuItem { Caption = "Kill %selword", Script = "kill %selword" });
        p.Root.Add(new PathSetting { Name = "home", Speedwalk = "3n2e" });
        p.Root.Add(new TabWord { Name = "Zugg", Value = "tell zugg" });
        return p;
    }

    private static string WritePackage(TempDir dir, string name)
    {
        var path = dir.File(name + ".pkg");
        CmudPackageWriter.Write(SamplePackage(name), path);
        return path;
    }

    private static Profile SessionWith(string name, params string[] packages)
    {
        var session = new Profile { Name = name, Host = "mud.example", Port = 4000 };
        session.Root.Add(new Alias { Name = "own", Script = "say mine" });
        session.Root.Add(new Variable { Name = "gold", Value = "12" });
        foreach (var pkg in packages)
        {
            PackageLoader.Load(session, pkg);
            PackageLoader.SetPaths(session, [.. PackageLoader.GetPaths(session), pkg]);
        }
        return session;
    }

    /// <summary>Every row of the package's tables, in id order, as text: equal dumps are the same package.</summary>
    private static string Dump(string pkg, string table, string order)
    {
        using var c = new SqliteConnection($"Data Source={pkg};Mode=ReadOnly;Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT * FROM [{table}] ORDER BY {order}";
        var sb = new StringBuilder();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            for (var i = 0; i < r.FieldCount; i++)
                sb.Append(r.IsDBNull(i) ? "NULL" : r.GetValue(i) is string s ? $"'{s}'" : r.GetValue(i)).Append(i + 1 < r.FieldCount ? "," : "\n");
        }
        return sb.ToString();
    }

    private static void AssertSamePackage(string expected, string actual)
    {
        foreach (var (table, order) in new[] { ("settings", "id"), ("config", "pid"), ("desc", "id"), ("views", "id") })
            Assert.Equal(Dump(expected, table, order), Dump(actual, table, order));
    }

    /// <summary>Each setting as its class path and native JSON (ids left out): equal lists are the same settings.</summary>
    private static List<string> Fingerprints(IEnumerable<SettingItem> items) =>
        items.Where(i => i is not ClassFolder).Select(i => i.ClassPath + " " + SettingSnapshot.Fingerprint(i)).Order(StringComparer.Ordinal).ToList();

    [AvaloniaFact]
    public void A_loaded_package_exported_on_its_own_round_trips_row_for_row()
    {
        using var dir = new TempDir();
        var original = WritePackage(dir, "combat");
        var session = SessionWith("Game", original);

        var export = new ExportSettingsViewModel(session);
        Assert.Equal(["Game", "combat"], export.Choices.Select(c => c.Name));
        Assert.True(export.Choices[0].IsChecked);   // the session by default
        Assert.False(export.Choices[1].IsChecked);
        export.Choices[0].IsChecked = false;
        export.Choices[1].IsChecked = true;
        Assert.Equal("combat.pkg", export.SuggestedFileName);

        var exported = dir.File("out/combat-export.pkg");
        Assert.True(export.ExportTo(exported), export.StatusText);
        Assert.Contains("Exported combat", export.StatusText);
        AssertSamePackage(original, exported);

        // Reimported: the same settings as the original file.
        var before = SettingsImporter.Import(original).Profile;
        var after = SettingsImporter.Import(exported).Profile;
        Assert.Equal("combat", after.Name);
        Assert.Equal(Fingerprints(before.Root.Descendants()), Fingerprints(after.Root.Descendants()));
    }

    [AvaloniaFact]
    public void A_package_exported_as_cMUD_XML_reimports_equal()
    {
        using var dir = new TempDir();
        var original = WritePackage(dir, "combat");
        var session = SessionWith("Game", original);
        var export = new ExportSettingsViewModel(session) { Format = ExportFormat.Xml };
        export.Choices[0].IsChecked = false;
        export.Choices[1].IsChecked = true;
        Assert.Equal("combat.xml", export.SuggestedFileName);

        var xml = dir.File("combat"); // the extension is added
        Assert.True(export.ExportTo(xml), export.StatusText);
        Assert.Equal(xml + ".xml", export.ExportedPath);
        Assert.StartsWith("<?xml", File.ReadAllText(export.ExportedPath!));
        var reread = SettingsImporter.Import(export.ExportedPath!).Profile;
        var before = SettingsImporter.Import(original).Profile;
        Assert.Equal(Fingerprints(before.Root.Descendants()), Fingerprints(reread.Root.Descendants()));
    }

    [AvaloniaFact]
    public void The_session_and_its_packages_go_into_one_file_each_package_a_module_in_order()
    {
        using var dir = new TempDir();
        var combat = WritePackage(dir, "combat");
        var travel = dir.File("travel.pkg");
        var travelProfile = new Profile { Name = "travel" };
        travelProfile.Root.Add(new PathSetting { Name = "bank", Speedwalk = "2s" });
        CmudPackageWriter.Write(travelProfile, travel);
        var session = SessionWith("Game", combat, travel);

        var export = new ExportSettingsViewModel(session);
        foreach (var c in export.Choices) c.IsChecked = true;
        export.SelectedChoice = export.Choices[2];
        export.MoveUpCommand.Execute(null);                 // travel before combat
        Assert.Equal(["Game", "travel", "combat"], export.Choices.Select(c => c.Name));
        export.SelectedChoice = export.Choices[1];
        export.MoveUpCommand.Execute(null);                 // the session stays first
        Assert.Equal("Game", export.Choices[0].Name);
        Assert.Equal("Game.pkg", export.SuggestedFileName);

        var path = dir.File("game.pkg");
        Assert.True(export.ExportTo(path), export.StatusText);
        var reread = SettingsImporter.Import(path).Profile;
        Assert.Equal("Game", reread.Name);
        Assert.Contains(reread.Root.Children, i => i is Alias { Name: "own" });
        var modules = reread.Root.Children.OfType<ClassFolder>().Where(f => f.ObjectType != ClassObjectType.Class).Select(f => f.Name).ToList();
        Assert.Equal(["travel", "combat"], modules);
        Assert.Equal("2s", reread.All<PathSetting>().Single(p => p.Name == "bank").Speedwalk);
        Assert.Equal("kill %1", reread.All<Alias>().Single(a => a.Name == "kk").Script);
        // The session's own settings are not inside the modules, and nothing is marked transient.
        Assert.DoesNotContain(reread.Root.Descendants(), i => i.Transient);

        // XML, session only: no package settings.
        export.Format = ExportFormat.Xml;
        foreach (var c in export.Choices.Skip(1)) c.IsChecked = false;
        Assert.True(export.ExportTo(dir.File("own.xml")));
        var own = SettingsImporter.Import(dir.File("own.xml")).Profile;
        Assert.Equal(["gold", "own"], own.Root.Descendants().Select(i => i.Name).Order());
    }

    [AvaloniaFact]
    public void Nothing_checked_cannot_be_exported()
    {
        var export = new ExportSettingsViewModel(SessionWith("Game"));
        export.Choices[0].IsChecked = false;
        Assert.False(export.ExportCommand.CanExecute(null));
        Assert.False(export.ExportTo(Path.Combine(Path.GetTempPath(), "never.pkg")));
        Assert.Equal("Choose what to export.", export.StatusText);
    }

    [AvaloniaFact]
    public async Task File_Export_Settings_opens_the_dialog_for_the_active_session()
    {
        using var dir = new TempDir();
        var windows = new ExportWindows();
        var vm = new MainWindowViewModel(new ProfileLibrary(new MemoryProfileStore()), new FakeSessionFactory(p => new FakeMudSession(p)),
            windows, new UnavailableImportService(), new MemoryPreferencesStore()) { Layouts = new AzMud.App.Docking.MemoryLayoutStore() };
        await vm.ExportSettingsCommand.ExecuteAsync(null);
        Assert.Empty(windows.Exports); // no session yet
        Assert.Contains("Open a session", vm.StatusText);

        var profile = vm.Library.Add(SessionWith("Game"));
        vm.ConnectTo(profile);
        windows.Path = dir.File("game.pkg");
        await vm.ExportSettingsCommand.ExecuteAsync(null);
        var export = Assert.Single(windows.Exports);
        Assert.Equal(windows.Path, export.ExportedPath);
        Assert.True(File.Exists(windows.Path));
        Assert.Equal("Game.pkg", windows.Suggested);
        vm.Dispose();
    }

    [AvaloniaFact]
    public void The_dialog_renders_without_binding_errors()
    {
        using var dir = new TempDir();
        using var errors = new BindingErrors();
        var window = new ExportSettingsWindow { DataContext = new ExportSettingsViewModel(SessionWith("Game", WritePackage(dir, "combat"))) };
        window.Show();
        Ui.Drain();
        Assert.Equal(2, window.FindControl<ListBox>("ChoiceList")!.ItemCount);
        window.Close();
        Assert.Empty(errors.Errors);
    }

    [AvaloniaFact]
    public void The_package_editor_moves_packages_up_and_down_the_load_order()
    {
        using var dir = new TempDir();
        var a = WritePackage(dir, "alpha");
        var b = WritePackage(dir, "beta");
        var session = SessionWith("Game", a, b);
        var editor = new SettingsEditorViewModel(session, _ => { }, () => { });
        editor.SelectedPackage = editor.Packages.Single(p => p.Name == "beta");
        Assert.False(editor.MovePackageDownCommand.CanExecute(null));
        Assert.True(editor.MovePackageUpCommand.CanExecute(null));
        editor.MovePackageUpCommand.Execute(null);

        Assert.Equal(["beta", "alpha"], PackageLoader.Loaded(session).Select(m => m.Name));
        Assert.Equal([b, a], PackageLoader.GetPaths(session));
        Assert.Equal(["beta", "alpha"], editor.Packages.Where(p => p.Kind == PackageTabKind.Package).Select(p => p.Name));
        Assert.Equal("beta", editor.SelectedPackage!.Name);
        Assert.False(editor.MovePackageUpCommand.CanExecute(null));

        // Reloading the session's packages keeps the new order.
        foreach (var m in PackageLoader.Loaded(session).ToList()) session.Root.Remove(m);
        PackageLoader.LoadAll(session);
        Assert.Equal(["beta", "alpha"], PackageLoader.Loaded(session).Select(m => m.Name));
        // The export dialog lists them in that order too.
        Assert.Equal(["Game", "beta", "alpha"], new ExportSettingsViewModel(session).Choices.Select(c => c.Name));
    }

    [AvaloniaFact]
    public void Every_sample_package_round_trips_through_a_session()
    {
        var folder = FindReferences("Packages");
        Assert.SkipWhen(folder is null, "testData/Packages is not present (local-only samples)");
        using var dir = new TempDir();
        var failures = new List<string>();
        foreach (var pkg in Directory.GetFiles(folder!, "*.pkg").Where(f => !f.EndsWith("_bak.pkg", StringComparison.OrdinalIgnoreCase)))
        {
            var copy = dir.File(Path.GetFileName(pkg));
            File.WriteAllBytes(copy, File.ReadAllBytes(pkg));
            try
            {
                var session = SessionWith("Game", copy);
                var export = new ExportSettingsViewModel(session);
                export.Choices[0].IsChecked = false;
                export.Choices[1].IsChecked = true;
                var output = dir.File("export-" + Path.GetFileName(pkg));
                Assert.True(export.ExportTo(output), export.StatusText);
                AssertSamePackage(copy, output);
            }
            catch (Exception ex) when (ex is not Xunit.Sdk.SkipException)
            {
                failures.Add($"{Path.GetFileName(pkg)}: {ex.Message}");
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    internal static string? FindReferences(string sub)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "testData", sub);
            if (Directory.Exists(candidate)) return candidate;
        }
        return null;
    }

    private sealed class ExportWindows : IWindowService
    {
        public List<ExportSettingsViewModel> Exports { get; } = [];
        public string? Path { get; set; }
        public string? Suggested { get; private set; }

        public Task ShowExportSettingsAsync(ExportSettingsViewModel export)
        {
            Exports.Add(export);
            export.PickSaveFile = (_, suggested, _) =>
            {
                Suggested = suggested;
                return Task.FromResult(Path);
            };
            return export.ExportCommand.ExecuteAsync(null);
        }

        public Task<Profile?> ShowSessionsAsync() => Task.FromResult<Profile?>(null);
        public void ShowSettingsEditor(SettingsEditorViewModel editor) { }
        public Task ShowPreferencesAsync(PreferencesViewModel preferences) => Task.CompletedTask;
        public Task<string?> PickFileAsync(string title, IReadOnlyList<FileFilter> filters) => Task.FromResult<string?>(null);
        public Task<string?> PickSaveFileAsync(string title, string suggestedName, IReadOnlyList<FileFilter> filters) => Task.FromResult<string?>(null);
        public void ShowRoomProperties(RoomPropertiesViewModel room) { }
        public Task ShowMessageAsync(string title, string message) => Task.CompletedTask;
        public void OpenUri(Uri uri) { }
        public void Quit() { }
    }
}
