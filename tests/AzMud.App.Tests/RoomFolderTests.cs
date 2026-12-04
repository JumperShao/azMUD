using AzMud.App.Tests.Support;
using AzMud.Core.Model;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD 3 room scripts (help, "New Mapper", KB 3042): "Each Room with a script is given a Class folder stored within the
/// main Map Object ... When you enter a room, the corresponding Room folder is enabled, causing the OnEnable script to
/// run. Your previous Room Script will be copied into the OnEnable script for the new room folder. When you exit a room,
/// the Room folder is disabled and the optional OnDisable script is executed."
/// </summary>
public class RoomFolderTests
{
    private static string? Var(LoopbackHarness h, string name) => h.Profile.FindVariable(name)?.Value;

    [AvaloniaFact]
    public async Task Entering_and_leaving_a_room_enables_and_disables_its_folder()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var market = h.Key(1004);
        var map = h.Profile.Root.Add(new ClassFolder { Name = "loopback Map", ObjectType = ClassObjectType.Map });
        var folder = map.Add(new ClassFolder
        {
            Name = market.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Enabled = false,
            OnEnableScript = "#ADD entered 1",
            OnDisableScript = "#ADD left 1",
        });
        // A setting stored in the room folder is only active in the room.
        folder.Add(new Alias { Name = "buy", Script = "#VAR bought yes" });
        h.Client.NotifySettingsChanged(map);

        h.ViewModel.Input.Submit("east");
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "move east");
        await Ui.WaitUntil(() => Var(h, "entered") == "1", what: "OnEnable");
        Assert.True(folder.Enabled);
        Assert.Null(Var(h, "left"));
        Assert.True(h.Profile.FindAlias("buy") is not null);

        h.ViewModel.Input.Submit("west");
        await Ui.WaitUntil(() => h.CurrentVnum == 1001, what: "move back");
        await Ui.WaitUntil(() => Var(h, "left") == "1", what: "OnDisable");
        Assert.False(folder.Enabled);
        Assert.Null(h.Profile.FindAlias("buy"));

        // Execute Room Script: the folder is disabled and enabled again.
        Assert.True(h.Mapper.ExecuteRoomScript(market));
        await Ui.WaitUntil(() => Var(h, "entered") == "2", what: "Execute Room Script");
    }

    [AvaloniaFact]
    public async Task Disabling_the_map_object_does_not_stop_the_room_scripts()
    {
        // azMUD class semantics: a folder's effective state ignores its ancestors, so the room folder's OnEnable
        // still runs when the Map object is disabled (unlike cMUD 3.03, where the parent disabled the scripts).
        await using var h = await LoopbackHarness.StartAsync();
        var map = h.Profile.Root.Add(new ClassFolder { Name = "loopback Map", ObjectType = ClassObjectType.Map, Enabled = false });
        map.Add(new ClassFolder { Name = h.Key(1004).ToString(System.Globalization.CultureInfo.InvariantCulture), Enabled = false, OnEnableScript = "#ADD entered 1" });
        h.Client.NotifySettingsChanged(map);
        h.ViewModel.Input.Submit("east");
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "move east");
        await Ui.WaitUntil(() => Var(h, "entered") == "1", what: "OnEnable");
        Assert.False(map.Enabled);
    }

    [AvaloniaFact]
    public async Task Legacy_room_scripts_are_converted_to_room_folders()
    {
        // An older map keeps its room script in the map (ObjectTbl.Script, zMUD's "All" section): as cMUD 3 does, it is
        // copied into the OnEnable script of a new room folder when the map is opened.
        await using var h = await LoopbackHarness.StartAsync(configure: profile =>
        {
            var db = MapDatabase.Load(profile.MapFile!);
            db.RoomsByVnum(1004).Single().Script = "All\u001E#ADD legacy 1\u001DWalk\u001E#nodir";
            db.Save();
        });
        var market = h.Key(1004);
        var folder = RoomFolders.Find(h.Profile, market);
        Assert.NotNull(folder);
        Assert.Equal(ClassObjectType.Map, folder.Parent!.ObjectType);
        Assert.Equal("loopback Map", folder.Parent.Name);
        Assert.Equal("#ADD legacy 1", folder.OnEnableScript);
        Assert.False(folder.Enabled);
        Assert.Null(Var(h, "legacy"));

        h.ViewModel.Input.Submit("east");
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "move east");
        await Ui.WaitUntil(() => Var(h, "legacy") == "1", what: "the converted script");
        // The script runs once: from the folder, not also from the map's column.
        await Task.Delay(50);
        Ui.Drain();
        Assert.Equal("1", Var(h, "legacy"));
        Assert.Equal("All\u001E#ADD legacy 1\u001DWalk\u001E#nodir", h.Mapper.Map!.Database.GetRoom(market)!.Script);
    }
}
