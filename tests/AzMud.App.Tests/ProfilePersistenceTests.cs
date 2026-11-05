using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Client.Threading;
using AzMud.Core.Model;
using AzMud.Import.Native;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>Background saving of profiles (<see cref="ProfileLibrary.MarkDirty"/>) and the migration of older data.</summary>
public class ProfileAutoSaveTests
{
    private sealed class Rig : IDisposable
    {
        public TempDir Dir { get; } = new();
        public ManualTimeProvider Time { get; } = new();
        public ManualDispatcher Dispatcher { get; } = new();
        public ProfileLibrary Library { get; }
        public Profile Profile { get; }

        public Rig()
        {
            Library = new ProfileLibrary(new NativeProfileStore(Dir.Path), Time, Dispatcher);
            Profile = Library.Add(new Profile { Name = "Auto" });
        }

        public string File => Path.Combine(Dir.Path, "Auto", "session.azmud.json");

        public Profile Reloaded => new NativeProfileStore(Dir.Path).LoadAll().Single(p => p.Name == Profile.Name);

        /// <summary>Moves time on, runs what the timer posted, and waits for the background writes.</summary>
        public void Advance(double seconds)
        {
            Time.Advance(TimeSpan.FromSeconds(seconds));
            Dispatcher.RunPending();
            Library.WhenWritten.Wait(TimeSpan.FromSeconds(10));
        }

        public void Dispose()
        {
            Library.Dispose();
            Dir.Dispose();
        }
    }

    [Fact]
    public void Changes_AreSavedTwoSecondsAfterTheLast_Coalesced()
    {
        using var rig = new Rig();
        var writes = rig.Library.WriteCount;
        rig.Profile.Root.Add(new Variable { Name = "hp", Value = "10" });
        rig.Library.MarkDirty(rig.Profile);
        rig.Advance(1);
        rig.Library.MarkDirty(rig.Profile); // a second change restarts the wait
        rig.Advance(1.5);
        Assert.Equal(writes, rig.Library.WriteCount);
        Assert.True(rig.Library.IsDirty(rig.Profile));
        rig.Advance(0.5);
        Assert.Equal(writes + 1, rig.Library.WriteCount); // one write for both changes
        Assert.False(rig.Library.IsDirty(rig.Profile));
        Assert.Equal("10", rig.Reloaded.FindVariable("hp")!.Value);
    }

    [Fact]
    public void ConstantChanges_AreSavedAtLeastEveryTenSeconds()
    {
        using var rig = new Rig();
        var writes = rig.Library.WriteCount;
        for (var i = 0; i < 10; i++)
        {
            rig.Library.MarkDirty(rig.Profile);
            rig.Advance(1);
        }
        Assert.Equal(writes + 1, rig.Library.WriteCount); // at 10 s, although changes never paused for 2 s
    }

    [Fact]
    public void Writes_AreAtomic_AndSkipTransientSettings()
    {
        using var rig = new Rig();
        var module = rig.Profile.Root.Add(new ClassFolder { Name = "loaded package", Transient = true });
        module.Add(new Alias { Name = "fromPackage", Script = "x" });
        rig.Profile.Root.Add(new Alias { Name = "own", Script = "y" });
        rig.Library.MarkDirty(rig.Profile);
        rig.Advance(2);
        var json = File.ReadAllText(rig.File);
        Assert.Contains("own", json);
        Assert.DoesNotContain("fromPackage", json);
        Assert.NotNull(NativeProfileSerializer.Deserialize(json)); // complete, valid JSON
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(rig.File)!, "*.tmp")); // no temp files left behind
    }

    [Fact]
    public void Flush_SavesWhatIsLeft()
    {
        using var rig = new Rig();
        rig.Profile.Root.Add(new Variable { Name = "gold", Value = "5" });
        rig.Library.MarkDirty(rig.Profile);
        rig.Library.Flush(); // quit, before the timer
        Assert.Equal("5", rig.Reloaded.FindVariable("gold")!.Value);
    }

    [AvaloniaFact]
    public async Task Quit_SavesChangesMadeByScripts()
    {
        using var dir = new TempDir();
        var library = new ProfileLibrary(new NativeProfileStore(Path.Combine(dir.Path, "sessions")));
        library.AutoSaveDelay = TimeSpan.FromHours(1); // only the quit can save it
        var profile = library.Add(LoopbackMud.CreateProfile());
        var vm = new MainWindowViewModel(library, new ClientSessionFactory { Loopback = new LoopbackMud(), DataDirectory = dir.Path },
            new FakeWindowService(), new UnavailableImportService(), new MemoryPreferencesStore());
        var tab = vm.ConnectTo(profile);
        await Ui.WaitUntil(() => tab.IsConnected, what: "connected");
        tab.Input.Submit("#VAR quitting yes");
        Ui.Drain();
        Assert.True(library.IsDirty(profile));
        vm.Dispose();
        var reloaded = new NativeProfileStore(Path.Combine(dir.Path, "sessions")).LoadAll().Single(p => p.Name == profile.Name);
        Assert.Equal("yes", reloaded.FindVariable("quitting")!.Value);
    }

    [AvaloniaFact]
    public async Task AVariableSetByATrigger_SurvivesARestart()
    {
        using var dir = new TempDir();
        var sessions = Path.Combine(dir.Path, "sessions");
        var library = new ProfileLibrary(new NativeProfileStore(sessions)) { AutoSaveDelay = TimeSpan.FromMilliseconds(50) };
        var profile = LoopbackMud.CreateProfile();
        profile.Root.Add(new Trigger { Pattern = "Town Square", Script = "#VAR seen square" });
        library.Add(profile);
        var vm = new MainWindowViewModel(library, new ClientSessionFactory { Loopback = new LoopbackMud(), DataDirectory = dir.Path },
            new FakeWindowService(), new UnavailableImportService(), new MemoryPreferencesStore());
        var tab = vm.ConnectTo(profile);
        await Ui.WaitUntil(() => profile.FindVariable("seen")?.Value == "square", what: "the trigger ran");

        // A "crash": nothing is closed or flushed; the background save must already have written it.
        await Ui.WaitUntil(() => !library.IsDirty(profile), what: "background save");
        await library.WhenWritten;
        var reloaded = new NativeProfileStore(sessions).LoadAll().Single(p => p.Name == profile.Name);
        Assert.Equal("square", reloaded.FindVariable("seen")!.Value);
        vm.Dispose();
    }
}

