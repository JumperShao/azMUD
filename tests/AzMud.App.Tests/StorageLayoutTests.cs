using AzMud.App.Mapping;
using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.Core.Model;
using AzMud.Import.Native;
using AzMud.Import.Package;

namespace AzMud.App.Tests;

/// <summary>Where azMUD keeps its data (<see cref="AppPaths"/>, the session folders of <see cref="NativeProfileStore"/>).</summary>
public class StorageLayoutTests
{
    [Fact]
    public void Home_IsTheTestFolder_NeverTheRealOne()
    {
        Assert.Equal(TestHome.Path, AppPaths.Home);
        Assert.True(AppPaths.IsHomeOverridden);
        Assert.Equal(Path.Combine(TestHome.Path, "azMUD.json"), AppPaths.PreferencesFile);
        Assert.Equal(Path.Combine(TestHome.Path, "sessions"), AppPaths.SessionsDirectory);
        Assert.Equal(Path.Combine(TestHome.Path, "packages"), AppPaths.PackagesDirectory);
        Assert.Equal(Path.Combine(TestHome.Path, "crash"), AppPaths.CrashDirectory);
        Assert.Equal(Path.Combine(TestHome.Path, "sessions", "Aard wolf"), AppPaths.SessionDirectory("Aard wolf"));
    }

    [Fact]
    public void ResolveHome_UsesTheOverride_ElseDotAzMudInTheHomeFolder()
    {
        var home = Path.Combine(Path.GetTempPath(), "some-user");
        Assert.Equal(Path.Combine(home, ".azMUD"), AppPaths.ResolveHome(null, home));
        Assert.Equal(Path.Combine(home, ".azMUD"), AppPaths.ResolveHome("  ", home));
        var portable = Path.Combine(Path.GetTempPath(), "portable-azmud");
        Assert.Equal(portable, AppPaths.ResolveHome(portable, home));
        Assert.Equal(Path.Combine(home, "azmud-data"), AppPaths.ResolveHome("~/azmud-data", home));
    }

    [Fact]
    public void Linux_follows_the_XDG_directories_unless_dot_azMUD_already_exists()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the XDG folders are Linux's (and Windows paths use \\)");
        var home = "/home/someone";
        var none = new Dictionary<string, string?>();
        var xdg = AppPaths.Xdg(none.GetValueOrDefault, home, _ => false);
        Assert.Equal("/home/someone/.local/share/azmud", xdg.Data);
        Assert.Equal("/home/someone/.config/azmud", xdg.Config);
        Assert.Equal("/home/someone/.local/state/azmud", xdg.State);

        var env = new Dictionary<string, string?>
        {
            ["XDG_DATA_HOME"] = "/data", ["XDG_CONFIG_HOME"] = "/cfg", ["XDG_STATE_HOME"] = "relative/ignored",
        };
        var custom = AppPaths.Xdg(env.GetValueOrDefault, home, _ => false);
        Assert.Equal("/data/azmud", custom.Data);
        Assert.Equal("/cfg/azmud", custom.Config);
        Assert.Equal("/home/someone/.local/state/azmud", custom.State); // a relative value is ignored (the spec)

