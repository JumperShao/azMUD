using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Client.Triggers;
using AzMud.Core.Model;
using Button = Avalonia.Controls.Button;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's trigger wizards: the Pattern Wizard as the highlight is changed, the Trigger Tester (Test Pattern) against the
/// runtime's own matching, the Script Wizard's Convert step, the trigger panel's buttons for them, and a trigger made
/// with them that needs Save (Revert throws it away).
/// </summary>
public class TriggerWizardTests
{
    private static (SettingsEditorViewModel Editor, TriggerNodeViewModel Trigger, PatternWizardViewModel Wizard) NewTrigger(
        Func<IReadOnlyList<string>>? recent = null)
    {
        var editor = new SettingsEditorViewModel(new Profile(), _ => { }, () => { }, new SettingsEditorOptions { RecentLines = recent });
        editor.Add(SettingKind.Trigger);
        var trigger = Assert.IsType<TriggerNodeViewModel>(editor.Selected);
        return (editor, trigger, editor.PatternWizard!);
    }

    private static PatternMatchChoice Choice(PatternMatchKind kind) => PatternWizardViewModel.Choices.Single(c => c.Kind == kind);

    // ------------------------------------------------------------------ pattern generation

    [AvaloniaFact]
    public void The_match_type_and_capture_apply_as_they_are_chosen_and_one_highlight_is_one_undo_step()
    {
        var (_, trigger, w) = NewTrigger();
        w.SampleText = "You get 120 coins";
        w.UseText();

        w.Select(8, 3);
        w.SelectedChoice = Choice(PatternMatchKind.Number); // no Merge needed (cMUD)
        Assert.Equal("You get %n coins", trigger.Pattern);
        w.SaveCapture = true;
        Assert.Equal("You get (%n) coins", trigger.Pattern);
        w.CaptureName = "gold";
        Assert.Equal("You get ($gold:%n) coins", trigger.Pattern);
        Assert.Equal(["%1 ($gold): 120"], w.Captures);

        w.UndoCommand.Execute(null); // the whole highlight's changes at once
        Assert.Equal("You get 120 coins", trigger.Pattern);
        w.RedoCommand.Execute(null);
        Assert.Equal("You get ($gold:%n) coins", trigger.Pattern);
    }

    [AvaloniaFact]
    public void Clicking_a_coloured_part_highlights_it_again_to_add_a_capture()
    {
        var (_, trigger, w) = NewTrigger();
        w.SampleText = "You get 120 coins";
        w.UseText();
        w.Select(8, 3);
        w.SelectedChoice = Choice(PatternMatchKind.AnyText);
        w.SelectedChoice = Choice(PatternMatchKind.Digits);
        w.Select(12, 5);
        w.SelectedChoice = Choice(PatternMatchKind.Word);
        Assert.Equal("You get %d %w", trigger.Pattern);
        Assert.Equal(["You get ", "%d", " ", "%w"], w.Parts.Select(p => p.Text));
        Assert.Equal("120", w.Parts[1].Sample); // each wildcard over the text it stands for
        Assert.NotEqual(w.Parts[1].ColorIndex, w.Parts[3].ColorIndex);

        w.Parts[1].Select!.Execute(w.Parts[1]);
        Assert.Equal("120", w.SelectedText);
        Assert.Equal(PatternMatchKind.Digits, w.SelectedChoice!.Kind); // the part's own settings
        Assert.False(w.SaveCapture);
        w.SaveCapture = true;
        Assert.Equal("You get (%d) %w", trigger.Pattern);

        w.SelectPart(w.Parts.Last());
        Assert.Equal("coins", w.SelectedText);
        Assert.Equal(PatternMatchKind.Word, w.SelectedChoice!.Kind);
        w.CaptureName = "what";
        Assert.Equal("You get (%d) ($what:%w)", trigger.Pattern);
        Assert.Equal(["%1: 120", "%2 ($what): coins"], w.Captures);

        w.SelectPart(w.Parts[1]);
        Assert.True(w.SaveCapture);
        w.SelectedChoice = Choice(PatternMatchKind.Literal); // a Literal capture keeps the text
        Assert.Equal("You get (120) ($what:%w)", trigger.Pattern);
        w.SaveCapture = false; // and without the capture the wildcard is gone
        Assert.Equal("You get 120 ($what:%w)", trigger.Pattern);
    }

