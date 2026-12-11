using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Import;
using AzMud.Import.Cmud;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Button = Avalonia.Controls.Button;

namespace AzMud.App.Tests;

/// <summary>
/// The package editor's own editors, as cMUD's: the path editor (direction buttons, the trashcan, Reverse, Expand,
/// Collapse and the keypad), the variable editor (string lists and database records in a table), and the package
/// properties with Save Package As. The variable editor shows table variables as a value tree with a node editor.
/// </summary>
public class PackageEditorEditorsTests
{
    private sealed class Rig
    {
        public Rig(params SettingItem[] items) : this(new Profile { Name = "Editors" }, items) { }

        public Rig(Profile profile, params SettingItem[] items)
        {
            Profile = profile;
            foreach (var item in items) Profile.Root.Add(item);
            Editor = new SettingsEditorViewModel(Profile, _ => { }, () => Saves++);
        }

        public Profile Profile { get; }
        public SettingsEditorViewModel Editor { get; }
        public int Saves { get; private set; }

        public T Select<T>(string label) where T : SettingNodeViewModel
        {
            var node = Editor.AllNodes().Single(n => n.Label == label);
            Editor.Selected = node;
            return (T)node;
        }
    }

    private static SettingsEditorWindow Open(SettingsEditorViewModel editor)
    {
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1100, Height = 720 };
        window.Show();
        Ui.Drain();
        return window;
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible);

    // ------------------------------------------------------------------ the path editor

    [AvaloniaFact]
    public void Path_buttons_add_directions_at_the_caret_and_each_is_an_undo_step()
    {
        var path = new PathSetting { Name = "home", Speedwalk = "3n" };
        var rig = new Rig(path);
        var node = rig.Select<PathNodeViewModel>("home");
        node.SpeedwalkCaret = 2;
        node.AddDirection(Direction.East);
        node.AddDirection(Direction.NorthWest); // cMUD's English directions: h
        Assert.Equal("3neh", node.Speedwalk);
        Assert.Equal(4, node.SpeedwalkCaret);
        node.SpeedwalkCaret = 0;
        node.AddDirection(Direction.In); // no direction character for it: the command in parentheses
        Assert.Equal("(in)3neh", node.Speedwalk);
        Assert.Equal("3n", path.Speedwalk); // drafts until Save

        rig.Editor.Undo();
        Assert.Equal("3neh", node.Speedwalk);
        rig.Editor.Undo();
        Assert.Equal("3ne", node.Speedwalk);
    }

    [AvaloniaFact]
    public void The_trashcan_Reverse_Expand_and_Collapse_edit_the_speedwalk()
    {
        var rig = new Rig(new PathSetting { Name = "home", Speedwalk = "3n2e" });
        var node = rig.Select<PathNodeViewModel>("home");
        node.SpeedwalkCaret = 2;
        node.DeleteDirection(); // the 3n before the caret loses one
        Assert.Equal("2n2e", node.Speedwalk);
        node.ReversePath();
        Assert.Equal("2w2s", node.Speedwalk);
        node.ExpandPath();
        Assert.Equal("wwss", node.Speedwalk);
        node.CollapsePath();
        Assert.Equal("2w2s", node.Speedwalk);
        Assert.Equal(4, node.SpeedwalkCaret);
        rig.Editor.Save();
        Assert.Equal("2w2s", Assert.Single(rig.Profile.All<PathSetting>()).Speedwalk);
    }

    [AvaloniaFact]
    public void The_path_panel_has_the_buttons_and_Enable_keypad_types_directions_from_the_keypad()
    {
        var rig = new Rig(new PathSetting { Name = "home", Speedwalk = "n" });
        var node = rig.Select<PathNodeViewModel>("home");
        var window = Open(rig.Editor);
        foreach (var name in new[] { "PathTrashButton", "PathReverseButton", "PathExpandButton", "PathCollapseButton" })
            Assert.NotNull(Named<Button>(window, name));
        var box = Named<TextBox>(window, "SpeedwalkBox");
        box.Focus();
        box.CaretIndex = 1;
        Ui.Drain();

        // Off by default: the keypad adds no directions (its digits type counts).
        window.KeyPress(Key.NumPad8, RawInputModifiers.None, PhysicalKey.NumPad8, null);
        Ui.Drain();
        Assert.Equal("n", node.Speedwalk);

        Named<CheckBox>(window, "PathKeypadBox").IsChecked = true;
        Assert.True(rig.Editor.PathKeypadEnabled);
        box.Focus();
        box.CaretIndex = 1;
        Ui.Drain();
        window.KeyPress(Key.NumPad6, RawInputModifiers.None, PhysicalKey.NumPad6, null);
        window.KeyPress(Key.Add, RawInputModifiers.None, PhysicalKey.NumPadAdd, null);
        Ui.Drain();
        Assert.Equal("ned", node.Speedwalk);

        // The buttons work on the caret too.
        Named<Button>(window, "PathTrashButton").Command!.Execute(null);
        Ui.Drain();
        Assert.Equal("ne", node.Speedwalk);
        window.Close();
    }

    // ------------------------------------------------------------------ the variable editor

    [AvaloniaFact]
    public void A_string_list_is_edited_as_a_tree_of_items_with_an_editable_leaf()
    {
        var variable = new Variable { Name = "foods", Type = VariableType.StringList, Value = "bread|water" };
        var rig = new Rig(variable);
        var node = rig.Select<VariableNodeViewModel>("foods");
        Assert.True(node.ShowTable);
        Assert.Equal(["bread", "water"], node.TreeRoot.Children.Select(c => c.Label));
        Assert.All(node.TreeRoot.Children, c => Assert.False(c.CanRename)); // a list's items are unnamed
        Assert.Equal("2 items", node.RowsSummary);

        // The right-most editor edits the selected leaf's content.
        node.SelectedNode = node.TreeRoot.Children[0];
        Assert.True(node.CanEditNodeValue);
        Assert.False(node.CanRenameNode);
        node.NodeValue = "rye|bread"; // an item with the separator is quoted when written back
        Assert.Equal("\"rye|bread\"|water", node.Value);
        Assert.Equal("bread|water", variable.Value); // drafts until Save

        // + adds an item, ↑/↓ reorder the siblings, − removes the selected node.
        node.AddNodeCommand.Execute(null);
        Assert.Equal(["rye|bread", "water", "(empty)"], node.TreeRoot.Children.Select(c => c.Label));
        Assert.Equal("\"rye|bread\"|water|", node.Value);
        node.SelectedNode = node.TreeRoot.Children[2];
        node.NodeValue = "new";
        Assert.Equal("\"rye|bread\"|water|new", node.Value);
        node.MoveNodeUpCommand.Execute(null);
        Assert.Equal("\"rye|bread\"|new|water", node.Value);
        node.DeleteNodeCommand.Execute(null);
        Assert.Equal("\"rye|bread\"|water", node.Value);

        rig.Editor.Save();
        Assert.Equal(["rye|bread", "water"], AzMud.ZScript.Runtime.ZFormat.ParseList(variable.Value).Select(v => v.AsString()));
    }

    [AvaloniaFact]
    public void A_database_record_is_a_tree_whose_branch_names_can_be_renamed()
    {
        var variable = new Variable
        {
            Name = "stats", Type = VariableType.Record, Value = "hp=100|gear={weapon=sword|shield=wood}",
        };
        var rig = new Rig(variable);
        var node = rig.Select<VariableNodeViewModel>("stats");
        Assert.True(node.IsRecord);
        Assert.Equal(["hp", "gear"], node.TreeRoot.Children.Select(c => c.Label));
        Assert.Equal("2 keys", node.RowsSummary);

        // A nested record is a branch; a leaf's content and any node's name are edited in the right-most column.
        var gear = node.TreeRoot.Children[1];
        Assert.Equal(VariableValueKind.Record, gear.Kind);
        Assert.Equal(["weapon", "shield"], gear.Children.Select(c => c.Label));
        node.SelectedNode = gear;
        Assert.True(node.CanRenameNode);
        Assert.False(node.CanEditNodeValue);
        node.NodeName = "equipment";
        Assert.Equal("hp=100|equipment={weapon=sword|shield=wood}", node.Value);
        node.SelectedNode = gear.Children[0];
        node.NodeValue = "axe";
        Assert.Equal("hp=100|equipment={weapon=axe|shield=wood}", node.Value);
        Assert.Equal("axe", gear.Children[0].Summary);

        // The text and the tree follow each other; the type decides which is shown.
        node.ShowAsText = true;
        Assert.True(node.ShowText);
        node.Value = "hp=1";
        node.ShowAsText = false;
        Assert.Equal(["hp"], node.TreeRoot.Children.Select(c => c.Label));
        node.Type = VariableType.Auto;
        Assert.False(node.HasTable);
        Assert.True(node.ShowText);

        // Undo goes back through the edits, and the tree follows.
        rig.Editor.Undo();
        Assert.Equal(VariableType.Record, node.Type);
        Assert.Equal(["hp"], node.TreeRoot.Children.Select(c => c.Label));
    }

    [AvaloniaFact]
    public void Expand_all_and_collapse_all_drive_every_branch()
    {
        var variable = new Variable
        {
            Name = "stats", Type = VariableType.Record,
            Value = "hp=100|gear={weapon=sword|nested={a=1|b=2}}|empty=",
        };
        var node = new Rig(variable).Select<VariableNodeViewModel>("stats");
        var branch = node.TreeRoot.Children[1];                 // gear
        var nested = branch.Children[1];                        // nested record inside gear

        Assert.False(branch.IsExpanded);
        Assert.False(nested.IsExpanded);
        node.ExpandAllCommand.Execute(null);
        Assert.True(branch.IsExpanded);
        Assert.True(nested.IsExpanded);

        node.CollapseAllCommand.Execute(null);
        Assert.False(branch.IsExpanded);
        Assert.False(nested.IsExpanded);
    }

    [AvaloniaFact]
    public void Expand_collapse_buttons_change_the_tree_view_items_in_the_ui()
    {
        var variable = new Variable
        {
            Name = "stats", Type = VariableType.Record,
            Value = "hp=100|gear={weapon=sword|shield=wood}",
        };
        var rig = new Rig(variable);
        var node = rig.Select<VariableNodeViewModel>("stats");
        var window = Open(rig.Editor);
        var tree = Named<TreeView>(window, "VariableTree");

        var gear = node.TreeRoot.Children[1];
        Assert.False(gear.IsExpanded);

        // A real click runs the Button's Command (view model) and raises Click (the view drives the containers).
        var expandButton = Named<Button>(window, "VariableExpandAllButton");
        expandButton.Command!.Execute(null);
        expandButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Drain();
        Assert.True(gear.IsExpanded, "VM branch should expand");

        var items = tree.GetVisualDescendants().OfType<TreeViewItem>().ToList();
        var gearItem = items.FirstOrDefault(i => i.DataContext == gear);
        Assert.NotNull(gearItem);
        Assert.True(gearItem!.IsExpanded, "the TreeViewItem container should reflect the expanded state");

        var collapseButton = Named<Button>(window, "VariableCollapseAllButton");
        collapseButton.Command!.Execute(null);
        collapseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Drain();
        Assert.False(gearItem.IsExpanded, "collapsing should update the container");
        window.Close();
    }

    [AvaloniaFact]
    public void The_variable_panel_shows_the_tree_for_lists_and_records()
    {
        var rig = new Rig(new Variable { Name = "foods", Type = VariableType.StringList, Value = "bread|water" },
            new Variable { Name = "gold", Value = "120" });
        rig.Select<VariableNodeViewModel>("foods");
        var window = Open(rig.Editor);
        var tree = Named<TreeView>(window, "VariableTree");
        Assert.Equal(2, ((VariableNodeViewModel)rig.Editor.Selected!).TreeRoot.Children.Count);
        foreach (var name in new[] { "VariableInsertButton", "VariableDeleteButton", "VariableUpButton", "VariableDownButton",
                     "VariableExpandAllButton", "VariableCollapseAllButton" })
            Assert.NotNull(Named<Button>(window, name));

        // Selecting a tree row makes its name/value editable in the right-most column.
        var node = (VariableNodeViewModel)rig.Editor.Selected!;
        tree.SelectedItem = node.TreeRoot.Children[1];
        Ui.Drain();
        Assert.Same(node.TreeRoot.Children[1], node.SelectedNode);

        rig.Select<VariableNodeViewModel>("gold");
        Ui.Drain();
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TreeView>(), t => t.Name == "VariableTree" && t.IsEffectivelyVisible);
        window.Close();
    }

    // ------------------------------------------------------------------ package properties and Save Package As

    /// <summary>A session with the package <c>combat.pkg</c> (one alias) loaded from <paramref name="dir"/>.</summary>
    private static (Rig Rig, string File) LoadedPackage(TempDir dir)
    {
        var file = dir.File("combat.pkg");
        var package = new Profile { Name = "combat" };
        package.Root.Add(new Alias { Name = "fb", Script = "cast fireball" });
        PackageExport.WriteFile(package, file);
        var session = new Profile { Name = "Session" };
        PackageLoader.SetPaths(session, [file]);
        PackageLoader.LoadAll(session);
        var rig = new Rig(session);
        rig.Editor.SelectedPackage = rig.Editor.Packages.Single(p => p.IsLoadedPackage);
        return (rig, file);
    }

    [AvaloniaFact]
    public void Package_properties_rename_a_package_and_give_it_a_version_and_description_saved_with_its_file()
    {
        using var dir = new TempDir();
        var (rig, file) = LoadedPackage(dir);
        var editor = rig.Editor;
        var properties = editor.CreatePackageProperties();
        Assert.Equal("combat", properties.Name);
        Assert.Equal(file, properties.File);
        Assert.Contains("Load order: 1 of 1", properties.Details);

        properties.Name = "My Combat Package";
        properties.Version = "2.1";
        properties.Description = "Fireballs and more";
        properties.SaveCommand.Execute(null);
        Assert.True(editor.IsDirty); // an unsaved edit, as any other
        Assert.Equal("My Combat Package", editor.SelectedPackage!.Name); // the tab shows the package's name...
        Assert.Equal("combat", editor.SelectedPackage.Node!.Folder.Name); // ...and its module keeps its own (cMUD's example)
        Assert.Equal("combat", SettingsImporter.Import(file).Metadata?.Name ?? "combat"); // not written yet

        editor.Save();
        Assert.False(editor.IsDirty);
        var written = SettingsImporter.Import(file).Metadata!;
        Assert.Equal(("My Combat Package", "2.1", "Fireballs and more"), (written.Name, written.Version, written.Description));
        Assert.Equal("cast fireball", Assert.Single(SettingsImporter.Import(file).Profile.All<Alias>()).Script);
        Assert.Equal("2.1", editor.CreatePackageProperties().Version);
    }

    [AvaloniaFact]
    public void Package_properties_set_whether_a_package_runs_with_cmuds_bugs()
    {
        using var dir = new TempDir();
        var (rig, file) = LoadedPackage(dir);
        var editor = rig.Editor;
        var module = editor.SelectedPackage!.Node!.Folder;
        Assert.True(PackageCompat.RunsAsCmud(module)); // read from a file azMUD did not write
        var properties = editor.CreatePackageProperties();
        Assert.True(properties.HasMode);
        Assert.Equal((int)PackageMode.Auto, properties.ModeIndex);
        Assert.Contains("cMUD 3.34", properties.ModeNote);
        Assert.Contains("Scripts: cMUD 3.34 behaviour (Auto)", editor.PackageProperties());

        properties.ModeIndex = (int)PackageMode.AzMud;
        properties.SaveCommand.Execute(null);
        Assert.False(PackageCompat.RunsAsCmud(module)); // at once
        Assert.True(editor.IsDirty);
        editor.Save();
        Assert.True(PackageCompat.IsSaved(module));

        // A cMUD .pkg keeps no marks: the session remembers them for the file.
        var again = PackageLoader.Load(editor.Profile, file);
        Assert.Equal(PackageMode.AzMud, PackageCompat.ModeOf(again));
        Assert.True(PackageCompat.IsSaved(again));

        // The session's own tab has no mode: the preferences decide.
        editor.SelectedPackage = editor.Packages.Single(p => p.Kind == PackageTabKind.Session);
        Assert.False(editor.CreatePackageProperties().HasMode);
    }

    [AvaloniaFact]
    public void Package_properties_Cancel_and_Revert_leave_them_as_they_were()
    {
        using var dir = new TempDir();
        var (rig, _) = LoadedPackage(dir);
        var properties = rig.Editor.CreatePackageProperties();
        properties.Name = "Renamed";
        properties.CancelCommand.Execute(null);
        Assert.False(rig.Editor.IsDirty);
        Assert.Equal("combat", rig.Editor.SelectedPackage!.Name);

        properties = rig.Editor.CreatePackageProperties();
        properties.Version = "3";
        properties.SaveCommand.Execute(null);
        Assert.True(rig.Editor.IsDirty);
        rig.Editor.Revert();
        Assert.False(rig.Editor.IsDirty);
        Assert.Equal("", rig.Editor.CreatePackageProperties().Version);
    }

    [AvaloniaFact]
    public void The_session_tab_edits_the_sessions_own_package_properties()
    {
        var rig = new Rig(new Alias { Name = "eb" });
        rig.Editor.SelectedPackage = rig.Editor.Packages.Single(p => p.Kind == PackageTabKind.Session);
        var properties = rig.Editor.CreatePackageProperties();
        Assert.Equal("Editors", properties.Name);
        Assert.False(properties.HasFile);
        properties.Description = "My Aardwolf scripts";
        properties.SaveCommand.Execute(null);
        rig.Editor.Save();
        Assert.Equal(1, rig.Saves);
        Assert.Equal("My Aardwolf scripts", rig.Profile.TryGetCmudData()!.Package!.Description);
        Assert.Contains("Description: My Aardwolf scripts", rig.Editor.PackageProperties());
    }

    [AvaloniaFact]
    public void Save_Package_As_switches_a_loaded_package_to_the_new_file()
    {
        using var dir = new TempDir();
        var (rig, file) = LoadedPackage(dir);
        var editor = rig.Editor;
        var copy = dir.File("mycombat.pkg");
        Assert.True(editor.SavePackageAsTo(copy));
        Assert.Equal(copy, editor.SelectedPackage!.File);
        Assert.Equal([copy], PackageLoader.GetPaths(rig.Profile));
        Assert.Equal(1, rig.Saves); // the package list is saved with the session
        Assert.Equal("cast fireball", Assert.Single(SettingsImporter.Import(copy).Profile.All<Alias>()).Script);

        // Save writes the package's edits to the new file; the old one is left as it was.
        ((AliasNodeViewModel)editor.AllNodes().Single(n => n.Label == "fb")).Script = "cast lightning";
        editor.Save();
        Assert.Equal("cast lightning", Assert.Single(SettingsImporter.Import(copy).Profile.All<Alias>()).Script);
        Assert.Equal("cast fireball", Assert.Single(SettingsImporter.Import(file).Profile.All<Alias>()).Script);

        // The session loads it from there the next time.
        var reloaded = new Profile { Name = "Session" };
        PackageLoader.SetPaths(reloaded, PackageLoader.GetPaths(rig.Profile));
        Assert.Empty(PackageLoader.LoadAll(reloaded));
        Assert.Equal(copy, PackageLoader.Loaded(reloaded).Single().GetExtension(PackageLoader.PackageExtension));
    }

    [AvaloniaFact]
    public void The_Package_Properties_window_edits_and_saves_the_changes()
    {
        using var dir = new TempDir();
        var (rig, _) = LoadedPackage(dir);
        var properties = rig.Editor.CreatePackageProperties();
        var window = new PackagePropertiesWindow { DataContext = properties };
        window.Show();
        Ui.Drain();
        Named<TextBox>(window, "PackageVersionBox").Text = "1.5";
        Assert.Equal("1.5", properties.Version);
        Assert.Contains("combat.pkg", window.GetVisualDescendants().OfType<SelectableTextBlock>().Single(t => t.IsEffectivelyVisible).Text);
        properties.SaveCommand.Execute(null);
        Ui.Drain();
        Assert.False(window.IsVisible);
        Assert.Equal("1.5", rig.Editor.PackageMetadataOf(rig.Editor.SelectedPackage!.Node!.Folder).Version);
    }

    [AvaloniaFact]
    public void Greying_depends_only_on_the_item_itself()
    {
        var main = new ClassFolder { Name = "main" };
        var a = new ClassFolder { Name = "a" };
        var deep = new ClassFolder { Name = "deep" };
        var inA = new Alias { Name = "in-a", Script = "x" };
        var inDeep = new Alias { Name = "in-deep", Script = "x" };
        main.Add(a);
        a.Add(deep);
        a.Add(inA);
        deep.Add(inDeep);
        var rig = new Rig(main);

        var nodes = rig.Editor.AllNodes().ToDictionary(n => n.Label);
        var mainNode = nodes["main"];
        var aNode = nodes["a"];
        var deepNode = nodes["deep"];
        var inANode = nodes["in-a"];
        var inDeepNode = nodes["in-deep"];
        Assert.All(new[] { mainNode, aNode, deepNode, inANode, inDeepNode }, n => Assert.False(n.IsGreyed));

        // Change the models directly: the editor's Enabled toggle now recurses, which is a separate behaviour.
        // Greyness never follows a folder: it reads only the item's own switch.
        main.Enabled = false;
        Assert.True(mainNode.IsGreyed);
        Assert.All(new[] { aNode, deepNode, inANode, inDeepNode }, n => Assert.False(n.IsGreyed));

        a.Enabled = false;
        Assert.True(aNode.IsGreyed);
        Assert.All(new[] { deepNode, inANode, inDeepNode }, n => Assert.False(n.IsGreyed));

        inDeep.Enabled = false;
        Assert.True(inDeepNode.IsGreyed);
        Assert.False(inANode.IsGreyed);
    }

    [AvaloniaFact]
    public void Toggling_a_folder_toggles_its_whole_subtree_and_undoes_as_one_step()
    {
        var main = new ClassFolder { Name = "main" };
        var a = new ClassFolder { Name = "a" };
        var deep = new ClassFolder { Name = "deep" };
        var inMain = new Variable { Name = "in-main" };
        var inA = new Trigger { Name = "in-a", Pattern = "x" };
        var inDeep = new Alias { Name = "in-deep", Script = "x" };
        main.Add(a);
        main.Add(inMain);
        a.Add(deep);
        a.Add(inA);
        deep.Add(inDeep);
        var rig = new Rig(main);
        var nodes = rig.Editor.AllNodes().ToDictionary(n => n.Label);
        var mainNode = nodes["main"];
        var aNode = nodes["a"];
        var deepNode = nodes["deep"];
        var variableNode = nodes["in-main"];
        var triggerNode = nodes["x"]; // a trigger's label is its pattern
        var aliasNode = nodes["in-deep"];
        var undoBefore = rig.Editor.UndoCount;

        mainNode.Enabled = false;
        Assert.False(mainNode.Enabled);
        Assert.False(aNode.Enabled);
        Assert.False(deepNode.Enabled);
        Assert.False(variableNode.Enabled);
        Assert.False(triggerNode.Enabled);
        Assert.False(aliasNode.Enabled);
        Assert.Equal(undoBefore + 1, rig.Editor.UndoCount); // the whole tree is one step

        rig.Editor.Undo();
        Assert.All(new[] { mainNode, aNode, deepNode, variableNode, triggerNode, aliasNode }, n => Assert.True(n.Enabled));

        mainNode.Enabled = false;
        rig.Editor.Save();
        Assert.False(main.Enabled);
        Assert.False(a.Enabled);
        Assert.False(deep.Enabled);
        Assert.False(inMain.Enabled);
        Assert.False(inA.Enabled);
        Assert.False(inDeep.Enabled);
    }

    [AvaloniaFact]
    public void Toggling_a_single_setting_only_changes_that_setting()
    {
        var main = new ClassFolder { Name = "main" };
        var a = new ClassFolder { Name = "a" };
        var inA = new Trigger { Name = "in-a", Pattern = "x" };
        var sibling = new Alias { Name = "sibling", Script = "y" };
        main.Add(a);
        a.Add(inA);
        a.Add(sibling);
        var rig = new Rig(main);
        var nodes = rig.Editor.AllNodes().ToDictionary(n => n.Label);
        var mainNode = nodes["main"];
        var aNode = nodes["a"];
        var triggerNode = nodes["x"]; // a trigger's label is its pattern
        var siblingNode = nodes["sibling"];

        triggerNode.Enabled = false;
        Assert.True(mainNode.Enabled);
        Assert.True(aNode.Enabled);
        Assert.False(triggerNode.Enabled);
        Assert.True(siblingNode.Enabled);

        rig.Editor.Save();
        Assert.True(main.Enabled);
        Assert.True(a.Enabled);
        Assert.False(inA.Enabled);
        Assert.True(sibling.Enabled);
    }
}
