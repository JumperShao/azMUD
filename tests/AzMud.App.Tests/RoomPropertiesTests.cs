using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// Room Properties as cMUD 3 lays it out: six pages behind icon tabs down the right (Description, Exits, Appearance, Other,
/// Contents, Script), the map and the hint in the status bar; as in cMUD each change is written as it is made (a typed field
/// after <see cref="RoomPropertiesViewModel.CommitDelay"/>, a pick at once), one undo step per write, and the window, not
/// modal, shows the room selected on the map.
/// </summary>
public class RoomPropertiesTests
{
    private sealed class Fixture : IDisposable
    {
        public Fixture()
        {
            var path = Dir.File("Loopback.dbm");
            LoopbackMud.CreateMap(path);
            Map = MapService.Open(path);
        }

        public TempDir Dir { get; } = new();
        public MapService Map { get; }
        public MapRoom Room(int vnum) => Map.Database.RoomsByVnum(vnum).Single();
        public RoomPropertiesViewModel Dialog(int vnum) => new(Map, Room(vnum));

        public void Dispose() => Dir.Dispose();
    }

    private static T Find<T>(Window window, string name) where T : Control => window.FindControl<T>(name) ?? throw new InvalidOperationException(name);

    [AvaloniaFact]
    public void Every_page_shows_the_rooms_fields_in_dark_and_light()
    {
        using var f = new Fixture();
        var market = f.Room(1004);
        market.ShortName = "market";
        market.UserString = "shops";
        market.UserInt = 7;
        market.Hint = "Buy spices here";
        market.ReloadDescription = true;
        market.Content = "2sa|6sa";
        f.Map.Editor.AddNote(market.Id, "a juggler");
        f.Map.SetCurrentRoom(f.Room(1001).Id);
        var vm = new RoomPropertiesViewModel(f.Map, market);
        using var errors = new BindingErrors();
        var window = new RoomPropertiesWindow { DataContext = vm, Width = 760, Height = 520 };
        window.Show();
        Ui.Drain();
        try
        {
            Assert.Equal("Room Properties — Market Street", window.Title);
            Assert.Equal(6, Find<ListBox>(window, "PageTabs").ItemCount);
            // On macOS the header is the title bar, as in Preferences and the package editor.
            Assert.Equal(AzMud.App.Services.PlatformInfo.IsMacOS, window.ExtendClientAreaToDecorationsHint);
            string[] pages = ["DescriptionPage", "ExitsPage", "AppearancePage", "OtherPage", "ContentsPage", "ScriptPage"];
            foreach (var (theme, name) in new[] { (ThemeVariant.Dark, "dark"), (ThemeVariant.Light, "light") })
            {
                window.RequestedThemeVariant = theme;
                for (var i = 0; i < pages.Length; i++)
                {
                    Find<ListBox>(window, "PageTabs").SelectedIndex = i;
                    Ui.Drain();
                    Assert.Equal(i, vm.SelectedPageIndex);
                    foreach (var page in pages) Assert.Equal(page == pages[i], Find<Control>(window, page).IsVisible);
                    Assert.Equal(RoomPropertiesViewModel.Pages[i].Name, Find<TextBlock>(window, "PageTitle").Text);
                    using var frame = window.CaptureRenderedFrame()!;
                    MapperRenderTests.Save(frame, $"room-properties-{name}-{i + 1}-{pages[i][..^4].ToLowerInvariant()}.png");
                }
            }

            // Description: name, short name, description, notes, the key; the compass knows the neighbours.
            Assert.Equal("Market Street", Find<TextBox>(window, "NameBox").Text);
            Assert.Equal("market", Find<TextBox>(window, "ShortNameBox").Text);
            Assert.Equal("Colourful stalls line both sides of the street.", Find<TextBox>(window, "DescriptionBox").Text);
            Assert.Equal("a juggler", Find<TextBox>(window, "NotesBox").Text);
            Assert.Equal(market.Id.ToString(), Find<TextBlock>(window, "KeyLabel").Text);
            Assert.True(Find<Button>(window, "GoEast").IsEffectivelyEnabled);
            Assert.True(Find<Button>(window, "GoNorth").IsEffectivelyEnabled);
            Assert.False(Find<Button>(window, "GoSouth").IsEffectivelyEnabled);
            Assert.False(Find<Button>(window, "GoUp").IsEffectivelyEnabled);
            Assert.True(Find<Button>(window, "GoHere").IsEffectivelyEnabled); // the character is in Town Square
            // Exits: cMUD's columns (To, Dir, DirTo, Name), From/To lines, the pickers show the selected link.
            Assert.Equal(3, Find<ListBox>(window, "ExitList").ItemCount);
            Assert.Equal("Market Street (" + market.Id + ")", Find<TextBlock>(window, "FromLine").Text);
            Assert.EndsWith($"({vm.SelectedExit!.Destination!.Id})", Find<TextBlock>(window, "ToLine").Text);
            Assert.Equal(vm.SelectedExit.Direction, Find<DirectionPicker>(window, "FromPicker").Direction);
            Assert.True(Find<RadioButton>(window, "NormalButton").IsChecked);
            // Appearance and Other.
            Assert.Equal(0m, Find<NumericUpDown>(window, "WidthBox").Value);
            Assert.Equal(MapDir.None, Find<DirectionPicker>(window, "LabelPicker").Direction);
            Assert.Equal(market.Vnum.ToString(), Find<TextBox>(window, "VnumBox").Text);
            Assert.Equal("7", Find<TextBox>(window, "UserIntBox").Text);
            Assert.Equal("shops", Find<TextBox>(window, "UserStrBox").Text);
            Assert.Equal("Buy spices here", Find<TextBox>(window, "HintBox").Text);
            Assert.True(Find<CheckBox>(window, "ReloadDescriptionBox").IsChecked);
            Assert.False(Find<CheckBox>(window, "ReloadNameBox").IsChecked);
            Assert.True(Find<CheckBox>(window, "MudRoomNumberBox").IsChecked);   // the loopback map's vnums are the MUD's
            // Contents: the references, in order.
            Assert.Equal(2, Find<ListBox>(window, "ContentList").ItemCount);
            // The status bar: the map object's name, and the hint of the control under the pointer.
            window.ShowHint(Find<TextBox>(window, "UserStrBox"));
            Assert.Equal("User defined text value (%roomflags)", Find<TextBlock>(window, "HintText").Text);
            Assert.Equal("Loopback Map", vm.MapName);
        }
        finally
        {
            window.Close();
        }
        Assert.Empty(errors.Errors);
    }