public class AppDataMigrationTests
{
    /// <summary>A synthetic old layout, as azMUD before ~/.azMUD wrote it.</summary>
    private sealed class OldLayout : IDisposable
    {
        public TempDir Root { get; } = new();
        public string Legacy => Path.Combine(Root.Path, "Application Support", "azMUD");
        public string Home => Path.Combine(Root.Path, "home", ".azMUD");
        public string External => Path.Combine(Root.Path, "cmud", "Aard.dbm");

        public OldLayout()
        {
            Directory.CreateDirectory(Legacy);
            File.WriteAllText(Path.Combine(Legacy, "preferences.json"), "{\"Theme\":\"Light\"}");
            Directory.CreateDirectory(Path.Combine(Legacy, "crashes"));
            File.WriteAllText(Path.Combine(Legacy, "crashes", "crash-20260930-101010.log"), "boom");
            File.WriteAllText(Path.Combine(Legacy, "crashes", "running-123.txt"), "pid=123");
            Directory.CreateDirectory(Path.Combine(Legacy, "loopback"));
            LoopbackMud.CreateMap(Path.Combine(Legacy, "loopback", "LoopbackTown.dbm"));
            Directory.CreateDirectory(Path.GetDirectoryName(External)!);
            LoopbackMud.CreateMap(External);

            var old = new ProfileStore(Path.Combine(Legacy, "profiles"));
            var town = new Profile { Name = "Loopback Town", Host = LoopbackMud.Host, MapFile = Path.Combine(Legacy, "loopback", "LoopbackTown.dbm") };
            town.Root.Add(new Variable { Name = "hp", Value = "42" });
            old.Save(town);
            old.Save(new Profile { Name = "Aardwolf", Host = "aardmud.org", Port = 23, MapFile = External, Password = "old-secret", SavePassword = true });
            File.WriteAllText(Path.Combine(Legacy, "profiles", "broken.azmud.json"), "{ not json");

            var data = Path.Combine(Legacy, "sessions", "Aardwolf");
            Directory.CreateDirectory(Path.Combine(data, "scripts"));
            File.WriteAllText(Path.Combine(data, "notes.txt"), "zscript file");
            File.WriteAllText(Path.Combine(data, "scripts", "combat.lua"), "return {}");
            Directory.CreateDirectory(Path.Combine(Legacy, "sessions", "Orphan", "logs"));
            File.WriteAllText(Path.Combine(Legacy, "sessions", "Orphan", "logs", "old.txt"), "log");
            File.WriteAllText(Path.Combine(Legacy, "stray.txt"), "?");
        }

        public void Dispose() => Root.Dispose();
    }

