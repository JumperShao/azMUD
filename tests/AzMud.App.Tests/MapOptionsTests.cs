using System.Text.RegularExpressions;
using AzMud.App.Mapping;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Mapper.Model;
using AzMud.Mapper.Tracking;
using AzMud.Mapper.Walking;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// Map Preferences' Appearance options (the map's colours, font and the rooms without a real vnum) and Speedwalking
/// options (step confirmation, prompt waits, double-click walking, the path highlight, the long-walk warning, Update map
/// on each step) in the app, the spreadsheet view's cell editing, and Follow mode never writing the map with them.
/// </summary>
public class MapOptionsTests
{
    private static MapPreferencesViewModel Preferences(LoopbackHarness h, string? page = null) =>
        new(new MapPreferencesContext(h.Mapper.Map, h.MapperView.View.Zone, h.ViewModel.CreatePreferencesContext(h.ViewModel.Active)), page);

    private static string IniText(LoopbackHarness h) => File.ReadAllText(Path.ChangeExtension(h.Mapper.Map!.Database.FilePath!, ".ini"));

    [AvaloniaFact]
    public async Task Appearance_colours_and_font_are_written_to_the_ini_and_the_map_draws_with_them()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var map = h.Mapper.Map!;
        var underline = map.Preferences.Clone();
        underline.FontStyle = 4; // underline, which azMUD does not draw, survives a change of style
        map.SavePreferences(underline);
        var room = map.Database.GetRoom(h.Key(1004))!;
        map.Editor.SetProperty(room, nameof(MapRoom.Flags), room.Flags & ~RoomFlags.RealVnum);

        var vm = Preferences(h);
        vm.ShowPage("Appearance/General");
        Assert.Equal(["", "", "", "", "Set Map Font", "azMUD options"], vm.Groups.Select(g => g.Title));
        ((BoolPreferenceItem)vm.Item("ColorvNum")!).IsChecked = true;
        ((ColorPreferenceItem)vm.Item("RealCol")!).Text = "#00FF00";
        ((FontPreferenceItem)vm.Item("FontName")!).Text = "Menlo";
        ((IntegerPreferenceItem)vm.Item("FontSize")!).Number = 12;
        var style = (ChoicePreferenceItem)vm.Item("FontStyle")!;
        Assert.Equal(["Regular", "Bold", "Italic", "Bold italic"], style.Choices.Select(c => c.Caption));
        Assert.Equal("Regular", style.Selected!.Caption); // underline alone is Regular here
        style.Selected = style.Choices[1];
        vm.ShowPage("Appearance/Colors");
        var background = (ColorPreferenceItem)vm.Item("Color")!;
        Assert.True(background.IsEmpty); // cMUD's none: the theme's
        Assert.Equal("#C0C0C0", vm.Item("RoomCol")!.Value);
        ((ColorPreferenceItem)vm.Item("RoomCol")!).Text = "#FF0000";
        var select = (ColorPreferenceItem)vm.Item("SelectCol")!;
        var yellow = select.Swatches.First(sw => sw.Name == "Yellow");
        select.PickCommand.Execute(yellow);
        vm.ApplyCommand.Execute(null);
        Assert.Null(vm.Error);

        var text = IniText(h);
        foreach (var line in new[] { "ColorvNum=1", "RealCol=65280", "FontName=Menlo", "FontSize=12", "FontStyle=5", "RoomCol=255" })
            Assert.Contains(line, text);
        Assert.DoesNotMatch(new Regex("^Color=", RegexOptions.Multiline), text); // untouched: not written, the map still follows the theme
        Assert.Equal(5, map.Preferences.FontStyle);
        var settings = h.MapperView.View.Settings;
        Assert.True(settings.UsesTheme);
        Assert.Equal(Colors.Red, settings.RoomColor); // a colour of its own wins over the theme
        Assert.True(settings.FontBold);
        Assert.False(settings.FontItalic);
        Assert.StartsWith("Menlo", settings.FontFamily);
        Assert.Equal(12, settings.FontSize);
        Assert.True(settings.ColorRoomsWithoutRealVnum);
        Assert.Equal(Color.FromRgb(0, 255, 0), h.MapperView.View.Geometry!.GetRoom(room.Id)!.Fill);
        Assert.Equal(Color.Parse(yellow.Value), settings.SelectColor);

