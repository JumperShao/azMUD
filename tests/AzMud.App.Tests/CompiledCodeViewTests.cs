using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's Compiled Code tab (View › Show advanced tabs): the parsed script as a read-only syntax tree in the window,
/// with the trigger pattern's regular expression.
/// </summary>
public class CompiledCodeViewTests
{
    [AvaloniaFact]
    public void The_Compiled_Code_tab_shows_the_syntax_tree_and_goes_with_the_advanced_tabs()
    {
        var profile = new Profile { Name = "Compiled" };
        profile.Root.Add(new Alias { Name = "heal", Script = "#if (@hp < 50) {cast heal} {rest};kill @target" });
        var editor = new SettingsEditorViewModel(profile, _ => { }, () => { });
        editor.SelectItem(profile.FindAlias("heal")!);
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1100, Height = 720 };
        window.Show();
        Ui.Drain();

        Assert.True(editor.ShowAdvancedTabs);
        editor.SelectTab(EditorTab.Compiled);
        Ui.Drain();
        Assert.True(editor.IsCompiledTab);
        var shown = window.GetVisualDescendants().OfType<SelectableTextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
        Assert.Contains("zScript: 2 statements, no errors.", window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
        var tree = Assert.Single(shown, t => t.Contains("#IF", StringComparison.Ordinal));
        Assert.Contains("(< @hp 50)", tree);
        Assert.Contains("send/alias cast heal", tree);
        Assert.Contains("send/alias kill @target", tree);
        UiShots.Save(window, "compiled-code-tab.png");

        // View › Show advanced tabs off: no Compiled Code tab, back on the script.
        editor.ToggleAdvancedTabsCommand.Execute(null);
        Ui.Drain();
        Assert.DoesNotContain(editor.AvailableTabs, t => t.Tab == EditorTab.Compiled);
        Assert.True(editor.IsScriptTab);
        window.Close();
    }
}
