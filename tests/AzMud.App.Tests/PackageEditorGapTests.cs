using AzMud.App.Controls;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Import;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// The package editor's search with next and previous, cMUD's F3–F11 kind keys, the XML tab's edits applied on Save,
/// default packages hidden until View › Show default packages, packages written back with a backup of the file first,
/// and copying settings by dragging with Shift.
/// </summary>
public class PackageEditorGapTests
{
    private sealed class Rig
    {
        public Rig(Profile? profile = null, SettingsEditorOptions? options = null)
        {
            Profile = profile ?? Sample();
            Editor = new SettingsEditorViewModel(Profile, Changes.Add, () => Saves++, options);
        }

        public Profile Profile { get; }
        public SettingsEditorViewModel Editor { get; }
        public List<SettingItem?> Changes { get; } = [];
        public int Saves { get; private set; }

        public SettingNodeViewModel Node(string label) => Editor.AllNodes().Single(n => n.Label == label);
    }

    private static Profile Sample()
    {
        var p = new Profile { Name = "Sample" };
        var combat = p.Root.Add(new ClassFolder { Name = "Combat" });
        combat.Add(new Alias { Name = "kk", Script = "kill %1" });
        combat.Add(new Alias { Name = "ks", Script = "kick" });
        combat.Add(new Trigger { Pattern = "You are hungry", Script = "eat bread" });
        p.Root.Add(new ClassFolder { Name = "Travel" }).Add(new PathSetting { Name = "home", Speedwalk = "3n2e" });
        p.Root.Add(new Variable { Name = "gold", Value = "120" });
        p.Root.Add(new Macro { Key = "F5", Script = "look" });
        return p;
    }