    [AvaloniaFact]
    public void Spaces_and_punctuation_are_wildcards_too_and_merging_lines_picks_them()
    {
        var (_, trigger, w) = NewTrigger();
        w.SampleText = "Bob says,   hi!";
        w.UseText();
        w.Select(9, 3);
        w.SelectedChoice = Choice(PatternMatchKind.Spaces);
        w.Select(14, 1);
        w.SelectedChoice = Choice(PatternMatchKind.Punctuation);
        w.SaveCapture = true;
        Assert.Equal("Bob says,%shi(%p)", trigger.Pattern);
        w.SampleText = "Bob says, hi?!";
        Assert.True(w.IsMatch);
        Assert.Equal(["%1: ?!"], w.Captures);

        var (_, t2, m) = NewTrigger();
        m.SampleText = "HP: 100/200 + 5";
        m.UseText();
        m.SampleText = "HP: 5/20 - 5";
        m.Merge();
        Assert.Equal("HP: %d/%d %p 5", t2.Pattern);
        m.SampleText = "HP: 100/200    + 5"; // only the spaces differ
        m.Merge();
        Assert.Equal("HP: %d/%d%s%p 5", t2.Pattern);
        Assert.True(m.IsMatch);
    }

    [AvaloniaFact]
    public void A_pattern_typed_by_hand_changes_only_on_Merge()
    {
        var (_, trigger, w) = NewTrigger();
        trigger.Pattern = "You get * coins";
        w.SampleText = "You get 120 coins";
        Assert.True(w.IsMatch);
        w.Select(8, 3);
        w.SelectedChoice = Choice(PatternMatchKind.Word);
        w.SelectedChoice = Choice(PatternMatchKind.Digits);
        Assert.Equal("You get * coins", trigger.Pattern);
        w.Merge();
        Assert.Equal("You get %d coins", trigger.Pattern);
    }

    [AvaloniaFact]
    public void The_wizard_tests_the_pattern_on_the_recent_lines()
    {
        var (_, trigger, w) = NewTrigger(() => ["You get 5 coins", "You get lots of coins", "The sun rises."]);
        w.SampleText = "You get 120 coins";
        w.UseText();
        Assert.Equal("0 of 3 recent lines match", w.RecentMatchStatus);
        w.Select(8, 3);
        w.SaveCapture = true;
        w.Merge();
        Assert.Equal("You get (%d) coins", trigger.Pattern);
        var match = Assert.Single(w.RecentMatches);
        Assert.Equal("You get 5 coins", match.Text);
        Assert.Equal("%1=5", match.Summary);
        Assert.Equal("1 of 3 recent lines match", w.RecentMatchStatus);

        match.Use!.Execute(match);
        Assert.Equal("You get 5 coins", w.SampleText);
        Assert.Equal(["%1: 5"], w.Captures);
        Assert.Equal("You get (%d) coins", trigger.Pattern); // the pattern is kept
    }

    // ------------------------------------------------------------------ the tester against the runtime

