using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// The package editor's tree as a virtualizing list of rows (<see cref="SettingTreeRows"/>): the rows follow expanding,
/// filtering, hidden classes, the class folders switch and settings added and deleted; only the rows on screen are built
/// (a few thousand settings open as fast as a few); the selection follows the editor's both ways and is scrolled to; the
/// tree's keys, expander and double-click work as a TreeView's.
/// </summary>
public class SettingsEditorTreeTests
{
    private static Profile Sample()
    {
        var profile = new Profile { Name = "tree" };
        var food = profile.Root.Add(new ClassFolder { Name = "Food" });
        food.Add(new Alias { Name = "eb", Script = "eat bread" });
        food.Add(new Trigger { Pattern = "You are hungry", Script = "eb" });
        food.Add(new ClassFolder { Name = "Drinks" }).Add(new Alias { Name = "dr", Script = "drink water" });
        profile.Root.Add(new ClassFolder { Name = "Secret", Flags = ClassFlags.Hidden }).Add(new Alias { Name = "sx", Script = "x" });
        profile.Root.Add(new ClassFolder { Name = "Empty" });
        profile.Root.Add(new Alias { Name = "top", Script = "look" });
        return profile;
    }

    /// <summary>Thousands of settings: <paramref name="classes"/> classes of <paramref name="each"/> aliases.</summary>
    private static Profile Large(int classes = 40, int each = 100)
    {
        var profile = new Profile { Name = "large" };
        for (var c = 0; c < classes; c++)
        {
            var folder = profile.Root.Add(new ClassFolder { Name = $"class{c:D2}" });
            for (var i = 0; i < each; i++) folder.Add(new Alias { Name = $"a{c:D2}_{i:D3}", Script = "say " + i });
        }
        return profile;
    }