        // An existing ~/.azMUD (an earlier build's) keeps everything in it.
        var legacy = AppPaths.Xdg(env.GetValueOrDefault, home, d => d == "/home/someone/.azMUD");
        Assert.Equal(AppPaths.XdgLayout.Single("/home/someone/.azMUD"), legacy);
    }

    [Fact]
    public void CrashReporter_WritesToTheCrashFolder()
    {
        using var reporter = new CrashReporter(AppPaths.CrashDirectory);
        Assert.Equal(Path.Combine(AppPaths.Home, "crash"), reporter.Directory);
        Assert.StartsWith(AppPaths.CrashDirectory, reporter.MarkerPath, StringComparison.Ordinal);
    }

    [Fact]
    public void EnsureHome_CreatesTheTopLevelFolders()
    {
        using var dir = new TempDir();
        var home = Path.Combine(dir.Path, ".azMUD");
        AppPaths.EnsureHome(home);
        Assert.All(new[] { "sessions", "packages", "crash" }, d => Assert.True(Directory.Exists(Path.Combine(home, d))));
        var session = new SessionPaths(Path.Combine(home, "sessions", "x")).Ensure();
        Assert.All(new[] { session.Scripts, session.Logs, session.Sounds, session.Data }, d => Assert.True(Directory.Exists(d)));
        Assert.Equal(Path.Combine(session.Directory, "layout.json"), session.LayoutFile);
        Assert.Equal(Path.Combine(session.Directory, "history.txt"), session.HistoryFile);
        Assert.Equal(Path.Combine(session.Directory, "map.dbm"), session.DefaultMapFile);
    }

    [Theory]
    [InlineData("Aardwolf", "Aardwolf")]
    [InlineData("a/b:c*d?", "a_b_c_d_")]
    [InlineData("", "session")]
    [InlineData("CON", "CON_")]
    [InlineData("trailing. ", "trailing")]
    public void SafeName_IsFileSystemSafe(string name, string expected) => Assert.Equal(expected, AppPaths.SafeName(name));

    [Fact]
    public void Save_WritesTheProfileIntoItsSessionFolder()
    {
        using var dir = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        store.Save(new Profile { Name = "Aardwolf", Host = "aardmud.org", Port = 23 });
        var file = Path.Combine(dir.Path, "Aardwolf", "session.azmud.json");
        Assert.True(File.Exists(file));
        Assert.Equal("aardmud.org", Assert.Single(new NativeProfileStore(dir.Path).LoadAll()).Host);
        Assert.Empty(Directory.GetFiles(dir.Path)); // nothing loose at the top
    }

    [Fact]
    public void Rename_MovesTheSessionFolder_WithItsFiles_AndRebasesTheMap()
    {
        using var dir = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        var p = new Profile { Name = "Old Name" };
        store.Save(p);
        var old = Path.Combine(dir.Path, "Old Name");
        LoopbackMud.CreateMap(Path.Combine(old, "map.dbm"));
        Directory.CreateDirectory(Path.Combine(old, "data"));
        File.WriteAllText(Path.Combine(old, "data", "notes.txt"), "hi");
        p.MapFile = Path.Combine(old, "map.dbm");
        store.Save(p);

        p.Name = "New Name";
        store.Save(p);
        var moved = Path.Combine(dir.Path, "New Name");
        Assert.False(Directory.Exists(old));
        Assert.True(File.Exists(Path.Combine(moved, "data", "notes.txt")));
        Assert.Equal(Path.Combine(moved, "map.dbm"), p.MapFile);
        Assert.Equal(Path.Combine(moved, "map.dbm"), Assert.Single(new NativeProfileStore(dir.Path).LoadAll()).MapFile);
        Assert.Equal(moved, SessionFolders.For(p));
    }

    [Fact]
    public void Rename_OnlyInCase_Works()
    {
        using var dir = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        var p = new Profile { Name = "aardwolf" };
        store.Save(p);
        p.Name = "Aardwolf";
        store.Save(p);
        Assert.Equal(["Aardwolf"], Directory.GetDirectories(dir.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void Names_ThatMapToTheSameFolder_GetNumberedFolders()
    {
        using var dir = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        store.Save(new Profile { Name = "a/b" });
        store.Save(new Profile { Name = "a_b" });
        Assert.Equal(["a_b", "a_b (2)"], Directory.GetDirectories(dir.Path).Select(Path.GetFileName).Order());
        Assert.Equal(["a/b", "a_b"], new NativeProfileStore(dir.Path).LoadAll().Select(p => p.Name).Order(StringComparer.Ordinal));

        // Renaming onto a taken name also gets a numbered folder.
        var c = new Profile { Name = "c" };
        store.Save(c);
        c.Name = "a_b";
        store.Save(c);
        Assert.Contains("a_b (3)", Directory.GetDirectories(dir.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void Rename_WhileTheSessionIsOpen_MovesTheFolderAfterItCloses()
    {
        using var dir = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        var p = new Profile { Name = "Busy" };
        store.Save(p);
        var folder = Path.Combine(dir.Path, "Busy");
        var use = SessionFolders.Use(folder);
        p.Name = "Renamed";
        store.Save(p);
        Assert.True(File.Exists(Path.Combine(folder, "session.azmud.json"))); // saved where it is
        Assert.Equal("Renamed", Assert.Single(new NativeProfileStore(dir.Path).LoadAll()).Name);

        use.Dispose();
        store.Save(p);
        Assert.False(Directory.Exists(folder));
        Assert.True(File.Exists(Path.Combine(dir.Path, "Renamed", "session.azmud.json")));
    }

    [Fact]
    public void Delete_RemovesTheProfile_ButKeepsMapsAndLogs()
    {
        using var dir = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        var keep = new Profile { Name = "Keep" };
        var empty = new Profile { Name = "Empty" };
        store.Save(keep);
        store.Save(empty);
        File.WriteAllText(Path.Combine(dir.Path, "Keep", "map.dbm"), "x");
        Directory.CreateDirectory(Path.Combine(dir.Path, "Empty", "logs"));
        store.Delete(keep);
        store.Delete(empty);
        Assert.False(File.Exists(Path.Combine(dir.Path, "Keep", "session.azmud.json")));
        Assert.True(File.Exists(Path.Combine(dir.Path, "Keep", "map.dbm")));
        Assert.False(Directory.Exists(Path.Combine(dir.Path, "Empty")));
        Assert.Empty(new NativeProfileStore(dir.Path).LoadAll());
    }

    [Fact]
    public void PathsInsideTheSessionFolder_AreSavedRelative_SoTheFolderCanBeMoved()
    {
        using var dir = new TempDir();
        using var elsewhere = new TempDir();
        var store = new NativeProfileStore(dir.Path);
        var p = new Profile { Name = "Portable" };
        store.Save(p);
        var folder = Path.Combine(dir.Path, "Portable");
        var shared = elsewhere.File("shared.dbm");
        p.MapFile = Path.Combine(folder, "map.dbm");
        PackageLoader.SetPaths(p, [Path.Combine(folder, "data", "combat.pkg"), shared, "library-package"]);
        store.Save(p);

        var json = File.ReadAllText(Path.Combine(folder, "session.azmud.json"));
        Assert.Contains("\"map.dbm\"", json);
        Assert.Contains("data/combat.pkg", json);
        Assert.Contains(shared.Replace("\\", "\\\\"), json); // outside the folder: absolute
        Assert.Equal(Path.Combine(folder, "map.dbm"), p.MapFile); // in memory: still absolute

        // Copy the whole session folder somewhere else: its paths follow.
        using var copyRoot = new TempDir();
        var copy = Path.Combine(copyRoot.Path, "Portable");
        Directory.CreateDirectory(copy);
        File.Copy(Path.Combine(folder, "session.azmud.json"), Path.Combine(copy, "session.azmud.json"));
        var loaded = Assert.Single(new NativeProfileStore(copyRoot.Path).LoadAll());
        Assert.Equal(Path.Combine(copy, "map.dbm"), loaded.MapFile);
        Assert.Equal([Path.Combine(copy, "data", "combat.pkg"), shared, "library-package"], PackageLoader.GetPaths(loaded));
    }

    [Fact]
    public void Credentials_NeverLandInAnyFile()
    {
        using var dir = new TempDir();
        var credentials = new MemoryCredentialStore();
        var library = new ProfileLibrary(new CredentialProfileStore(new NativeProfileStore(dir.Path), credentials));
        var p = library.Add(new Profile { Name = "Secret", Host = "h", Character = "Bob", Password = "hunter2-xyzzy", SavePassword = true });
        p.Name = "Secret Renamed";
        library.MarkDirty(p);
        library.Flush();
        Assert.Equal("hunter2-xyzzy", p.Password);
        foreach (var file in Directory.GetFiles(dir.Path, "*", SearchOption.AllDirectories))
            Assert.DoesNotContain("hunter2-xyzzy", File.ReadAllText(file));
        Assert.Contains("hunter2-xyzzy", credentials.Secrets.Values);
    }
}

/// <summary>The shared package library (<see cref="PackageLibrary"/>) and library references in sessions.</summary>
public class PackageLibraryTests
{
    private static string WritePackage(string path, string alias)
    {
        var source = new Profile();
        source.Root.Add(new ClassFolder { Name = "Combat" }).Add(new Alias { Name = alias, Script = "kill %1" });
        CmudPackageWriter.Write(source, path);
        return path;
    }

    [Fact]
    public void Import_List_Load_Save_Rename_Delete()
    {
        using var dir = new TempDir();
        var library = new PackageLibrary(Path.Combine(dir.Path, "packages"));
        Assert.Empty(library.List());

        var pkg = WritePackage(dir.File("combat.pkg"), "kk");
        var imported = library.Import(pkg);
        Assert.Equal("combat", imported.Name);
        Assert.Equal(Path.Combine(library.Directory, "combat", "package.pkg"), imported.File);
        Assert.False(imported.IsNative);
        File.WriteAllText(Path.Combine(imported.Directory, "hit.wav"), "x");
        Assert.Equal(["hit.wav"], imported.Assets);

        Assert.Equal(["combat"], library.List().Select(p => p.Name));
        var loaded = library.Load("COMBAT");
        Assert.Contains(loaded.Profile.All<Alias>(), a => a.Name == "kk");

        // Saving writes the native format, which then wins; the .pkg stays as the original.
        var edited = loaded.Profile;
        edited.Root.Add(new Alias { Name = "added", Script = "x" });
        var saved = library.Save("combat", edited);
        Assert.True(saved.IsNative);
        Assert.True(File.Exists(Path.Combine(saved.Directory, "package.pkg")));
        Assert.Contains(library.Load("combat").Profile.All<Alias>(), a => a.Name == "added");

        // Re-importing the .pkg updates the package and keeps its assets.
        library.Import(pkg);
        Assert.False(library.Find("combat")!.IsNative);
        Assert.True(File.Exists(Path.Combine(saved.Directory, "hit.wav")));

        var renamed = library.Rename("combat", "fighting");
        Assert.Equal("fighting", renamed.Name);
        Assert.Null(library.Find("combat"));
        Assert.True(library.Delete("fighting"));
        Assert.Empty(library.List());
        Assert.False(library.Delete("fighting"));
    }

    [Fact]
    public void Import_AFolder_CopiesThePackageAndItsAssets()
    {
        using var dir = new TempDir();
        var source = Path.Combine(dir.Path, "sounds-pack");
        Directory.CreateDirectory(Path.Combine(source, "sounds"));
        WritePackage(Path.Combine(source, "anything.pkg"), "zz");
        File.WriteAllText(Path.Combine(source, "sounds", "boom.wav"), "x");
        var library = new PackageLibrary(Path.Combine(dir.Path, "packages"));
        var package = library.Import(source);
        Assert.Equal("sounds-pack", package.Name);
        Assert.Equal(Path.Combine("sounds", "boom.wav"), Assert.Single(package.Assets));
        Assert.True(File.Exists(Path.Combine(package.Directory, "package.pkg")));
    }

    [Fact]
    public void Sessions_ReferToLibraryPackagesByName()
    {
        using var dir = new TempDir();
        var library = new PackageLibrary(Path.Combine(dir.Path, "packages"));
        library.Import(WritePackage(dir.File("combat.pkg"), "kk"));
        var profile = new Profile { Name = "s" };
        PackageLoader.AddLibraryPackage(profile, "combat");
        Assert.True(PackageLoader.IsLibraryReference("combat"));
        Assert.False(PackageLoader.IsLibraryReference("combat.pkg"));
        Assert.Equal(["combat"], PackageLoader.GetLibraryPackages(profile));

        Assert.Empty(PackageLoader.LoadAll(profile, dir.Path, library));
        var module = Assert.Single(PackageLoader.Loaded(profile));
        Assert.Equal("combat", module.Name);
        Assert.True(module.Transient);
        Assert.Contains(profile.All<Alias>(), a => a.Name == "kk");

        // The package is not saved into the profile file, only its name.
        var json = NativeProfileSerializer.Serialize(profile);
        Assert.DoesNotContain("\"kk\"", json);
        Assert.Contains("combat", json);

        Assert.True(PackageLoader.RemoveLibraryPackage(profile, "combat"));
        Assert.Empty(PackageLoader.GetPaths(profile));
        Assert.NotEmpty(PackageLoader.LoadAll(new Profile { Options = { [PackageLoader.OptionKey] = "missing" } }, dir.Path, library));
    }

    [Fact]
    public async Task ImportService_ImportsIntoTheLibrary_AndReferencesByName()
    {
        using var dir = new TempDir();
        var library = new PackageLibrary(Path.Combine(dir.Path, "packages"));
        var service = new CmudImportService(p => Path.Combine(dir.Path, "sessions", p.Name), library);
        var target = new Profile { Name = "t" };
        var summary = await service.ImportLibraryPackageAsync(WritePackage(dir.File("combat.pkg"), "kk"), target);
        Assert.Contains("package library", summary);
        Assert.Equal(["combat"], PackageLoader.GetPaths(target));
        Assert.NotNull(library.Find("combat"));
    }
}