    private static SettingsEditorWindow Open(SettingsEditorViewModel editor)
    {
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1100, Height = 720 };
        window.Show();
        Ui.Drain();
        return window;
    }

    // ------------------------------------------------------------------ search

    [AvaloniaFact]
    public void Search_NextAndPrevious_WalkTheMatchesInTreeOrder_AndWrap()
    {
        var r = new Rig();
        r.Editor.SearchText = "k"; // kk, ks (names and scripts) and the macro's script "look"
        Assert.Equal(["kk", "ks", "F5"], r.Editor.SearchMatches.Select(n => n.Label));
        Assert.Equal("3 found", r.Editor.SearchMatchText);

        r.Editor.FindNext();
        Assert.Equal("kk", r.Editor.Selected!.Label);
        Assert.Equal("1 of 3", r.Editor.SearchMatchText);
        r.Editor.FindNext();
        r.Editor.FindNext();
        Assert.Equal("F5", r.Editor.Selected!.Label);
        Assert.Equal("3 of 3", r.Editor.SearchMatchText);
        r.Editor.FindNext(); // wraps to the top
        Assert.Equal("kk", r.Editor.Selected!.Label);
        Assert.Contains("wrapped", r.Editor.StatusText);
        r.Editor.FindPrevious(); // and back round to the bottom
        Assert.Equal("F5", r.Editor.Selected!.Label);

        // Names only: the macro's script no longer counts; from a selection that is not a match, the next one before it.
        r.Editor.SearchNamesOnly = true;
        Assert.Equal(["kk", "ks"], r.Editor.SearchMatches.Select(n => n.Label));
        Assert.Equal("2 found", r.Editor.SearchMatchText);
        r.Editor.FindPrevious();
        Assert.Equal("ks", r.Editor.Selected!.Label);

        // A collapsed class's settings are found, and the class opens.
        r.Editor.SearchNamesOnly = false;
        r.Editor.SearchText = "3n2e";
        var travel = (ClassNodeViewModel)r.Node("Travel");
        travel.IsExpanded = false;
        r.Editor.FindNext();
        Assert.Equal("home", r.Editor.Selected!.Label);
        Assert.True(travel.IsExpanded);

        r.Editor.SearchText = "nothing like this";
        Assert.Equal("No match", r.Editor.SearchMatchText);
        r.Editor.FindNext();
        Assert.Contains("Nothing matches", r.Editor.StatusText);
        r.Editor.SearchText = "";
        Assert.Equal("", r.Editor.SearchMatchText);
        Assert.Empty(r.Editor.SearchMatches);
    }

    [AvaloniaFact]
    public void Search_EnterAndShiftEnterInTheSearchBox_SelectTheNextAndPreviousMatch()
    {
        var r = new Rig();
        var window = Open(r.Editor);
        window.KeyPressQwerty(PhysicalKey.F, PlatformInfo.IsMacOS ? RawInputModifiers.Meta : RawInputModifiers.Control);
        Ui.Drain();
        window.KeyTextInput("ks");
        Ui.Drain();
        Assert.Equal(["ks"], r.Editor.SearchMatches.Select(n => n.Label));

        r.Editor.SearchText = "k";
        Ui.Drain();
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Ui.Drain();
        Assert.Equal("kk", r.Editor.Selected!.Label);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Ui.Drain();
        Assert.Equal("ks", r.Editor.Selected!.Label);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Shift);
        Ui.Drain();
        Assert.Equal("kk", r.Editor.Selected!.Label);
        Assert.True(window.FindControl<TextBox>("SearchBox")!.IsFocused);
        Assert.Equal("1 of 3", window.FindControl<TextBlock>("SearchMatchText")!.Text);
        Assert.True(window.FindControl<Avalonia.Controls.Button>("FindNextButton")!.IsEffectivelyEnabled);
        window.Close();
    }

    // ------------------------------------------------------------------ F3–F11

    [AvaloniaFact]
    public void FunctionKeys_ShowOneKind_AsCmudsF3ToF11()
    {
        var r = new Rig();
        Assert.True(r.Editor.ShowKindForFunctionKey(5));
        Assert.True(r.Editor.IsShowingOnly(SettingKind.Alias));
        Assert.True(r.Editor.ShowKindForFunctionKey(3));
        Assert.True(r.Editor.IsShowingOnly(SettingKind.Class));
        Assert.True(r.Editor.ShowKindForFunctionKey(4));
        Assert.True(r.Editor.IsShowingOnly(null));
        Assert.False(r.Editor.ShowKindForFunctionKey(12));
        Assert.Equal([SettingKind.Class, null, SettingKind.Alias, SettingKind.Variable, SettingKind.Path, SettingKind.Trigger, SettingKind.Macro,
            SettingKind.Button, SettingKind.Menu], SettingsEditorViewModel.FunctionKeyKinds.OrderBy(k => k.Key).Select(k => k.Value));

        var window = Open(r.Editor);
        r.Editor.Selected = r.Node("gold");
        window.FindControl<ListBox>("Tree")!.Focus();
        window.KeyPressQwerty(PhysicalKey.F8, RawInputModifiers.None);
        Ui.Drain();
        Assert.True(r.Editor.IsShowingOnly(SettingKind.Trigger));
        window.KeyPressQwerty(PhysicalKey.F4, RawInputModifiers.None);
        Ui.Drain();
        Assert.True(r.Editor.IsShowingOnly(null));

        // A macro's key box takes the F-keys for itself.
        r.Editor.Selected = r.Node("F5");
        Ui.Drain();
        var capture = window.GetVisualDescendants().OfType<KeyCaptureBox>().First(b => b.IsEffectivelyVisible);
        capture.Focus();
        window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.None);
        Ui.Drain();
        Assert.True(r.Editor.IsShowingOnly(null));
        window.Close();
    }

    // ------------------------------------------------------------------ XML tab

    [AvaloniaFact]
    public void XmlTab_EditsAreAppliedOnSave_AndBrokenXmlIsNotSaved()
    {
        var r = new Rig();
        var kk = r.Node("kk");
        var live = (Alias)kk.Model;
        r.Editor.Selected = kk;
        r.Editor.SelectTab(EditorTab.Xml);
        Assert.Contains("kill %1", r.Editor.XmlText);
        Assert.False(r.Editor.IsDirty);

        // An edit in the XML is an unsaved change; Save reads it back without Apply XML.
        r.Editor.XmlText = r.Editor.XmlText.Replace("kill %1", "kill %2");
        Assert.True(r.Editor.HasXmlEdits);
        Assert.True(r.Editor.IsDirty);
        Assert.True(r.Editor.SaveCommand.CanExecute(null));
        Assert.True(r.Editor.TrySave());
        Assert.Equal("kill %2", live.Script);
        Assert.False(r.Editor.IsDirty);
        Assert.Equal(1, r.Saves);

        // Broken XML: Save refuses, says why and saves nothing (other edits included).
        r.Node("ks").Enabled = false;
        r.Editor.Selected = kk;
        r.Editor.SelectTab(EditorTab.Xml);
        r.Editor.XmlText = "<cmud><alias name=\"kk\"><value>x</value></cmud>";
        Assert.False(r.Editor.TrySave());
        Assert.Contains("Not saved", r.Editor.StatusText);
        Assert.NotNull(r.Editor.XmlError);
        Assert.True(r.Editor.IsXmlTab);
        Assert.Equal(1, r.Saves);
        Assert.True(((Alias)r.Node("ks").Model).Enabled);
        Assert.Equal("kill %2", live.Script);

        // Closing asks Save / Discard / Cancel: Save with broken XML keeps the editor open.
        r.Editor.Ask = (_, _) => Task.FromResult<int?>(0);
        Assert.False(r.Editor.ResolveUnsavedAsync().GetAwaiter().GetResult());
        Assert.False(r.Editor.CanCloseNow);
    }

    [AvaloniaFact]
    public void XmlTab_EditsGoIntoTheDraft_WhenAnotherSettingIsSelected()
    {
        var r = new Rig();
        var kk = r.Node("kk");
        r.Editor.Selected = kk;
        r.Editor.SelectTab(EditorTab.Xml);
        r.Editor.XmlText = r.Editor.XmlText.Replace("kill %1", "kill them");
        r.Editor.Selected = r.Node("gold");
        Assert.False(r.Editor.HasXmlEdits);
        Assert.True(kk.IsModified);
        Assert.Equal("kill them", ((Alias)kk.Current).Script);
        Assert.Equal("kill %1", ((Alias)kk.Model).Script); // not before Save

        // Broken XML left behind is dropped, and the status bar says so.
        r.Editor.Selected = kk;
        r.Editor.SelectTab(EditorTab.Xml);
        r.Editor.XmlText = "<cmud><var name=\"x\"><value>1</value></var></cmud>";
        r.Editor.Selected = r.Node("gold");
        Assert.Contains("were not applied", r.Editor.StatusText);
        Assert.Equal("kill them", ((Alias)kk.Current).Script);
    }

    // ------------------------------------------------------------------ default packages

    private static ClassFolder LoadedModule(Profile p, string name, string file, params SettingItem[] items)
    {
        var module = p.Root.Add(new ClassFolder { Name = name, ObjectType = ClassObjectType.Module, Transient = true });
        module.SetExtension(PackageLoader.PackageExtension, file);
        foreach (var item in items) module.Add(item);
        return module;
    }

    [AvaloniaFact]
    public void DefaultPackages_AreHiddenUntilShowDefaultPackages()
    {
        using var dir = new TempDir();
        var p = Sample();
        var keypadFile = dir.File("keypad.pkg");
        LoadedModule(p, "English Keypad", dir.File("English Keypad/package.pkg"), new Alias { Name = "k8", Script = "north" });
        LoadedModule(p, "keypad", keypadFile, new Alias { Name = "k5", Script = "look" });
        LoadedModule(p, "combat", dir.File("combat.pkg"), new Alias { Name = "fb", Script = "cast fireball" });
        // A library name and a file: both are default packages.
        var r = new Rig(p, new SettingsEditorOptions { DefaultPackages = () => ["English Keypad", keypadFile] });

        Assert.Equal(["All", "Sample", "combat"], r.Editor.Packages.Select(t => t.Name));
        Assert.False(r.Node("English Keypad").IsVisibleInTree);
        Assert.False(r.Node("keypad").IsVisibleInTree);
        Assert.True(r.Node("combat").IsVisibleInTree);
        Assert.DoesNotContain(r.Editor.ClassChoices, c => c.Label.Trim() is "English Keypad" or "keypad");
        Assert.True(r.Editor.IsDefaultPackage((ClassNodeViewModel)r.Node("keypad")));
        Assert.False(r.Editor.IsDefaultPackage((ClassNodeViewModel)r.Node("combat")));

        r.Editor.ShowDefaultPackages = true;
        Assert.Equal(["All", "Sample", "English Keypad", "keypad", "combat"], r.Editor.Packages.Select(t => t.Name));
        Assert.True(r.Node("English Keypad").IsVisibleInTree);

        // #EDITOR on a setting in a hidden default package shows them.
        r.Editor.ShowDefaultPackages = false;
        Assert.False(r.Node("keypad").IsVisibleInTree);
        Assert.True(r.Editor.SelectItem(r.Node("k5").Model));
        Assert.True(r.Editor.ShowDefaultPackages);
        Assert.Equal("k5", r.Editor.Selected!.Label);
    }

    // ------------------------------------------------------------------ writing packages back, with a backup

    [AvaloniaFact]
    public void PackageFile_IsBackedUpBeforeItsFirstWriteBack()
    {
        using var dir = new TempDir();
        var file = dir.File("combat.pkg");
        var package = new Profile { Name = "combat" };
        package.Root.Add(new Alias { Name = "fb", Script = "cast fireball" });
        PackageExport.WriteFile(package, file);
        var original = File.ReadAllBytes(file);

        var p = new Profile { Name = "Session" };
        PackageLoader.Load(p, file);
        var r = new Rig(p, new SettingsEditorOptions { PackageLibraryDirectory = dir.File("library") });
        var fb = (AliasNodeViewModel)r.Node("fb");
        fb.Script = "cast fireball at @target";
        r.Editor.Save();
        Assert.Contains("combat_bak.pkg", r.Editor.StatusText);
        Assert.Equal(original, File.ReadAllBytes(dir.File("combat_bak.pkg")));
        Assert.Equal("cast fireball at @target", Assert.Single(SettingsImporter.Import(file).Profile.All<Alias>()).Script);

        // Later saves keep that backup: it is the file as it was before azMUD first wrote it.
        fb.Script = "cast lightning";
        r.Editor.Save();
        Assert.Equal("cast lightning", Assert.Single(SettingsImporter.Import(file).Profile.All<Alias>()).Script);
        Assert.Equal(original, File.ReadAllBytes(dir.File("combat_bak.pkg")));
        Assert.Single(Directory.GetFiles(dir.Path, "*_bak*"));
    }

    [AvaloniaFact]
    public void PackageFile_BackUp_NeverReplacesAnExistingBackup()
    {
        using var dir = new TempDir();
        var file = dir.File("Aardwolf.xml");
        File.WriteAllText(file, "now");
        File.WriteAllText(dir.File("Aardwolf_bak.xml"), "cMUD's own backup");
        var backup = PackageExport.BackUp(file);
        Assert.NotNull(backup);
        Assert.Matches(@"Aardwolf-\d{8}-\d{6}_bak\.xml$", backup);
        Assert.Equal("now", File.ReadAllText(backup));
        Assert.Equal("cMUD's own backup", File.ReadAllText(dir.File("Aardwolf_bak.xml")));
        Assert.Null(PackageExport.BackUp(file)); // once per run
        Assert.Null(PackageExport.BackUp(dir.File("missing.pkg")));

        // azMUD's native package file keeps its double extension.
        var native = dir.File("package.azmud.json");
        File.WriteAllText(native, "{}");
        Assert.Equal(dir.File("package_bak.azmud.json"), PackageExport.BackUp(native));
    }

    [AvaloniaFact]
    public void LibraryPackage_NativeFileIsBackedUpBeforeItIsOverwritten()
    {
        using var dir = new TempDir();
        var library = dir.File("packages");
        var r = new Rig(new Profile { Name = "Session" }, new SettingsEditorOptions { PackageLibraryDirectory = library });
        Assert.True(r.Editor.CreatePackage("combat"));
        var native = Path.Combine(library, "combat", PackageLibrary.NativeFileName);
        var before = File.ReadAllText(native);

        r.Editor.Selected = r.Editor.SelectedPackage!.Node;
        r.Editor.Add(SettingKind.Alias);
        ((AliasNodeViewModel)r.Editor.Selected!).Name = "fb";
        r.Editor.Save();
        Assert.Equal(before, File.ReadAllText(Path.Combine(library, "combat", "package_bak.azmud.json")));
        Assert.Equal("fb", Assert.Single(new PackageLibrary(library).Load("combat").Profile.All<Alias>()).Name);
    }

    // ------------------------------------------------------------------ copying by dragging

    [AvaloniaFact]
    public void CopyTo_AddsANewSettingAsEdited_AndLeavesTheOriginal()
    {
        var r = new Rig();
        var kk = (AliasNodeViewModel)r.Node("kk");
        kk.Script = "kill %1;loot"; // a draft: the copy takes it
        var travel = (ClassNodeViewModel)r.Node("Travel");
        var copy = r.Editor.CopyTo(kk, travel);
        Assert.True(copy.IsNew);
        Assert.Same(travel, copy.Parent);
        Assert.Same(copy, r.Editor.Selected);
        Assert.Equal("kill %1;loot", ((Alias)copy.Model).Script);
        Assert.NotEqual(kk.Model.Id, copy.Model.Id);
        Assert.Same(r.Node("Combat"), kk.Parent); // the original stays where it was

        r.Editor.Save();
        var liveTravel = r.Profile.Root.Children.OfType<ClassFolder>().Single(c => c.Name == "Travel");
        Assert.Contains(liveTravel.Children, i => i is Alias { Name: "kk", Script: "kill %1;loot" });
        var liveCombat = r.Profile.Root.Children.OfType<ClassFolder>().Single(c => c.Name == "Combat");
        Assert.Contains(liveCombat.Children, i => i is Alias { Name: "kk", Script: "kill %1;loot" });

        // A class is copied with its contents as the tree has them; a loaded package copied to the top level is the
        // session's own module.
        var combat = (ClassNodeViewModel)r.Editor.AllNodes().First(n => n.Label == "Combat");
        ((AliasNodeViewModel)combat.Children.First(c => c.Label == "ks")).Script = "kick hard";
        var classCopy = (ClassNodeViewModel)r.Editor.CopyTo(combat, null);
        Assert.Equal(["kk", "ks", "You are hungry"], classCopy.Children.Select(c => c.Label));
        Assert.Equal("kick hard", ((Alias)classCopy.Children[1].Model).Script);

        var module = LoadedModule(r.Profile, "pkg", "/tmp/azmud-no-such/pkg.pkg", new Alias { Name = "fb" });
        r.Editor.Sync();
        var moduleCopy = (ClassNodeViewModel)r.Editor.CopyTo(r.Editor.NodeOf(module)!, null);
        Assert.False(moduleCopy.IsLoadedPackage);
        Assert.False(moduleCopy.Folder.Transient);
    }

    [AvaloniaFact]
    public void A_narrow_window_shows_the_toolbar_buttons_without_labels_so_the_search_box_covers_nothing()
    {
        var profile = new Profile();
        profile.Root.Add(new Alias { Name = "a", Script = "look" });
        var editor = new SettingsEditorViewModel(profile, _ => { }, () => { });
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1000, Height = 700 };
        window.Show();
        Ui.Drain();
        Ui.Drain();
        var bar = window.FindControl<Border>("EditorTitleBar")!;
        var left = window.FindControl<StackPanel>("ToolbarLeft")!;
        var right = window.FindControl<StackPanel>("ToolbarRight")!;
        double RightEdgeOfLeftButtons() =>
            left.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Where(b => b.IsEffectivelyVisible)
                .Max(b => b.TranslatePoint(new Avalonia.Point(b.Bounds.Width, 0), window)!.Value.X);
        Assert.Contains("compact", bar.Classes);
        Assert.True(RightEdgeOfLeftButtons() <= right.TranslatePoint(default, window)!.Value.X + 0.5, "the buttons run under the search box");

        window.Width = 1600;
        Ui.Drain();
        Ui.Drain();
        Assert.DoesNotContain("compact", bar.Classes); // room again: the labels are back
        window.Close();
    }
}
