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
/// The package editor's Undo and Redo: every structural edit (new, delete, cut, move, drag-move, drag-copy, paste) and
/// each field change is a step; typing into one field is one step; they work across selection changes, on the unsaved
/// draft only (Save commits, Revert discards, both clear the stacks); ⌘Z outside a text field is the editor's, inside one
/// the text's own.
/// </summary>
public class PackageEditorUndoTests
{
    private sealed class Rig
    {
        public Rig()
        {
            Profile = new Profile { Name = "Undo" };
            var combat = Profile.Root.Add(new ClassFolder { Name = "Combat" });
            combat.Add(new Alias { Name = "kk", Script = "kill %1" });
            combat.Add(new Trigger { Pattern = "You are hungry", Script = "eat bread" });
            Profile.Root.Add(new ClassFolder { Name = "Travel" }).Add(new PathSetting { Name = "home", Speedwalk = "3n2e" });
            Profile.Root.Add(new Variable { Name = "gold", Value = "120" });
            Editor = new SettingsEditorViewModel(Profile, Changes.Add, () => Saves++);
        }

        public Profile Profile { get; }
        public SettingsEditorViewModel Editor { get; }
        public List<SettingItem?> Changes { get; } = [];
        public int Saves { get; private set; }

        public AliasNodeViewModel Kk => Editor.AllNodes().OfType<AliasNodeViewModel>().Single(a => a.Model.Name == "kk");
        public ClassNodeViewModel Class(string name) => Editor.AllNodes().OfType<ClassNodeViewModel>().Single(c => c.Name == name);
        public List<string> Labels(ClassNodeViewModel c) => c.Children.Select(n => n.Label).ToList();
    }

    private static RawInputModifiers Command => PlatformInfo.IsMacOS ? RawInputModifiers.Meta : RawInputModifiers.Control;

    [AvaloniaFact]
    public void FieldEdits_AreOneStepPerFieldChange_AndUndoFollowsThemAcrossTheSelection()
    {
        var r = new Rig();
        var kk = r.Kk;
        r.Editor.Selected = kk;
        Assert.False(r.Editor.CanUndo);

        // Typing into Name, a letter at a time: one step. Then the script: another.
        kk.Name = "kx";
        kk.Name = "kxy";
        kk.Name = "kxyz";
        Assert.Equal(1, r.Editor.UndoCount);
        Assert.Equal("Undo Name", r.Editor.UndoText);
        kk.Script = "kill %1;loot";
        Assert.Equal(2, r.Editor.UndoCount);

        // Another setting is selected meanwhile: Undo goes back to kk and selects it.
        r.Editor.Selected = r.Class("Travel");
        r.Editor.Undo();
        Assert.Same(kk, r.Editor.Selected);
        Assert.Equal("kill %1", kk.Script);
        Assert.Equal("kxyz", kk.Name);
        r.Editor.Undo();
        Assert.Equal("kk", kk.Name);
        Assert.False(kk.IsModified);
        Assert.False(r.Editor.IsDirty); // everything undone: nothing unsaved
        Assert.False(r.Editor.CanUndo);
        Assert.Equal("kk", r.Profile.All<Alias>().Single().Name); // the live setting was never touched

        r.Editor.Redo();
        r.Editor.Redo();
        Assert.Equal("kxyz", kk.Name);
        Assert.Equal("kill %1;loot", kk.Script);
        Assert.True(r.Editor.IsDirty);
        Assert.False(r.Editor.CanRedo);

        // Typing into the same field again after another setting was selected is a step of its own.
        r.Editor.Selected = r.Class("Travel");
        r.Editor.Selected = kk;
        kk.Script = "kill %1;loot;bury";
        Assert.Equal(3, r.Editor.UndoCount);

        // A new edit after Undo drops what Redo had.
        r.Editor.Undo();
        Assert.True(r.Editor.CanRedo);
        kk.Enabled = false;
        Assert.False(r.Editor.CanRedo);

        // Switches are a step per change, not one for the run of them.
        kk.Enabled = true;
        Assert.Equal(4, r.Editor.UndoCount);
        r.Editor.Undo();
        Assert.False(kk.Enabled);
    }

