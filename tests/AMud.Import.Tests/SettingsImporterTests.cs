using AMud.Core.Model;
using AMud.Import.Cmud;
using AMud.Import.Session;
using AMud.Import.Tests.Support;
using Xunit.Abstractions;

namespace AMud.Import.Tests;

public sealed class SettingsImporterTests
{
    private readonly ITestOutputHelper _out;

    public SettingsImporterTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void Detects_formats_by_content_and_extension()
    {
        var pkg = SyntheticPackage.BuildEverything();
        Assert.Equal(SettingsFormat.CmudPackage, SettingsImporter.DetectFormat(pkg));

        var xml = TempFiles.NewPath(".txt"); // content wins over extension
        File.WriteAllText(xml, XmlTests.DocExample);
        Assert.Equal(SettingsFormat.CmudXml, SettingsImporter.DetectFormat(xml));

        var text = TempFiles.NewPath(".zsc");
        File.WriteAllText(text, "// my aliases\n#ALIAS k {kill %1}\n");
        Assert.Equal(SettingsFormat.ZScriptText, SettingsImporter.DetectFormat(text));
        Assert.Equal("kill %1", SettingsImporter.Import(text).Profile.All<Alias>().Single().Script);

        var json = TempFiles.NewPath(".json");
        File.WriteAllText(json, Native.NativeProfileSerializer.Serialize(new Profile { Name = "J" }));
        Assert.Equal(SettingsFormat.NativeJson, SettingsImporter.DetectFormat(json));

        var ini = Path.Combine(TempFiles.NewDirectory(), "Map.ini");
        File.WriteAllText(ini, "[Options]\r\nDoubleSpeed=1\r\n");
        var ir = SettingsImporter.Import(ini);
        Assert.Equal("1", ir.Profile.Options[CmudSessionImporter.SessionIniPrefix + "Options.DoubleSpeed"]);

        var mud = TempFiles.NewPath(".mud");
        File.WriteAllBytes(mud, [1, 0, 2, 0, 3]);
        Assert.Contains("zMUD binary", Assert.Throws<UnsupportedFormatException>(() => SettingsImporter.Import(mud)).Message);

        var junk = TempFiles.NewPath(".dat");
        File.WriteAllText(junk, "just some words");
        Assert.Throws<UnsupportedFormatException>(() => SettingsImporter.Import(junk));
    }

    [Fact]
    public void Imports_a_synthetic_session_folder()
    {
        var dir = Path.Combine(TempFiles.NewDirectory(), "mymud");
        Directory.CreateDirectory(dir);
        SyntheticPackage.BuildEverything(Path.Combine(dir, "mymud.pkg"));
        File.WriteAllBytes(Path.Combine(dir, "mymud_bak.pkg"), System.Text.Encoding.ASCII.GetBytes("** This file contains an SQLite 2.1 database **\0"));
        File.WriteAllText(Path.Combine(dir, "Everything.dbm"), "map");
        File.WriteAllText(Path.Combine(dir, "mymud.ini"), "[Options]\r\nLookCommand=look\r\n[Startup]\r\nStartRoom=0\r\n");
        File.WriteAllText(Path.Combine(dir, "Everything.ini"), "[Colors]\r\nMapHue=142\r\n");
        File.WriteAllText(Path.Combine(dir, "mymud.txt"), "A MUD.");

        Assert.Equal(SettingsFormat.CmudSessionFolder, SettingsImporter.DetectFormat(dir));
        var r = SettingsImporter.Import(dir);
        var p = r.Profile;
        Assert.Equal("Everything", p.Name);
        Assert.Equal(("mud.example.org", 4000), (p.Host, p.Port));
        Assert.Equal(Path.Combine(Path.GetFullPath(dir), "Everything.dbm"), p.MapFile);
        Assert.Equal("look", p.Options["cmud.sessionIni.Options.LookCommand"]);
        Assert.Equal("142", p.Options["cmud.mapIni.Colors.MapHue"]);
        Assert.Equal("A MUD.", p.Options["cmud.description"]);
        Assert.Same(r.Data, p.GetCmudData());
    }

    [Fact]
    public void Session_host_can_come_from_sessions_db()
    {
        var root = TempFiles.NewDirectory();
        var dir = Path.Combine(root, "zmud");
        Directory.CreateDirectory(dir);
        using (var sp = new SyntheticPackage(Path.Combine(dir, "zmud.pkg")))
            sp.Row(0, 0, SyntheticPackage.NoParent, "zmud", owner: SyntheticPackage.NoParent);
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(root, "sessions.db")};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TABLE mud (Title TEXT, Host TEXT, Port INTEGER, FileName TEXT, CharName TEXT, Password TEXT); " +
                              "INSERT INTO mud VALUES ('zMUD test','zuggsoft.com',23,'zmud.pkg','Zugg','s3cret')";
            cmd.ExecuteNonQuery();
        }
        var r = SettingsImporter.Import(dir);
        Assert.Equal("zuggsoft.com", r.Profile.Host);
        Assert.Equal("Zugg", r.Profile.Character);
        Assert.Equal("s3cret", r.Profile.Password); // imported, but not saved by the native store unless opted in
        Assert.DoesNotContain("s3cret", Native.NativeProfileSerializer.Serialize(r.Profile));
        Assert.DoesNotContain(r.Warnings, w => w.Severity >= ImportWarningSeverity.Warning && w.Code == ImportWarningCodes.MissingConnection);
    }

    [Fact]
    public void Folder_with_only_legacy_packages_is_rejected_clearly()
    {
        var dir = TempFiles.NewDirectory();
        File.WriteAllBytes(Path.Combine(dir, "old.pkg"), System.Text.Encoding.ASCII.GetBytes("** This file contains an SQLite 2.1 database **\0"));
        Assert.Throws<UnsupportedLegacyPackageException>(() => CmudSessionImporter.ImportFolder(dir));
    }

    [SamplesFact("aardwolf")]
    public void Imports_the_real_aardwolf_session_folder()
    {
        var r = SettingsImporter.Import(Samples.AardwolfDir!);
        var p = r.Profile;
        Assert.Equal(SettingsFormat.CmudSessionFolder, r.Format);
        Assert.Equal("Aardwolf", p.Name);
        Assert.EndsWith("AardMap.dbm", p.MapFile);
        Assert.True(File.Exists(p.MapFile));
        Assert.Equal("forestseer", p.Character);
        Assert.Equal("1", p.Options["cmud.sessionIni.Options.DoubleSpeed"]);
        Assert.Equal("142", p.Options["cmud.mapIni.Colors.MapHue"]);
        Assert.StartsWith("Aardwolf", p.Options["cmud.description"]);
        Assert.EndsWith("aardwolf.pkg", p.Options["cmud.package"]);
        Assert.Equal(3, p.All<Trigger>().Count());
        Assert.Single(r.Locations);
        // cMUD keeps host/port in its global session list, which is not part of the folder.
        Assert.Contains(r.Warnings, w => w.Code == ImportWarningCodes.MissingConnection);
        _out.WriteLine(SamplePackageTests.Summarize("references/aardwolf/ (session folder)", r));
        foreach (var w in r.Warnings) _out.WriteLine("  " + w);
    }
}