    [AvaloniaFact]
    public async Task Changes_are_written_as_they_are_made_one_undo_step_per_write()
    {
        using var f = new Fixture();
        var market = f.Room(1004);
        var vm = f.Dialog(1004);

        // Typed fields: written together shortly after the last keystroke (no OK or Apply), as one undo step.
        vm.Name = "Bazaar";
        vm.ShortName = "baz";
        vm.RoomWidth = 80;
        vm.RoomHeight = 40;
        vm.UserInt = "12";
        vm.UserString = "flagged";
        vm.RoomHint = "Hint text";
        vm.Cost = "3";
        vm.ColorText = "#FF8000";
        Assert.True(vm.HasPendingChanges);
        Assert.Equal("Market Street", market.Name);                     // not yet: the user may still be typing
        await Ui.WaitUntil(() => market.Name == "Bazaar", what: "the typed fields written");
        Assert.False(vm.HasPendingChanges);
        Assert.Null(vm.Error);
        Assert.Equal("Room Properties — Bazaar", vm.Title);
        Assert.Equal(("Bazaar", "baz", 80, 40), (market.Name, market.ShortName, market.Width, market.Height));
        Assert.Equal((12, "flagged", "Hint text", 3), (market.UserInt, market.UserString, market.Hint, market.Cost));
        Assert.Equal("Room properties", f.Map.Editor.UndoDescription);
        f.Map.Editor.Undo();
        Assert.False(f.Map.Editor.CanUndo);                              // all of it was one step
        Assert.Equal(("Market Street", "", 0, 0), (market.Name, market.ShortName, market.Width, market.Height));
        Assert.Equal((0, "", "", 0), (market.UserInt, market.UserString, market.Hint, market.Cost));
        Assert.Equal("Market Street", vm.Name);                          // the undo is shown

        // A pick is written at once, with what was typed before it: one step.
        vm.Name = "Spice Row";
        vm.ReloadExits = true;
        Assert.Equal("Spice Row", market.Name);
        Assert.True(market.ReloadExits);
        vm.LabelPosition = MapDir.North;
        vm.ForceEntry = true;
        Assert.Equal(MapDir.North, market.LabelDir);
        Assert.True(market.ForceEntry);
        Assert.True((market.Flags & RoomFlags.RealVnum) != 0);            // the other bits are kept
        f.Map.Editor.Undo();                                              // Force Entry
        f.Map.Editor.Undo();                                              // the label
        Assert.Equal(("Spice Row", MapDir.None, false), (market.Name, market.LabelDir, market.ForceEntry));
        f.Map.Editor.Undo();                                              // the name and Reload exits, together
        Assert.Equal(("Market Street", false), (market.Name, market.ReloadExits));
        Assert.False(f.Map.Editor.CanUndo);

        // An invalid field writes nothing and says why, until it is fixed.
        vm.UserInt = "many";
        Assert.False(vm.Commit());
        Assert.Contains("UserInt", vm.Error);
        Assert.False(f.Map.Editor.CanUndo);
        vm.UserInt = "5";
        Assert.True(vm.Commit());
        Assert.Null(vm.Error);
        Assert.Equal(5, market.UserInt);
    }