    [AvaloniaFact]
    public async Task The_tester_captures_what_the_session_trigger_captures_on_the_same_line()
    {
        const string pattern = "^(@mobs) hits you for ($dmg:%d) damage, you feel &%w{mood}$";
        const string line = "orc hits you for 12 damage, you feel angry";
        await using var h = TransportHarness.Create();
        Trigger? trigger = null;
        var tab = await h.ConnectAsync("Tester", p =>
        {
            p.Root.Add(new Variable { Name = "mobs", Value = "rabbit|orc" });
            trigger = p.Root.Add(new Trigger { Pattern = pattern, Script = "#var gotmob %1;#var gotdmg $dmg" });
        });
        IReadOnlyList<string>? runtime = null;
        tab.Client!.Client.Triggers.Fired += (_, _, args) => runtime = args;
        h.ServerSend(tab, line + "\r\n");
        var engine = tab.Client.Scripting!.ZScript;
        await Ui.WaitUntil(() => engine.GetVariable("gotmob").AsString() == "orc", what: "the trigger");
        // The tester's recent lines are the output's: the line is shown after its trigger ran (on a slow machine, later).
        await Ui.WaitUntil(() => Enumerable.Range(0, tab.Output.Count).Any(i => tab.Output[tab.Output.FirstIndex + i].Text == line), what: "the line shown");

        // The session's own compiler, as the trigger processor uses it (@mobs is the session's variable).
        var tested = TriggerTester.Test(tab.Client.Client.Triggers.PatternCompiler, pattern, TriggerPatternType.ZMud, trigger!.Flags, line);
        var match = Assert.Single(tested.Matches);
        Assert.Equal(runtime, match.Args);
        Assert.Equal(engine.GetVariable("gotdmg").AsString(), match.Named["dmg"]);
        Assert.Equal(engine.GetVariable("mood").AsString(), match.Captures.Single(c => c.Kind == TriggerCaptureKind.Variable && c.Name == "mood").Value);

        // The Test Pattern tab shows the same, and finds the line among the recent ones.
        Assert.True(tab.ShowSettingsOf(null));
        var editor = Assert.Single(h.Windows.SettingsEditors);
        editor.Selected = editor.NodeOf(trigger);
        editor.SelectTab(EditorTab.Test);
        var tester = editor.TriggerTester!;
        tester.SampleText = line;
        tester.TestCommand.Execute(null);
        Assert.True(tester.IsMatch);
        Assert.Equal(["%1: orc", "%2 ($dmg): 12", "%3 (@mood): angry"], tester.Captures);
        Assert.Contains(tester.RecentResults, r => r.Text == line && r.IsMatch);
        Assert.Contains(tester.RecentResults, r => !r.IsMatch);

        // The pattern wizard's tester agrees.
        var wizard = editor.PatternWizard!;
        wizard.SampleText = line;
        Assert.True(wizard.IsMatch);
        Assert.Equal(tester.Captures, wizard.Captures);

        // A mob not in @mobs does not match, in the tester as in the session.
        tester.SampleText = "dragon hits you for 12 damage, you feel angry";
        Assert.False(tester.IsMatch);
        Assert.Empty(tester.Captures);
    }

    [AvaloniaFact]
    public void The_tester_uses_the_trigger_options()
    {
        var (editor, trigger, _) = NewTrigger();
        trigger.Pattern = "(%d) coins";
        editor.SelectTab(EditorTab.Test);
        Assert.True(editor.IsTestTab);
        var tester = editor.TriggerTester!;
        Assert.False(tester.HasResult);
        tester.SampleText = "5 coins and 7 coins";
        Assert.Equal(["%1: 5"], tester.Captures);

        trigger.RepeatMatches = true; // fires once per match
        Assert.Equal(["[1] %0: 5 coins", "[1] %1: 5", "[2] %0: 7 coins", "[2] %1: 7"], tester.Captures);

        trigger.RepeatMatches = false;
        trigger.CaseSensitive = true;
        tester.SampleText = "5 COINS";
        Assert.False(tester.IsMatch);
        trigger.CaseSensitive = false;
        Assert.True(tester.IsMatch);

        trigger.Verbatim = true; // matched literally
        Assert.False(tester.IsMatch);
        tester.SampleText = "you have (%d) coins";
        Assert.True(tester.IsMatch);
        Assert.Equal("Verbatim text", tester.PatternKind);

        trigger.Verbatim = false;
        trigger.PatternType = TriggerPatternType.Regex;
        trigger.Pattern = "(\\d+";
        Assert.False(tester.IsMatch);
        Assert.Equal("Pattern error", tester.MatchStatus);
        Assert.NotNull(tester.PatternError);
    }

