using AzMud.Core.Model;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;

namespace AzMud.Mapper.Tests;

/// <summary>cMUD 3 zone scripts: a class folder per zone in the map object, enabled while the character is in the zone.</summary>
public sealed class ZoneFolderTests
{
    private readonly Profile _profile = new();
    private readonly List<string> _notified = [];
    private readonly MapDatabase _db = MapDatabase.CreateNew();

    private ZoneFolders Folders() => new(_profile, Notify, _db);

    private void Notify(SettingItem? item) => _notified.Add(item is ClassFolder f ? $"{f.Name}:{(f.Enabled ? "on" : "off")}" : "all");

    [Fact]
    public void Zone_folders_are_found_by_extension_or_zone_name_and_are_not_room_folders()
    {
        var town = _db.CreateZone("Town");
        var tower = _db.CreateZone("Tower");
        var numbered = _db.CreateZone("12");
        var map = _profile.Root.Add(new ClassFolder { Name = "Map", ObjectType = ClassObjectType.Map });
        var byExt = map.Add(new ClassFolder { Name = "Scripts for the town" });
        byExt.SetExtension(ZoneFolders.ZoneExtension, town.Id.ToString());
        var byName = map.Add(new ClassFolder { Name = "tower" });
        var room = map.Add(new ClassFolder { Name = "12" }); // a room folder, not zone "12"
        var numberedZone = map.Add(new ClassFolder { Name = "12" });
        numberedZone.SetExtension(ZoneFolders.ZoneExtension, numbered.Id.ToString());

        Assert.Same(byExt, ZoneFolders.Find(_profile, town.Id));
        Assert.Null(ZoneFolders.Find(_profile, tower.Id)); // the name fallback needs the map
        Assert.Same(byName, ZoneFolders.Find(_profile, tower.Id, _db));
        Assert.Same(numberedZone, ZoneFolders.Find(_profile, numbered.Id, _db));
        Assert.Equal([(byExt, town.Id), (byName, tower.Id), (numberedZone, numbered.Id)], ZoneFolders.All(_profile, _db));
        // Room folders ignore zone folders, even one whose name is a number.
        Assert.Equal([(room, 12)], RoomFolders.All(_profile));
    }

    [Fact]
    public void GetOrCreate_makes_the_map_object_and_a_disabled_zone_folder()
    {
        var town = _db.CreateZone("Town");
        var folder = ZoneFolders.GetOrCreate(_profile, _db, town);
        var map = RoomFolders.MapObjects(_profile).Single();
        Assert.Equal("Map Map", map.Name);
        Assert.Same(map, folder.Parent);
        Assert.Equal("Town", folder.Name);
        Assert.False(folder.Enabled);
        Assert.Equal(town.Id.ToString(), folder.GetExtension(ZoneFolders.ZoneExtension));
        Assert.Same(folder, ZoneFolders.GetOrCreate(_profile, _db, town));
        Assert.Same(folder, ZoneFolders.Find(_profile, town.Id));

        // The Room Properties "Room Script" is the room folder's OnEnable script.
        var shop = _db.CreateRoom(town.Id, 0, 0, 0, "Shop");
        var roomFolder = RoomFolders.GetOrCreate(_profile, _db, shop);
        Assert.Same(map, roomFolder.Parent);
        Assert.Equal((shop.Id.ToString(), "Shop", false), (roomFolder.Name, roomFolder.Comment, roomFolder.Enabled));
        Assert.Same(roomFolder, RoomFolders.GetOrCreate(_profile, _db, shop));
        Assert.Same(roomFolder, RoomFolders.Find(_profile, shop.Id));
        Assert.Same(folder, ZoneFolders.Find(_profile, town.Id));
    }

