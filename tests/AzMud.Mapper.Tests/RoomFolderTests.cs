using AzMud.Core.Model;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;

namespace AzMud.Mapper.Tests;

/// <summary>cMUD 3 room folders (help, "New Mapper", KB 3042): the class folder of a room inside the map object.</summary>
public class RoomFolderTests
{
    private static (Profile Profile, RoomFolders Folders, List<string> Notified) Setup()
    {
        var profile = new Profile();
        var notified = new List<string>();
        var folders = new RoomFolders(profile, item => notified.Add(item is ClassFolder f ? $"{f.Name}:{(f.Enabled ? "on" : "off")}" : "all"));
        return (profile, folders, notified);
    }

    [Fact]
    public void Room_folders_are_the_classes_of_the_map_object_named_by_room_key()
    {
        var (profile, _, _) = Setup();
        var map = profile.Root.Add(new ClassFolder { Name = "AardMap Map", ObjectType = ClassObjectType.Map });
        var a = map.Add(new ClassFolder { Name = "12" });
        var b = map.Add(new ClassFolder { Name = "Shop" });
        b.SetExtension(RoomFolders.RoomExtension, "34");
        map.Add(new ClassFolder { Name = "notes" });
        profile.Root.Add(new ClassFolder { Name = "56" }); // not inside a map object
        Assert.Same(a, RoomFolders.Find(profile, 12));
        Assert.Same(b, RoomFolders.Find(profile, 34));
        Assert.Null(RoomFolders.Find(profile, 56));
        Assert.Equal([12, 34], RoomFolders.All(profile).Select(r => r.RoomId));
    }

    [Fact]
    public void Enter_disables_the_room_left_then_enables_the_room_entered()
    {
        var (profile, folders, notified) = Setup();
        var map = profile.Root.Add(new ClassFolder { Name = "Map", ObjectType = ClassObjectType.Map });
        var one = map.Add(new ClassFolder { Name = "1", Enabled = false });
        var two = map.Add(new ClassFolder { Name = "2", Enabled = false });
        Assert.True(folders.Enter(-1, 1));
        Assert.Equal(["1:on"], notified);
        Assert.True(folders.Enter(1, 2));
        Assert.Equal(["1:on", "1:off", "2:on"], notified);
        Assert.False(folders.Enter(2, 3)); // no folder
        Assert.False(two.Enabled);
        Assert.False(one.Enabled);
        notified.Clear();
        Assert.True(folders.Execute(2));
        Assert.Equal(["2:on"], notified);
        Assert.True(folders.Execute(2));
        Assert.Equal(["2:on", "2:off", "2:on"], notified);
    }

    [Fact]
    public void Reset_disables_every_other_room_folder()
    {
        var (profile, folders, notified) = Setup();
        var map = profile.Root.Add(new ClassFolder { Name = "Map", ObjectType = ClassObjectType.Map });
        var one = map.Add(new ClassFolder { Name = "1" });
        var two = map.Add(new ClassFolder { Name = "2" });
        folders.Reset(2);
        Assert.False(one.Enabled);
        Assert.True(two.Enabled);
        Assert.Equal(["1:off", "2:on"], notified);
    }

    [Fact]
    public void Legacy_scripts_become_room_folders()
    {
        var (profile, folders, _) = Setup();
        var db = MapDatabase.CreateNew();
        var zone = db.CreateZone("Town");
        var shop = db.CreateRoom(zone.Id, 0, 0, 0, "Shop");
        shop.Script = "All\u001Elist\u001DWalk\u001E#nodir";
        var plain = db.CreateRoom(zone.Id, 1, 0, 0, "Street");
        plain.Script = "All\u001E"; // an empty script: no folder
        var both = db.CreateRoom(zone.Id, 2, 0, 0, "Bank");
        both.Script = "balance";
        Assert.Equal(2, folders.ConvertLegacyScripts(db));
        var map = RoomFolders.MapObjects(profile).Single();
        Assert.Equal("Map Map", map.Name);
        var folder = RoomFolders.Find(profile, shop.Id)!;
        Assert.Equal("list", folder.OnEnableScript);
        Assert.Equal("Shop", folder.Comment);
        Assert.False(folder.Enabled);
        Assert.Equal("balance", RoomFolders.Find(profile, both.Id)!.OnEnableScript);
        Assert.Null(RoomFolders.Find(profile, plain.Id));
        // Converting again adds nothing.
        Assert.Equal(0, folders.ConvertLegacyScripts(db));
    }
}
