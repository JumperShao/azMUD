using AzMud.App.ViewModels;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>The trigger Pattern wizard and the Script wizard of the package editor.</summary>
public class EditorWizardTests
{
    private static (SettingsEditorViewModel Editor, TriggerNodeViewModel Trigger, PatternWizardViewModel Wizard) NewTrigger()
    {
        var editor = new SettingsEditorViewModel(new Profile(), _ => { }, () => { });
        editor.Add(SettingKind.Trigger);
        var trigger = Assert.IsType<TriggerNodeViewModel>(editor.Selected);
        Assert.True(editor.IsPatternTab); // a new trigger starts on the Pattern wizard
        return (editor, trigger, editor.PatternWizard!);
    }

    private static PatternMatchChoice Choice(PatternMatchKind kind) => PatternWizardViewModel.Choices.Single(c => c.Kind == kind);

    [AvaloniaFact]
    public void YouGet120Coins_DigitsCapture()
    {
        var (_, trigger, w) = NewTrigger();
        w.SampleText = "You get 120 coins";
        w.UseText();
        Assert.Equal("You get 120 coins", trigger.Pattern);
        Assert.True(w.IsMatch);

        w.Select(8, 3);
        Assert.Equal("120", w.SelectedText);
        w.SelectedChoice = Choice(PatternMatchKind.Digits);
        w.SaveCapture = true;
        w.Merge();

        Assert.Equal("You get (%d) coins", trigger.Pattern);
        Assert.True(w.IsMatch);
        Assert.Equal("PATTERN MATCHES!", w.MatchStatus);
        Assert.Equal(["%1: 120"], w.Captures);
        Assert.Equal(@"You\ get\ (?<1>\d+)\ coins", w.RegexPreview);
        Assert.Equal(["You get ", "(%d)", " coins"], w.Parts.Select(p => p.Text));
        Assert.True(w.Parts[1].IsWildcard);

        w.SampleText = "You get 7 gold";
        Assert.False(w.IsMatch);
        Assert.Equal("Pattern does not match", w.MatchStatus);
    }

    [AvaloniaFact]
    public void Anchors_WordListAndUndo()
    {
        var (_, trigger, w) = NewTrigger();
        w.SampleText = "You get 120 coins";
        w.UseText();
        w.Select(8, 3);
        w.SelectedChoice = Choice(PatternMatchKind.Digits);
        w.Merge();
        Assert.Equal("You get %d coins", trigger.Pattern);

        w.AnchorStart = true;
        w.AnchorEnd = true;
        Assert.Equal("^You get %d coins$", trigger.Pattern);
        Assert.True(w.IsMatch);
        w.SampleText = "Then You get 120 coins";
        Assert.False(w.IsMatch);
        w.SampleText = "You get 120 coins";

        w.Select(12, 5); // coins
        w.SelectedChoice = Choice(PatternMatchKind.Word);
        w.Merge();
        Assert.Equal("^You get %d %w$", trigger.Pattern);

        w.Select(12, 5);
        w.SelectedChoice = Choice(PatternMatchKind.List);
        Assert.Equal("coins", w.ListItems);
        w.ListItems = "coins|gold";
        w.SaveCapture = true;
        w.Merge();
        Assert.Equal("^You get %d ({coins|gold})$", trigger.Pattern);
        Assert.True(w.IsMatch);
        Assert.Equal(["%1: coins"], w.Captures);
        w.SampleText = "You get 5 gold";
        Assert.True(w.IsMatch);
        w.SampleText = "You get 5 silver";
        Assert.False(w.IsMatch);

        w.UndoCommand.Execute(null);
        Assert.Equal("^You get %d %w$", trigger.Pattern);
        w.RedoCommand.Execute(null);
        Assert.Equal("^You get %d ({coins|gold})$", trigger.Pattern);
    }

    [AvaloniaFact]
    public void NamedCaptures_LocalAndVariable()
    {
        var (_, trigger, w) = NewTrigger();
        w.SampleText = "You get 120 coins";
        w.UseText();
        w.Select(8, 3);
        w.SelectedChoice = Choice(PatternMatchKind.Digits);
        w.CaptureName = "coins";
        w.Merge();
        Assert.Equal("You get ($coins:%d) coins", trigger.Pattern); // cMUD's wizard: a named capture
        Assert.True(w.IsMatch);
        Assert.Equal(["%1 ($coins): 120"], w.Captures);

        w.UndoCommand.Execute(null);
        w.Select(8, 3);
        w.CaptureName = "gold";
        w.CaptureIntoVariable = true;
        w.Merge();
        Assert.Equal("You get &%d{gold} coins", trigger.Pattern);
        Assert.True(w.IsMatch);
        Assert.Equal(["%1 (@gold): 120"], w.Captures);
    }