    [Fact]
    public void Changing_zone_disables_the_old_zone_folder_then_enables_the_new_one()
    {
        var town = _db.CreateZone("Town");
        var tower = _db.CreateZone("Tower");
        var road = _db.CreateZone("Road");
        var townFolder = ZoneFolders.GetOrCreate(_profile, _db, town);
        var towerFolder = ZoneFolders.GetOrCreate(_profile, _db, tower);
        var zones = Folders();

        Assert.True(zones.OnZoneChanged(-1, town.Id));
        Assert.Equal(["Town:on"], _notified);
        Assert.True(zones.OnZoneChanged(town.Id, town.Id)); // same zone: nothing runs
        Assert.Equal(["Town:on"], _notified);
        Assert.True(zones.OnZoneChanged(town.Id, tower.Id));
        Assert.Equal(["Town:on", "Town:off", "Tower:on"], _notified);
        Assert.False(zones.OnZoneChanged(tower.Id, road.Id)); // no folder
        Assert.False(townFolder.Enabled);
        Assert.False(towerFolder.Enabled);

        townFolder.Enabled = true;
        _notified.Clear();
        zones.Reset(tower.Id);
        Assert.Equal(["Town:off", "Tower:off"], _notified);
    }

    [Fact]
    public void A_move_into_another_zone_leaves_the_room_then_the_zone_then_enters_both()
    {
        var town = _db.CreateZone("Town");
        var tower = _db.CreateZone("Tower");
        var gate = _db.CreateRoom(town.Id, 0, 0, 0, "Gate");
        var stairs = _db.CreateRoom(tower.Id, 0, 0, 0, "Stairs");
        foreach (var f in new[] { ZoneFolders.GetOrCreate(_profile, _db, town), RoomFolders.GetOrCreate(_profile, _db, gate) })
            f.Enabled = true;
        RoomFolders.GetOrCreate(_profile, _db, stairs);
        ZoneFolders.GetOrCreate(_profile, _db, tower);
        var rooms = new RoomFolders(_profile, Notify);
        var zones = Folders();
        rooms.Leave(gate.Id);
        zones.OnZoneChanged(town.Id, tower.Id);
        Assert.True(rooms.Enter(gate.Id, stairs.Id));
        Assert.Equal([$"{gate.Id}:off", "Town:off", "Tower:on", $"{stairs.Id}:on"], _notified);
    }

    [Fact]
    public void Legacy_zone_scripts_become_zone_folders()
    {
        var plain = _db.CreateZone("Plains");
        plain.Script = "All\u001E\u001DExplore\u001E"; // 193 zones of AardMap.dbm: nothing to convert
        var mesolar = _db.CreateZone("Continent of Mesolar");
        mesolar.Script = "Explore|All=\"#T+ \"\"Insanitaria\"\"\"";
        var city = _db.CreateZone("City");
        city.Script = "All\u001E#echo welcome\u001DWalk\u001E#nodir";
        var zones = Folders();
        Assert.Equal(2, zones.ConvertLegacyScripts(_db));
        Assert.Equal(["all"], _notified);
        Assert.Equal("#T+ \"Insanitaria\"", ZoneFolders.Find(_profile, mesolar.Id)!.OnEnableScript);
        Assert.Equal("#echo welcome", ZoneFolders.Find(_profile, city.Id)!.OnEnableScript);
        Assert.False(ZoneFolders.Find(_profile, city.Id)!.Enabled);
        Assert.Null(ZoneFolders.Find(_profile, plain.Id));
        Assert.Equal(0, zones.ConvertLegacyScripts(_db));
    }

    [Fact]
    public void Legacy_script_record_form_and_bare_event_names()
    {
        Assert.Equal([("Explore", ""), ("All", "#T+ \"Insanitaria\"")], MapScripts.ParseLegacy("Explore|All=\"#T+ \"\"Insanitaria\"\"\""));
        Assert.Equal([("All", ""), ("Walk", "#nodir")], MapScripts.ParseLegacy("All|Walk=#nodir"));
        Assert.Equal("", MapScripts.EntryScript("All")); // AardMap.dbm rooms 16252 and 16253
        Assert.Equal("balance", MapScripts.EntryScript("balance"));
        Assert.Equal("say hi|wave", MapScripts.EntryScript("say hi|wave"));
        Assert.Equal("All=\"broken", MapScripts.EntryScript("All=\"broken")); // not a record: kept as a script
    }
}