        // A background of its own draws the whole map in cMUD's colours (as before, from a cMUD .ini).
        var again = Preferences(h, "Appearance/Colors");
        ((ColorPreferenceItem)again.Item("Color")!).Text = "#102030";
        again.OkCommand.Execute(null);
        Assert.Contains("Color=3153936", IniText(h)); // $00302010, a TColor (BGR)
        Assert.False(h.MapperView.View.Settings.UsesTheme);
        Assert.Equal(Color.FromRgb(0x10, 0x20, 0x30), h.MapperView.View.Settings.Background);
        Assert.Equal("#102030", Preferences(h).Item("Color")!.Value);
    }

    [AvaloniaFact]
    public async Task Speedwalking_switches_double_click_path_highlight_long_walk_warning_and_follow()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.Mud.ResponseDelay = TimeSpan.FromMilliseconds(30);
        var vm = Preferences(h, "Speedwalking");
        Assert.Equal(["", "", "", "", "azMUD options"], vm.Groups.Select(g => g.Title));
        ((BoolPreferenceItem)vm.Item("DoubleSpeed")!).IsChecked = false;
        ((BoolPreferenceItem)vm.Item("ShowPath")!).IsChecked = false;
        Assert.True(((BoolPreferenceItem)vm.Item("WarnWalk")!).IsChecked); // cMUD's default
        ((IntegerPreferenceItem)vm.Item("WarnWalkSteps")!).Number = 3;
        Assert.False(((BoolPreferenceItem)vm.Item("WalkRefresh")!).IsChecked);
        vm.OkCommand.Execute(null);
        Assert.Contains("WarnWalkSteps=3", IniText(h));
        Assert.False(h.MapperView.View.WalkOnDoubleClick);

        // Warn about long speedwalks: four steps to the Lighthouse; No sends nothing.
        var lighthouse = h.Key(1015);
        Assert.Equal(WalkResult.Confirming, h.MapperView.WalkTo(lighthouse));
        Assert.Contains("4 steps", Assert.Single(h.Windows.Confirmations));
        Ui.Drain();
        Assert.False(h.MapperView.IsWalking);
        Assert.Empty(h.Mapper.Map!.Tracker.Queue);
        Assert.Contains("Walk cancelled", h.ViewModel.StatusText);

        // Yes walks: without the path highlight, and (Update map on each step off) the view waits for the walk's end.
        h.Windows.ConfirmAnswers.Enqueue(true);
        Assert.Equal(WalkResult.Confirming, h.MapperView.WalkTo(lighthouse));
        Assert.True(h.MapperView.IsWalking);
        Assert.Empty(h.MapperView.View.PathRoomIds);
        Assert.True(h.MapperView.View.HoldFollow);
        await Ui.WaitUntil(() => h.CurrentVnum == 1015, what: "arrival");
        await Ui.WaitUntil(() => !h.MapperView.IsWalking, what: "walk end");
        Assert.False(h.MapperView.View.HoldFollow);

        // A short walk does not ask; with Update map on each step the view follows every step.
        var on = Preferences(h, "Speedwalking");
        ((BoolPreferenceItem)on.Item("WalkRefresh")!).IsChecked = true;
        ((BoolPreferenceItem)on.Item("ShowPath")!).IsChecked = true;
        on.OkCommand.Execute(null);
        Assert.Equal(WalkResult.Started, h.MapperView.WalkTo(h.Key(1006)));
        Assert.False(h.MapperView.View.HoldFollow);
        Assert.NotEmpty(h.MapperView.View.PathRoomIds);
        Assert.Equal(2, h.Windows.Confirmations.Count); // only the two long walks asked
    }

    [AvaloniaFact]
    public async Task Step_confirmation_and_prompt_waits_reach_the_walks()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.Mud.ResponseDelay = TimeSpan.FromMilliseconds(20);
        var map = h.Mapper.Map!;
        var vm = Preferences(h, "Configuration/MUD Prompt");
        Assert.False(((BoolPreferenceItem)vm.Item("PromptStepSafe")!).IsChecked);
        Assert.True(((BoolPreferenceItem)vm.Item("PromptStepSlow")!).IsChecked); // cMUD's defaults
        Assert.True(((BoolPreferenceItem)vm.Item("BlankPrompt")!).IsChecked);
        ((BoolPreferenceItem)vm.Item("PromptStepSafe")!).IsChecked = true;
        vm.ShowPage("Speedwalking");
        var confirm = (ChoicePreferenceItem)vm.Item("MapStepConfirm")!;
        Assert.Equal(["Match first line of room Description", "Match Room Name", "Disable automatic confirmation"], confirm.Choices.Select(c => c.Caption));
        Assert.Equal("Match Room Name", confirm.Selected!.Caption);
        confirm.Selected = confirm.Choices[0];
        vm.OkCommand.Execute(null);
        Assert.Equal("Description", h.Profile.Options["azmud.mapper.walk.confirm"]);
        Assert.Equal(StepConfirmation.Description, map.Tracker.Options.StepConfirmation);

        // A Slow walk waits for the prompt after each room (the loopback MUD ends each answer with a GA prompt).
        h.MapperView.WalkMode = WalkMode.Slow;
        Assert.Equal(WalkResult.Started, h.MapperView.WalkTo(h.Key(1015)));
        var walker = h.Mapper.Walker!;
        Assert.True(walker.WaitForPromptSlow);
        Assert.True(walker.WaitForPromptSafe);
        Assert.True(map.Tracker.Speedwalking);
        await Ui.WaitUntil(() => h.CurrentVnum == 1015, what: "slow walk arrival");
        Assert.False(map.Tracker.Speedwalking);
        Assert.Equal(["e", "e", "e", "n"], h.Mud.Received.Where(c => c is "e" or "n").ToList());

        // Disable automatic confirmation: the room the MUD sends does not move the walk; #OK does.
        var off = Preferences(h, "Speedwalking");
        ((ChoicePreferenceItem)off.Item("MapStepConfirm")!).Selected = ((ChoicePreferenceItem)off.Item("MapStepConfirm")!).Choices[2];
        off.OkCommand.Execute(null);
        Assert.Equal(StepConfirmation.None, map.Tracker.Options.StepConfirmation);
        var south = h.Mud.Received.Count(c => c == "s");
        Assert.Equal(WalkResult.Started, h.MapperView.WalkTo(h.Key(1006)));
        await Ui.WaitUntil(() => h.Mud.Received.Count(c => c == "s") == south + 1, what: "the step");
        await Task.Delay(200);
        Ui.Drain();
        Assert.Equal(1015, h.CurrentVnum); // the MUD's room did not confirm it
        Assert.Single(map.Tracker.Queue);
        h.ViewModel.Input.Submit("#OK");
        await Ui.WaitUntil(() => h.CurrentVnum == 1006, what: "#OK confirms the step");
    }

    [AvaloniaFact]
    public async Task Follow_mode_walks_with_every_new_option_never_write_the_map()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.Mud.ResponseDelay = TimeSpan.FromMilliseconds(10);
        var map = h.Mapper.Map!;
        Assert.Equal(MapperMode.Follow, h.MapperView.Mode);
        var vm = Preferences(h);
        ((BoolPreferenceItem)vm.Item("ColorvNum")!).IsChecked = true;
        ((BoolPreferenceItem)vm.Item("PromptStepSafe")!).IsChecked = true;
        ((BoolPreferenceItem)vm.Item("WalkRefresh")!).IsChecked = true;
        ((ChoicePreferenceItem)vm.Item("MapStepConfirm")!).Selected = ((ChoicePreferenceItem)vm.Item("MapStepConfirm")!).Choices[0];
        ((IntegerPreferenceItem)vm.Item("MapSafeBurst")!).Number = 2;
        vm.OkCommand.Execute(null);
        var revision = map.Database.Revision;
        Assert.False(map.Database.HasChanges);

        foreach (var mode in new[] { WalkMode.Safe, WalkMode.Slow, WalkMode.Fast })
        {
            h.MapperView.WalkMode = mode;
            var target = h.CurrentVnum == 1015 ? 1001 : 1015;
            Assert.Equal(WalkResult.Started, h.MapperView.WalkTo(h.Key(target)));
            await Ui.WaitUntil(() => h.CurrentVnum == target && !h.MapperView.IsWalking, what: $"{mode} walk");
            await Task.Delay(100); // the MUD's answers to the last steps
            Ui.Drain();
        }
        Assert.Equal(revision, map.Database.Revision);
        Assert.False(map.Database.HasChanges);
    }

    // ------------------------------------------------------------------ spreadsheet view

    [AvaloniaFact]
    public async Task Spreadsheet_cells_are_edited_only_in_Map_or_Edit_mode_and_saved_as_one_undo_step()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var vm = h.MapperView;
        var map = h.Mapper.Map!;
        Assert.Equal(MapperMode.Follow, vm.Mode);
        Assert.False(vm.EditMode); // Follow mode locks the map
        var square = map.Database.GetRoom(h.Key(1001))!;
        var (name, x, y, z) = (square.Name, square.X, square.Y, square.Z);
        h.Windows.UseRoomList = async list =>
        {
            // Follow mode: read only, and typing is refused.
            Assert.False(list.CanEdit);
            Assert.Contains("Read only", list.EditHint);
            var row = list.Rows.Single(r => r.Key == square.Id);
            Assert.True(row.IsReadOnly);
            row.NameCell = "Changed";
            Assert.Equal(name, row.NameCell);
            Assert.False(list.HasChanges);

            // Map mode unlocks the map: the open view follows.
            vm.Mode = MapperMode.Map;
            Assert.True(list.CanEdit);
            Assert.False(row.IsReadOnly);
            row.NameCell = "Grand Square";
            row.VnumCell = "abc";
            row.PositionCell = "480, -240";
            Assert.True(row.IsChanged);
            Assert.Equal(3, list.ChangeCount);
            Assert.Equal(name, square.Name); // drafts only
            Assert.False(list.SaveChanges());
            Assert.Contains("vnum must be a whole number", list.Error);
            Assert.Equal(name, square.Name);
            row.VnumCell = "1001"; // its own value again: no longer a change
            Assert.Equal(2, list.ChangeCount);
            list.Filter = "Square"; // the drafts survive the list being read again
            row = list.Rows.Single(r => r.Key == square.Id);
            Assert.Equal("Grand Square", row.NameCell);
            Assert.True(list.SaveCommand.CanExecute(null));
            list.SaveCommand.Execute(null);
            Assert.Null(list.Error);
            Assert.False(list.HasChanges);
            Assert.Equal(("Grand Square", 480, -240), (square.Name, square.X, square.Y));
            Assert.Equal("Spreadsheet edits", map.Editor.UndoDescription);
            map.Editor.Undo();
            Assert.Equal((name, x, y), (square.Name, square.X, square.Y));

            // Revert drops the drafts; closing with drafts asks first.
            list.Filter = "";
            row = list.Rows.Single(r => r.Key == square.Id);
            row.ShortNameCell = "sq";
            list.RevertCommand.Execute(null);
            Assert.False(list.HasChanges);
            Assert.Equal(square.ShortName, row.ShortNameCell);
            row.LevelCell = "+2";
            Assert.False(await list.TryCloseAsync()); // "Discard?" answered No
            Assert.True(list.HasChanges);
            h.Windows.ConfirmAnswers.Enqueue(true);
            Assert.True(await list.TryCloseAsync());
            Assert.Equal(z, square.Z);
        };
        Assert.NotNull(await vm.ShowSpreadsheetAsync());
        Assert.Contains(h.Windows.Confirmations, q => q.Contains("Discard"));
    }

    [AvaloniaFact]
    public async Task The_spreadsheet_window_shows_editable_cells_and_Save_Changes()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        using var errors = new BindingErrors();
        var map = h.Mapper.Map!;
        var list = new RoomListViewModel(map, h.MapperView.View.ZoneId);
        var window = new RoomListWindow { DataContext = list, Width = 900, Height = 500 };
        window.Show();
        try
        {
            Ui.Drain();
            var cells = window.GetVisualDescendants().OfType<TextBox>().Where(t => t.Classes.Contains("cell")).ToList();
            Assert.NotEmpty(cells);
            Assert.All(cells, c => Assert.True(c.IsReadOnly));
            Assert.False(window.FindControl<Button>("SaveButton")!.IsEffectivelyEnabled);
            list.CanEdit = true;
            Ui.Drain();
            Assert.All(cells, c => Assert.False(c.IsReadOnly));
            var nameCell = cells.First(c => c.Text == list.Rows[0].Room.Name);
            nameCell.Text = "Renamed Room";
            Ui.Drain();
            Assert.True(list.HasChanges);
            Assert.True(window.FindControl<Button>("SaveButton")!.IsEffectivelyEnabled);
            Assert.Contains("1 change", window.FindControl<TextBlock>("EditHintText")!.Text);
            window.FindControl<Button>("SaveButton")!.Command!.Execute(null);
            Ui.Drain();
            Assert.Contains(map.Database.Rooms, r => r.Name == "Renamed Room");
            using var frame = window.CaptureRenderedFrame()!;
        }
        finally
        {
            window.Close();
        }
        Assert.Empty(errors.Errors);
    }
}
