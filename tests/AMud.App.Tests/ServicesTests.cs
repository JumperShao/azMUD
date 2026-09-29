using AMud.App.Services;
using AMud.App.Tests.Support;
using AMud.Core.Model;
using AMud.Import;
using AMud.Import.Cmud;
using ImportDirection = AMud.Import.Cmud.DirectionDefinition;

namespace AMud.App.Tests;

public class ImportMergeTests
{
    private static SettingsImportResult Imported(Action<Profile>? fill = null, Action<CmudProfileData>? data = null)
    {
        var p = new Profile { Name = "src", Host = "mud.example", Port = 4000, MapFile = "/maps/src.dbm", Character = "Bob" };
        var cls = p.Root.Add(new ClassFolder { Name = "Combat" });
        cls.Add(new Alias { Name = "k", Script = "kill @target" });
        p.Root.Add(new Trigger { Pattern = "^You are hungry", Script = "eat" });
        p.Options["cmud.sessionIni.x"] = "1";
        fill?.Invoke(p);
        var d = new CmudProfileData();
        d.Items[p.Root.Id] = new SettingExtras();
        d.Directions.Add(new ImportDirection { Character = "n", MapDirection = MapDirection.North, Commands = ["n", "north"] });
        d.Locations.Add(new LocationObject { Name = "me", RoomId = "12" });
        data?.Invoke(d);
        return new SettingsImportResult(SettingsFormat.ZScriptText, "src.txt", p, d, []);
    }

    [Fact]
    public void Merge_IntoEmptyProfile_MovesSettingsAndFillsBlanks()
    {
        var target = new Profile { Name = "target" };
        var added = CmudImportService.Merge(Imported(), target);
        Assert.Equal(3, added); // class, alias, trigger
        Assert.Equal(["Combat", ""], target.Root.Children.Select(c => c.Name));
        Assert.Equal("mud.example", target.Host);
        Assert.Equal(4000, target.Port);
        Assert.Equal("/maps/src.dbm", target.MapFile);
        Assert.Equal("Bob", target.Character);
        Assert.Equal("1", target.Options["cmud.sessionIni.x"]);
        var data = target.TryGetCmudData()!;
        Assert.True(data.Items.ContainsKey(target.Root.Id)); // primary window extras re-keyed to the target root
        Assert.Single(data.Directions);
        Assert.Single(data.Locations);
    }

    [Fact]
    public void Merge_KeepsExistingConnectionAndData()
    {
        var target = new Profile { Name = "t", Host = "keep.example", Port = 23, MapFile = "/keep.dbm", Character = "Al" };
        target.Options["cmud.sessionIni.x"] = "old";
        var existing = target.GetCmudData();
        existing.Directions.Add(new ImportDirection { Character = "u", MapDirection = MapDirection.Up, Commands = ["up"] });

        CmudImportService.Merge(Imported(), target);
        Assert.Equal("keep.example", target.Host);
        Assert.Equal(23, target.Port);
        Assert.Equal("/keep.dbm", target.MapFile);
        Assert.Equal("Al", target.Character);
        Assert.Equal("old", target.Options["cmud.sessionIni.x"]);
        Assert.Same(existing, target.TryGetCmudData());
        Assert.Equal(2, existing.Directions.Count); // appended
        Assert.Single(existing.Locations);
    }

    [Fact]
    public async Task ImportSettingsAsync_ReadsATextScript()
    {
        using var dir = new TempDir();
        var file = dir.File("script.txt");
        await File.WriteAllTextAsync(file, "#ALIAS gs {say hi}\n#TRIGGER {^You are hungry} {eat bread}\n#VAR target orc\n");
        var target = new Profile { Name = "t" };
        var summary = await new CmudImportService().ImportSettingsAsync(file, target);
        Assert.StartsWith("Imported 3 settings", summary);
        Assert.Contains(target.All<Alias>(), a => a.Name == "gs");
        Assert.Contains(target.All<Trigger>(), t => t.Script == "eat bread");
    }

    [Fact]
    public async Task ImportMapAsync_AttachesTheMap()
    {
        var target = new Profile { Name = "t" };
        var summary = await new CmudImportService().ImportMapAsync("some/map.dbm", target);
        Assert.Equal(Path.GetFullPath("some/map.dbm"), target.MapFile);
        Assert.Contains("map.dbm", summary);
    }
}

public class NativeProfileStoreTests
{
    [Fact]
    public void SaveLoad_RoundTripsSettingsAndOptions()
    {
        using var dir = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        var p = new Profile { Name = "Aardwolf", Host = "aardmud.org", Port = 23, MapFile = "/m/aard.dbm" };
        p.Root.Add(new Alias { Name = "k", Script = "kill %1" });
        p.Options["amud.mapper.view"] = "zone=3";
        store.Save(p);

        var loaded = Assert.Single(new NativeProfileStore(dir.Path).LoadAll());
        Assert.Equal("Aardwolf", loaded.Name);
        Assert.Equal("aardmud.org", loaded.Host);
        Assert.Equal("/m/aard.dbm", loaded.MapFile);
        Assert.Equal("kill %1", Assert.Single(loaded.All<Alias>()).Script);
        Assert.Equal("zone=3", loaded.Options["amud.mapper.view"]);
    }

    [Fact]
    public void Rename_MovesTheFile_AndDeleteRemovesIt()
    {
        using var dir = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        var p = new Profile { Name = "Old Name" };
        store.Save(p);
        Assert.Single(Directory.GetFiles(dir.Path, "*.amud.json"));
        p.Name = "New Name";
        store.Save(p);
        var file = Assert.Single(Directory.GetFiles(dir.Path, "*.amud.json"));
        Assert.Contains("New Name", Path.GetFileName(file));
        Assert.Equal("New Name", Assert.Single(new NativeProfileStore(dir.Path).LoadAll()).Name);

        store.Delete(p);
        Assert.Empty(Directory.GetFiles(dir.Path, "*.amud.json"));
    }

    [Fact]
    public void LoadAll_SortsByName_AndSkipsUnreadableFiles()
    {
        using var dir = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        store.Save(new Profile { Name = "zeta" });
        store.Save(new Profile { Name = "Alpha" });
        File.WriteAllText(Path.Combine(dir.Path, "broken.amud.json"), "{ not json");
        var all = new NativeProfileStore(dir.Path).LoadAll();
        Assert.Equal(["Alpha", "zeta"], all.Select(p => p.Name));
    }

    [Fact]
    public void LoadedProfile_RenamedAfterLoad_ReplacesItsFile()
    {
        using var dir = new TempDir();
        new NativeProfileStore(dir.Path).Save(new Profile { Name = "First" });
        var store = new NativeProfileStore(dir.Path);
        var p = Assert.Single(store.LoadAll());
        p.Name = "Second";
        store.Save(p);
        Assert.Equal(["Second"], new NativeProfileStore(dir.Path).LoadAll().Select(x => x.Name));
    }
}
