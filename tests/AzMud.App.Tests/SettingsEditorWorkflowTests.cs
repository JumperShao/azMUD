using System.Text;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// The package editor's workflow: drafts, Save / Revert, the close prompt, following changes made outside the editor
/// (without clobbering unsaved edits), the kind filter and search, package tabs and package management, Compiled Code,
/// XML, keyboard shortcuts and moving settings between classes.
/// </summary>
public class SettingsEditorWorkflowTests
{
    private sealed class Rig
    {
        public Rig(Profile? profile = null, SettingsEditorOptions? options = null)
        {
            Profile = profile ?? new Profile { Name = "Rig" };
            Editor = new SettingsEditorViewModel(Profile, Changes.Add, () => Saves++, options);
        }

        public Profile Profile { get; }
        public SettingsEditorViewModel Editor { get; }
        public List<SettingItem?> Changes { get; } = [];
        public int Saves { get; private set; }

        public T Node<T>(Func<T, bool>? where = null) where T : SettingNodeViewModel =>
            Editor.AllNodes().OfType<T>().First(n => where?.Invoke(n) ?? true);
    }

    private static Profile Sample()
    {
        var p = new Profile { Name = "Sample" };
        var combat = p.Root.Add(new ClassFolder { Name = "Combat" });
        combat.Add(new Alias { Name = "kk", Script = "kill %1" });
        combat.Add(new Trigger { Pattern = "You are hungry", Script = "eat bread" });
        p.Root.Add(new ClassFolder { Name = "Travel" }).Add(new PathSetting { Name = "home", Speedwalk = "3n2e" });
        p.Root.Add(new Variable { Name = "gold", Value = "120" });
        p.Root.Add(new Macro { Key = "F5", Script = "look" });
        return p;
    }

    private static IEnumerable<SettingNodeViewModel> Visible(SettingsEditorViewModel editor) =>
        editor.AllNodes().Where(n => n.IsVisibleInTree && SettingsEditorViewModel.IsShown(n) && Ancestors(n).All(a => a.IsVisibleInTree));

    private static IEnumerable<SettingNodeViewModel> Ancestors(SettingNodeViewModel n)
    {
        for (var p = n.Parent; p is not null; p = p.Parent) yield return p;
    }

    // ------------------------------------------------------------------ drafts, Save, Revert

