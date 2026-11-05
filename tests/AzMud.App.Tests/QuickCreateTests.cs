using AzMud.App.Controls;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's quick-create keys as azMUD's commands: a trigger or alias from the selected output (the right-click menu, the
/// Tools menu), Define Macro (press a key, type its command) and Record Path (#MARK and #PATH).
/// </summary>
public class QuickCreateTests
{
    [AvaloniaFact]
    public async Task Create_Trigger_from_Selection_opens_the_pattern_wizard_filled_in()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Quick");
        h.ServerSend(tab, "You get 120 coins.\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Contains("You get 120 coins."), what: "the line");
        tab.OutputSelectionProvider = () => "You get 120 coins.";

        var menu = tab.MenuFor(new OutputClick("You get 120 coins.", "coins", 10));
        Assert.Contains(menu.Entries, e => e.Caption == "Create Alias from Selection…");
        menu.Entries.Single(e => e.Caption == "Create Trigger from Selection…").Run!();
        Ui.Drain();

        var editor = Assert.Single(h.Windows.SettingsEditors);
        var trigger = Assert.IsType<TriggerNodeViewModel>(editor.Selected);
        Assert.True(trigger.IsNew);
        Assert.Equal(EditorTab.Pattern, editor.ActiveTab?.Tab);
        Assert.Equal("You get 120 coins.", editor.PatternWizard!.SampleText);
        Assert.Equal("You get 120 coins.", trigger.Pattern);
        Assert.Empty(tab.Session!.Profile.All<Trigger>()); // not saved until the editor's Save
        editor.Save();
        Assert.Single(tab.Session.Profile.All<Trigger>(), t => t.Pattern == "You get 120 coins.");
    }

    [AvaloniaFact]
    public async Task Without_a_selection_the_right_clicked_line_makes_the_trigger_and_an_alias_takes_the_text()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Quick2");
        tab.OutputSelectionProvider = () => "";
        var menu = tab.MenuFor(new OutputClick("A rabbit hops by.", "rabbit", 2));
        var entry = Assert.Single(menu.Entries, e => e.Caption == "Create Trigger from This Line…");
        entry.Run!();
        Ui.Drain();
        var editor = Assert.Single(h.Windows.SettingsEditors);
        Assert.Equal("A rabbit hops by.", Assert.IsType<TriggerNodeViewModel>(editor.Selected).Pattern);

        Assert.True(tab.CreateAliasFrom("kill rabbit;get all corpse"));
        var alias = Assert.IsType<AliasNodeViewModel>(editor.Selected);
        Assert.Equal("kill rabbit;get all corpse", alias.Script);

        // Tools › Make Alias uses the command line's text.
        tab.Input.SetText("cast 'heal' me");
        h.ViewModel.MakeAliasCommand.Execute(null);
        Assert.Equal("cast 'heal' me", Assert.IsType<AliasNodeViewModel>(editor.Selected).Script);
    }

    [AvaloniaFact]
    public async Task Define_Macro_assigns_a_command_to_the_key_pressed()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Macros");
        var profile = tab.Session!.Profile;
        h.Windows.EditDefineMacro = m =>
        {
            Assert.Contains("Click in the box", m.KeyStatus, StringComparison.Ordinal);
            m.Key = "F5";
            Assert.Equal("F5 has no macro yet.", m.KeyStatus);
            Assert.False(m.CanSave);
            m.Command = "kill rabbit";
            m.SaveCommand.Execute(null);
        };
        await tab.DefineMacro();
        var macro = Assert.Single(profile.All<Macro>());
        Assert.Equal(("F5", "kill rabbit"), (macro.Key, macro.Script));
        Assert.True(tab.MacroHandler.HandleKey("F5"));
        await h.WaitSent(tab, "kill rabbit\r\n");

        // A key that has a macro shows its command, and Save changes it.
        h.Windows.EditDefineMacro = m =>
        {
            m.Key = "F5";
            Assert.Equal("kill rabbit", m.Command);
            Assert.Contains("already has a macro", m.KeyStatus, StringComparison.Ordinal);
            m.Command = "flee";
            m.SaveCommand.Execute(null);
        };
        await tab.DefineMacro();
        Assert.Equal("flee", Assert.Single(profile.All<Macro>()).Script);

        // Cancel changes nothing.
        h.Windows.EditDefineMacro = m =>
        {
            m.Key = "F6";
            m.Command = "rest";
            m.CancelCommand.Execute(null);
        };
        await tab.DefineMacro();
        Assert.Single(profile.All<Macro>());
    }

    [AvaloniaFact]
    public void The_Define_Macro_window_renders_and_takes_the_key()
    {
        using var errors = new BindingErrors();
        var profile = new Profile { Name = "m" };
        var vm = new DefineMacroViewModel(profile, _ => { });
        var window = new DefineMacroWindow { DataContext = vm };
        window.Show();
        Ui.Drain();
        window.KeyPressQwerty(Avalonia.Input.PhysicalKey.F7, Avalonia.Input.RawInputModifiers.Control);
        Ui.Drain();
        Assert.Equal("CTRL-F7", vm.Key);
        UiShots.Save(window, "define-macro.png");
        window.Close();
        Assert.Empty(errors.Errors);
    }

    [AvaloniaFact]
    public async Task Record_Path_records_the_walk_and_saves_it_as_a_path()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Walker");
        await tab.RecordPath();
        Assert.True(tab.IsRecordingPath);
        foreach (var dir in new[] { "n", "n", "e" }) tab.Input.Submit(dir);
        await h.WaitSent(tab, "e\r\n");
        tab.UpdatePathRecording();
        Assert.Equal("Recording path: .2ne", tab.RecordingPathText);

        h.Windows.DialogAnswers.Enqueue("fountain");
        await tab.RecordPath();
        Assert.Contains(h.Windows.Dialogs, d => d.Kind == "prompt" && d.Caption == "Save the path .2ne as:");
        Assert.False(tab.IsRecordingPath);
        var path = Assert.Single(tab.Session!.Profile.All<PathSetting>());
        Assert.Equal(("fountain", "2ne"), (path.Name, path.Speedwalk));

        // Stopping with nothing walked saves nothing; cancelling the name keeps recording.
        await tab.RecordPath();
        tab.Input.Submit("s");
        await h.WaitSent(tab, "s\r\n");
        await tab.RecordPath(); // the prompt is cancelled (no answer queued)
        Assert.True(tab.IsRecordingPath);
        tab.StopRecordingPath();
        Assert.False(tab.IsRecordingPath);
        await tab.RecordPath();
        await tab.RecordPath();
        Assert.False(tab.IsRecordingPath);
        Assert.Single(tab.Session.Profile.All<PathSetting>());
    }

    [Fact]
    public void The_colour_picker_names_named_colours_and_codes_the_others()
    {
        var picker = new ColorPickerViewModel();
        Assert.Equal("red", picker.Value); // zMUD's red first
        picker.SelectedSwatch = ColorPickerViewModel.Basic.Single(c => c.Name == "high,cyan");
        Assert.Equal(("high,cyan", 0, 255, 255), (picker.Value, picker.Red, picker.Green, picker.Blue));
        picker.SelectedSwatch = ColorPickerViewModel.Named.Single(c => c.Name == "gold");
        Assert.Equal(("gold", "$FFD700"), (picker.Value, picker.Hex));
        // cMUD 3: "Color Picker now uses $RRGGBB color values for un-named colors".
        picker.Red = 0x12;
        Assert.Equal("$12D700", picker.Value);
        Assert.Null(picker.SelectedSwatch);
        picker.Hex = "#000080"; // a colour that has a name gets it
        Assert.Equal("blue", picker.Value);
        picker.Hex = "aliceblue";
        Assert.Equal("aliceblue", picker.Value);
        Assert.Contains(ColorPickerViewModel.Named, c => c.Name == "aliceblue");
        Assert.DoesNotContain(ColorPickerViewModel.Named, c => c.Name.Contains("grey"));
        // The colour at the caret is the one first shown.
        Assert.Equal("gold", new ColorPickerViewModel("gold").Value);
        Assert.Equal("$102030", new ColorPickerViewModel("$102030").Value);
        picker.Value = "bold,gold";
        picker.InsertCommand.Execute(null);
        Assert.Equal("bold,gold", picker.Result);
        picker.CancelCommand.Execute(null);
        Assert.Null(picker.Result);
    }

    [AvaloniaFact]
    public async Task Pick_Colour_inserts_the_colour_at_the_command_lines_caret()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Colours");
        tab.Input.SetText("#COLOR ;look");
        tab.Input.CaretMoved(7);
        h.Windows.EditColorPicker = p =>
        {
            p.SelectedSwatch = ColorPickerViewModel.Named.Single(c => c.Name == "orange");
            p.InsertCommand.Execute(null);
        };
        await h.ViewModel.PickColorCommand.ExecuteAsync(null);
        Assert.Equal("#COLOR orange;look", tab.Input.Text);
        Assert.Equal(13, tab.Input.Caret);
        // Cancel inserts nothing; the word at the caret is what the picker starts on.
        h.Windows.EditColorPicker = p => p.CancelCommand.Execute(null);
        await tab.PickColor();
        Assert.Equal("orange", h.Windows.ColorPickers[^1].Value);
        Assert.Equal("#COLOR orange;look", tab.Input.Text);
    }

    [AvaloniaFact]
    public void The_colour_picker_window_closes_with_the_colour_to_insert()
    {
        var picker = new ColorPickerViewModel();
        var window = new ColorPickerWindow { DataContext = picker };
        string? closedWith = "unset";
        window.Closed += (_, _) => closedWith = picker.Result;
        window.Show();
        window.FindControl<ListBox>("NamedList")!.SelectedItem = ColorPickerViewModel.Named.Single(c => c.Name == "teal");
        Assert.Equal("teal", window.FindControl<TextBox>("ValueBox")!.Text);
        window.FindControl<Avalonia.Controls.Button>("InsertButton")!.Command!.Execute(null);
        Assert.Equal("teal", closedWith);
    }
}