    [AvaloniaFact]
    public void NewDeleteMoveCopyAndPaste_EachUndoAndRedo()
    {
        var r = new Rig();
        var combat = r.Class("Combat");
        var travel = r.Class("Travel");
        var kk = r.Kk;

        // New
        r.Editor.Selected = kk;
        r.Editor.Add(SettingKind.Alias);
        var added = r.Editor.Selected!;
        Assert.Equal(3, combat.Children.Count);
        Assert.Equal("Undo New Alias", r.Editor.UndoText);
        r.Editor.Undo();
        Assert.Equal(2, combat.Children.Count);
        Assert.Null(r.Editor.NodeOf(added.Model));
        Assert.False(r.Editor.IsDirty);
        Assert.Same(kk, r.Editor.Selected);
        r.Editor.Redo();
        Assert.Same(added, combat.Children[1]);
        Assert.Same(added, r.Editor.Selected);
        r.Editor.Undo();

        // Delete (and Cut)
        r.Editor.DeleteNode(kk);
        Assert.DoesNotContain(kk, combat.Children);
        r.Editor.Undo();
        Assert.Same(kk, combat.Children[0]);
        Assert.Same(kk, r.Editor.NodeOf(kk.Model));
        Assert.False(r.Editor.IsDirty);
        r.Editor.Redo();
        Assert.DoesNotContain(kk, combat.Children);
        r.Editor.Undo();

        // Move up/down and a drag to another class
        r.Editor.Selected = kk;
        r.Editor.MoveDownCommand.Execute(null);
        Assert.Equal(["You are hungry", "kk"], r.Labels(combat));
        r.Editor.Undo();
        Assert.Equal(["kk", "You are hungry"], r.Labels(combat));
        Assert.True(r.Editor.MoveTo(kk, travel, 0));
        Assert.True(kk.IsMoved);
        r.Editor.Undo();
        Assert.Same(combat, kk.Parent);
        Assert.False(kk.IsMoved);
        Assert.Equal("Combat", kk.ClassPath);
        Assert.Equal(["home"], r.Labels(travel));
        r.Editor.Redo();
        Assert.Same(travel, kk.Parent);
        Assert.Equal(["kk", "home"], r.Labels(travel));
        r.Editor.Undo();

        // A drag with Shift: a copy
        var copy = r.Editor.CopyTo(kk, travel);
        Assert.Contains(copy, travel.Children);
        r.Editor.Undo();
        Assert.Equal(["home"], r.Labels(travel));
        Assert.False(r.Editor.IsDirty);

        // Paste: every setting of the clipboard is one step
        r.Editor.Selected = r.Class("Travel").Children[0];
        Assert.Equal(2, r.Editor.AddXml("""<cmud><alias name="a1"><value>x</value></alias><alias name="a2"><value>y</value></alias></cmud>"""));
        Assert.Equal(3, travel.Children.Count);
        Assert.Equal("Undo Paste", r.Editor.UndoText);
        r.Editor.Undo();
        Assert.Equal(["home"], r.Labels(travel));
        Assert.False(r.Editor.IsDirty);
        r.Editor.Redo();
        Assert.Equal(["home", "a1", "a2"], r.Labels(travel));

        // Structure and fields mix: undo the field, then the move, in order.
        r.Editor.Undo();
        r.Editor.MoveTo(kk, travel);
        kk.Script = "moved and edited";
        r.Editor.Undo();
        Assert.Equal("kill %1", kk.Script);
        Assert.Same(travel, kk.Parent);
        r.Editor.Undo();
        Assert.Same(combat, kk.Parent);
        Assert.False(r.Editor.IsDirty);
        Assert.Empty(r.Changes); // nothing reached the live settings
        Assert.Equal(0, r.Saves);
    }

