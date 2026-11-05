using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Mapper.Model;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>Edit › Room Types: the map's room types (<c>KindTbl</c>), their numbers, names and colours.</summary>
public sealed class RoomKindsTests
{
    [AvaloniaFact]
    public async Task Room_Types_adds_renames_renumbers_swaps_and_removes_types_as_one_undo_step()
    {
        await using var h = await LoopbackHarness.StartAsync();
        h.MapperView.EditMode = true;
        var map = h.Mapper.Map!;
        var db = map.Database;
        var a = map.Editor.AddRoomKind("alpha", 10);
        var b = map.Editor.AddRoomKind("beta", 11);
        map.Editor.SetRoomKind(h.Key(1001), 10);
        map.Editor.SetRoomKind(h.Key(1002), 11);

        h.Windows.EditRoomKinds = kinds =>
        {
            Assert.False(kinds.Rows[0].CanRenumber);
            var alpha = kinds.Rows.Single(r => r.Name == "alpha");
            var beta = kinds.Rows.Single(r => r.Name == "beta");
            Assert.Equal("1 room", alpha.RoomsText);
            (alpha.NumberText, beta.NumberText) = ("11", "10"); // a swap
            alpha.ColorText = "#804000";
            beta.Name = "gamma";
            kinds.AddCommand.Execute(null);
            Assert.Equal("12", kinds.Selected!.NumberText); // after the highest
            kinds.Selected.Name = "shop";
            kinds.Selected.NumberText = "64";
        };
        Assert.True(await h.MapperView.ShowRoomKindsAsync());
        Assert.Equal("alpha", db.RoomKinds.Get(11)!.Name);
        Assert.Equal("gamma", db.RoomKinds.Get(10)!.Name);
        Assert.Equal("#804000", db.RoomKinds.Get(11)!.Color.ToHex());
        Assert.Equal("shop", db.RoomKinds.Get(64)!.Name);
        Assert.Equal(11, db.GetRoom(h.Key(1001))!.KindId); // the rooms moved with their types
        Assert.Equal(10, db.GetRoom(h.Key(1002))!.KindId);
        Assert.Equal("Room types", map.Editor.UndoDescription);
        map.Editor.Undo();
        Assert.Equal("alpha", db.RoomKinds.Get(10)!.Name);
        Assert.Equal(10, db.GetRoom(h.Key(1001))!.KindId);
        Assert.Null(db.RoomKinds.Get(64));

        // Remove: its rooms become type 0.
        h.Windows.EditRoomKinds = kinds =>
        {
            kinds.Selected = kinds.Rows.Single(r => r.Name == "alpha");
            kinds.RemoveCommand.Execute(null);
        };
        Assert.True(await h.MapperView.ShowRoomKindsAsync());
        Assert.Null(db.RoomKinds.Get(10));
        Assert.Equal(0, db.GetRoom(h.Key(1001))!.KindId);

        // Invalid input: nothing is applied, the reason is shown.
        foreach (var (edit, error) in new (Action<RoomKindsViewModel>, string)[]
                 {
                     (k => k.Rows.Single(r => r.Name == "beta").NumberText = "0", "numbers start at 1"),
                     (k => k.Rows.Single(r => r.Name == "beta").Name = k.Rows[0].Name, "Two room types are called"),
                     (k => k.Rows.Single(r => r.Name == "beta").ColorText = "not a colour", "unknown colour"),
                 })
        {
            h.Windows.EditRoomKinds = edit;
            Assert.False(await h.MapperView.ShowRoomKindsAsync());
            Assert.Contains(error, h.Windows.RoomKindDialogs[^1].Error);
        }
        Assert.Equal("beta", db.RoomKinds.Get(11)!.Name);
        Assert.Same(b, db.RoomKinds.Get(11));
        _ = a;
    }

    [AvaloniaFact]
    public void The_Room_Types_window_shows_the_selected_type()
    {
        var db = MapDatabase.CreateNew();
        var map = new AzMud.Mapper.Services.MapService(db);
        map.Editor.AddRoomKind("shop", 64);
        var vm = new RoomKindsViewModel(map) { Selected = null };
        var window = new RoomKindsWindow { DataContext = vm };
        window.Show();
        vm.Selected = vm.Rows.Single(r => r.Name == "shop");
        Ui.Drain();
        Assert.Equal("shop", window.FindControl<TextBox>("NameBox")!.Text);
        Assert.Equal("64", window.FindControl<TextBox>("NumberBox")!.Text);
        Assert.True(window.FindControl<TextBox>("NumberBox")!.IsEnabled);
        window.Close();
    }
}