    [AvaloniaFact]
    public void Changes_made_elsewhere_are_shown_and_a_deleted_room_closes_the_window()
    {
        using var f = new Fixture();
        var market = f.Room(1004);
        var vm = f.Dialog(1004);
        var closes = 0;
        vm.CloseRequested += () => closes++;

        // A script (or the map, or Undo) renames the room: the window shows it.
        f.Map.Editor.SetProperty(market, nameof(MapRoom.Name), "Bazaar");
        Assert.Equal("Bazaar", vm.Name);
        Assert.Equal("Room Properties — Bazaar", vm.Title);

        // Something typed here and not written yet is kept (and then written over only the field typed).
        vm.Notes = "a juggler";
        f.Map.Editor.SetProperty(market, nameof(MapRoom.Hint), "spices");
        Assert.Equal("a juggler", vm.Notes);
        Assert.True(vm.Commit());
        Assert.Equal(("a juggler", "spices", "Bazaar"), (market.NoteText, market.Hint, market.Name));

        // The room deleted: the window closes.
        f.Map.Editor.DeleteRoom(market.Id);
        Assert.Equal(1, closes);
        vm.WindowClosed();
    }

    [AvaloniaFact]
    public void Mud_Room_Number_reads_and_sets_the_real_vnum_flag()
    {
        using var f = new Fixture();
        var market = f.Room(1004);
        Assert.True((market.Flags & RoomFlags.RealVnum) != 0);
        var vm = f.Dialog(1004);
        Assert.True(vm.MudRoomNumber);
        vm.MudRoomNumber = false;                                         // written at once
        Assert.Equal(RoomFlags.None, market.Flags & RoomFlags.RealVnum);
        Assert.False(new RoomPropertiesViewModel(f.Map, market).MudRoomNumber);

        // The check box sets it.
        vm = f.Dialog(1004);
        var window = new RoomPropertiesWindow { DataContext = vm };
        window.Show();
        vm.SelectedPageIndex = 3;
        Ui.Drain();
        var box = Find<CheckBox>(window, "MudRoomNumberBox");
        Assert.False(box.IsChecked);
        box.IsChecked = true;
        Assert.True((market.Flags & RoomFlags.RealVnum) != 0);
        Assert.Equal(1004, market.Vnum);
        // No OK, Apply, Cancel or Close: the window's own close button, or Escape, closes it.
        Assert.Null(window.FindControl<Button>("OkButton"));
        Assert.Null(window.FindControl<Button>("CloseButton"));
        var closing = false;
        vm.CloseRequested += () => closing = true;
        window.KeyPress(Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Escape, null);
        Ui.Drain();
        Assert.True(closing);
        window.Close();
    }

