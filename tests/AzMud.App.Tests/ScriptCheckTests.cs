using AzMud.App.Controls;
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
/// cMUD's syntax check (Ctrl-K in the command line and the package editor) and Tools › Check Scripts, the Syntax and
/// Compatibility Report: parse errors, the parser's warnings, bad patterns, Lua errors and zMUD-only syntax, each with
/// its setting and position, and a click that opens the setting in the editor at the problem.
/// </summary>
public class ScriptCheckTests
{
    private static Profile Sample()
    {
        var p = new Profile { Name = "Checked" };
        var combat = p.Root.Add(new ClassFolder { Name = "Combat", OnEnableScript = "#echo on" });
        combat.Add(new Alias { Name = "broken", Script = "look\n#if (@hp < 10) {flee" });
        combat.Add(new Alias { Name = "fine", Script = "kill %1;#echo done" });
        p.Root.Add(new Alias { Name = "heal", Script = "#VAR hp [@maxhp/2]" });
        p.Root.Add(new Alias { Name = "atconnect", Script = "#echo hello" });
        p.Root.Add(new Trigger { Pattern = "(unclosed", PatternType = TriggerPatternType.Regex, Script = "#echo x" });
        p.Root.Add(new Alias { Name = "luabad", Script = "print(", Language = ScriptLanguage.Lua });
        p.Root.Add(new Variable { Name = "notscript", Value = "#if (" });
        return p;
    }

    private static string Dump(IEnumerable<ScriptProblem> problems) => string.Join("\n", problems.Select(p => p.ToString()));

    [Fact]
    public void Every_setting_is_checked_for_errors_bad_patterns_Lua_and_zMUD_syntax()
    {
        var p = Sample();
        var problems = ScriptCheck.CheckProfile(p);
        var dump = Dump(problems);

        var broken = Assert.Single(problems, x => x.Setting is Alias { Name: "broken" } && x.Kind == ScriptProblemKind.Error);
        Assert.Equal("script", broken.Field);
        Assert.Equal(2, broken.Line); // the error is on the second line
        Assert.Equal("alias \"broken\" (Combat)", broken.SettingText);

        Assert.Contains(problems, x => x.Setting is Alias { Name: "heal" } && x.Kind == ScriptProblemKind.ZMud);
        Assert.Contains(problems, x => x.Setting is Alias { Name: "atconnect" } && x.Kind == ScriptProblemKind.ZMud && x.Message.Contains("onConnect"));
        Assert.Contains(problems, x => x.Setting is Trigger && x.Field == "pattern" && x.Kind == ScriptProblemKind.Error);
        Assert.Contains(problems, x => x.Setting is Alias { Name: "luabad" } && x.Kind == ScriptProblemKind.Error);
        Assert.DoesNotContain(problems, x => x.Setting is Alias { Name: "fine" });
        Assert.DoesNotContain(problems, x => x.Setting is Variable || x.Setting is ClassFolder);
        Assert.True(problems.All(x => x.Setting is not null), dump);

        Assert.Equal(7, ScriptCheck.CountChecked(p));
        var summary = ScriptCheck.Summary(problems, 7);
        Assert.StartsWith("7 settings checked:", summary);
        Assert.Contains("error", summary);
        Assert.Contains("zMUD", summary);
        var text = ScriptCheck.ToText("Report", problems, 7);
        Assert.Contains("Errors (", text);
        Assert.Contains("zMUD syntax", text);
        Assert.Contains("alias \"atconnect\"", text);
    }

    [Fact]
    public void A_clean_package_has_nothing_to_report()
    {
        var p = new Profile();
        p.Root.Add(new Alias { Name = "k", Script = "kill %1" });
        p.Root.Add(new Trigger { Pattern = "You are hungry", Script = "eat bread" });
        Assert.Empty(ScriptCheck.CheckProfile(p));
        Assert.Equal("2 settings checked: no problems found.", ScriptCheck.Summary([], 2));
        Assert.Equal("Syntax check: no problems found.", ScriptCheck.StatusLine([]));
    }