    [AvaloniaFact]
    public void Undo_WorksOnTheUnsavedDraft_SaveAndRevertClearIt()
    {
        var r = new Rig();
        var kk = r.Kk;

        // Revert discards everything and there is nothing to undo into.
        kk.Script = "draft";
        r.Editor.DeleteNode(r.Editor.AllNodes().OfType<VariableNodeViewModel>().Single());
        r.Editor.Revert();
        Assert.False(r.Editor.CanUndo);
        Assert.False(r.Editor.CanRedo);
        Assert.Single(r.Profile.All<Variable>());

        // Save commits; Undo cannot take a saved edit back.
        kk = r.Kk;
        kk.Script = "saved";
        r.Editor.Undo();
        r.Editor.Redo();
        r.Editor.Save();
        Assert.Equal("saved", ((Alias)kk.Model).Script);
        Assert.False(r.Editor.CanUndo);
        Assert.False(r.Editor.CanRedo);
        Assert.False(r.Editor.UndoCommand.CanExecute(null));
        r.Editor.Undo();
        Assert.Equal("saved", kk.Script);

        // A delete that is undone is not applied by Save.
        var gold = r.Editor.AllNodes().OfType<VariableNodeViewModel>().Single();
        r.Editor.DeleteNode(gold);
        r.Editor.Undo();
        r.Editor.Save();
        Assert.Single(r.Profile.All<Variable>());
    }

    [AvaloniaFact]
    public void Undo_KeepsChangesMadeOutsideTheEditor()
    {
        var r = new Rig();
        r.Editor.Selected = r.Kk;
        r.Editor.Add(SettingKind.Trigger);
        r.Profile.Root.Add(new Alias { Name = "fromscript", Script = "say hi" }); // #ALIAS while the editor is open
        r.Editor.Sync();
        r.Editor.Undo();
        Assert.Contains(r.Editor.AllNodes(), n => n.Label == "fromscript");
        Assert.DoesNotContain(r.Editor.AllNodes(), n => n is TriggerNodeViewModel { IsNew: true });
        Assert.False(r.Editor.IsDirty);
    }

    [AvaloniaFact]
    public void CommandZ_IsTheEditorsOutsideTextFields_AndTheTextsOwnInsideThem()
    {
        var r = new Rig();
        var kk = r.Kk;
        r.Editor.Selected = kk;
        var window = new SettingsEditorWindow { DataContext = r.Editor, Width = 1100, Height = 720 };
        window.Show();
        Ui.Drain();

        // Type into the Name field.
        var name = window.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.Text == "kk");
        name.Focus();
        name.CaretIndex = 2;
        window.KeyTextInput("x");
        Ui.Drain();
        Assert.Equal("kkx", kk.Name);
        Assert.Equal(1, r.Editor.UndoCount);

        // ⌘Z in the text box is the text box's: the editor keeps its step.
        window.KeyPress(Key.Z, Command, PhysicalKey.Z, "z");
        Ui.Drain();
        Assert.Equal(1, r.Editor.UndoCount);

        // In the tree: the editor's Undo, then ⇧⌘Z its Redo.
        kk.Name = "kkx";
        var item = window.FindControl<ListBox>("Tree")!.GetVisualDescendants().OfType<ListBoxItem>().First(i => i.DataContext == kk);
        item.Focus();
        Ui.Drain();
        window.KeyPress(Key.Z, Command, PhysicalKey.Z, "z");
        Ui.Drain();
        Assert.Equal("kk", kk.Name);
        Assert.False(r.Editor.IsDirty);
        window.KeyPress(Key.Z, Command | RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        Ui.Drain();
        Assert.Equal("kkx", kk.Name);

        // The menu's items go the same way.
        var bar = NativeMenu.GetMenu(window)!;
        var edit = bar.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Edit").Menu!;
        var undo = edit.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Undo");
        Assert.NotNull(undo.Gesture);
        undo.Command!.Execute(null);
        Ui.Drain();
        Assert.Equal("kk", kk.Name);
        window.Close();
        Ui.Drain();
    }
}