    [AvaloniaFact]
    public void No_Portal_and_No_Recall_are_words_in_the_room_flags_written_at_once()
    {
        using var f = new Fixture();
        var market = f.Room(1004);
        market.UserString = "ImmortalHomes";
        var vm = f.Dialog(1004);
        Assert.False(vm.NoPortal);
        Assert.False(vm.NoRecall);
        vm.NoPortal = true;                                               // a pick: written at once
        Assert.Equal("ImmortalHomes NoPortal", market.UserString);
        Assert.Equal("ImmortalHomes NoPortal", vm.UserString);          // the UserStr field shows the word
        vm.NoRecall = true;
        Assert.Equal("ImmortalHomes NoPortal NoRecall", market.UserString);
        Assert.True(market.IsNoPortal && market.IsNoRecall);
        f.Map.Editor.Undo();                                              // one undo step per tick
        Assert.Equal("ImmortalHomes NoPortal", market.UserString);
        Assert.False(vm.NoRecall);
        // Typing the word in UserStr ticks the box.
        vm.UserString = "ImmortalHomes noportal norecall";
        Assert.True(vm.NoPortal && vm.NoRecall);
        Assert.True(vm.Commit());
        vm.NoPortal = false;
        Assert.Equal("ImmortalHomes norecall", market.UserString);
        // Maze, beside them: the same, as the word Maze.
        Assert.False(vm.Maze);
        vm.Maze = true;
        Assert.Equal("ImmortalHomes norecall Maze", market.UserString);
        Assert.True(market.IsMaze);
        vm.Maze = false;
        Assert.Equal("ImmortalHomes norecall", market.UserString);

        // A bracketed form carries a command the player's scripts may use: unticking asks first.
        market.UserString = "NoPortal(home) ImmortalHomes";
        var answers = new Queue<bool>([false, true]);
        var questions = new List<string>();
        vm.ConfirmClearFlag = (_, question) =>
        {
            questions.Add(question);
            return Task.FromResult(answers.Dequeue());
        };
        Assert.True(vm.NoPortal);
        vm.NoPortal = false;
        Ui.Drain();
        Assert.Contains("NoPortal(home)", questions[0]);
        Assert.Equal("NoPortal(home) ImmortalHomes", market.UserString); // declined
        Assert.True(vm.NoPortal);
        vm.NoPortal = false;
        Ui.Drain();
        Assert.Equal("ImmortalHomes", market.UserString);
        Assert.False(vm.NoPortal);

        // The check boxes, on the Other page.
        var window = new RoomPropertiesWindow { DataContext = vm };
        window.Show();
        vm.SelectedPageIndex = 3;
        Ui.Drain();
        var box = Find<CheckBox>(window, "NoRecallBox");
        Assert.True(box.IsEnabled);
        Assert.False(box.IsChecked);
        box.IsChecked = true;
        Assert.Equal("ImmortalHomes NoRecall", market.UserString);
        Assert.Equal("ImmortalHomes NoRecall", Find<TextBox>(window, "UserStrBox").Text);
        Assert.False(Find<CheckBox>(window, "NoPortalBox").IsChecked);
        window.Close();
    }

