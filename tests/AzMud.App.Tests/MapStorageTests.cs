using AzMud.App.Mapping;
using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Core.Model;
using AzMud.Import.Package;
using AzMud.Mapper.Model;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// Where maps live (New Map in the session folder, Open Map in place, imports copied), maps shared by several sessions
/// (<see cref="SharedMapRegistry"/>), and each session's remembered location.
/// </summary>
public class MapStorageTests
{
    private static SessionMapper Mapper(string name, string? sessionDirectory = null) =>
        new(new Profile { Name = name }, dispatcher: new AzMud.Client.Threading.ManualDispatcher()) { SessionDirectory = sessionDirectory };

    // ------------------------------------------------------------------ copying into the session folder

    [Fact]
    public void CopyIntoSession_CopiesOnce_AndNeverOverwritesAnEditedCopy()
    {
        using var dir = new TempDir();
        var source = dir.File("cmud/Aard.dbm");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        LoopbackMud.CreateMap(source);
        File.WriteAllText(Path.ChangeExtension(source, ".ini"), "[Options]\nAutoDoor=1\n");
        var session = Path.Combine(dir.Path, "session");

        var copy = SessionMaps.CopyIntoSession(source, session);
        Assert.Equal(Path.Combine(session, "Aard.dbm"), copy);
        Assert.True(File.Exists(Path.Combine(session, "Aard.ini"))); // the map's cMUD preferences go along
        Assert.Equal(copy, SessionMaps.CopyIntoSession(source, session)); // same contents: reused
        File.AppendAllText(copy, "edited");
        Assert.Equal(Path.Combine(session, "Aard (2).dbm"), SessionMaps.CopyIntoSession(source, session));
        Assert.Equal(Path.Combine(session, "map.dbm"), SessionMaps.NewMapPath(session));
    }

    [Fact]
    public async Task ImportMap_CopiesIntoTheSessionFolder_ByDefault_OrUsesTheOriginal()
    {
        using var dir = new TempDir();
        var source = dir.File("Aard.dbm");
        LoopbackMud.CreateMap(source);
        var before = File.GetLastWriteTimeUtc(source);
        var folder = Path.Combine(dir.Path, "sessions", "t");
        var service = new CmudImportService(_ => folder);

        var target = new Profile { Name = "t" };
        var summary = await service.ImportMapAsync(source, target);
        Assert.Equal(Path.Combine(folder, "Aard.dbm"), target.MapFile);
        Assert.Contains("copied", summary);
        Assert.Contains("original is not changed", summary);

        var inPlace = new Profile { Name = "t" };
        await service.ImportMapAsync(source, inPlace, inPlace: true);
        Assert.Equal(source, inPlace.MapFile);
        Assert.Equal(before, File.GetLastWriteTimeUtc(source));
    }

    [Fact]
    public async Task ImportingASessionFolder_CopiesItsMap_AndLeavesTheOriginal()
    {
        using var dir = new TempDir();
        var cmud = Path.Combine(dir.Path, "cmud", "aard");
        Directory.CreateDirectory(cmud);
        var package = new Profile { Name = "aard" };
        package.Root.Add(new Alias { Name = "k", Script = "kill %1" });
        CmudPackageWriter.Write(package, Path.Combine(cmud, "aard.pkg"));
        var map = Path.Combine(cmud, "aard.dbm");
        LoopbackMud.CreateMap(map);
        var bytes = File.ReadAllBytes(map);
        var folder = Path.Combine(dir.Path, "sessions", "aard");

        var target = new Profile { Name = "aard" };
        var summary = await new CmudImportService(_ => folder).ImportSettingsAsync(cmud, target);
        Assert.Contains("copied into the session folder", summary);
        Assert.Equal(Path.Combine(folder, "aard.dbm"), target.MapFile);
        Assert.Contains(target.All<Alias>(), a => a.Name == "k");

        // Saving the session's map never touches cMUD's.
        using var mapper = Mapper("aard", folder);
        Assert.True(mapper.Open(target.MapFile!));
        mapper.Map!.Locked = false; // Edit map on
        mapper.Map!.SetRoomProperty(mapper.Map.Database.Rooms.First().Id, "note", "changed");
        Assert.True(mapper.Save());
        mapper.Close();
        Assert.Equal(bytes, File.ReadAllBytes(map));
    }

