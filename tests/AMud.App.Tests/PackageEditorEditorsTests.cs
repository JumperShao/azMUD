using AMud.App.Tests.Support;
using AMud.App.ViewModels;
using AMud.App.Views;
using AMud.Core.Mapping;
using AMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Button = Avalonia.Controls.Button;

namespace AMud.App.Tests;

/// <summary>
/// The package editor's own editors, as cMUD's: the path editor (direction buttons, the trashcan, Reverse, Expand,
/// Collapse and the keypad) and the variable editor (string lists and database records in a table).
/// </summary>
public class PackageEditorEditorsTests
{
    private sealed class Rig
    {
        public Rig(params SettingItem[] items)
        {
            Profile = new Profile { Name = "Editors" };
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
    public void A_string_list_is_edited_in_a_table_with_a_blank_row_to_add_to_the_end()
    {
        var variable = new Variable { Name = "foods", Type = VariableType.StringList, Value = "bread|water" };
        var rig = new Rig(variable);
        var node = rig.Select<VariableNodeViewModel>("foods");
        Assert.True(node.ShowTable);
        Assert.Equal(["bread", "water", ""], node.Rows.Select(r => r.Value));
        Assert.Equal(["1", "2", ""], node.Rows.Select(r => r.Number));
        Assert.True(node.Rows[^1].IsNew);
        Assert.Equal("2 items", node.RowsSummary);

        node.Rows[^1].Value = "cheese, aged"; // typing into the blank row adds an item, and a new blank row follows
        Assert.Equal("bread|water|cheese, aged", node.Value);
        Assert.Equal(4, node.Rows.Count);
        Assert.True(node.Rows[^1].IsNew);
        node.Rows[0].Value = "rye|bread"; // an item with the separator is quoted
        Assert.Equal("\"rye|bread\"|water|cheese, aged", node.Value);
        Assert.Equal("bread|water", variable.Value); // drafts until Save

        node.SelectedRow = node.Rows[1];
        node.MoveRowUpCommand.Execute(null);
        Assert.Equal("water|\"rye|bread\"|cheese, aged", node.Value);
        node.DeleteRowCommand.Execute(null);
        Assert.Equal("\"rye|bread\"|cheese, aged", node.Value);
        node.SelectedRow = node.Rows[0];
        node.InsertRowCommand.Execute(null);
        node.SelectedRow!.Value = "salt";
        Assert.Equal("salt|\"rye|bread\"|cheese, aged", node.Value);
        Assert.False(node.MoveRowUpCommand.CanExecute(null)); // the first row

        rig.Editor.Save();
        Assert.Equal(["salt", "rye|bread", "cheese, aged"], AMud.ZScript.Runtime.ZFormat.ParseList(variable.Value).Select(v => v.AsString()));
    }

    [AvaloniaFact]
    public void A_database_record_is_edited_as_keys_and_values()
    {
        var variable = new Variable { Name = "stats", Type = VariableType.Record, Value = "hp=100|mana=50" };
        var rig = new Rig(variable);
        var node = rig.Select<VariableNodeViewModel>("stats");
        Assert.True(node.IsRecord);
        Assert.Equal(["hp", "mana", ""], node.Rows.Select(r => r.Key));
        Assert.Equal("2 keys", node.RowsSummary);
        node.Rows[1].Value = "75";
        node.Rows[^1].Key = "moves";
        node.Rows[^2].Value = "200";
        Assert.Equal("hp=100|mana=75|moves=200", node.Value);

        // The text and the table follow each other; the type decides which is shown.
        node.ShowAsText = true;
        Assert.True(node.ShowText);
        node.Value = "hp=1";
        node.ShowAsText = false;
        Assert.Equal(["hp", ""], node.Rows.Select(r => r.Key));
        node.Type = VariableType.Auto;
        Assert.False(node.HasTable);
        Assert.True(node.ShowText);

        // Undo goes back through the edits, and the rows follow.
        rig.Editor.Undo();
        Assert.Equal(VariableType.Record, node.Type);
        Assert.Equal(["hp", ""], node.Rows.Select(r => r.Key));
    }

    [AvaloniaFact]
    public void The_variable_panel_shows_the_table_for_lists_and_records()
    {
        var rig = new Rig(new Variable { Name = "foods", Type = VariableType.StringList, Value = "bread|water" },
            new Variable { Name = "gold", Value = "120" });
        rig.Select<VariableNodeViewModel>("foods");
        var window = Open(rig.Editor);
        var rows = Named<ListBox>(window, "VariableRows");
        Assert.Equal(3, rows.ItemCount);
        foreach (var name in new[] { "VariableInsertButton", "VariableDeleteButton", "VariableUpButton", "VariableDownButton" })
            Assert.NotNull(Named<Button>(window, name));

        // Typing in a row selects it for the buttons.
        var second = rows.GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible).ElementAt(1);
        second.Focus();
        Ui.Drain();
        var node = (VariableNodeViewModel)rig.Editor.Selected!;
        Assert.Same(node.Rows[1], node.SelectedRow);

        rig.Select<VariableNodeViewModel>("gold");
        Ui.Drain();
        Assert.Empty(window.GetVisualDescendants().OfType<ListBox>().Where(l => l.Name == "VariableRows" && l.IsEffectivelyVisible));
        window.Close();
    }
}
