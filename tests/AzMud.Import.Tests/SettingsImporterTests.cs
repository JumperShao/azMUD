using AzMud.Core.Model;
using AzMud.Import.Cmud;
using AzMud.Import.Session;
using AzMud.Import.Tests.Support;
using Xunit.Abstractions;

namespace AzMud.Import.Tests;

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
        Assert.Contains("not a zMUD settings file azMUD can read", Assert.Throws<UnsupportedFormatException>(() => SettingsImporter.Import(mud)).Message);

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
        _out.WriteLine(SamplePackageTests.Summarize("testData/aardwolf/ (session folder)", r));
        foreach (var w in r.Warnings) _out.WriteLine("  " + w);
    }

    /// <summary>Builds a sessions.db with cMUD 3.x's schema (the columns of the user's 2021 file), without real data.</summary>
    private static string CmudSessionsDb3(string dir)
    {
        var path = Path.Combine(dir, "sessions.db");
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText =
                "CREATE TABLE version ([id] INTEGER PRIMARY KEY);" +
                "CREATE TABLE chardb ([RecNum] INTEGER PRIMARY KEY,[MUDRec] INTEGER DEFAULT '0',[Title] VARCHAR(81),[CharName] VARCHAR(81),[MUDType] VARCHAR(41),[hostid] INTEGER,[pid] INTEGER,[Host] VARCHAR(81),[Port] INTEGER DEFAULT '0',[Filename] VARCHAR(255),[UseIP] Boolean,[Addr] INTEGER DEFAULT '0',[Password] VARCHAR(81),[LastTime] TIMESTAMP,[DescFile] VARCHAR(81),[Packages] TEXT,[Secs] INTEGER DEFAULT '0',[cName] VARCHAR(81),[Notes] TEXT,[Days] INTEGER DEFAULT '0',[IconIndex] SMALLINT DEFAULT '0',[LockCap] BOOLEAN,[PromptPass] BOOLEAN,[UseProxy] BOOLEAN,[Level] INTEGER DEFAULT '0',[FolderIndex] INTEGER DEFAULT '0',[RecKind] INTEGER DEFAULT '0',[Layoutname] VARCHAR(255),[UseLayout] BOOLEAN,[Autolog] BOOLEAN,[Imagefile] VARCHAR(255),[layout] TEXT,[modules] TEXT,[hosts] TEXT,[ConnType] INTEGER DEFAULT '0',[Flags] INTEGER DEFAULT '0',[KeyFile] VARCHAR(255));" +
                "CREATE TABLE hosts ([id] INTEGER PRIMARY KEY,[host] VARCHAR(128),[port] INTEGER DEFAULT '0',[username] VARCHAR(80),[password] VARCHAR(80),[title] VARCHAR(128));" +
                "INSERT INTO hosts (id,host,port,title) VALUES (2,'other.example.org',3000,''),(5,'mud.example.org',4000,'Example');" +
                // cMUD 3.34 leaves Host/Port empty and points at the hosts table; Filename is the Windows package path.
                "INSERT INTO chardb (RecNum,Title,hostid,pid,Host,Port,Filename,cName,hosts,LastTime,Secs,PromptPass) VALUES " +
                "(1,'Example',5,2,'',0,'C:\\Users\\someone\\Documents\\My Games\\CMUD\\Example\\Example.pkg','Example','[{GUID}]\r\nHostID=-1'," +
                "'2021-04-29 02:54:04',288305,'Y');";
            cmd.ExecuteNonQuery();
        }
        return path;
    }

    [Fact]
    public void Cmud3_sessions_db_takes_the_host_from_the_hosts_table_and_finds_the_copied_session_folder()
    {
        var root = TempFiles.NewDirectory();
        var db = CmudSessionsDb3(root);
        Directory.CreateDirectory(Path.Combine(root, "Example"));
        var s = Assert.Single(CmudSessionsDb.Read(db)); // the hosts table is the host list, not more sessions
        Assert.Equal(("Example", "mud.example.org", 4000), (s.Name, s.Host, s.Port));
        Assert.EndsWith("Example.pkg", s.PackagePath);
        // The recorded C:\ folder does not exist here; the folder of that name next to sessions.db does.
        Assert.Equal(Path.Combine(root, "Example"), s.Folder);
        // cMUD's Last Connected (LastTime, local time) and Total Time (Secs: 80:05:05).
        Assert.Equal(new DateTime(2021, 4, 29, 2, 54, 4), s.LastConnected);
        Assert.Equal(DateTimeKind.Local, s.LastConnected!.Value.Kind);
        Assert.Equal(288305, s.TotalSeconds);
        Assert.True(s.PromptPassword); // Edit Session's "Prompt for password" (the 2021 file has N)

        // A session folder next to it gets its host from there.
        using (var sp = new SyntheticPackage(Path.Combine(root, "Example", "Example.pkg")))
            sp.Row(0, 0, SyntheticPackage.NoParent, "Example", owner: SyntheticPackage.NoParent);
        var r = SettingsImporter.Import(Path.Combine(root, "Example"));
        Assert.Equal(("mud.example.org", 4000), (r.Profile.Host, r.Profile.Port));
    }

    /// <summary>The user's 2021 cMUD data folder: the session folder import finds the map, its .ini and the host.</summary>
    [SamplesFact("new-cmud/CMUD/Aardwolf")]
    public void Imports_the_2021_aardwolf_session_folder_with_its_host_from_sessions_db()
    {
        var r = SettingsImporter.Import(Samples.Aardwolf2021Dir!);
        var p = r.Profile;
        Assert.EndsWith("Aardwolf.pkg", p.Options["cmud.package"]);
        Assert.EndsWith("Aardwolf.dbm", p.MapFile);
        Assert.Equal("0", p.Options["cmud.sessionIni.Options.MaxSteps"]);
        Assert.Equal("<name>\\n#<id>", p.Options["cmud.sessionIni.Options.RoomHint"]);
        Assert.Equal(("aardmud.org", 4000), (p.Host, p.Port));
        Assert.DoesNotContain(r.Warnings, w => w.Severity >= ImportWarningSeverity.Warning && w.Code == ImportWarningCodes.MissingConnection);

        var sessions = CmudSessionsDb.Read(Path.Combine(Samples.CmudFolder!, "sessions.db"));
        var aard = Assert.Single(sessions);
        Assert.Equal(("Aardwolf", "aardmud.org", 4000), (aard.Name, aard.Host, aard.Port));
        Assert.Equal(Samples.Aardwolf2021Dir, aard.Folder);
        Assert.Equal(new DateTime(2021, 4, 29, 2, 54, 4), aard.LastConnected); // the file's LastTime and Secs
        Assert.Equal(288305, aard.TotalSeconds);
    }
}