    private static (SettingsEditorViewModel Editor, SettingsEditorWindow Window, ListBox Tree) Open(Profile profile)
    {
        var editor = new SettingsEditorViewModel(profile, _ => { }, () => { });
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1100, Height = 700 };
        window.Show();
        Ui.Drain();
        return (editor, window, window.FindControl<ListBox>("Tree")!);
    }

    private static SettingNodeViewModel Node(SettingsEditorViewModel editor, string label) => editor.AllNodes().Single(n => n.Label == label);

    private static string[] Rows(SettingsEditorViewModel editor) =>
        editor.TreeRows.Rows.Select(n => new string(' ', n.TreeDepth) + n.Label).ToArray();

    private static ListBoxItem Row(ListBox tree, SettingNodeViewModel node) =>
        tree.GetVisualDescendants().OfType<ListBoxItem>().Single(i => ReferenceEquals(i.DataContext, node) && i.IsVisible);

    [AvaloniaFact]
    public void The_rows_are_the_visible_nodes_depth_first_and_follow_expanding_filtering_and_hidden_classes()
    {
        var (editor, window, _) = Open(Sample());
        Assert.Equal(["Food", " eb", " You are hungry", " Drinks", "Empty", "top"], Rows(editor)); // Drinks starts collapsed
        Assert.True(Node(editor, "Food").HasTreeChildren);
        Assert.False(Node(editor, "Empty").HasTreeChildren); // no expander for an empty class
        Assert.True(Node(editor, "Drinks").HasTreeChildren);

        Node(editor, "Drinks").IsExpanded = true;
        Ui.Drain();
        Assert.Equal(["Food", " eb", " You are hungry", " Drinks", "  dr", "Empty", "top"], Rows(editor));

        Node(editor, "Food").IsExpanded = false;
        Ui.Drain();
        Assert.Equal(["Food", "Empty", "top"], Rows(editor));

        // A search expands the classes of what it finds and lists only that.
        editor.SearchText = "drink";
        Ui.Drain();
        Assert.Equal(["Food", " Drinks", "  dr"], Rows(editor));
        editor.SearchText = "";
        Ui.Drain();

        editor.ShowHidden = true;
        Ui.Drain();
        Assert.Contains("Secret", Rows(editor));

        // Without class folders: the settings only, at the top level.
        editor.ShowClassFolders = false;
        Ui.Drain();
        Assert.Equal(["eb", "You are hungry", "dr", "sx", "top"], Rows(editor));
        window.Close();
    }

    [AvaloniaFact]
    public void Settings_added_and_deleted_while_the_editor_is_open_add_and_remove_rows()
    {
        var (editor, window, tree) = Open(Sample());
        editor.Selected = Node(editor, "eb");
        Ui.Drain();
        editor.Add(SettingKind.Alias);
        Ui.Drain();
        var added = editor.Selected!;
        Assert.Equal(2, editor.TreeRows.Rows.IndexOf(added));
        Assert.Equal(1, added.TreeDepth);
        Assert.Same(added, tree.SelectedItem);

        editor.DeleteNode(Node(editor, "You are hungry"));
        Ui.Drain();
        Assert.DoesNotContain("You are hungry", editor.TreeRows.Rows.Select(n => n.Label));
        window.Close();
    }

    [AvaloniaFact]
    public void Thousands_of_settings_build_only_the_rows_on_screen_and_a_selection_from_code_is_scrolled_to()
    {
        var (editor, window, tree) = Open(Large());
        Assert.Equal(40 * 101, editor.TreeRows.Rows.Count);
        var realized = tree.GetVisualDescendants().OfType<ListBoxItem>().Count();
        Assert.InRange(realized, 1, 60);

        // #EDITOR / a link / Find Next: the setting deep in the list is selected and shown.
        var far = Node(editor, "a37_050");
        Assert.True(editor.SelectItem(far.Model));
        Ui.Drain();
        Assert.Same(far, tree.SelectedItem);
        var row = Row(tree, far);
        var top = row.TranslatePoint(default, tree)!.Value.Y;
        Assert.InRange(top, 0, tree.Bounds.Height - row.Bounds.Height);
        Assert.InRange(tree.GetVisualDescendants().OfType<ListBoxItem>().Count(), 1, 60);
        window.Close();
    }

    [AvaloniaFact]
    public void A_class_collapsed_over_the_selection_keeps_it_and_its_row_is_selected_again_when_it_comes_back()
    {
        var (editor, window, tree) = Open(Sample());
        var eb = Node(editor, "eb");
        editor.Selected = eb;
        Ui.Drain();
        Assert.Same(eb, tree.SelectedItem);

        Node(editor, "Food").IsExpanded = false;
        Ui.Drain();
        Assert.Same(eb, editor.Selected); // the editor still shows it
        Assert.Null(tree.SelectedItem);

        Node(editor, "Food").IsExpanded = true;
        Ui.Drain();
        Assert.Same(eb, tree.SelectedItem);
        window.Close();
    }

    [AvaloniaFact]
    public void Clicking_a_row_selects_it_and_its_expander_and_a_double_click_expand_and_collapse()
    {
        var (editor, window, tree) = Open(Sample());
        var food = Node(editor, "Food");
        var top = Node(editor, "top");

        var at = Row(tree, top).TranslatePoint(new Point(120, 12), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Ui.Drain();
        Assert.Same(top, editor.Selected);

        // The expander toggles the class without selecting it.
        var chevron = Row(tree, food).GetVisualDescendants().OfType<ToggleButton>().Single(b => b is not CheckBox);
        var mid = chevron.TranslatePoint(new Point(6, 6), window)!.Value;
        window.MouseDown(mid, MouseButton.Left);
        window.MouseUp(mid, MouseButton.Left);
        Ui.Drain();
        Assert.False(food.IsExpanded);
        Assert.Same(top, editor.Selected);
        Assert.DoesNotContain(Node(editor, "eb"), editor.TreeRows.Rows);

        // A double-click on the class's name expands it again.
        var name = Row(tree, food).TranslatePoint(new Point(110, 12), window)!.Value;
        window.MouseDown(name, MouseButton.Left);
        window.MouseUp(name, MouseButton.Left);
        window.MouseDown(name, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(name, MouseButton.Left);
        Ui.Drain();
        Assert.True(food.IsExpanded);
        Assert.Same(food, editor.Selected);
        window.Close();
    }

    [AvaloniaFact]
    public void Refreshing_while_filtered_does_not_expand_folders_again()
    {
        var (editor, window, _) = Open(Sample());
        var food = Node(editor, "Food");
        var drinks = Node(editor, "Drinks");

        editor.SearchText = "drink";
        Ui.Drain();
        Assert.True(food.IsExpanded);
        Assert.True(drinks.IsExpanded);

        // The user collapses a folder that matches the search.
        drinks.IsExpanded = false;
        Ui.Drain();
        Assert.False(drinks.IsExpanded);

        // View > Refresh keeps the user's choice.
        editor.Refresh();
        Ui.Drain();
        Assert.False(drinks.IsExpanded);
        window.Close();
    }

    [AvaloniaFact]
    public void The_tree_keys_move_expand_and_collapse_as_a_TreeViews()
    {
        var (editor, window, tree) = Open(Sample());
        var food = Node(editor, "Food");
        editor.Selected = food;
        Ui.Drain();
        Row(tree, food).Focus();

        void Press(PhysicalKey key)
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            Ui.Drain();
        }

        Press(PhysicalKey.ArrowLeft); // collapses
        Assert.False(food.IsExpanded);
        Press(PhysicalKey.ArrowRight); // expands
        Assert.True(food.IsExpanded);
        Press(PhysicalKey.ArrowRight); // to its first row
        Assert.Same(Node(editor, "eb"), editor.Selected);
        Press(PhysicalKey.ArrowDown); // the list's own
        Assert.Same(Node(editor, "You are hungry"), editor.Selected);
        Press(PhysicalKey.ArrowLeft); // to its class
        Assert.Same(food, editor.Selected);
        Press(PhysicalKey.Enter); // collapses
        Assert.False(food.IsExpanded);
        Press(PhysicalKey.ArrowDown);
        Assert.Same(Node(editor, "Empty"), editor.Selected);
        window.Close();
    }
}