    [AvaloniaFact]
    public void MergingSampleLines_ChoosesTheLeastGreedyWildcards()
    {
        var (_, trigger, w) = NewTrigger();
        w.SampleText = "You get 120 coins";
        w.UseText();
        w.SampleText = "You get 9999 coins";
        w.Merge();
        Assert.Equal("You get %d coins", trigger.Pattern);
        w.SampleText = "You get 9999 gold";
        w.Merge();
        Assert.Equal("You get %d %w", trigger.Pattern);
        Assert.True(w.IsMatch);
    }

    [AvaloniaFact]
    public void SpecialCharacters_AreEscaped_AndAHandTypedPatternIsKept()
    {
        var (_, trigger, w) = NewTrigger();
        w.SampleText = "[Gossip] Bob: 50% off (today)";
        w.UseText();
        Assert.Equal("~[Gossip] Bob: 50~% off ~(today~)", trigger.Pattern);
        Assert.True(w.IsMatch);

        trigger.Pattern = "Bob: %d~% off*";
        w.Select(14, 2); // "50": not literal text of the hand-typed pattern
        w.SelectedChoice = Choice(PatternMatchKind.Digits);
        w.Merge();
        Assert.Equal("~[Gossip] Bob: %d~% off ~(today~)", trigger.Pattern); // not in it: starts from the text
        Assert.True(w.IsMatch);
    }

    [AvaloniaFact]
    public void RegexTriggers_GetTheTesterOnly()
    {
        var (_, trigger, w) = NewTrigger();
        trigger.PatternType = TriggerPatternType.Regex;
        trigger.Pattern = @"^You get (\d+) coins$";
        Assert.False(w.CanBuild);
        Assert.Contains("Regular expression", w.HelpText);
        w.SampleText = "You get 12 coins";
        Assert.True(w.IsMatch);
        Assert.Equal(["%1: 12"], w.Captures);
        w.Merge(); // nothing to merge for a regex
        Assert.Equal(@"^You get (\d+) coins$", trigger.Pattern);
    }

    [AvaloniaFact]
    public void NextAddActions_OpensTheScriptWizard()
    {
        var (editor, _, w) = NewTrigger();
        w.NextCommand.Execute(null);
        Assert.True(editor.IsWizardTab);
        Assert.NotNull(editor.ScriptWizard);
    }

    // ------------------------------------------------------------------ script wizard