    [Fact]
    public void Migrate_CopiesEverythingIntoTheNewLayout_AndLeavesTheOldFolder()
    {
        using var old = new OldLayout();
        var credentials = new MemoryCredentialStore();
        var report = new AppDataMigration(old.Legacy, old.Home, credentials).Run();
        Assert.Equal(MigrationStatus.Migrated, report.Status);
        Assert.Empty(report.Problems);

        var home = old.Home;
        Assert.Contains("Light", File.ReadAllText(Path.Combine(home, "azMUD.json")));
        Assert.True(File.Exists(Path.Combine(home, "crash", "crash-20260930-101010.log")));
        Assert.False(File.Exists(Path.Combine(home, "crash", "running-123.txt"))); // an old run's marker is not a crash of ours
        Assert.True(File.Exists(Path.Combine(home, "legacy", "stray.txt")));

        var profiles = new NativeProfileStore(Path.Combine(home, "sessions")).LoadAll();
        Assert.Equal(["Aardwolf", "Loopback Town"], profiles.Select(p => p.Name));

        // A map that lived in the old folder is copied into the session folder; an external one keeps its path.
        var town = profiles.Single(p => p.Name == "Loopback Town");
        Assert.Equal(Path.Combine(home, "sessions", "Loopback Town", "LoopbackTown.dbm"), town.MapFile);
        Assert.True(File.Exists(town.MapFile));
        Assert.Equal("42", town.FindVariable("hp")!.Value);
        var aard = profiles.Single(p => p.Name == "Aardwolf");
        Assert.Equal(old.External, aard.MapFile);

        // The old data folder: loose zScript files into data/, scripts/ as it is.
        Assert.True(File.Exists(Path.Combine(home, "sessions", "Aardwolf", "data", "notes.txt")));
        Assert.True(File.Exists(Path.Combine(home, "sessions", "Aardwolf", "scripts", "combat.lua")));
        Assert.True(File.Exists(Path.Combine(home, "sessions", "Orphan", "logs", "old.txt")));
        Assert.True(File.Exists(Path.Combine(home, "sessions", "broken", "session.azmud.json"))); // kept, still skipped

        // The password went to the credential store, never into the new file.
        Assert.Null(aard.Password);
        Assert.Equal("old-secret", credentials.Secrets[aard.Options[CredentialProfileStore.CredentialIdKey]]);
        foreach (var file in Directory.GetFiles(home, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".dbm", StringComparison.Ordinal)))
            Assert.DoesNotContain("old-secret", File.ReadAllText(file));

        // The old folder is left as it was, with a note.
        Assert.True(File.Exists(Path.Combine(old.Legacy, "profiles", "Aardwolf.azmud.json")));
        Assert.True(File.Exists(Path.Combine(old.Legacy, "loopback", "LoopbackTown.dbm")));
        Assert.Contains(home, File.ReadAllText(Path.Combine(old.Legacy, AppDataMigration.MovedMarkerFileName)));
    }

    [Fact]
    public void Migrate_IsIdempotent()
    {
        using var old = new OldLayout();
        Assert.Equal(MigrationStatus.Migrated, new AppDataMigration(old.Legacy, old.Home).Run().Status);
        var files = Directory.GetFiles(old.Home, "*", SearchOption.AllDirectories).Order().ToList();
        var changed = File.GetLastWriteTimeUtc(Path.Combine(old.Home, "sessions", "Aardwolf", "session.azmud.json"));

        // A second launch: nothing to do.
        Assert.Equal(MigrationStatus.AlreadyMigrated, new AppDataMigration(old.Legacy, old.Home).Run().Status);
        Assert.Equal(files, Directory.GetFiles(old.Home, "*", SearchOption.AllDirectories).Order().ToList());

        // An interrupted run (no note yet) run again: nothing is duplicated or overwritten.
        File.Delete(Path.Combine(old.Legacy, AppDataMigration.MovedMarkerFileName));
        var again = new AppDataMigration(old.Legacy, old.Home).Run();
        Assert.Equal(MigrationStatus.Migrated, again.Status);
        Assert.Equal(files, Directory.GetFiles(old.Home, "*", SearchOption.AllDirectories).Order().ToList());
        Assert.Equal(changed, File.GetLastWriteTimeUtc(Path.Combine(old.Home, "sessions", "Aardwolf", "session.azmud.json")));
        Assert.DoesNotContain(Directory.GetDirectories(Path.Combine(old.Home, "sessions")), d => d.EndsWith("(2)", StringComparison.Ordinal));
    }

    [Fact]
    public void Migrate_WithNothingToMove_DoesNothing()
    {
        using var dir = new TempDir();
        var report = new AppDataMigration(Path.Combine(dir.Path, "missing"), Path.Combine(dir.Path, "home")).Run();
        Assert.Equal(MigrationStatus.NothingToMigrate, report.Status);
        Assert.False(Directory.Exists(Path.Combine(dir.Path, "home")));
    }

    [Fact]
    public void RunDefault_IsSkippedWhenAzMudHomeIsSet() => Assert.Null(AppDataMigration.RunDefault(new MemoryCredentialStore()));
}
