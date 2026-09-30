using AMud.App.Session;
using AMud.App.Tests.Support;
using AMud.App.ViewModels;
using AMud.App.Views;
using AMud.Mapper.Model;
using AMud.Mapper.Services;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace AMud.App.Tests;

/// <summary>
/// Room Properties as cMUD 3 lays it out: six pages behind icon tabs down the right (Description, Exits, Appearance, Other,
/// Contents, Script), the map and the hint in the status bar; OK/Apply write the draft as one undo step, Cancel drops it.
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
            Assert.Equal(AMud.App.Services.PlatformInfo.IsMacOS, window.ExtendClientAreaToDecorationsHint);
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
    public void Ok_and_Apply_are_one_undo_step_and_Cancel_changes_nothing()
    {
        using var f = new Fixture();
        var market = f.Room(1004);
        var vm = f.Dialog(1004);
        var closed = new List<bool>();
        vm.CloseRequested += closed.Add;

        // Cancel: nothing is written.
        vm.Name = "Bazaar";
        vm.RoomWidth = 80;
        vm.UserString = "x";
        Assert.True(vm.HasChanges);
        vm.CancelCommand.Execute(null);
        Assert.Equal([false], closed);
        Assert.Equal("Market Street", market.Name);
        Assert.Equal(0, market.Width);
        Assert.False(f.Map.Editor.CanUndo);

        // Apply: one undo step, the window stays open with the fields as applied.
        vm = f.Dialog(1004);
        vm.CloseRequested += closed.Add;
        vm.Name = "Bazaar";
        vm.ShortName = "baz";
        vm.RoomWidth = 80;
        vm.RoomHeight = 40;
        vm.LabelPosition = MapDir.North;
        vm.UserInt = "12";
        vm.UserString = "flagged";
        vm.RoomHint = "Hint text";
        vm.Cost = "3";
        vm.ReloadExits = true;
        vm.ForceEntry = true;
        vm.ColorText = "#FF8000";
        vm.ApplyChangesCommand.Execute(null);
        Assert.Null(vm.Error);
        Assert.False(vm.HasChanges);
        Assert.True(vm.Accepted);
        Assert.Equal(("Bazaar", "baz", 80, 40, MapDir.North), (market.Name, market.ShortName, market.Width, market.Height, market.LabelDir));
        Assert.Equal((12, "flagged", "Hint text", 3), (market.UserInt, market.UserString, market.Hint, market.Cost));
        Assert.True(market.ReloadExits && market.ForceEntry);
        Assert.True((market.Flags & RoomFlags.RealVnum) != 0); // the other bits are kept
        Assert.Equal("Room properties", f.Map.Editor.UndoDescription);
        f.Map.Editor.Undo();
        Assert.False(f.Map.Editor.CanUndo); // all of it was one step
        Assert.Equal(("Market Street", "", 0, 0, MapDir.None), (market.Name, market.ShortName, market.Width, market.Height, market.LabelDir));
        Assert.Equal((0, "", "", 0), (market.UserInt, market.UserString, market.Hint, market.Cost));
        Assert.False(market.ReloadExits || market.ForceEntry);

        // OK: applies and closes; an invalid field refuses and says why.
        vm = f.Dialog(1004);
        vm.CloseRequested += closed.Add;
        vm.UserInt = "many";
        vm.OkCommand.Execute(null);
        Assert.Contains("UserInt", vm.Error);
        Assert.Single(closed);                 // still open
        vm.UserInt = "5";
        vm.OkCommand.Execute(null);
        Assert.True(closed[^1]);
        Assert.Equal(5, market.UserInt);
    }

    [AvaloniaFact]
    public void Mud_Room_Number_reads_and_sets_the_real_vnum_flag()
    {
        using var f = new Fixture();
        var market = f.Room(1004);
        Assert.True((market.Flags & RoomFlags.RealVnum) != 0);
        var vm = f.Dialog(1004);
        Assert.True(vm.MudRoomNumber);
        vm.MudRoomNumber = false;
        Assert.True(vm.Apply());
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
        Find<Button>(window, "OkButton").Command!.Execute(null);
        Assert.True((market.Flags & RoomFlags.RealVnum) != 0);
        Assert.Equal(1004, market.Vnum);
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

        // One-way, a locked door with a name, a label, not drawn, a command; nothing is written before Apply.
        east.IsOneWay = true;
        east.IsLocked = true;
        east.DoorName = "gate";
        east.Label = "A";
        east.DrawLink = false;
        east.Command = "enter market";
        var link = east.Exit!;
        Assert.NotNull(link.Reverse);
        Assert.True(east.IsDoor);
        // A new stub, and the north link deleted.
        vm.AddLinkCommand.Execute(null);
        var added = vm.SelectedExit!;
        Assert.True(added.IsNew);
        added.Direction = MapDir.Up;
        var north = vm.Exits.Single(x => x.Direction == MapDir.North);
        var northLink = north.Exit!;
        vm.SelectedExit = north;
        vm.DeleteLinkCommand.Execute(null);
        Assert.Equal(3, vm.Exits.Count);
        Assert.NotNull(f.Map.Database.Exits.Get(northLink.Id));
        Assert.True(vm.Apply());

        Assert.True(link.IsOneWay);
        Assert.Equal(2, link.KindId);                     // locked door
        Assert.Equal(("gate", "A", "enter market"), (link.DoorName, link.Label, link.Command));
        Assert.Equal(ExitFlags.None, link.Flags & ExitFlags.DrawLink);
        Assert.Null(f.Map.Database.Exits.Get(northLink.Id));
        Assert.Contains(f.Map.Database.ExitsFrom(market.Id), x => x.Direction == MapDir.Up && x.IsStub);
        f.Map.Editor.Undo();                              // one step
        Assert.False(link.IsOneWay);
        Assert.Equal(0, link.KindId);
        Assert.NotNull(f.Map.Database.Exits.Get(northLink.Id));
        Assert.DoesNotContain(f.Map.Database.ExitsFrom(market.Id), x => x.Direction == MapDir.Up);

        // The From compass redraws the link (and the other half's arrival side follows).
        vm = f.Dialog(1004);
        east = vm.Exits.Single(x => x.Direction == MapDir.East);
        east.Direction = MapDir.NorthEast;
        Assert.True(vm.Apply());
        Assert.Equal(MapDir.NorthEast, link.Direction);
        Assert.Equal(MapDir.NorthEast, link.Reverse!.ArrivalDirection);

        // Go To Room: the dialog shows the destination.
        vm = f.Dialog(1004);
        vm.SelectedExit = vm.Exits.Single(x => x.Exit!.Id == link.Id);
        vm.GoToLinkedRoomCommand.Execute(null);
        Assert.Same(spice, vm.Room);
    }

    [AvaloniaFact]
    public void The_compass_shows_the_neighbour_and_asks_about_changes_not_applied()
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

        // A change not applied: the window asks. Stay keeps it; Discard drops it and goes; Apply writes it and goes.
        vm.Name = "Pepper Market";
        vm.GoCommand.Execute(MapDir.West);
        Assert.True(vm.IsConfirming);
        Assert.Equal("Spice Market has changes that are not applied.", vm.ConfirmText);
        vm.ConfirmStayCommand.Execute(null);
        Assert.False(vm.IsConfirming);
        Assert.Equal("Pepper Market", vm.Name);
        vm.GoCommand.Execute(MapDir.West);
        vm.ConfirmDiscardCommand.Execute(null);
        Assert.Equal("Market Street", vm.Name);
        Assert.Equal("Spice Market", f.Room(1005).Name);

        vm.Notes = "stalls";
        vm.GoToCurrentRoomCommand.Execute(null);                // the rose: the room the character is in
        Assert.True(vm.IsConfirming);
        vm.ConfirmApplyCommand.Execute(null);
        Assert.Same(square, vm.Room);
        Assert.Equal("stalls", f.Room(1004).NoteText);
        Assert.False(vm.GoToCurrentRoomCommand.CanExecute(null));

        // The window's bar asks the same.
        var window = new RoomPropertiesWindow { DataContext = vm };
        window.Show();
        Ui.Drain();
        Assert.False(Find<Border>(window, "ConfirmBar").IsVisible);
        vm.Name = "Fountain";
        vm.GoCommand.Execute(MapDir.North);
        Ui.Drain();
        Assert.True(Find<Border>(window, "ConfirmBar").IsVisible);
        using (var frame = window.CaptureRenderedFrame()!) MapperRenderTests.Save(frame, "room-properties-confirm.png");
        Find<Button>(window, "ConfirmApplyButton").Command!.Execute(null);
        Ui.Drain();
        Assert.Equal("North Road", vm.Name);
        Assert.Equal("Fountain", square.Name);
        window.Close();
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
        vm.SelectedContent = vm.ContentItems[0];
        vm.DeleteContentCommand.Execute(null);
        Assert.Equal("odd|6sa", vm.Contents);
        Assert.Equal("2sa|6sa|odd", market.Content);           // not before Apply
        Assert.True(vm.Apply());
        Assert.Equal("odd|6sa", market.Content);
        Assert.Equal("odd|6sa", f.Map.GetRoomProperty(market.Id, "contents"));
    }

    [AvaloniaFact]
    public async Task The_script_page_shows_the_script_and_opens_the_settings_editor()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var temple = h.Key(1003);
        Assert.True(h.MapperView.EditRoomScript(temple));
        var folder = AMud.Mapper.Services.RoomFolders.Find(h.Profile, temple)!;
        folder.OnEnableScript = "#ADD prayers 1";
        h.Client.NotifySettingsChanged(folder);
        var editors = h.Windows.SettingsEditors.Count;

        RoomPropertiesViewModel? shown = null;
        h.Windows.AcceptRoomDialog = false;
        h.Windows.EditRoomDialog = dialog =>
        {
            shown = dialog;
            Assert.Equal("#ADD prayers 1", dialog.RoomScript);
            Assert.True(dialog.CanEditScript);
            dialog.EditScriptsCommand.Execute(null);
        };
        Assert.False(await h.MapperView.EditRoomAsync(temple));
        Assert.True(shown!.OpenScriptEditor);
        Assert.Equal(editors + 1, h.Windows.SettingsEditors.Count);   // at the room's folder
        Assert.Same(folder, h.Windows.SettingsEditors.Last().Selected!.Model);
    }
}
