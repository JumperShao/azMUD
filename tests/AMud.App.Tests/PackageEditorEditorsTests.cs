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
/// Collapse and the keypad).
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
}