    [AvaloniaFact]
    public void Edits_AreDrafts_UntilSave_AndRevertThrowsThemAway()
    {
        var r = new Rig(Sample());
        var alias = r.Node<AliasNodeViewModel>();
        var live = (Alias)alias.Model;

        alias.Script = "kill %1;loot";
        alias.Name = "kx";
        Assert.Equal("kill %1", live.Script);
        Assert.Equal("kk", live.Name);
        Assert.True(alias.IsModified);
        Assert.True(r.Editor.IsDirty);
        Assert.Contains("(unsaved)", r.Editor.Title);
        Assert.Contains("1 unsaved change", r.Editor.Summary);
        Assert.Empty(r.Changes);

        r.Editor.Revert();
        Assert.False(r.Editor.IsDirty);
        alias = r.Node<AliasNodeViewModel>();
        Assert.Equal("kk", alias.Name);
        Assert.Equal("kill %1", alias.Script);

        alias.Script = "kill %1;loot";
        r.Editor.SaveCommand.Execute(null);
        Assert.Equal("kill %1;loot", live.Script);
        Assert.False(r.Editor.IsDirty);
        Assert.False(alias.IsModified);
        Assert.Equal([live], r.Changes);
        Assert.Equal(1, r.Saves);
        Assert.False(r.Editor.SaveCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void ChangingAFieldBack_LeavesNothingToSave()
    {
        var r = new Rig(Sample());
        var alias = r.Node<AliasNodeViewModel>();
        alias.Script = "something else";
        Assert.True(r.Editor.IsDirty);
        alias.Script = "kill %1";
        Assert.False(alias.IsModified);
        Assert.False(r.Editor.IsDirty);
    }

    [AvaloniaFact]
    public void AddDeleteAndMove_AreAppliedOnSave()
    {
        var r = new Rig(Sample());
        var combat = r.Node<ClassNodeViewModel>(c => c.Name == "Combat");
        var travel = r.Node<ClassNodeViewModel>(c => c.Name == "Travel");
        var liveCombat = combat.Folder;

        // Add into Combat, delete the trigger, move the alias to Travel.
        r.Editor.Selected = combat;
        r.Editor.Add(SettingKind.Variable);
        var added = r.Editor.Selected!;
        ((VariableNodeViewModel)added).Name = "target";
        r.Editor.DeleteNode(r.Node<TriggerNodeViewModel>());
        Assert.True(r.Editor.MoveTo(r.Node<AliasNodeViewModel>(), travel));
        Assert.False(r.Editor.MoveTo(combat, combat)); // not into itself

        Assert.Equal(2, liveCombat.Children.Count); // nothing applied yet
        Assert.Equal(3, r.Editor.UnsavedCount); // the new variable, the deleted trigger, the moved alias
        r.Editor.Save();

        Assert.Equal(["target"], liveCombat.Children.Select(c => c.Name));
        Assert.Equal(["home", "kk"], travel.Folder.Children.Select(c => c.Name));
        Assert.DoesNotContain(r.Profile.Root.Descendants(), i => i is Trigger);
        Assert.Contains(null, r.Changes);
        Assert.False(r.Editor.IsDirty);
        Assert.Equal(0, r.Editor.UnsavedCount);
    }

    [AvaloniaFact]
    public async Task Delete_AsksFirst()
    {
        var r = new Rig(Sample());
        var answers = new Queue<int?>([1, 0]); // Cancel, then Delete
        var questions = new List<string>();
        r.Editor.Ask = (q, buttons) =>
        {
            questions.Add(q);
            Assert.Equal(["Delete", "Cancel"], buttons);
            return Task.FromResult(answers.Dequeue());
        };
        r.Editor.Selected = r.Node<ClassNodeViewModel>(c => c.Name == "Combat");
        await r.Editor.DeleteCommand.ExecuteAsync(null);
        Assert.Contains(r.Editor.Nodes, n => n.Name == "Combat");
        await r.Editor.DeleteCommand.ExecuteAsync(null);
        Assert.DoesNotContain(r.Editor.Nodes, n => n.Name == "Combat");
        Assert.Contains("the 2 settings in it", questions[0]);
        Assert.Contains(r.Profile.Root.Children, c => c.Name == "Combat"); // until Save
        r.Editor.Save();
        Assert.DoesNotContain(r.Profile.Root.Children, c => c.Name == "Combat");
    }

    // ------------------------------------------------------------------ closing

    [AvaloniaFact]
    public async Task Close_WithUnsavedEdits_AsksSaveDiscardCancel()
    {
        var r = new Rig(Sample());
        var closed = 0;
        r.Editor.CloseRequested += (_, _) => closed++;
        var answer = 2;
        r.Editor.Ask = (_, buttons) =>
        {
            Assert.Equal(["Save", "Discard", "Cancel"], buttons);
            return Task.FromResult<int?>(answer);
        };
        var alias = r.Node<AliasNodeViewModel>();
        var live = (Alias)alias.Model;

        alias.Script = "one";
        Assert.False(r.Editor.CanCloseNow);
        await r.Editor.CloseCommand.ExecuteAsync(null); // Cancel
        Assert.Equal(0, closed);
        Assert.True(r.Editor.IsDirty);

        answer = 1; // Discard
        await r.Editor.CloseCommand.ExecuteAsync(null);
        Assert.Equal(1, closed);
        Assert.Equal("kill %1", live.Script);
        Assert.False(r.Editor.IsDirty);

        r.Editor.OnOpened();
        r.Node<AliasNodeViewModel>().Script = "two";
        answer = 0; // Save
        await r.Editor.CloseCommand.ExecuteAsync(null);
        Assert.Equal(2, closed);
        Assert.Equal("two", live.Script);
        Assert.Equal(1, r.Saves);
    }

    [AvaloniaFact]
    public void TheWindowsCloseButton_WithUnsavedEdits_Asks()
    {
        var r = new Rig(Sample());
        var asked = 0;
        r.Editor.Ask = (_, _) =>
        {
            asked++;
            return Task.FromResult<int?>(2); // Cancel
        };
        var window = new SettingsEditorWindow { DataContext = r.Editor, Width = 1000, Height = 700 };
        window.Show();
        Ui.Drain();
        r.Node<AliasNodeViewModel>().Script = "changed";
        window.Close();
        Ui.Drain();
        Assert.Equal(1, asked);
        Assert.True(window.IsVisible);

        r.Editor.Ask = (_, _) => Task.FromResult<int?>(1); // Discard
        window.Close();
        Ui.Drain();
        Assert.False(window.IsVisible);
        Assert.Equal("kill %1", ((Alias)r.Node<AliasNodeViewModel>().Model).Script);
    }

    // ------------------------------------------------------------------ outside changes

    [AvaloniaFact]
    public void Sync_FollowsOutsideChanges_WithoutClobberingDrafts()
    {
        var r = new Rig(Sample());
        var gold = r.Node<VariableNodeViewModel>();
        var alias = r.Node<AliasNodeViewModel>();
        alias.Script = "my edit";
        r.Editor.Selected = alias;

        // Outside: a new alias, a changed variable, the edited alias changed too, and a class reordered.
        var liveAlias = (Alias)alias.Model;
        liveAlias.Script = "script edit";
        ((Variable)gold.Model).Value = "999";
        r.Profile.Root.Add(new Alias { Name = "new1", Script = "x" });
        r.Editor.Sync();

        Assert.Contains(r.Editor.Nodes, n => n.Name == "new1");
        Assert.Equal("999", gold.Value);
        Assert.Equal("my edit", alias.Script); // the draft stays
        Assert.True(alias.HasExternalChange);
        Assert.True(r.Editor.ShowExternalChangeNotice);
        Assert.Contains("Changed outside", r.Editor.ExternalChangeText);

        // Keep mine: Save overwrites the outside change.
        r.Editor.KeepMineCommand.Execute(null);
        Assert.False(alias.HasExternalChange);
        r.Editor.Save();
        Assert.Equal("my edit", liveAlias.Script);

        // Reload: the draft goes, the live setting shows.
        alias.Script = "again";
        liveAlias.Script = "from a script";
        r.Editor.Sync();
        Assert.True(alias.HasExternalChange);
        r.Editor.ReloadSelectedCommand.Execute(null);
        Assert.Equal("from a script", alias.Script);
        Assert.False(r.Editor.IsDirty);
    }

    [AvaloniaFact]
    public void Sync_KeepsSettingsAddedAndDeletedInTheEditor()
    {
        var r = new Rig(Sample());
        r.Editor.Selected = r.Node<ClassNodeViewModel>(c => c.Name == "Combat");
        r.Editor.Add(SettingKind.Alias);
        var added = r.Editor.Selected!;
        r.Editor.DeleteNode(r.Node<MacroNodeViewModel>());
        r.Profile.Root.Add(new Variable { Name = "outside" });
        r.Node<ClassNodeViewModel>(c => c.Name == "Combat").Folder.Add(new Alias { Name = "also" });

        r.Editor.Sync();
        Assert.Contains(r.Editor.AllNodes(), n => ReferenceEquals(n, added));
        Assert.DoesNotContain(r.Editor.AllNodes(), n => n is MacroNodeViewModel);
        Assert.Contains(r.Editor.AllNodes(), n => n.Name == "outside");
        Assert.Contains(r.Editor.AllNodes(), n => n.Name == "also");

        r.Editor.Save();
        Assert.Contains(r.Profile.Root.Descendants(), i => ReferenceEquals(i, added.Model));
        Assert.Contains(r.Profile.Root.Descendants(), i => i.Name == "outside");
        Assert.Contains(r.Profile.Root.Descendants(), i => i.Name == "also");
        Assert.DoesNotContain(r.Profile.Root.Descendants(), i => i is Macro);
    }

    [AvaloniaFact]
    public void DeletedOutsideWhileEdited_IsKept_AndSaveAddsItAgain()
    {
        var r = new Rig(Sample());
        var macro = r.Node<MacroNodeViewModel>();
        macro.Script = "look;score";
        r.Profile.Root.Remove(macro.Model);
        r.Editor.Sync();
        Assert.Contains(r.Editor.AllNodes(), n => ReferenceEquals(n, macro));
        Assert.True(macro.HasExternalChange);
        Assert.Contains("Deleted outside", macro.ExternalChangeText);
        r.Editor.Save();
        Assert.Equal("look;score", Assert.Single(r.Profile.All<Macro>()).Script);
    }

    [AvaloniaFact]
    public async Task QueuedChanges_RefreshOnlyTheChangedNode_AndAreCoalesced()
    {
        var p = Sample();
        for (var i = 0; i < 2000; i++) p.Root.Add(new Variable { Name = "v" + i, Value = "0" });
        var r = new Rig(p, new SettingsEditorOptions { LiveRefreshInterval = TimeSpan.FromMilliseconds(40) });
        var gold = r.Node<VariableNodeViewModel>(v => v.Name == "gold");
        var live = (Variable)gold.Model;
        var syncs = r.Editor.SyncCount;

        // 1000 changes a second for a second: bounded refreshes, no full reconcile.
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 1000; i++)
        {
            live.Value = i.ToString();
            r.Editor.QueueExternalChange(live);
            if (i % 10 == 0)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                await Task.Delay(10);
            }
        }
        await Ui.WaitUntil(() => gold.Value == "999", what: "last value shown");
        Assert.Equal(syncs, r.Editor.SyncCount);
        Assert.InRange(r.Editor.RefreshCount, 1, 1 + (int)(sw.ElapsedMilliseconds / 40) + 5);

        // A new setting reconciles the tree (once, for a burst).
        var added = p.Root.Add(new Variable { Name = "brandnew" });
        for (var i = 0; i < 50; i++) r.Editor.QueueExternalChange(added);
        await Ui.WaitUntil(() => r.Editor.NodeOf(added) is not null, what: "new node");
        Assert.Equal(syncs + 1, r.Editor.SyncCount);
    }

