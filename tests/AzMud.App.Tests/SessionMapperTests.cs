using System.Text;
using AzMud.App.Mapping;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.Client;
using AzMud.Client.Net;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Mapper.Model;
using AzMud.Mapper.Tracking;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

public class SessionMapperTests
{
    [AvaloniaFact]
    public async Task OpensProfileMap_SetsClientMap_AndLocatesFromGmcp()
    {
        await using var h = await LoopbackHarness.StartAsync();
        Assert.Same(h.Mapper.Map, h.Client.Map);
        Assert.Equal(1001, h.CurrentVnum);
        Assert.Equal("Town Square", h.MapperView.RoomName);
        Assert.Equal("1001", h.MapperView.RoomVnum);
        Assert.Equal(LoopbackMud.ZoneName, h.MapperView.RoomZone);
    }

    [AvaloniaFact]
    public async Task TypedMovement_IsReported_AndGmcpMovesTheMarker()
    {
        // Without script engines: the mapper's own fallback reports typed lines.
        await using var h = await LoopbackHarness.StartAsync(scripting: false);
        var events = new List<ScriptEventArgs>();
        h.Client.EventRaised += (_, e) => events.Add(e);

        h.ViewModel.Input.Submit("east");
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "move east");
        Assert.Empty(h.Mapper.Map!.Tracker.Queue);
        Assert.Contains(events, e => e.Name == "onRoomEnter" && e.Args[0] == h.Key(1004).ToString());