    [AvaloniaFact]
    public void Ctrl_K_in_the_package_editor_moves_the_caret_to_the_error()
    {
        var p = Sample();
        var editor = new SettingsEditorViewModel(p, _ => { }, () => { });
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1100, Height = 760 };
        window.Show();
        Ui.Drain();
        Assert.True(editor.SelectItem(p.All<Alias>().Single(a => a.Name == "broken")));
        Ui.Drain();

        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
        Ui.Drain();
        Assert.Contains("error", editor.StatusText);
        Assert.StartsWith("Syntax check: line 2", editor.StatusText);
        var expected = editor.LastCheck.First(x => x.Kind == ScriptProblemKind.Error).Offset;
        var script = window.GetVisualDescendants().OfType<ScriptEditor>().First(e => e.IsEffectivelyVisible);
        Assert.Equal(expected, script.Editor.TextArea.Caret.Offset);
        Assert.Equal(2, editor.CaretLine);

        // A clean setting.
        editor.SelectItem(p.All<Alias>().Single(a => a.Name == "fine"));
        Ui.Drain();
        editor.CheckSyntaxCommand.Execute(null);
        Assert.Equal("Syntax check: no problems found.", editor.StatusText);
        // An unsaved draft is what is checked.
        ((AliasNodeViewModel)editor.Selected!).Script = "#if (1) {look";
        Assert.False(editor.RunSyntaxCheck());
        window.Close();
    }

    [AvaloniaFact]
    public void Ctrl_K_on_the_command_line_reports_and_moves_the_caret()
    {
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var window = new MainWindow { DataContext = vm, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        var box = window.ActiveView!.CommandInput;
        box.Focus();
        box.Text = "look;#if (@x) {flee";
        box.CaretIndex = 0;
        Ui.Drain();
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
        Ui.Drain();
        Assert.Contains("error", vm.StatusText);
        Assert.True(box.CaretIndex > 0);
        Assert.Equal("look;#if (@x) {flee", box.Text); // nothing sent or changed

        box.Text = "kill orc";
        Ui.Drain();
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
        Ui.Drain();
        Assert.Equal("Syntax check: no problems found.", vm.StatusText);
        window.Close();
        vm.Dispose();
    }

    [AvaloniaFact]
    public void Tools_Check_Scripts_lists_the_problems_and_opens_them_in_the_editor()
    {
        var windows = new FakeWindowService();
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)), windows);
        vm.CheckScriptsCommand.Execute(null);
        Assert.Empty(windows.ScriptChecks); // no session
        var profile = vm.Library.Add(Sample());
        vm.ConnectTo(profile);
        Ui.Drain();

        vm.CheckScriptsCommand.Execute(null);
        var report = Assert.Single(windows.ScriptChecks);
        Assert.Contains("Checked", report.Title);
        Assert.Equal(report.Summary, vm.StatusText);
        Assert.NotEmpty(report.Problems);
        Assert.False(report.OpenCommand.CanExecute(null));

        // Warnings can be hidden; errors and zMUD syntax stay.
        var all = report.Problems.Count;
        report.ShowWarnings = false;
        Assert.True(report.Problems.Count <= all);
        Assert.All(report.Problems, x => Assert.NotEqual(ScriptProblemKind.Warning, x.Kind));

        report.Selected = report.Problems.First(x => x.Setting is Alias { Name: "broken" });
        Assert.True(report.OpenCommand.CanExecute(null));
        report.OpenCommand.Execute(null);
        var editor = Assert.Single(windows.SettingsEditors);
        Assert.Same(report.Selected.Setting, editor.Selected!.Model);
        Assert.Contains("error", editor.StatusText);

        // Fixed in the editor, then checked again.
        ((Alias)report.Selected.Setting!).Script = "look";
        report.RecheckCommand.Execute(null);
        Assert.DoesNotContain(report.All, x => x.Setting is Alias { Name: "broken" });

        string? clip = null;
        report.SetClipboard = t => clip = t;
        report.CopyCommand.Execute(null);
        Assert.Equal(report.ToText(), clip);
        vm.Dispose();
    }

    [AvaloniaFact]
    public void The_report_window_renders_without_binding_errors_and_a_double_click_opens()
    {
        using var errors = new BindingErrors();
        ScriptProblem? opened = null;
        var report = new ScriptCheckViewModel(Sample(), x => opened = x);
        var window = new ScriptCheckWindow { DataContext = report };
        window.Show();
        Ui.Drain();
        var list = window.FindControl<ListBox>("ProblemList")!;
        Assert.Equal(report.Problems.Count, list.ItemCount);
        report.Selected = report.Problems[0];
        report.Open();
        Assert.Same(report.Problems[0], opened);
        if (window.CaptureRenderedFrame() is { } frame) TestShots.Save(frame, "script-check-report.png");
        window.Close();
        Assert.Empty(errors.Errors);
    }
}