    [AvaloniaFact]
    public async Task PromptTrigger_UpdatesTheSelectedVariablesValueBox()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p =>
        {
            p.Root.Add(new Variable { Name = "hp", Value = "0" });
            p.Root.Add(new Trigger { Pattern = "~<(%d)hp~>", Script = "#var hp %1", Flags = TriggerFlags.OnPrompt });
            p.Root.Add(new Variable { Name = "mine", Value = "a" });
        });
        await h.ViewModel.ShowSettingsEditorCommand.ExecuteAsync(null);
        var editor = h.Windows.SettingsEditors.Last();
        var hp = editor.AllNodes().OfType<VariableNodeViewModel>().Single(v => v.Name == "hp");
        var mine = editor.AllNodes().OfType<VariableNodeViewModel>().Single(v => v.Name == "mine");
        mine.Value = "my draft";
        editor.Selected = hp;
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1000, Height = 700 };
        window.Show();
        Ui.Drain();

        h.Client.ReceiveData(Encoding.ASCII.GetBytes("\r\n<42hp> ").Concat(new byte[] { 255, 249 }).ToArray()); // IAC GA: a prompt
        await Ui.WaitUntil(() => h.Profile.FindVariable("hp")?.Value == "42", what: "trigger set @hp");
        await Ui.WaitUntil(() => window.GetVisualDescendants().OfType<TextBox>().Any(t => t.Text == "42" && t.IsEffectivelyVisible), what: "Value box shows 42");
        Assert.Equal("42", hp.Detail);

        // A draft is not overwritten by the script: it keeps the edit and shows the notice.
        h.ViewModel.Input.Submit("#var mine {from the command line}");
        await Ui.WaitUntil(() => mine.HasExternalChange, what: "notice on the edited variable");
        Assert.Equal("my draft", mine.Value);
        editor.Selected = mine;
        Ui.Drain();
        Assert.True(editor.ShowExternalChangeNotice);
        Assert.Contains(window.GetVisualDescendants().OfType<Avalonia.Controls.Button>(), b => b.Content as string == "Reload" && b.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task TimerDrivenChange_UpdatesTheTreeLabel()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false, configure: p =>
        {
            p.Root.Add(new Variable { Name = "ticks", Value = "0" });
            p.Root.Add(new Alarm { Name = "ticker", TimeSpec = "*0.2", Script = "#add ticks 1" });
        });
        await h.ViewModel.ShowSettingsEditorCommand.ExecuteAsync(null);
        var editor = h.Windows.SettingsEditors.Last();
        var ticks = editor.AllNodes().OfType<VariableNodeViewModel>().Single(v => v.Name == "ticks");
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1000, Height = 700 };
        window.Show();
        await Ui.WaitUntil(() => int.TryParse(ticks.Detail, out var n) && n >= 2, timeoutMs: 8000, what: "tick count in the tree");
        await Ui.WaitUntil(() => window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == ticks.Detail), what: "tree shows the value");
        window.Close();
        // Stop the alarm before the session goes, so no timer tick outlives the test.
        h.ViewModel.Input.Submit("#T- ticker");
        await Task.Delay(300);
        Ui.Drain();
    }

    // ------------------------------------------------------------------ filter, search, package tabs

    [AvaloniaFact]
    public void KindFilter_AndSearch_FilterTheTree()
    {
        var r = new Rig(Sample());
        var aliases = r.Editor.KindFilters.Single(f => f.Kind == SettingKind.Alias);
        aliases.Toggle();
        Assert.Equal(["Combat", "kk"], Visible(r.Editor).Select(n => n.Name));
        r.Editor.KindFilters.Single(f => f.Kind == SettingKind.Macro).Toggle(additive: true);
        Assert.Equal(["Combat", "kk", "F5"], Visible(r.Editor).Select(n => n.Name));
        aliases.Toggle(); // exclusive click on an already-checked filter with others: aliases only
        Assert.Equal(["Combat", "kk"], Visible(r.Editor).Select(n => n.Name));

        r.Editor.ClearFilters();
        Assert.Equal(r.Editor.AllNodes().Count(), Visible(r.Editor).Count());

        r.Editor.SearchText = "bread"; // the trigger's script
        Assert.Equal(["Combat", "You are hungry"], Visible(r.Editor).Select(n => n.Label));
        r.Editor.SearchText = "HUNGRY"; // the pattern, any case
        Assert.Contains(Visible(r.Editor), n => n is TriggerNodeViewModel);
        r.Editor.SearchText = "3n2e"; // a path's speedwalk
        Assert.Equal(["Travel", "home"], Visible(r.Editor).Select(n => n.Name));

        // Without class folders: a flat list of the matching settings.
        r.Editor.SearchText = "";
        r.Editor.ShowClassFolders = false;
        Assert.Equal(["kk", "You are hungry", "home", "gold", "F5"], r.Editor.TreeRoots.Select(n => n.Label));
        Assert.All(r.Editor.TreeRoots, n => Assert.Null(n.TreeChildren));
    }

    [AvaloniaFact]
    public void PackageTabs_ShowTheSessionAndEachPackage()
    {
        var p = Sample();
        var window = p.Root.Add(new ClassFolder { Name = "chat", ObjectType = ClassObjectType.Window });
        window.Add(new Trigger { Pattern = "* tells you *" });
        var module = p.Root.Add(new ClassFolder { Name = "combatpkg", ObjectType = ClassObjectType.Module, Transient = true });
        module.SetExtension(PackageLoader.PackageExtension, "/tmp/combat.pkg");
        module.Add(new Alias { Name = "fb", Script = "cast fireball" });
        var r = new Rig(p);

        Assert.Equal(["All", "Sample", "chat", "combatpkg"], r.Editor.Packages.Select(t => t.Name));
        Assert.Equal(PackageTabKind.All, r.Editor.SelectedPackage!.Kind);
        Assert.Contains(Visible(r.Editor), n => n.Name == "fb");

        r.Editor.SelectedPackage = r.Editor.Packages[1]; // the session: no packages
        Assert.DoesNotContain(Visible(r.Editor), n => n.Name is "fb" or "chat" or "combatpkg");
        Assert.Contains(Visible(r.Editor), n => n.Name == "kk");

        r.Editor.SelectedPackage = r.Editor.Packages[3];
        Assert.True(r.Editor.IsSharedPackage);
        Assert.Contains("/tmp/combat.pkg", r.Editor.SharedPackageNote);
        var root = Assert.Single(r.Editor.TreeRoots);
        Assert.Equal("combatpkg", root.Name);
        Assert.True(r.Editor.UnloadPackageCommand.CanExecute(null));
        Assert.Equal(["(root)", "combatpkg"], r.Editor.ClassChoices.Select(c => c.Label.Trim()));

        // A setting added on a package tab goes into that package.
        r.Editor.Selected = null;
        r.Editor.Add(SettingKind.Alias);
        Assert.Same(root, r.Editor.Selected!.Parent);

        // The class selector roots the tree at a class.
        r.Editor.SelectedPackage = r.Editor.Packages[0];
        r.Editor.SelectedClassChoice = r.Editor.ClassChoices.Single(c => c.Label.Trim() == "Combat");
        Assert.Equal(["kk", "You are hungry"], r.Editor.TreeRoots.Select(n => n.Label));
    }

    [AvaloniaFact]
    public void LibraryPackages_CreateLoadEditSaveBackExportAndUnload()
    {
        using var dir = new TempDir();
        var library = Path.Combine(dir.Path, "packages");
        var p = Sample();
        var r = new Rig(p, new SettingsEditorOptions { PackageLibraryDirectory = library });

        Assert.True(r.Editor.CreatePackage("combat"));
        var tab = Assert.Single(r.Editor.Packages, t => t.Kind == PackageTabKind.Package);
        Assert.Same(tab, r.Editor.SelectedPackage);
        // cMUD creates the package's first module, named as the package: the tab is that module.
        Assert.Equal(ClassObjectType.Module, tab.Node!.Folder.ObjectType);
        Assert.Equal("combat", tab.Node.Folder.Name);
        Assert.Equal("combat", Assert.Single(new PackageLibrary(library).Load("combat").Profile.Root.Children).Name);
        Assert.Equal(["combat"], PackageLoader.GetPaths(p));
        Assert.Contains(null, r.Changes);
        r.Editor.RefreshLibrary();
        Assert.True(Assert.Single(r.Editor.LibraryPackages).IsLoaded);

        // Edit the package and save: it is written back to the library.
        r.Editor.Selected = tab.Node;
        r.Editor.Add(SettingKind.Alias);
        ((AliasNodeViewModel)r.Editor.Selected!).Name = "fb";
        ((AliasNodeViewModel)r.Editor.Selected!).Script = "cast fireball";
        Assert.True(r.Editor.IsSelectionInSharedPackage);
        r.Editor.Save();
        Assert.Contains("written back", r.Editor.StatusText);
        var reread = new PackageLibrary(library).Load("combat");
        Assert.Equal("cast fireball", Assert.Single(reread.Profile.All<Alias>()).Script);

        // Export the package as cMUD XML and as a .pkg.
        var xml = Path.Combine(dir.Path, "combat.xml");
        Assert.True(r.Editor.ExportTo(xml));
        Assert.Contains("<alias name=\"fb\"", File.ReadAllText(xml));
        var pkg = Path.Combine(dir.Path, "combat.pkg");
        Assert.True(r.Editor.ExportTo(pkg));
        Assert.Equal("fb", Assert.Single(AzMud.Import.SettingsImporter.Import(pkg).Profile.All<Alias>()).Name);

        // Unload: gone from the session and its list; still in the library.
        r.Editor.UnloadPackageCommand.Execute(null);
        Ui.Drain();
        Assert.DoesNotContain(r.Editor.Packages, t => t.Kind == PackageTabKind.Package);
        Assert.Empty(PackageLoader.GetPaths(p));
        Assert.Empty(PackageLoader.Loaded(p));
        Assert.False(Assert.Single(r.Editor.LibraryPackages).IsLoaded);
        Assert.True(r.Editor.LoadLibraryPackage("combat"));
        Assert.Equal("fb", Assert.Single(PackageLoader.Loaded(p)).Children.Single().Name);
    }

    // ------------------------------------------------------------------ Compiled Code, XML

    [AvaloniaFact]
    public void CompiledCode_ShowsTheTree_OrTheDiagnostics_AndTheScriptIsUnderlined()
    {
        var p = new Profile();
        var good = p.Root.Add(new Alias { Name = "ok", Script = "#if (@hp < 10) {flee} {#echo fine}\nkill @target" });
        var bad = p.Root.Add(new Alias { Name = "bad", Script = "#if (@hp > ) {flee}" });
        var lua = p.Root.Add(new Alias { Name = "lua", Language = ScriptLanguage.Lua, Script = "if x then" });
        var trigger = p.Root.Add(new Trigger { Pattern = "^You get (%d) coins", Script = "#var gold %1" });
        var r = new Rig(p);

        var ok = ScriptAnalysis.Analyze(r.Editor.NodeOf(good)!);
        Assert.False(ok.HasErrors);
        Assert.Contains("#IF", ok.Tree);
        Assert.Contains("(< @hp 10)", ok.Tree);
        Assert.Contains("send/alias kill", ok.Tree);

        var badNode = (ScriptedNodeViewModel)r.Editor.NodeOf(bad)!;
        var result = ScriptAnalysis.Analyze(badNode);
        Assert.True(result.HasErrors);
        Assert.Contains(result.Diagnostics, d => d.IsError && d.Line == 1);
        Assert.Contains(badNode.ScriptMarkers, m => m.IsError);

        var luaNode = (ScriptedNodeViewModel)r.Editor.NodeOf(lua)!;
        Assert.True(ScriptAnalysis.Analyze(luaNode).HasErrors);
        Assert.NotEmpty(luaNode.ScriptMarkers);

        var t = ScriptAnalysis.Analyze(r.Editor.NodeOf(trigger)!);
        Assert.Equal(@"^You\ get\ (?<1>\d+)\ coins", t.PatternRegex);

        // The tab, through the editor: follows edits.
        r.Editor.Selected = badNode;
        r.Editor.SelectTab(EditorTab.Compiled);
        Assert.True(r.Editor.CompiledCode!.HasErrors);
        badNode.Script = "#if (@hp > 10) {flee}";
        Assert.False(r.Editor.CompiledCode!.HasErrors);
        Assert.Empty(badNode.ScriptMarkers);
    }

    public static TheoryData<string> XmlItems => new() { "alias", "trigger", "variable", "macro", "event", "button", "function", "path", "tab" };

    private static SettingItem XmlItem(string kind) => kind switch
    {
        "alias" => new Alias { Name = "kk", Script = "kill %1", Parameters = { "$target" }, Priority = 20, Comment = "notes" },
        "trigger" => new Trigger { Pattern = "^You get (%d) coins", Script = "#var gold %1", Flags = TriggerFlags.OnLine | TriggerFlags.CaseSensitive, Conditions = { } },
        "variable" => new Variable { Name = "list", Type = VariableType.StringList, Value = "a|b|c", Sorted = true },
        "macro" => new Macro { Key = "F5", Script = "look", Options = MacroOptions.Append },
        "event" => new EventSetting { EventName = "onConnect", Script = "#echo hi", Parameters = { "$a" } },
        "button" => new AzMud.Core.Model.Button { Caption = "Kill", Script = "kill", Type = ButtonType.Toggle, OffCaption = "Stop", OffScript = "flee" },
        "function" => new FunctionSetting { Name = "add", Parameters = { "$a", "$b" }, Script = "#RETURN $a+$b" },
        "path" => new PathSetting { Name = "home", Speedwalk = "3n2e" },
        _ => new TabWord { Name = "fireball", Value = "cast fireball" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(XmlItems))]
    public void XmlTab_RoundTrips(string kind)
    {
        var original = XmlItem(kind);
        var p = new Profile();
        var live = p.Root.Add(SettingFactory.ShallowCopy(original));
        var r = new Rig(p);
        var node = r.Editor.NodeOf(live)!;
        r.Editor.Selected = node;
        r.Editor.SelectTab(EditorTab.Xml);
        Assert.StartsWith("<?xml", r.Editor.XmlText);
        Assert.True(r.Editor.IsXmlEditable);

        // Reading the XML back changes nothing.
        Assert.True(r.Editor.ApplyXml(), r.Editor.XmlError);
        Assert.False(r.Editor.IsDirty);

        // An edit in the XML lands in the draft, then in the live setting on Save.
        var edited = r.Editor.XmlText.Replace("</cmud>", "").Replace("<cmud>", "");
        var marker = kind == "trigger" ? "<pattern>" : null;
        r.Editor.XmlText = marker is null
            ? r.Editor.XmlText.Replace("enabled=\"false\"", "").Replace($"<{ElementOf(kind)} ", $"<{ElementOf(kind)} enabled=\"false\" ")
            : r.Editor.XmlText.Replace("^You get", "^You now get");
        Assert.True(r.Editor.ApplyXml(), r.Editor.XmlError);
        Assert.True(r.Editor.IsDirty);
        r.Editor.Save();
        if (kind == "trigger") Assert.Equal("^You now get (%d) coins", ((Trigger)live).Pattern);
        else Assert.False(live.Enabled);
        _ = edited;

        // Everything else survived the trip.
        live.Enabled = original.Enabled;
        if (live is Trigger lt) lt.Pattern = ((Trigger)original).Pattern;
        Assert.True(SettingSnapshot.SameContent(original, live), SettingSnapshot.Fingerprint(live));
    }

    private static string ElementOf(string kind) => kind switch
    {
        "variable" => "var",
        "function" => "func",
        _ => kind,
    };

    [AvaloniaFact]
    public void XmlTab_RejectsBrokenXmlAndOtherKinds()
    {
        var p = new Profile();
        var alias = p.Root.Add(new Alias { Name = "kk" });
        var r = new Rig(p);
        r.Editor.Selected = r.Editor.NodeOf(alias);
        r.Editor.SelectTab(EditorTab.Xml);
        r.Editor.XmlText = "<cmud><alias name=\"a\"><value>x</value></cmud>";
        Assert.False(r.Editor.ApplyXml());
        Assert.NotNull(r.Editor.XmlError);
        r.Editor.XmlText = "<cmud><var name=\"a\"><value>x</value></var></cmud>";
        Assert.False(r.Editor.ApplyXml());
        Assert.Contains("not a alias", r.Editor.XmlError);
        Assert.True(r.Editor.IsDirty); // the XML edit is pending (Save would refuse it)
        r.Editor.ResetXmlCommand.Execute(null);
        Assert.False(r.Editor.IsDirty);
    }

    // ------------------------------------------------------------------ keyboard, drag and drop

    private static RawInputModifiers Command => PlatformInfo.IsMacOS ? RawInputModifiers.Meta : RawInputModifiers.Control;

    [AvaloniaFact]
    public void Keyboard_SaveSearchNewAndDelete()
    {
        var r = new Rig(Sample());
        var answers = 0;
        r.Editor.Ask = (_, _) =>
        {
            answers++;
            return Task.FromResult<int?>(0);
        };
        var window = new SettingsEditorWindow { DataContext = r.Editor, Width = 1100, Height = 720 };
        window.Show();
        Ui.Drain();

        r.Node<AliasNodeViewModel>().Script = "via keyboard";
        window.KeyPressQwerty(PhysicalKey.S, Command);
        Ui.Drain();
        Assert.Equal("via keyboard", ((Alias)r.Node<AliasNodeViewModel>().Model).Script);
        Assert.Equal(1, r.Saves);

        window.KeyPressQwerty(PhysicalKey.F, Command);
        Ui.Drain();
        Assert.True(window.FindControl<TextBox>("SearchBox")!.IsFocused);
        window.KeyTextInput("hungry");
        Ui.Drain();
        Assert.Equal("hungry", r.Editor.SearchText);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Ui.Drain();
        Assert.Equal("", r.Editor.SearchText);

        window.KeyPressQwerty(PhysicalKey.N, Command);
        Ui.Drain();
        Assert.True(window.FindControl<Avalonia.Controls.Button>("NewButton")!.Flyout!.IsOpen);
        window.FindControl<Avalonia.Controls.Button>("NewButton")!.Flyout!.Hide();

        var tree = window.FindControl<ListBox>("Tree")!;
        r.Editor.Selected = r.Node<MacroNodeViewModel>();
        Ui.Drain();
        tree.GetVisualDescendants().OfType<ListBoxItem>().First(i => i.DataContext is MacroNodeViewModel).Focus();
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Ui.Drain();
        Assert.Equal(1, answers);
        Assert.DoesNotContain(r.Editor.AllNodes(), n => n is MacroNodeViewModel);
        window.Close();
        Ui.Drain();
    }

    [AvaloniaFact]
    public void MovingASettingToAnotherClass_KeepsItsDraft()
    {
        var r = new Rig(Sample());
        var alias = r.Node<AliasNodeViewModel>();
        var travel = r.Node<ClassNodeViewModel>(c => c.Name == "Travel");
        alias.Script = "moved and edited";
        r.Editor.MoveTo(alias, travel, 0);
        Assert.Same(travel, alias.Parent);
        Assert.Equal("Travel", alias.ClassPath);
        Assert.True(alias.IsMoved);
        r.Profile.Root.Add(new Variable { Name = "meanwhile" });
        r.Editor.Sync(); // an outside change does not undo the move
        Assert.Same(travel, alias.Parent);
        r.Editor.Save();
        Assert.Same(travel.Folder, alias.Model.Parent);
        Assert.Equal(0, travel.Folder.Children.ToList().IndexOf(alias.Model));
        Assert.Equal("moved and edited", ((Alias)alias.Model).Script);
    }

    [Theory]
    [InlineData("KEY8", "KEY_PAD8")]
    [InlineData("key5", "KEY_PAD5")]
    [InlineData("ADD", "KEY_PAD+")]
    [InlineData("CTRL-SUB", "CTRL-KEY_PAD-")]
    [InlineData("KEY_PAD-", "KEY_PAD-")]
    [InlineData("F5", "F5")]
    [InlineData("CTRL-ALT-DEC", "CTRL-ALT-KEY_PAD.")]
    [InlineData("SHIFT-CTRL-UP", "CTRL-SHIFT-UP")]
    [InlineData("shift-alt-ctrl-F2", "CTRL-ALT-SHIFT-F2")]
    [InlineData("CMD-SHIFT-K", "SHIFT-META-K")]
    public void ImportedKeypadMacroNames_MatchTheKeypadKeys(string cmud, string canonical) =>
        Assert.Equal(canonical, AzMud.App.Input.ProfileKeyMacroHandler.CanonicalKey(cmud));

    [Fact]
    public void Macros_on_keys_macOS_keeps_get_a_note_on_where_to_free_them()
    {
        var note = AzMud.App.Input.ProfileKeyMacroHandler.MacOSReservedNotice(["SHIFT-CTRL-UP", "CTRL-UP", "F5", "KEY8"])!;
        Assert.Contains("CTRL-UP (Mission Control)", note);
        Assert.DoesNotContain("CTRL-SHIFT-UP", note);
        Assert.Contains("standard function keys", note);
        Assert.Null(AzMud.App.Input.ProfileKeyMacroHandler.MacOSReservedNotice(["KEY8", "CTRL-SHIFT-UP", "ALT-F5"]));
    }
}