    [AvaloniaFact]
    public void The_exits_page_lists_and_edits_the_links()
    {
        using var f = new Fixture();
        var market = f.Room(1004);
        var spice = f.Room(1005);
        var vm = f.Dialog(1004);
        Assert.Equal(["e", "n", "w"], vm.Exits.Select(x => x.DirText).Order());
        Assert.Equal(3, vm.Exits.Count);
        var east = vm.Exits.Single(x => x.Direction == MapDir.East);
        Assert.Equal(("Spice Market", spice.Id.ToString(), "e", "w"), (east.ToText, east.ToKeyText, east.DirText, east.DirToText));
        vm.SelectedExit = east;
        Assert.Equal($"Spice Market ({spice.Id})", vm.ToText);

        // One-way and a locked door are written at once; a name, a label and a command when typed.
        var link = east.Exit!;
        Assert.NotNull(link.Reverse);
        east.IsOneWay = true;
        Assert.True(link.IsOneWay);
        east.IsLocked = true;
        Assert.Equal(2, link.KindId);                                     // locked door
        Assert.True(east.IsDoor);
        east.DoorName = "gate";
        east.Label = "A";
        east.Command = "enter market";
        Assert.Equal("", link.DoorName);
        Assert.True(vm.Commit());                                         // what the pause after typing does
        Assert.Equal(("gate", "A", "enter market"), (link.DoorName, link.Label, link.Command));
        Assert.Same(east, vm.SelectedExit);                               // the link being edited keeps its place
        east.DrawLink = false;
        Assert.Equal(ExitFlags.None, link.Flags & ExitFlags.DrawLink);

        // A new stub (written at once, and selected), then the north link deleted.
        vm.AddLinkCommand.Execute(null);
        var added = vm.SelectedExit!;
        Assert.False(added.IsNew);
        Assert.Equal(MapDir.NorthEast, added.Direction);
        Assert.True(added.Exit!.IsStub);
        added.Direction = MapDir.Up;
        Assert.Contains(f.Map.Database.ExitsFrom(market.Id), x => x.Direction == MapDir.Up && x.IsStub);
        var north = vm.Exits.Single(x => x.Direction == MapDir.North);
        var northLink = north.Exit!;
        vm.SelectedExit = north;
        vm.DeleteLinkCommand.Execute(null);
        Assert.Null(f.Map.Database.Exits.Get(northLink.Id));
        Assert.Equal(3, vm.Exits.Count);
        f.Map.Editor.Undo();                                              // each was a step: the delete comes back
        Assert.NotNull(f.Map.Database.Exits.Get(northLink.Id));
        Assert.Equal(4, vm.Exits.Count);                                  // and is shown

        // The From compass redraws the link (and the other half's arrival side follows).
        vm = f.Dialog(1004);
        east = vm.Exits.Single(x => x.Exit == link);
        east.IsOneWay = false;
        east.Direction = MapDir.NorthEast;
        Assert.Equal(MapDir.NorthEast, link.Direction);
        Assert.Equal(MapDir.NorthEast, link.Reverse!.ArrivalDirection);

        // Go To Room: the window shows the destination.
        vm = f.Dialog(1004);
        vm.SelectedExit = vm.Exits.Single(x => x.Exit!.Id == link.Id);
        vm.GoToLinkedRoomCommand.Execute(null);
        Assert.Same(spice, vm.Room);
    }

    [AvaloniaFact]
    public void The_compass_shows_the_neighbour_and_writes_what_was_typed_first()
    {
        using var f = new Fixture();
        var square = f.Room(1001);
        f.Map.SetCurrentRoom(square.Id);
        var vm = f.Dialog(1004);
        var shown = new List<int>();
        vm.RoomShown += shown.Add;
        Assert.False(vm.GoCommand.CanExecute(MapDir.South));
        Assert.True(vm.GoCommand.CanExecute(MapDir.East));

        vm.GoCommand.Execute(MapDir.East);
        Assert.Equal("Spice Market", vm.Name);
        Assert.Equal([f.Room(1005).Id], shown);

        // Typed and not written yet: written to the room it was typed for before the next is shown.
        vm.Name = "Pepper Market";
        vm.GoCommand.Execute(MapDir.West);
        Assert.Equal("Market Street", vm.Name);
        Assert.Equal("Pepper Market", f.Room(1005).Name);

        vm.Notes = "stalls";
        vm.GoToCurrentRoomCommand.Execute(null);                // the rose: the room the character is in
        Assert.Same(square, vm.Room);
        Assert.Equal("stalls", f.Room(1004).NoteText);
        Assert.False(vm.GoToCurrentRoomCommand.CanExecute(null));

        // An invalid field cannot be written: moving on drops it.
        vm.Vnum = "abc";
        vm.GoCommand.Execute(MapDir.North);
        Assert.Equal("North Road", vm.Name);
        Assert.Null(vm.Error);
        Assert.Equal(1001, square.Vnum);
    }

