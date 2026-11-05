using AzMud.App.Controls;
using AzMud.App.Scripting;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's variable and alias links in the package editor's script editor: hovering over <c>@var</c> shows its value,
/// ⌘-click (Ctrl+click; F12) on a variable, alias, function, class or event name opens that setting, and Back and
/// Forward go through the settings the links reached.
/// </summary>
public class ScriptLinkTests
{
    private static readonly RawInputModifiers LinkModifier = PlatformInfo.IsMacOS ? RawInputModifiers.Meta : RawInputModifiers.Control;

    private static Profile LinkedProfile()
    {
        var profile = new Profile { Name = "Links" };
        profile.Root.Add(new Variable { Name = "target", Value = "Zugg" });
        profile.Root.Add(new ClassFolder { Name = "Combat" }).Add(new Variable { Name = "hp", Value = "42" });
        profile.Root.Add(new Alias { Name = "kill", Script = "kill %1;#say attacking" });
        var fn = profile.Root.Add(new FunctionSetting { Name = "double", Script = "#return %1*2" });
        fn.Parameters.Add("n");
        profile.Root.Add(new EventSetting { Name = "lvl", EventName = "onLevel", Script = "cheer" });
        profile.Root.Add(new Alias { Name = "attack", Script = "kill @target\n#ADD hp 1;#show @double(2)\n#T+ Combat;#RAISE onLevel\n#say kill @nobody" });
        return profile;
    }

    [Fact]
    public void Names_in_a_script_link_to_their_settings()
    {
        var profile = LinkedProfile();
        var links = new ScriptAssistance(() => profile);
        var script = profile.FindAlias("attack")!.Script;
        SettingItem? At(string text, int nth = 0)
        {
            var offset = -1;
            for (var i = 0; i <= nth; i++) offset = script.IndexOf(text, offset + 1, StringComparison.Ordinal);
            return links.LinkAt(script, offset + 1, ScriptLanguage.ZScript)?.Target;
        }
        Assert.Same(profile.FindVariable("target"), At("@target"));
        Assert.Same(profile.FindAlias("kill"), At("kill")); // the first word of a statement
        Assert.Same(profile.FindVariable("hp"), At("hp")); // #ADD's variable name
        Assert.Same(profile.All<FunctionSetting>().Single(), At("@double")); // @name( is a function
        Assert.Same(profile.FindClassByName("Combat"), At("Combat"));
        Assert.Same(profile.All<EventSetting>().Single(), At("onLevel"));
        Assert.Null(At("kill", 1)); // "#say kill" sends the word: not an alias call
        Assert.Null(At("@nobody")); // no such variable
        Assert.Null(At("#ADD")); // commands are not settings

        var link = links.LinkAt(script, script.IndexOf("@target", StringComparison.Ordinal) + 3, ScriptLanguage.ZScript)!;
        Assert.Equal((script.IndexOf("@target", StringComparison.Ordinal), 7), (link.Start, link.Length)); // the whole name, with its @
        Assert.StartsWith("@target = Zugg", link.Tip);
        Assert.StartsWith("@hp = 42\nin class Combat", links.LinkAt("#show @hp", 7, ScriptLanguage.ZScript)!.Tip);
        Assert.StartsWith("Function @double(n)\n#return %1*2", links.LinkAt("@double(2)", 2, ScriptLanguage.ZScript)!.Tip);
        Assert.StartsWith("Alias kill\nkill %1", links.LinkAt("kill orc", 1, ScriptLanguage.ZScript)!.Tip);

        // Lua: zs.var.name.
        Assert.Same(profile.FindVariable("target"), links.LinkAt("print(zs.var.target)", 15, ScriptLanguage.Lua)!.Target);
        Assert.Null(links.LinkAt("print(\"zs.var.target\")", 16, ScriptLanguage.Lua));
    }