    [AvaloniaFact]
    public void ScriptWizard_GeneratesTheScript()
    {
        var (editor, trigger, _) = NewTrigger();
        editor.SelectTab(EditorTab.Wizard);
        var w = editor.ScriptWizard!;
        Assert.True(w.IsTrigger);
        Assert.Contains(w.AvailableActions, a => a.Kind == WizardActionKind.GagLine);

        void Add(WizardActionKind kind)
        {
            w.SelectedAction = w.AvailableActions.Single(a => a.Kind == kind);
            w.AddStep();
        }

        Add(WizardActionKind.ColorText);
        Add(WizardActionKind.CaptureLine);
        Add(WizardActionKind.Command);
        ((CommandStep)w.Steps[2]).Command = "split %1";
        Assert.Equal("#color red\n#capture log\nsplit %1", trigger.Script);
        Assert.Equal(trigger.Script, w.ScriptSummary);

        Add(WizardActionKind.SetVariable);
        var set = (SetVariableStep)w.Steps[3];
        set.Variable = "gold";
        Add(WizardActionKind.GagLine);
        Add(WizardActionKind.PlaySound);
        Add(WizardActionKind.Highlight);
        Add(WizardActionKind.Substitute);
        ((SubstituteStep)w.Steps[7]).Text = "You get lots of coins";
        Add(WizardActionKind.RaiseEvent);
        var raise = (RaiseEventStep)w.Steps[8];
        raise.EventName = "onGold";
        raise.Arguments = "%1";
        ((ColorStep)w.Steps[0]).Foreground = "yellow";
        ((ColorStep)w.Steps[0]).WordsOnly = true;
        w.Steps[1].Description = "keep a copy";

        Assert.Equal(
            "#cw yellow\n// keep a copy\n#capture log\nsplit %1\n#var gold %1\n#gag\n#beep\n#highlight\n#sub {You get lots of coins}\n#raise onGold %1",
            trigger.Script);
        Assert.Equal("1. Colour the matching text yellow", w.Steps[0].OverviewLine);

        // Reorder and delete.
        w.SelectedStep = w.Steps[5]; // #beep
        w.MoveStepUpCommand.Execute(null);
        Assert.Equal(4, w.Steps.IndexOf(w.SelectedStep!));
        w.DeleteStepCommand.Execute(null);
        Assert.DoesNotContain("#beep", trigger.Script);
        Assert.Equal(8, w.Steps.Count);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8], w.Steps.Select(s => s.Number));
    }

    [AvaloniaFact]
    public void ScriptWizard_ParsesTheScriptBack()
    {
        const string script = "#color red,blue\n#capture tells\nsplit %1\n#var gold {%1 coins}\n#gag\n#play alert.wav\n#say {Loot it all}\n#raise onGold %1 %2";
        var steps = ScriptWizardViewModel.Parse(script, out var byHand);
        Assert.False(byHand);
        Assert.Equal(
            [WizardActionKind.ColorText, WizardActionKind.CaptureLine, WizardActionKind.Command, WizardActionKind.SetVariable,
             WizardActionKind.GagLine, WizardActionKind.PlaySound, WizardActionKind.PrintText, WizardActionKind.RaiseEvent],
            steps.Select(s => s.Kind));
        Assert.Equal("blue", ((ColorStep)steps[0]).Background);
        Assert.Equal("%1 coins", ((SetVariableStep)steps[3]).Value);
        Assert.True(((PrintStep)steps[6]).TriggersFire);
        Assert.Equal(script, string.Join("\n", steps.Select(s => s.Script)));

        // Abbreviations are recognised by the zScript parser.
        var abbreviated = ScriptWizardViewModel.Parse("#co red\n#ga\n#cap", out _);
        Assert.Equal([WizardActionKind.ColorText, WizardActionKind.GagLine, WizardActionKind.CaptureLine], abbreviated.Select(s => s.Kind));
    }

    [AvaloniaFact]
    public void ScriptWizard_ShowsHandEditedPartsAsCustomSteps()
    {
        var p = new Profile();
        var t = p.Root.Add(new Trigger { Pattern = "x", Script = "#color red\n#if (@hp < 10) {\n  flee\n}\n// next step\nb = 456\n#unknowncommand 1" });
        var editor = new SettingsEditorViewModel(p, _ => { }, () => { });
        editor.Selected = editor.NodeOf(t);
        editor.SelectTab(EditorTab.Wizard);
        var w = editor.ScriptWizard!;
        Assert.True(w.EditedByHand);
        Assert.Equal([WizardActionKind.ColorText, WizardActionKind.Custom, WizardActionKind.Custom, WizardActionKind.Custom], w.Steps.Select(s => s.Kind));
        Assert.Equal("#if (@hp < 10) {\n  flee\n}", ((CustomStep)w.Steps[1]).Code);
        Assert.Equal("next step", w.Steps[2].Description);
        Assert.Equal("b = 456", ((CustomStep)w.Steps[2]).Code);

        // Editing a step writes the whole script back, custom parts unchanged.
        ((ColorStep)w.Steps[0]).Foreground = "green";
        Assert.Equal("#color green\n#if (@hp < 10) {\n  flee\n}\n// next step\nb = 456\n#unknowncommand 1", ((TriggerNodeViewModel)editor.Selected!).Script);

        // The script edited as text is parsed again when the wizard is shown.
        editor.SelectTab(EditorTab.Script);
        ((TriggerNodeViewModel)editor.Selected!).Script = "#gag";
        editor.SelectTab(EditorTab.Wizard);
        Assert.False(w.EditedByHand);
        Assert.Equal(WizardActionKind.GagLine, Assert.Single(w.Steps).Kind);
    }

    [AvaloniaFact]
    public void ScriptWizard_ForAliases_HasNoTriggerOnlyActions_AndHideByDefaultIsAPreference()
    {
        var hide = false;
        var p = new Profile();
        var a = p.Root.Add(new Alias { Name = "a" });
        var editor = new SettingsEditorViewModel(p, _ => { }, () => { }, new SettingsEditorOptions { GetHideWizard = () => hide, SetHideWizard = v => hide = v });
        editor.Selected = editor.NodeOf(a);
        var w = editor.ScriptWizard!;
        Assert.DoesNotContain(w.AvailableActions, x => x.TriggerOnly);
        w.HideByDefault = true;
        Assert.True(hide);

        // With the preference, a new trigger opens on Script Text.
        editor.Add(SettingKind.Trigger);
        Assert.True(editor.IsScriptTab);
    }
}