    [AvaloniaFact]
    public void Contents_are_listed_and_can_be_removed_and_reordered()
    {
        using var f = new Fixture();
        var market = f.Room(1004);
        market.Content = "2sa|6sa|odd";
        var vm = f.Dialog(1004);
        Assert.Equal(["record 2 of the sa database", "record 6 of the sa database", "\"odd\" (not a record reference)"],
            vm.ContentItems.Select(i => i.Description));
        Assert.False(vm.MoveContentUpCommand.CanExecute(null));
        vm.SelectedContent = vm.ContentItems[2];
        vm.MoveContentUpCommand.Execute(null);
        Assert.Equal("2sa|odd|6sa", vm.Contents);
        Assert.Equal("odd", vm.SelectedContent!.Raw);
        Assert.Equal("2sa|odd|6sa", market.Content);           // written at once
        vm.SelectedContent = vm.ContentItems[0];
        vm.DeleteContentCommand.Execute(null);
        Assert.Equal("odd|6sa", vm.Contents);
        Assert.Equal("odd|6sa", market.Content);
        Assert.Equal("odd|6sa", f.Map.GetRoomProperty(market.Id, "contents"));
    }

    [AvaloniaFact]
    public async Task The_script_page_shows_the_script_and_opens_the_settings_editor()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var temple = h.Key(1003);
        Assert.True(h.MapperView.EditRoomScript(temple));
        var folder = AzMud.Mapper.Services.RoomFolders.Find(h.Profile, temple)!;
        folder.OnEnableScript = "#ADD prayers 1";
        h.Client.NotifySettingsChanged(folder);
        var editors = h.Windows.SettingsEditors.Count;

        RoomPropertiesViewModel? shown = null;
        h.Windows.KeepRoomDialogOpen = true;                      // Edit Scripts closes it
        h.Windows.EditRoomDialog = dialog =>
        {
            shown = dialog;
            Assert.Equal("#ADD prayers 1", dialog.RoomScript);
            Assert.True(dialog.CanEditScript);
            dialog.EditScriptsCommand.Execute(null);
        };
        Assert.True(await h.MapperView.EditRoomAsync(temple));
        Assert.True(shown!.OpenScriptEditor);
        Assert.Null(h.MapperView.RoomProperties);                 // closed
        Assert.Equal(editors + 1, h.Windows.SettingsEditors.Count);   // at the room's folder
        Assert.Same(folder, h.Windows.SettingsEditors.Last().Selected!.Model);
    }

    [AvaloniaFact]
    public async Task The_window_is_not_modal_and_shows_the_room_selected_on_the_map()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true;
        var view = h.MapperView.View;
        var map = h.Mapper.Map!;
        var market = map.Database.GetRoom(h.Key(1004))!;
        var spice = map.Database.GetRoom(h.Key(1005))!;
        var temple = map.Database.GetRoom(h.Key(1003))!;
        h.Windows.KeepRoomDialogOpen = true;

        Assert.True(await h.MapperView.EditRoomAsync(market.Id));
        var vm = Assert.Single(h.Windows.RoomDialogs);
        Assert.Same(vm, h.MapperView.RoomProperties);

        // Typed and then another room clicked on the map: written to the market, and the window shows the other room.
        vm.Name = "Bazaar";
        view.Select(spice.Id);
        Assert.Same(spice, vm.Room);
        Assert.Equal("Spice Market", vm.Name);
        Assert.Equal("Bazaar", market.Name);
        Assert.Equal("Room properties", map.Editor.UndoDescription);

        // The window's compass selects the room on the map (and the map's selection does not loop back).
        vm.GoCommand.Execute(MapDir.West);
        Assert.Same(market, vm.Room);
        Assert.Equal(market.Id, view.SelectedRoomId);

        // Several rooms selected: the window stays on its room.
        view.SelectRooms([spice.Id, temple.Id]);
        Assert.Same(market, vm.Room);

        // Room Properties again (another room): the same window, showing it.
        Assert.True(await h.MapperView.EditRoomAsync(temple.Id));
        Assert.Single(h.Windows.RoomDialogs);
        Assert.Same(temple, vm.Room);

        // Closed: the next opening is a new window.
        vm.CloseCommand.Execute(null);
        Assert.Null(h.MapperView.RoomProperties);
        view.Select(spice.Id);
        Assert.Same(temple, vm.Room);
    }
}