    [AvaloniaFact]
    public async Task ImportMapCommand_AsksAndCopiesByDefault()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false);
        var source = h.Dir.File("elsewhere.dbm");
        LoopbackMud.CreateMap(source);
        h.Windows.PickResult = source;
        await h.ViewModel.ImportMapCommand.ExecuteAsync(null); // the dialog is dismissed: the default, copy
        Assert.Contains(h.Windows.Dialogs, d => d.Kind == "yesno" && d.Caption!.Contains("Copy elsewhere.dbm"));
        var folder = h.Scripting!.ProfileDirectory;
        Assert.Equal(Path.Combine(folder, "elsewhere.dbm"), h.Profile.MapFile);
        Assert.NotNull(h.Mapper.Map);

        // "Use Original File" uses it in place.
        h.Windows.DialogAnswers.Enqueue(1);
        await h.ViewModel.ImportMapCommand.ExecuteAsync(null);
        Assert.Equal(source, h.Profile.MapFile);

        // Cancel leaves the map alone.
        h.Windows.DialogAnswers.Enqueue(2);
        h.Windows.PickResult = h.Dir.File("other.dbm");
        await h.ViewModel.ImportMapCommand.ExecuteAsync(null);
        Assert.Equal(source, h.Profile.MapFile);
    }

    [AvaloniaFact]
    public async Task OpenMap_UsesTheFileInPlace_WithoutCopying()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false);
        var shared = h.Dir.File("shared.dbm");
        LoopbackMud.CreateMap(shared);
        h.Windows.PickResult = shared;
        await h.ViewModel.OpenMapCommand.ExecuteAsync(null);
        Assert.Equal(shared, h.Profile.MapFile);
        Assert.Empty(Directory.GetFiles(h.Scripting!.ProfileDirectory, "*.dbm"));
    }

    [AvaloniaFact]
    public async Task NewMap_IsCreatedInTheSessionFolder()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false);
        await h.ViewModel.NewMapCommand.ExecuteAsync(null);
        var folder = h.Scripting!.ProfileDirectory;
        Assert.Equal(Path.Combine(folder, "map.dbm"), h.Profile.MapFile);
        Assert.True(File.Exists(h.Profile.MapFile));
        Assert.Empty(h.Windows.SavePrompts); // no file dialog

        await h.ViewModel.NewMapCommand.ExecuteAsync(null); // never overwrites the first
        Assert.Equal(Path.Combine(folder, "map (2).dbm"), h.Profile.MapFile);
    }

    // ------------------------------------------------------------------ shared maps

    [Fact]
    public void TwoSessions_OnOneMapFile_ShareTheDatabase_AndTrackTheirOwnRooms()
    {
        using var dir = new TempDir();
        var path = dir.File("shared.dbm");
        LoopbackMud.CreateMap(path);
        var registry = new SharedMapRegistry();
        using var a = new SessionMapper(new Profile { Name = "a" }, dispatcher: new AzMud.Client.Threading.ManualDispatcher()) { Registry = registry };
        using var b = new SessionMapper(new Profile { Name = "b" }, dispatcher: new AzMud.Client.Threading.ManualDispatcher()) { Registry = registry };
        Assert.True(a.Open(path));
        Assert.True(b.Open(path));
        Assert.Same(a.Map!.Database, b.Map!.Database);
        Assert.NotSame(a.Map, b.Map);
        Assert.Equal(2, registry.LeaseCount(path));

        var db = a.Map.Database;
        var square = db.RoomsByVnum(1001).Single().Id;
        var tavern = db.RoomsByVnum(1011).Single().Id;
        a.Teleport(square);
        b.Teleport(tavern);
        Assert.Equal(square, a.Map.CurrentRoomId);
        Assert.Equal(tavern, b.Map.CurrentRoomId);

        // An edit in one is visible in the other at once (the views listen to the shared database).
        var changes = 0;
        b.Map.Database.Changed += (_, _) => changes++;
        a.Map.Locked = false; // Edit map on
        a.Map.SetRoomProperty(square, "note", "meet here");
        Assert.Equal("meet here", b.Map.GetRoomProperty(square, "note"));
        Assert.True(changes > 0);

        // Closing: saved once, by the last session to let go.
        var saves = 0;
        registry.Saved += _ => saves++;
        a.Close();
        Assert.Equal(0, saves);
        Assert.True(registry.IsOpen(path));
        b.Close();
        Assert.Equal(1, saves);
        Assert.False(registry.IsOpen(path));
        Assert.Equal("meet here", MapDatabase.Load(path).GetRoom(square)!.NoteText);
        Assert.False(File.Exists(path + SharedMapRegistry.LockSuffix));
    }

    [Fact]
    public void SavesAreCoordinated_OnlyChangesAreWritten()
    {
        using var dir = new TempDir();
        var path = dir.File("coord.dbm");
        LoopbackMud.CreateMap(path);
        var registry = new SharedMapRegistry();
        using var a = new SessionMapper(new Profile { Name = "a" }) { Registry = registry };
        using var b = new SessionMapper(new Profile { Name = "b" }) { Registry = registry };
        a.Open(path);
        b.Open(path);
        a.Map!.Locked = false; // Edit map on
        a.Map!.SetRoomProperty(a.Map.Database.Rooms.First().Id, "note", "x");
        Assert.True(a.Save());
        Assert.True(b.Save()); // nothing left to write
        Assert.Equal(1, registry.SaveCount(path));
    }

    [Fact]
    public void AMapHeldByAnotherProcess_OpensReadOnly_WithAWarning()
    {
        using var dir = new TempDir();
        var path = dir.File("locked.dbm");
        LoopbackMud.CreateMap(path);
        // Another machine's azMUD (a map on a shared drive): it cannot be checked, so it counts as running.
        File.WriteAllText(path + SharedMapRegistry.LockSuffix, "pid=4242\nmachine=some-other-host\n");
        var registry = new SharedMapRegistry();
        using var mapper = new SessionMapper(new Profile { Name = "x" }) { Registry = registry };
        var status = new List<string>();
        mapper.StatusChanged += (_, s) => status.Add(s);
        Assert.True(mapper.Open(path));
        Assert.True(mapper.Lease!.IsReadOnly);
        Assert.Contains(status, s => s.Contains("another copy of azMUD"));
        mapper.Map!.Locked = false; // Edit map on
        mapper.Map!.SetRoomProperty(mapper.Map.Database.Rooms.First().Id, "note", "x");
        mapper.Close();
        Assert.Equal(0, registry.SaveCount(path));
        Assert.True(File.Exists(path + SharedMapRegistry.LockSuffix)); // the other process's lock is left alone

        // A lock left by a process that has ended is taken over.
        File.WriteAllText(path + SharedMapRegistry.LockSuffix, $"pid={int.MaxValue - 7}\nmachine={Environment.MachineName}\n");
        Assert.True(mapper.Open(path));
        Assert.False(mapper.Lease!.IsReadOnly);
        mapper.Close();
        Assert.False(File.Exists(path + SharedMapRegistry.LockSuffix));
    }

    // ------------------------------------------------------------------ the remembered location

    [AvaloniaFact]
    public async Task Location_IsRemembered_AcrossReconnectsAndRestarts_WithoutRoomData()
    {
        using var dir = new TempDir();
        var sessions = Path.Combine(dir.Path, "sessions");
        var map = dir.File("town.dbm");
        LoopbackMud.CreateMap(map);
        var db = MapDatabase.Load(map);
        int Key(int vnum) => db.RoomsByVnum(vnum).Single().Id;

        // First run: GMCP locates the player; walk north.
        var library = new ProfileLibrary(new NativeProfileStore(sessions));
        var profile = library.Add(LoopbackMud.CreateProfile(map));
        var factory = new ClientSessionFactory { Loopback = new LoopbackMud(), DataDirectory = dir.Path };
        var vm = new MainWindowViewModel(library, factory, new FakeWindowService(), new UnavailableImportService(), new MemoryPreferencesStore());
        var tab = vm.ConnectTo(profile);
        await Ui.WaitUntil(() => tab.SessionMapper?.Map is { CurrentRoomId: >= 0 }, what: "located by GMCP");
        tab.Input.Submit("n");
        await Ui.WaitUntil(() => tab.SessionMapper!.Map!.CurrentRoomId == Key(1002), what: "north road");
        var marker = Assert.Single(profile.All<LocationSetting>(), l => l.Name == SessionMapper.LocationName);
        Assert.Equal(Key(1002), marker.RoomId);
        Assert.Equal(SharedMapRegistry.KeyOf(map), marker.MapGuid);

        // Reconnect to a MUD that sends no room data: the room is kept.
        tab.DisconnectCommand.Execute(null);
        await Ui.WaitUntil(() => !tab.IsConnected, what: "disconnected");
        factory.Loopback = new LoopbackMud { UseGmcp = false, SendRoomOnConnect = false };
        tab.ReconnectCommand.Execute(null);
        await Ui.WaitUntil(() => tab.IsConnected, what: "reconnected");
        await Task.Delay(100);
        Ui.Drain();
        Assert.Equal(Key(1002), tab.SessionMapper!.Map!.CurrentRoomId);
        vm.Dispose();

        // Restart: a new library reads the profile back; still no room data from the MUD.
        var silent = new LoopbackMud { UseGmcp = false, SendRoomOnConnect = false };
        var library2 = new ProfileLibrary(new NativeProfileStore(sessions));
        var reloaded = library2.Find(profile.Name)!;
        var vm2 = new MainWindowViewModel(library2, new ClientSessionFactory { Loopback = silent, DataDirectory = dir.Path },
            new FakeWindowService(), new UnavailableImportService(), new MemoryPreferencesStore());
        var tab2 = vm2.ConnectTo(reloaded);
        await Ui.WaitUntil(() => tab2.SessionMapper?.Map is not null && tab2.IsConnected, what: "map opened after the restart");
        Assert.Equal(Key(1002), tab2.SessionMapper!.Map!.CurrentRoomId);
        Assert.Equal("North Road", tab2.Mapper.RoomName);
        Assert.Empty(silent.GmcpReceived);
        vm2.Dispose();

        // GMCP room data, when it comes, overrides the remembered room (a new MUD instance starts in the square).
        var library3 = new ProfileLibrary(new NativeProfileStore(sessions));
        var vm3 = new MainWindowViewModel(library3, new ClientSessionFactory { Loopback = new LoopbackMud(), DataDirectory = dir.Path },
            new FakeWindowService(), new UnavailableImportService(), new MemoryPreferencesStore());
        var tab3 = vm3.ConnectTo(library3.Find(profile.Name)!);
        await Ui.WaitUntil(() => tab3.SessionMapper?.Map is { } m && m.CurrentRoomId == Key(1001), what: "GMCP overrides");
        vm3.Dispose();
    }

    [Fact]
    public void Location_ForAnotherMap_OrAGoneRoom_FallsBackGracefully()
    {
        using var dir = new TempDir();
        var first = dir.File("first.dbm");
        var second = dir.File("second.dbm");
        LoopbackMud.CreateMap(first);
        LoopbackMud.CreateMap(second);
        var profile = new Profile { Name = "p" };
        using (var m = new SessionMapper(profile) { Registry = new SharedMapRegistry() })
        {
            m.Open(first);
            m.Teleport(m.Map!.Database.RoomsByVnum(1011).Single().Id);
            m.Close();
        }
        var marker = profile.All<LocationSetting>().Single(l => l.Name == SessionMapper.LocationName);
        Assert.Equal(SharedMapRegistry.KeyOf(first), marker.MapGuid);

        // Another map of the same world: found again by vnum.
        using (var m = new SessionMapper(profile) { Registry = new SharedMapRegistry() })
        {
            m.Open(second);
            Assert.Equal(1011, m.Map!.Database.GetRoom(m.Map.CurrentRoomId)!.Vnum);
            m.Close(save: false);
        }

        // The room is gone and its vnum unknown: no current room, no error.
        profile.Options.Remove(SessionMapper.RoomVnumOptionKey);
        profile.Options.Remove(SessionMapper.RoomOptionKey);
        marker.RoomId = 999_999;
        marker.MapGuid = SharedMapRegistry.KeyOf(first);
        using (var m = new SessionMapper(profile) { Registry = new SharedMapRegistry() })
        {
            Assert.True(m.Open(first));
            Assert.Equal(-1, m.Map!.CurrentRoomId);
        }
    }
}