        h.ViewModel.Input.Submit("look"); // not a movement: stays
        await Ui.WaitUntil(() => h.Mud.Received.Count(c => c == "look") == 1);
        await Task.Delay(50);
        Assert.Equal(1004, h.CurrentVnum);
    }

    [AvaloniaFact]
    public async Task NoAutoNotify_WhenCommandProcessorIsRegistered()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var processor = new RecordingProcessor(h.Client);
        h.Client.CommandProcessor = processor;
        h.ViewModel.Input.Submit("north");
        Assert.Equal(["north"], processor.Inputs);
        Assert.Empty(h.Mapper.Map!.Tracker.Queue); // the engine reports moves itself
    }

    [AvaloniaFact]
    public async Task AutoNotify_CanBeSwitchedOff()
    {
        await using var h = await LoopbackHarness.StartAsync(scripting: false);
        h.Mapper.AutoNotifyMoves = false;
        h.Mud.ResponseDelay = TimeSpan.FromSeconds(1);
        h.ViewModel.Input.Submit("east");
        Assert.Empty(h.Mapper.Map!.Tracker.Queue);
    }

    [AvaloniaFact]
    public async Task MapMode_CreatesRooms_AndRaisesOnRoomCreate()
    {
        // The map lacks the Library: walking into it in Map mode creates it.
        await using var h = await LoopbackHarness.StartAsync();
        var map = h.Mapper.Map!;
        map.Locked = false; // Edit map on, to take the Library off the map
        map.Editor.DeleteRoom(h.Key(1012));
        var events = new List<string>();
        h.Client.EventRaised += (_, e) => events.Add(e.Name);
        h.MapperView.Mode = MapperMode.Map;
        Assert.Equal(MapperMode.Map, map.Tracker.Mode);
        Assert.Equal("Map", h.Profile.Options[SessionMapper.ModeOptionKey]);

        h.ViewModel.Input.Submit("e");
        await Ui.WaitUntil(() => h.CurrentVnum == 1004);
        h.ViewModel.Input.Submit("n");
        await Ui.WaitUntil(() => h.CurrentVnum == 1012, what: "new room");
        var created = map.Database.GetRoom(map.CurrentRoomId)!;
        Assert.Equal("Library", created.Name);
        Assert.Equal(["onRoomCreate", "onRoomEnter"], events.Where(e => e.StartsWith("onRoom")).TakeLast(2));
        Assert.True(map.Database.HasChanges);
    }

    [AvaloniaFact]
    public async Task EmptyNewMap_InMapMode_RecordsTheFirstRoom()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false);
        Assert.Null(h.Mapper.Map);
        await h.ViewModel.NewMapCommand.ExecuteAsync(null);
        var map = h.Mapper.Map!;
        Assert.Equal(Path.Combine(h.Scripting!.ProfileDirectory, "map.dbm"), h.Profile.MapFile); // in the session folder
        Assert.Equal(0, map.NumRooms);
        h.MapperView.Mode = MapperMode.Map;

        h.ViewModel.Input.Submit("look");
        await Ui.WaitUntil(() => map.NumRooms == 1, what: "first room");
        h.ViewModel.Input.Submit("n");
        await Ui.WaitUntil(() => map.NumRooms == 2, what: "second room");
        // The room is created before the tracker moves onto it: wait for the move too.
        try { await Ui.WaitUntil(() => map.Database.GetRoom(map.CurrentRoomId)?.Name == "North Road", what: "moved into the new room"); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // What the tracker saw, for a failure on another platform.
            var rooms = string.Join(", ", map.Database.Rooms.Select(r => $"{r.Id}:'{r.Name}'"));
            Assert.Fail($"{ex.Message} Current room {map.CurrentRoomId} ('{map.Database.GetRoom(map.CurrentRoomId)?.Name}'); rooms: {rooms}; " +
                        $"output: {string.Join(" | ", Enumerable.Range(0, h.ViewModel.Output.Count).Select(i => h.ViewModel.Output[h.ViewModel.Output.FirstIndex + i].Text).TakeLast(12))}");
        }
        Assert.True(h.MapperView.HasMap);
    }

    [AvaloniaFact]
    public async Task SavesOnDisconnect_AndRemembersTheRoom()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var map = h.Mapper.Map!;
        map.Locked = false; // Edit map on
        map.SetRoomProperty(h.Key(1001), "note", "fountain");
        Assert.True(map.Database.HasChanges);
        h.ViewModel.DisconnectCommand.Execute(null);
        await Ui.WaitUntil(() => !h.Client.IsConnected);
        await Ui.WaitUntil(() => !map.Database.HasChanges, what: "save on disconnect");

        var reloaded = MapDatabase.Load(h.Profile.MapFile!);
        Assert.Equal("fountain", reloaded.GetRoom(h.Key(1001))!.NoteText);

        var square = h.Key(1001);
        h.MapperView.SaveViewState();
        h.Mapper.Close();
        Assert.Equal(square.ToString(), h.Profile.Options[SessionMapper.RoomOptionKey]);
        Assert.Contains("zone=", h.Profile.Options[ViewModels.MapperViewModel.ViewStateOptionKey]);
    }

    [AvaloniaFact]
    public async Task MissingMapFile_IsReported()
    {
        await using var dir = new AsyncTempDir();
        FakeMudSession? fake = null;
        var windows = new FakeWindowService();
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => fake = new FakeMudSession(p)), windows);
        vm.ConnectTo(new Profile { Name = "lost", Host = "x.invalid", MapFile = dir.Dir.File("gone.dbm") });
        await Ui.WaitUntil(() => vm.StatusText.Contains("not found"));
        Assert.True(vm.SessionMapper!.MapFileMissing);
        Assert.True(vm.Mapper.HasNoMap);
        Assert.Contains("gone.dbm", vm.Mapper.EmptyText);

        // Open Map… then attaches one to the profile.
        LoopbackMud.CreateMap(dir.Dir.File("found.dbm"));
        windows.PickResult = dir.Dir.File("found.dbm");
        await vm.OpenMapCommand.ExecuteAsync(null);
        Assert.True(vm.Mapper.HasMap);
        Assert.Equal(dir.Dir.File("found.dbm"), vm.Session!.Profile.MapFile);
        Assert.True(vm.IsMapperVisible); // the map panel shows it (the profile had a map, so it was open already)
        vm.Dispose();
    }

    [AvaloniaFact]
    public async Task MxpRoomTags_AreTracked_CompletedOnPrompt()
    {
        using var dir = new TempDir();
        var path = dir.File("mxp.dbm");
        LoopbackMud.CreateMap(path);
        var transport = new InMemoryTransport();
        var session = new ClientSession(new Profile { Name = "mxp" }, dispatcher: new AvaloniaScriptDispatcher(),
            transportFactory: () => transport);
        using var mapper = new SessionMapper(session.Profile, session);
        Assert.True(mapper.Open(path));
        await session.ConnectAsync("mxp.invalid", 23);
        await Ui.WaitUntil(() => session.IsConnected);
        session.SetMxpEnabled(true);
        void Receive(string text) => session.ReceiveData(Encoding.UTF8.GetBytes(text));
        // A server-defined element with a mapper FLAG, and the built-in RName/RDesc/RExits tags.
        Receive("\e[1z<!ELEMENT RoomTitle '<B>' FLAG=\"RoomName\">\r\n");
        Receive("\e[1z<RoomTitle>Spice Market</RoomTitle>\r\n");
        Receive("\e[1z<RDesc>The air is thick with cinnamon and pepper.</RDesc>\r\n");
        Receive("\e[1z<RExits>west east</RExits>\r\n");
        Assert.Equal(-1, mapper.Map!.CurrentRoomId); // not before the prompt
        session.ReceiveData([.. "<100hp> "u8.ToArray(), 0xFF, 0xF9]); // IAC GA
        await Ui.WaitUntil(() => mapper.Map.CurrentRoomId >= 0, what: "MXP room located");
        Assert.Equal(1005, mapper.Map.Database.GetRoom(mapper.Map.CurrentRoomId)!.Vnum);
        await session.DisposeAsync();
    }

    [AvaloniaFact]
    public void ProfileDirections_And_Locations_AreApplied()
    {
        using var dir = new TempDir();
        var path = dir.File("dirs.dbm");
        LoopbackMud.CreateMap(path);
        var profile = new Profile { Name = "dirs" };
        var x = profile.Root.Add(new DirectionSetting { Character = "x", ReverseCharacter = "s", MapDirection = Direction.North });
        x.Commands.Add("xnorth");
        var q = profile.Root.Add(new DirectionSetting { Character = "q", MapDirection = Direction.South, Enabled = false });
        q.Commands.Add("qsouth");
        var db = MapDatabase.Load(path);
        var tavern = db.RoomsByVnum(1011).Single().Id;
        profile.Root.Add(new LocationSetting { Name = "me", RoomId = tavern });

        using var mapper = new SessionMapper(profile);
        Assert.True(mapper.Open(path));
        var map = mapper.Map!;
        Assert.True(map.Directions.TryGetDirection("xnorth", out var d) && d == MapDir.North);
        Assert.False(map.Directions.TryGetDirection("qsouth", out _)); // disabled direction ignored
        Assert.True(map.Directions.TryGetDirection("n", out _));      // DirTbl / English still there
        Assert.Equal(tavern, map.Locations["me"]);
        Assert.Equal(tavern, map.CurrentRoomId); // cMUD's location marker restores the position
        Assert.Equal('.', map.SpeedwalkChar);
    }

    [Fact]
    public void AardMapIntegration_OpensAndFindsPaths()
    {
        var path = FindReference("aardwolf/AardMap.dbm"); // the 2009 map as downloaded (testData/AardMap.dbm may be a live map)
        Assert.SkipWhen(path is null, "testData/AardMap.dbm is not available");
        using var mapper = new SessionMapper(new Profile { Name = "aard" }, dispatcher: new AzMud.Client.Threading.ManualDispatcher());
        Assert.True(mapper.Open(path!));
        var map = mapper.Map!;
        Assert.True(map.NumRooms > 10_000);
        var rooms = map.Database.Rooms.Where(r => !r.IsDeleted && r.Exits.Any(e => !e.IsStub && e.ToId != r.Id)).Take(2000).ToList();
        var from = rooms[0];
        var to = map.Database.GetRoom(from.Exits.First(e => !e.IsStub && e.ToId != from.Id).ToId)!;
        Assert.NotNull(map.PathFinder.FindPath(from.Id, to.Id, map.PathOptions));
        mapper.Close(save: false);
    }

    /// <summary>
    /// A temporary copy of a reference map (with its <c>.ini</c>) if it exists locally, or null: the user's maps in
    /// <c>testData/</c> are never opened in place.
    /// </summary>
    internal static string? FindReference(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "testData", name);
            if (!File.Exists(candidate)) continue;
            var folder = Path.Combine(Path.GetTempPath(), "azmud-app-tests-refs-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var copy = Path.Combine(folder, Path.GetFileName(name));
            File.WriteAllBytes(copy, File.ReadAllBytes(candidate));
            var ini = Path.ChangeExtension(candidate, ".ini");
            if (File.Exists(ini)) File.WriteAllBytes(Path.ChangeExtension(copy, ".ini"), File.ReadAllBytes(ini));
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                try { Directory.Delete(folder, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            };
            return copy;
        }
        return null;
    }

    private sealed class RecordingProcessor(ClientSession session) : ICommandProcessor
    {
        public List<string> Inputs { get; } = new();

        public void ProcessInput(string input, ScriptContext? context = null)
        {
            Inputs.Add(input);
            session.Send(input);
        }
    }

    private sealed class AsyncTempDir : IAsyncDisposable
    {
        public TempDir Dir { get; } = new();

        public async ValueTask DisposeAsync()
        {
            await Task.Delay(20);
            Dir.Dispose();
        }
    }
}
