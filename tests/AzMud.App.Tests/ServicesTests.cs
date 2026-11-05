using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Import;
using AzMud.Import.Cmud;

namespace AzMud.App.Tests;

public class ImportMergeTests
{
    private static SettingsImportResult Imported(Action<Profile>? fill = null, Action<CmudProfileData>? data = null)
    {
        var p = new Profile { Name = "src", Host = "mud.example", Port = 4000, MapFile = "/maps/src.dbm", Character = "Bob" };
        var cls = p.Root.Add(new ClassFolder { Name = "Combat" });
        cls.Add(new Alias { Name = "k", Script = "kill @target" });
        p.Root.Add(new Trigger { Pattern = "^You are hungry", Script = "eat" });
        p.Root.ObjectType = ClassObjectType.Window;
        p.Root.Guid = "{G}";
        p.Options["cmud.sessionIni.x"] = "1";
        fill?.Invoke(p);
        var d = new CmudProfileData();
        d.Items[p.Root.Id] = new SettingExtras();
        d.Unsupported.Add(new PreservedSetting { Kind = (CmudKind)42 });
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
        Assert.Single(data.Unsupported);
        Assert.Equal((ClassObjectType.Window, "{G}"), (target.Root.ObjectType, target.Root.Guid)); // the primary window
    }

    [Fact]
    public void Merge_KeepsExistingConnectionAndData()
    {
        var target = new Profile { Name = "t", Host = "keep.example", Port = 23, MapFile = "/keep.dbm", Character = "Al" };
        target.Options["cmud.sessionIni.x"] = "old";
        var existing = target.GetCmudData();
        existing.Unsupported.Add(new PreservedSetting { Kind = (CmudKind)43 });
        var up = target.Root.Add(new DirectionSetting { Character = "u", MapDirection = Direction.Up });
        up.Commands.Add("up");

        CmudImportService.Merge(Imported(), target);
        Assert.Equal("keep.example", target.Host);
        Assert.Equal(23, target.Port);
        Assert.Equal("/keep.dbm", target.MapFile);
        Assert.Equal("Al", target.Character);
        Assert.Equal("old", target.Options["cmud.sessionIni.x"]);
        Assert.Same(existing, target.TryGetCmudData());
        Assert.Equal(2, existing.Unsupported.Count); // appended
        Assert.Same(target.Root, up.Parent);
    }

    [Fact]
    public async Task ImportSettingsAsync_ReadsATextScript()
    {
        using var dir = new TempDir();
        var file = dir.File("script.txt");
        await File.WriteAllTextAsync(file, "#ALIAS gs {say hi}\n#TRIGGER {^You are hungry} {eat bread}\n#VAR target orc\n", TestContext.Current.CancellationToken);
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
        var summary = await new CmudImportService().ImportMapAsync("some/map.dbm", target, inPlace: true);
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
        p.Options["azmud.mapper.view"] = "zone=3";
        store.Save(p);

        var loaded = Assert.Single(new NativeProfileStore(dir.Path).LoadAll());
        Assert.Equal("Aardwolf", loaded.Name);
        Assert.Equal("aardmud.org", loaded.Host);
        Assert.Equal("/m/aard.dbm", loaded.MapFile);
        Assert.Equal("kill %1", Assert.Single(loaded.All<Alias>()).Script);
        Assert.Equal("zone=3", loaded.Options["azmud.mapper.view"]);
    }

    [Fact]
    public void Rename_MovesTheFile_AndDeleteRemovesIt()
    {
        using var dir = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        var p = new Profile { Name = "Old Name" };
        store.Save(p);
        Assert.Single(Directory.GetFiles(dir.Path, "*.azmud.json", SearchOption.AllDirectories));
        p.Name = "New Name";
        store.Save(p);
        var file = Assert.Single(Directory.GetFiles(dir.Path, "*.azmud.json", SearchOption.AllDirectories));
        Assert.Equal("New Name", Path.GetFileName(Path.GetDirectoryName(file)));
        Assert.Equal("New Name", Assert.Single(new NativeProfileStore(dir.Path).LoadAll()).Name);

        store.Delete(p);
        Assert.Empty(Directory.GetFiles(dir.Path, "*.azmud.json", SearchOption.AllDirectories));
    }

    [Fact]
    public void LoadAll_SortsByName_AndSkipsUnreadableFiles()
    {
        using var dir = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        store.Save(new Profile { Name = "zeta" });
        store.Save(new Profile { Name = "Alpha" });
        Directory.CreateDirectory(Path.Combine(dir.Path, "broken"));
        File.WriteAllText(Path.Combine(dir.Path, "broken", "session.azmud.json"), "{ not json");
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