    // ------------------------------------------------------------------ script wizard

    [AvaloniaFact]
    public void Convert_step_turns_a_step_into_a_compatible_one()
    {
        var (editor, trigger, _) = NewTrigger();
        editor.SelectTab(EditorTab.Wizard);
        var w = editor.ScriptWizard!;
        void Pick(WizardActionKind kind) => w.SelectedAction = w.AvailableActions.Single(a => a.Kind == kind);

        Pick(WizardActionKind.Command);
        w.AddStep();
        ((CommandStep)w.Steps[0]).Command = "say thanks for %1";
        w.Steps[0].Description = "thank them";
        Pick(WizardActionKind.SendText);
        Assert.True(w.ConvertStepCommand.CanExecute(null));
        w.ConvertStep();
        Assert.Equal("// thank them\n#send {say thanks for %1}", trigger.Script);
        Assert.IsType<SendStep>(w.SelectedStep);

        Pick(WizardActionKind.ColorText); // not compatible
        Assert.False(w.ConvertStepCommand.CanExecute(null));
        Pick(WizardActionKind.Custom); // every step can become a custom script
        w.ConvertStep();
        var custom = Assert.IsType<CustomStep>(w.SelectedStep);
        Assert.Equal("#send {say thanks for %1}", custom.Code);

        custom.Code = "#gag";
        Pick(WizardActionKind.GagLine); // custom code the wizard knows becomes its step
        Assert.True(w.ConvertStepCommand.CanExecute(null));
        w.ConvertStep();
        Assert.IsType<GagStep>(w.SelectedStep);
        Assert.Equal("// thank them\n#gag", trigger.Script);

        // The Overview's lines are links to their steps.
        w.ShowOverviewCommand.Execute(null);
        Assert.True(w.IsOverview);
        w.Steps[0].Show!.Execute(w.Steps[0]);
        Assert.Same(w.Steps[0], w.SelectedStep);
    }

    [AvaloniaFact]
    public void The_script_wizard_builds_colour_gag_substitute_capture_send_print_and_sound_steps()
    {
        var (editor, trigger, _) = NewTrigger();
        trigger.Pattern = "(%w) tells you (*)";
        editor.SelectTab(EditorTab.Wizard);
        var w = editor.ScriptWizard!;
        T Add<T>(WizardActionKind kind) where T : WizardStepViewModel
        {
            w.SelectedAction = w.AvailableActions.Single(a => a.Kind == kind);
            w.AddStep();
            return Assert.IsType<T>(w.SelectedStep);
        }

        var color = Add<ColorStep>(WizardActionKind.ColorText);
        color.Foreground = "high,yellow";
        color.Background = "blue";
        Add<CaptureStep>(WizardActionKind.CaptureLine).Window = "tells";
        Add<SubstituteStep>(WizardActionKind.Substitute).Text = "%1: %2";
        Add<GagStep>(WizardActionKind.GagLine);
        Add<SendStep>(WizardActionKind.SendText).Text = "reply thanks";
        var print = Add<PrintStep>(WizardActionKind.PrintText);
        print.Text = "Tell from %1";
        Add<PlaySoundStep>(WizardActionKind.PlaySound).File = "tell.wav";

        const string script = "#color high,yellow,blue\n#capture tells\n#sub {%1: %2}\n#gag\n#send {reply thanks}\n#print {Tell from %1}\n#play tell.wav";
        Assert.Equal(script, trigger.Script);
        Assert.Equal(script, w.ScriptSummary); // the generated zScript to review before Save
        Assert.Equal(
            ["1. Colour the line high,yellow,blue", "2. Capture the line to the window “tells”", "3. Replace the matching text with “%1: %2”",
             "4. Remove the line from the screen", "5. Send “reply thanks” to the MUD", "6. Show “Tell from %1” on the screen", "7. Play tell.wav"],
            w.Steps.Select(s => s.OverviewLine));

        // Read back from the script, as when the Wizard tab is shown again.
        Assert.Equal(script, string.Join("\n", ScriptWizardViewModel.Parse(script, out var byHand).Select(s => s.Script)));
        Assert.False(byHand);
    }

