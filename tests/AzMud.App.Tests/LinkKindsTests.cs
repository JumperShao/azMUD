using AzMud.App.Preferences;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Mapper.Model;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// Custom exit types: Edit › Link Kinds (the map's <c>ExitKindTbl</c>), and the door strings on Map Preferences ›
/// Strings and Doors, which are the Door and Locked Door kinds' scripts.
/// </summary>
public sealed class LinkKindsTests
{
    private static MapPreferencesViewModel Preferences(LoopbackHarness h) =>
        new(new MapPreferencesContext(h.Mapper.Map, h.MapperView.View.Zone, h.ViewModel.CreatePreferencesContext(h.ViewModel.Active)), "Strings and Doors");

    [AvaloniaFact]
    public async Task Link_Kinds_adds_edits_and_removes_kinds_as_one_undo_step()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var map = h.Mapper.Map!;
        var db = map.Database;
        var link = db.FindExit(h.Key(1001), MapDir.East)!;
        map.Editor.SetProperty(link, nameof(MapExit.KindId), 1); // a door
        h.Windows.EditLinkKinds = kinds =>
        {
            Assert.Equal(["Normal Exit", "Door", "Locked Door"], kinds.Rows.Select(r => r.Name));
            Assert.False(kinds.Rows[0].CanRemove);
            Assert.Equal("1 link", kinds.Rows[1].LinksText);
            kinds.AddCommand.Execute(null);
            var road = kinds.Selected!;
            Assert.Equal("New Kind", road.Name);
            road.Name = "Road";
            road.Style = LinkKindsViewModel.Styles[1];
            road.ColorText = "#804000";
            road.InnerWidth = 2;
            kinds.Rows[2].Script = "unlock %1 %2;open %1";
            kinds.Selected = kinds.Rows[1];
            kinds.RemoveCommand.Execute(null); // the Door kind: its link becomes a normal exit
        };
        Assert.True(await h.MapperView.ShowLinkKindsAsync());
        var added = db.ExitKinds.Single(k => k.Name == "Road");
        Assert.Equal(1, added.Style);
        Assert.Equal(2, added.InnerWidth);
        Assert.Equal("#804000", added.Color.ToHex());
        Assert.True(added.InnerColor.IsNone);
        Assert.Equal("unlock %1 %2;open %1", db.ExitKinds.Get(2)!.Script);
        Assert.Null(db.ExitKinds.Get(1));
        Assert.Equal(0, link.KindId);
        Assert.Equal("Link kinds", map.Editor.UndoDescription);
        map.Editor.Undo();
        Assert.NotNull(db.ExitKinds.Get(1));
        Assert.Equal(1, link.KindId);
        Assert.DoesNotContain(db.ExitKinds, k => k.Name == "Road");

        // Invalid input: nothing is applied, the reason is shown.
        h.Windows.EditLinkKinds = kinds => kinds.Rows[1].ColorText = "not a colour";
        Assert.False(await h.MapperView.ShowLinkKindsAsync());
        Assert.Contains("unknown line colour", h.Windows.LinkKindDialogs[^1].Error);
        Assert.True(db.ExitKinds.Get(1)!.Color.IsNone);
    }

    [AvaloniaFact]
    public void The_Link_Kinds_window_shows_the_selected_kind()
    {
        var db = MapDatabase.CreateNew();
        var map = new AzMud.Mapper.Services.MapService(db);
        var vm = new LinkKindsViewModel(map) { Selected = null };
        var window = new LinkKindsWindow { DataContext = vm };
        window.Show();
        vm.Selected = vm.Rows.Single(r => r.Name == "Locked Door");
        AzMud.App.Tests.Support.Ui.Drain();
        Assert.Equal("Locked Door", window.FindControl<TextBox>("NameBox")!.Text);
        Assert.Equal("unlock %1;open %1", window.FindControl<TextBox>("ScriptBox")!.Text);
        Assert.True(window.FindControl<CheckBox>("LockedBox")!.IsChecked);
        Assert.Equal(3, window.FindControl<ListBox>("KindList")!.ItemCount);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_door_strings_are_the_door_kinds_scripts_saved_in_the_map()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true; // Edit map on: the test changes the map
        var map = h.Mapper.Map!;
        var db = map.Database;
        var vm = Preferences(h);
        var door = (TextPreferenceItem)vm.Item(MapPreferenceCatalog.DoorStringId)!;
        var locked = (TextPreferenceItem)vm.Item(MapPreferenceCatalog.LockedDoorStringId)!;
        Assert.Equal("The door string", door.Label);
        Assert.Equal("Command send to unlock and open locked door", locked.Label);
        Assert.Equal("open %1", door.Text);
        Assert.Equal("unlock %1;open %1", locked.Text);
        Assert.Equal("link kind: Door", vm.IdText(door.Definition));
        Assert.Contains("door link kinds", vm.Note(door.Definition));
        Assert.Equal("Strings and Doors/Strings and Doors", vm.TabOf(door));

        door.Text = "open %1 %2";
        locked.Text = "unlock %1 %2;open %1 %2";
        vm.ApplyCommand.Execute(null);
        Assert.Equal("open %1 %2", db.DoorKind(locked: false)!.Script);
        Assert.Equal("unlock %1 %2;open %1 %2", db.DoorKind(locked: true)!.Script);
        Assert.Equal("Door strings", map.Editor.UndoDescription);
        var ini = Path.ChangeExtension(db.FilePath!, ".ini");
        Assert.False(File.Exists(ini) && File.ReadAllText(ini).Contains("open %1 %2")); // the map database, not the .ini

        // A walk through a door sends the new string: %1 the direction, %2 the door name.
        var gate = db.FindExit(h.Key(1001), MapDir.North)!;
        map.Editor.SetDoor(gate.Id, 1, "gate");
        var path = map.PathFinder.FindPath(h.Key(1001), h.Key(1002), map.PathOptions with { SendDoorCommands = true })!;
        Assert.Contains("open n gate", path.Commands); // the direction as the session's direction table spells it

        // A map without a locked door kind: the row is read only, and says why.
        map.Editor.RemoveExitKind(db.DoorKind(locked: true)!.Id);
        var again = Preferences(h);
        Assert.Contains("no locked door link kind", again.ReadOnlyReason(again.Item(MapPreferenceCatalog.LockedDoorStringId)!.Definition));
    }
}