    private static (SettingsEditorWindow Window, SettingsEditorViewModel Editor, ScriptEditor Script) OpenAttack()
    {
        var profile = LinkedProfile();
        var editor = new SettingsEditorViewModel(profile, _ => { }, () => { });
        editor.SelectItem(profile.FindAlias("attack")!);
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1100, Height = 720 };
        window.Show();
        Ui.Drain();
        var script = window.GetVisualDescendants().OfType<ScriptEditor>().First(e => e.IsEffectivelyVisible && !e.IsReadOnly && e.HighlightingName is null);
        Assert.Equal(profile.FindAlias("attack")!.Script, script.Text);
        return (window, editor, script);
    }

    /// <summary>The middle of the character at <paramref name="offset"/>, in the window's coordinates.</summary>
    private static Point PointAt(Window window, ScriptEditor script, int offset)
    {
        var text = script.Editor.TextArea.TextView;
        text.EnsureVisualLines();
        Point Visual(int at) =>
            text.GetVisualPosition(new TextViewPosition(script.Editor.Document.GetLocation(at)), VisualYPosition.LineMiddle) - text.ScrollOffset;
        var (a, b) = (Visual(offset), Visual(offset + 1));
        return text.TranslatePoint(new Point((a.X + b.X) / 2, a.Y), window)!.Value;
    }

    [AvaloniaFact]
    public void Hovering_over_a_variable_shows_its_value_and_modifier_click_opens_it_with_Back_and_Forward()
    {
        var (window, editor, script) = OpenAttack();
        var text = script.Text!;
        var target = PointAt(window, script, text.IndexOf("@target", StringComparison.Ordinal) + 2);

        window.MouseMove(target);
        Ui.Drain();
        Assert.Equal("@target", text.Substring(script.HoverLink!.Start, script.HoverLink.Length));
        Assert.StartsWith("@target = Zugg", script.HoverTip);
        Assert.False(script.IsLinkActive); // no underline without ⌘

        window.MouseMove(target, LinkModifier);
        Ui.Drain();
        Assert.True(script.IsLinkActive);
        UiShots.Save(window, "script-link-hover.png");

        // Off the name (past the end of the line): no link.
        window.MouseMove(PointAt(window, script, text.IndexOf('\n') - 1) + new Vector(300, 0));
        Ui.Drain();
        Assert.Null(script.HoverLink);
        Assert.Null(script.HoverTip);

        // ⌘-click: the variable is selected; Back returns to the alias, Forward to the variable again.
        Assert.False(editor.GoBackCommand.CanExecute(null));
        window.MouseDown(target, MouseButton.Left, LinkModifier);
        window.MouseUp(target, MouseButton.Left, LinkModifier);
        Ui.Drain();
        Assert.Equal("target", editor.Selected!.Model.Name);
        Assert.IsType<Variable>(editor.Selected.Model);
        Assert.True(editor.GoBackCommand.CanExecute(null));
        editor.GoBackCommand.Execute(null);
        Assert.Equal("attack", editor.Selected!.Model.Name);
        Assert.True(editor.GoForwardCommand.CanExecute(null));
        editor.GoForwardCommand.Execute(null);
        Assert.Equal("target", editor.Selected!.Model.Name);
        Assert.False(editor.GoForwardCommand.CanExecute(null));
        window.Close();
    }

    [AvaloniaFact]
    public void F12_opens_the_alias_at_the_caret_and_the_menu_and_toolbar_go_back()
    {
        var (window, editor, script) = OpenAttack();
        script.FocusAt(1); // in "kill", the first word
        window.KeyPressQwerty(PhysicalKey.F12, RawInputModifiers.None);
        Ui.Drain();
        Assert.Equal("kill", editor.Selected!.Model.Name);
        Assert.IsType<Alias>(editor.Selected.Model);

        // A link to the selected setting itself keeps it; then View › Back, and the toolbar's Forward.
        var kill = window.GetVisualDescendants().OfType<ScriptEditor>().First(e => e.IsEffectivelyVisible && !e.IsReadOnly && e.HighlightingName is null);
        Assert.Equal("kill %1;#say attacking", kill.Text);
        Assert.True(kill.FollowLinkAt(1)); // "kill" in the kill alias itself: it stays selected, and the history is unchanged
        Assert.Equal("kill", editor.Selected!.Model.Name);
        var menu = NativeMenu.GetMenu(window)!;
        var back = menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == "View").Menu!.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Back");
        back.Command!.Execute(null);
        Assert.Equal("attack", editor.Selected!.Model.Name);
        var backButton = window.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == "BackButton");
        Assert.False(backButton.Command!.CanExecute(null));
        var forward = window.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == "ForwardButton");
        forward.Command!.Execute(null);
        Assert.Equal("kill", editor.Selected!.Model.Name);
        window.Close();
    }
}
