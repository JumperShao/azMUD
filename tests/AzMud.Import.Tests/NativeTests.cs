using System.Text.Json.Nodes;
using AzMud.Core.Model;
using AzMud.Import.Cmud;
using AzMud.Import.Native;
using AzMud.Import.Package;
using AzMud.Import.Tests.Support;

namespace AzMud.Import.Tests;

public sealed class NativeTests
{
    private static Profile CodedProfile()
    {
        var p = PackageWriterTests.BuildProfile();
        p.Encoding = "iso-8859-1";
        p.Syntax.CommandChar = '/';
        p.Syntax.SpeedwalkEnabled = false;
        p.Options["ui.theme"] = "dark";
        p.Options["window.layout"] = "{\"a\":1}";
        var t = p.All<Trigger>().First();
        t.SetExtension("xml:@custom", "yes");
        t.Flags |= TriggerFlags.Verbatim;
        return p;
    }

    [Fact]
    public void Code_built_profile_round_trips()
    {
        var p = CodedProfile();
        var json = NativeProfileSerializer.Serialize(p);
        var back = NativeProfileSerializer.Deserialize(json);
        Assert.Empty(ProfileComparer.Diff(p, back));
        // Ids are stable so external references (directions -> classes) survive.
        Assert.Equal(p.All<ClassFolder>().Select(c => c.Id), back.All<ClassFolder>().Select(c => c.Id));
        // Serialization is deterministic.
        Assert.Equal(json, NativeProfileSerializer.Serialize(back));
    }

    [Fact]
    public void Imported_package_round_trips_with_rows()
    {
        var a = CmudPackageReader.Read(SyntheticPackage.BuildEverything()).Profile;
        var back = NativeProfileSerializer.Deserialize(NativeProfileSerializer.Serialize(a));
        Assert.Empty(ProfileComparer.Diff(a, back, compareRows: true, compareIds: true));

        var src = TempFiles.NewPath(".pkg");
        SyntheticPackage.BuildEverything(src);
        var dst = TempFiles.NewPath(".pkg");
        CmudPackageWriter.Write(back, dst);
        PackageWriterTests.AssertSameRows(src, dst);
    }

    [Fact]
    public void Json_is_readable_and_diffable()
    {
        var p = new Profile { Name = "Readable", Host = "h", Port = 4000 };
        p.Root.Add(new Alias { Name = "multi", Script = "line1\nline2 <b> & 'q'" });
        p.Root.Add(new Variable { Name = "v", Value = "x" });
        var json = NativeProfileSerializer.Serialize(p);
        Assert.Contains("\"format\": \"azmud-profile\"", json);
        Assert.Contains("\"formatVersion\": 2", json);
        Assert.Contains("\"type\": \"alias\"", json);
        Assert.Contains("\"line2 <b> & 'q'\"", json); // lines as array, no \u escapes
        Assert.DoesNotContain("\"enabled\"", json); // defaults omitted
        var doc = JsonNode.Parse(json)!;
        Assert.Equal(2, doc["root"]!["children"]![0]!["script"]!.AsArray().Count);
    }

    [Fact]
    public void Hand_edited_json_with_comments_and_any_property_order_loads()
    {
        const string json = """
            {
              // hand edited
              "name": "Hand",
              "formatVersion": 1,
              "format": "azmud-profile",
              "root": { "children": [
                { "name": "a", "script": "x", "type": "alias" },
                { "type": "trigger", "pattern": "p", "flags": "OnLine, OnPrompt", "script": ["a", "b"], },
              ] },
            }
            """;
        var p = NativeProfileSerializer.Deserialize(json);
        Assert.Equal("x", p.All<Alias>().Single().Script);
        var t = p.All<Trigger>().Single();
        Assert.Equal(TriggerFlags.OnLine | TriggerFlags.OnPrompt, t.Flags);
        Assert.Equal("a\nb", t.Script);
    }

    [Fact]
    public void Versioning()
    {
        var newer = """{ "format": "azmud-profile", "formatVersion": 99, "name": "x", "root": {} }""";
        Assert.Contains("newer", Assert.Throws<SettingsImportException>(() => NativeProfileSerializer.Deserialize(newer)).Message);
        var old = """{ "format": "azmud-profile", "name": "legacy", "root": {} }""";
        Assert.Equal("legacy", NativeProfileSerializer.Deserialize(old).Name);
        Assert.Throws<SettingsImportException>(() => NativeProfileSerializer.Deserialize("""{ "name": "x" }"""));
    }

    [Fact]
    public void Store_saves_atomically_and_lists_loads_deletes()
    {
        var dir = TempFiles.NewDirectory();
        var store = new ProfileStore(dir);
        var p = CodedProfile();
        p.Name = "My: MUD/Profile";
        var path = store.Save(p);
        Assert.Equal(Path.Combine(store.Directory, "My_ MUD_Profile.azmud.json"), path);
        Assert.Equal(new[] { "My_ MUD_Profile" }, store.List());
        Assert.Empty(Directory.GetFiles(dir, "*.tmp", SearchOption.AllDirectories));
        Assert.Empty(ProfileComparer.Diff(p, store.Load("My: MUD/Profile")));

        p.Root.Add(new Alias { Name = "later", Script = "y" });
        store.Save(p);
        Assert.Single(store.Load(path).All<Alias>(), a => a.Name == "later");
        Assert.Equal(new[] { "My_ MUD_Profile" }, store.List());
        Assert.DoesNotContain(Directory.GetFiles(dir), f => !f.EndsWith(ProfileStore.Extension));

        Assert.True(store.Delete("My: MUD/Profile"));
        Assert.False(store.Exists("My: MUD/Profile"));
        Assert.Throws<FileNotFoundException>(() => store.Load("nope"));
    }

    [Fact]
    public void Store_file_is_importable_by_the_entry_point()
    {
        var store = new ProfileStore(TempFiles.NewDirectory());
        var path = store.Save(CodedProfile(), "coded");
        var r = SettingsImporter.Import(path);
        Assert.Equal(SettingsFormat.NativeJson, r.Format);
        Assert.Equal("Coded", r.Profile.Name);
        Assert.Equal(2, r.Directions.Count);
    }
}