    // ------------------------------------------------------------------ entry points

    [AvaloniaFact]
    public void The_trigger_panel_has_buttons_for_the_pattern_wizard_the_tester_and_the_script_wizard()
    {
        var profile = new Profile();
        var t = profile.Root.Add(new Trigger { Pattern = "You get %d coins", Script = "#beep" });
        var editor = new SettingsEditorViewModel(profile, _ => { }, () => { }, new SettingsEditorOptions { GetHideWizard = () => true });
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1180, Height = 760 };
        window.Show();
        try
        {
            editor.Selected = editor.NodeOf(t);
            Ui.Drain();
            Assert.True(editor.IsScriptTab); // "Hide wizard by default": Script Text first
            Button Find(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name && b.IsEffectivelyVisible);

            Find("ScriptWizardButton").Command!.Execute(null); // the script box
            Assert.True(editor.IsWizardTab);
            Find("PatternWizardButton").Command!.Execute(null); // the pattern box
            Assert.True(editor.IsPatternTab);
            Assert.Equal("You get %d coins", editor.PatternWizard!.Pattern);
            Find("TestPatternButton").Command!.Execute(null);
            Assert.True(editor.IsTestTab);
            Ui.Drain();
            Assert.Contains(window.GetVisualDescendants().OfType<TriggerTesterView>(), v => v.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_trigger_made_with_the_wizards_needs_Save_and_Revert_throws_it_away()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Wizards");
        var profile = tab.Session!.Profile;

        async Task<SettingsEditorViewModel> Make()
        {
            await h.ViewModel.NewTriggerWizardCommand.ExecuteAsync(null); // Actions › Simple Trigger Wizard…
            var editor = h.Windows.SettingsEditors.Last(); // the session's one editor, shown again
            Assert.True(editor.IsPatternTab);
            var w = editor.PatternWizard!;
            w.SampleText = "You get 120 coins";
            w.UseText();
            w.Select(8, 3);
            w.SaveCapture = true;
            w.NextCommand.Execute(null);
            var script = editor.ScriptWizard!;
            script.SelectedAction = script.AvailableActions.Single(a => a.Kind == WizardActionKind.SendText);
            script.AddStep();
            ((SendStep)script.Steps[0]).Text = "say thanks for %1";
            var trigger = Assert.IsType<TriggerNodeViewModel>(editor.Selected);
            Assert.True(trigger.IsNew);
            Assert.Equal("You get (%d) coins", trigger.Pattern);
            Assert.Equal("#send {say thanks for %1}", trigger.Script);
            return editor;
        }

        var editor = await Make();
        Assert.Empty(profile.All<Trigger>()); // nothing until Save
        editor.Revert(); // Revert: the new trigger is gone
        Assert.Empty(profile.All<Trigger>());
        Assert.DoesNotContain(editor.AllNodes(), n => n is TriggerNodeViewModel);
        Assert.False(editor.IsDirty);

        Assert.Same(editor, await Make()); // the same editor, a new trigger
        editor.Save();
        var saved = Assert.Single(profile.All<Trigger>());
        Assert.Equal("You get (%d) coins", saved.Pattern);
        Assert.Equal("#send {say thanks for %1}", saved.Script);

        // Saved, it fires in the session.
        h.ServerSend(tab, "You get 42 coins\r\n");
        await h.WaitSent(tab, "say thanks for 42\r\n");
    }
}
