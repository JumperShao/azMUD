using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;
using AzMud.ZScript;

namespace AzMud.Mapper.Tests;

/// <summary>cMUD mapper script examples run by the zScript engine against the real <see cref="MapService"/>.</summary>
public sealed class ZScriptMapperTests
{
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);
    private readonly ScriptHost _host;
    private readonly ZScriptEngine _engine = new();

    public ZScriptMapperTests()
    {
        _host = new ScriptHost(_map);
        _engine.Initialize(_host);
        _map.SetCurrentRoom(1);
    }

    private void Run(string script) => _engine.Execute(script, new ScriptContext());

    private string Eval(string expression) => _engine.EvaluateExpression(expression).AsString();

    [Fact]
    public void Room_functions_read_and_write_the_map()
    {
        Assert.Equal("Room 1", Eval("%roomname()"));
        Assert.Equal("101", Eval("%roomnum()"));
        Run("#CALL %roomcol(,blue);#CALL %roomflags(,shop);#CALL %roomcost(2,5);#CALL %roomname(3,Bank);#CALL %roomid(3,bank)");
        Assert.Equal(new CmudColor(16711680).Value, _map.Database.GetRoom(1)!.Color.Value);
        Assert.Equal("shop", _map.Database.GetRoom(1)!.UserString);
        Assert.Equal("5", Eval("%roomcost(2)"));
        Assert.Equal("Bank", Eval("%roomname(bank)"));
        Run("#CALL %roomkind(,128)");
        Assert.True(_map.Database.GetRoom(1)!.DoNotEnter);
        Assert.Equal("5", Eval("%roomkey(105)"));
        Assert.Equal("1", Eval("%roommode()"));
        Run("#CALL %roommode(0)");
        Assert.Equal("Room 5", Eval("%roomname(105)")); // vnum mode
        Assert.Equal("106", Eval("%roomlink(105, e)"));
        Assert.Equal("Room 1", Eval("%roomname()"));
        Assert.Empty(_host.Errors);
    }

    [Fact]
    public void Filter_loop_from_the_help()
    {
        Run("#CALL %mapfilter(%concat(\"ZoneID = \",%zonenum()))");
        Assert.Equal("9", Eval("%numrooms"));
        Run("#LOOP %numrooms {#SAY %roomname(%mapvnum(%i))}");
        Assert.Equal(Enumerable.Range(1, 9).Select(i => $"Room {i}"), _host.Echoes);
        Run("#CALL %mapfilter(\"\")");
        Assert.Equal("10", Eval("%numrooms"));
        Assert.Equal("4", Eval("%mapquery(\"RefNum = 104\")"));
        Assert.Equal("Town|Tower", Eval("%concat(%zonename(%zonevnum(1)),\"|\",%zonename(%zonevnum(2)))"));
    }

    [Fact]
    public void Editing_commands()
    {
        Run("#TE 9;#MAKE \"enter|e|exit\" {Closet} {You are in a dark closet}");
        Assert.Equal("Closet", Eval("%roomname()"));
        var closet = _map.CurrentRoomId;
        Assert.Equal($"enter|{closet}", Eval("%roomportal(9,enter)"));
        Run("#TE 1;#DOOR n gate");
        Assert.Equal("gate", Eval("%doorname(1,n)"));
        Run("#PORTAL \"cast recall\"");
        Assert.Equal("1", Eval("%portal(\"cast recall\")"));
        Run("#TE 3;#WALK 1");
        Assert.Equal(["cast recall"], _host.Sent);
        Run("#UNP \"cast recall\";#ZONE Sewers");
        Assert.Equal("-1", Eval("%portal(\"cast recall\")"));
        Assert.Equal("3", Eval("%numzones"));
        Assert.Empty(_host.Errors);
    }

    [Fact]
    public void Safe_walk_follows_the_room_output()
    {
        Run("#CALL %walkmode(safe);#WALK 3");
        Assert.Equal(["e", "e"], _host.Sent);
        Assert.Equal("1", Eval("%inwalk"));
        Assert.Equal("3", Eval("%destroom"));
        Assert.Equal("2", Eval("%nextroom"));
        _map.OnRoomInfo(new RoomObservation { Name = "Room 2" });
        Assert.Contains(_host.Events, e => e.Name == "onRoomWalk" && e.Args[0] == "2");
        _map.OnRoomInfo(new RoomObservation { Name = "Room 3" });
        Assert.Contains(_host.Events, e => e.Name == "onWalkEnd" && e.Args[0] == "3");
        Assert.Equal("-1", Eval("%destroom"));
        Assert.Equal("0", Eval("%inwalk"));
    }

    [Fact]
    public void Slow_walk_steps_as_the_mapper_confirms_them()
    {
        Run("#CALL %walkmode(slow);#WALK 3");
        Assert.Equal(["e"], _host.Sent);
        _map.OnRoomInfo(new RoomObservation { Name = "Room 2" }); // confirmed by the mapper; waits for the prompt
        Assert.Equal(["e"], _host.Sent);
        Run("#OK 1"); // take the next step now
        Assert.Equal(["e", "e"], _host.Sent);
        _map.OnRoomInfo(new RoomObservation { Name = "Room 3" });
        Assert.Single(_host.Events, e => e.Name == "onWalkEnd");
        Assert.Equal("3", Eval("%walkroom"));
    }

    [Fact]
    public void Teleport_zones_queue_and_recall()
    {
        Run("#TE 500 Tower");
        Assert.Equal(10, _map.CurrentRoomId);
        Run("#TE 1");
        _engine.ProcessInput("e");
        Run("#TELEPORT 4 noclear;#QUEUE");
        Assert.Equal(5, _map.NextRoomId);
        Assert.Equal("e", Eval("%lastdir"));
        Run("#NODIR 1;#RECALL");
        Assert.Contains(_host.Errors, e => e.Contains("recall"));
        _map.ApplyPreferences(MapPreferences.Parse("[Startup]\r\nRecallRoom=9\r\n"));
        Run("#RECALL");
        Assert.Equal(9, _map.CurrentRoomId);
    }

    [Fact]
    public void Look_and_tags_update_the_map()
    {
        _map.Tracker.Mode = MapperMode.Map;
        Run("#LOOK");
        Assert.Equal(["look"], _host.Sent);
        _map.OnRoomInfo(new RoomObservation { Name = "Temple", Description = "A quiet temple." });
        Assert.Equal("Temple", Eval("%roomname()"));
        Assert.Equal("A quiet temple.", Eval("%roomdesc()"));

        Run("#MOVE e");
        Assert.Equal(2, _map.CurrentRoomId);
        _engine.ProcessInput("e");
        Run("#TAG name {Room 3};#TAG prompt");
        Assert.Equal(3, _map.CurrentRoomId);
    }

    // cMUD: typing a direction towards a door link opens the door first, as a walk does (room 5 east is the door "gate").

    [Fact]
    public void A_typed_direction_into_a_door_opens_it_first()
    {
        Run("#TE 5");
        _engine.ProcessInput("e");
        Assert.Equal(["open gate", "e"], _host.Sent);
        Assert.Equal(6, _map.NextRoomId); // the move is queued; "open gate" is not a movement
        Assert.Single(_map.Tracker.Queue);
    }

    [Fact]
    public void A_typed_direction_into_a_door_stub_opens_it_too()
    {
        // cMUD 3.34 sent "open n" before "n" towards an unexplored door exit. Room 3 has an unexplored stub to the north.
        var stub = _map.Database.ExitsFrom(3).Single(e => e.Direction == MapDir.North);
        Assert.True(stub.IsStub);
        _map.Editor.SetProperty(stub, nameof(MapExit.KindId), 1);
        _map.Editor.SetProperty(_map.Database.DoorKind(locked: false)!, nameof(MapExitKind.Script), "open %1");
        Run("#TE 3");
        _engine.ProcessInput("n");
        Assert.Equal(["open n", "n"], _host.Sent);
    }

    [Fact]
    public void A_walk_through_a_door_opens_it_once()
    {
        // The walk sends the door command with its step; the step's move must not open the door a second time.
        Run("#TE 5");
        Run("#WALK 6");
        Assert.Equal(["open gate", "e"], _host.Sent);
    }

    [Fact]
    public void A_typed_speedwalk_through_a_door_opens_it_once()
    {
        // A speedwalk string carries no door commands: its step opens the door as a typed direction does.
        Run("#TE 5");
        _engine.ProcessInput(".e");
        Assert.Equal(["open gate", "e"], _host.Sent);
    }

    [Fact]
    public void A_typed_direction_with_no_door_is_sent_alone()
    {
        Run("#TE 5");
        _engine.ProcessInput("s");
        Assert.Equal(["s"], _host.Sent);
    }

    [Fact]
    public void The_door_script_runs_as_a_command_so_an_alias_works()
    {
        // The user's Aardwolf map: the Door kind's script is "opendoor %1 %2", an alias of their package.
        _map.Editor.SetProperty(_map.Database.DoorKind(locked: false)!, nameof(MapExitKind.Script), "opendoor %1 %2");
        Run("#ALIAS opendoor {open %2 %1}");
        Run("#TE 5");
        _engine.ProcessInput("e");
        Assert.Equal(["open gate e", "e"], _host.Sent);
    }

    [Fact]
    public void Doors_are_not_opened_when_door_commands_are_off()
    {
        _map.PathOptions = _map.PathOptions with { SendDoorCommands = false };
        Run("#TE 5");
        _engine.ProcessInput("e");
        Assert.Equal(["e"], _host.Sent);
    }

    [Fact]
    public void Only_send_door_command_lets_the_door_script_make_the_move()
    {
        _map.PathOptions = _map.PathOptions with { DoorCommandOnly = true };
        _map.Editor.SetProperty(_map.Database.DoorKind(locked: false)!, nameof(MapExitKind.Script), "open %2;%1");
        Run("#TE 5");
        _engine.ProcessInput("e");
        Assert.Equal(["open gate", "e"], _host.Sent);
        Assert.Single(_map.Tracker.Queue); // the script's "e" is the move, queued once
        Assert.Equal(6, _map.NextRoomId);
    }

    [Fact]
    public void Locations_withloc_and_track()
    {
        Run("#LOC Dog 6 red");
        Assert.Equal("Room 6", Eval("%roomname()"));
        Assert.Equal(6, _map.Locations["Dog"]);
        Run("#WITHLOC Dog {#TELEPORT 9;#SAY %roomname()}");
        Assert.Equal(["Room 9"], _host.Echoes);
        Assert.Equal(1, _map.CurrentRoomId);
        Run("#TRACK Dog");
        Assert.Equal(9, _map.CurrentRoomId);
        Assert.Equal("9", Eval("%roomkey(:Dog)"));
        Assert.Equal("9", Eval("%roomkey()"));
    }

    /// <summary>A minimal host: records what scripts send and raise.</summary>
    internal sealed class ScriptHost(IMapService map) : IClientHost
    {
        public Profile Profile { get; } = new() { Name = "Test" };
        public bool IsConnected => true;
        public List<string> Sent { get; } = new();
        public List<string> Echoes { get; } = new();
        public List<string> Errors { get; } = new();
        public List<(string Name, string[] Args)> Events { get; } = new();
        public IMapService? Map => map;
        public IReadOnlyDictionary<string, string> GmcpData { get; } = new Dictionary<string, string>();
        public void Send(string text) => Sent.Add(text);
        public void SendRaw(string text) => Sent.Add(text);
        public void Echo(string text) => Echoes.Add(text);
        public void Echo(StyledLine line) => Echoes.Add(line.Text);
        public void Show(string text) => Echoes.Add(text);
        public void ExecuteInput(string input, ScriptContext? context = null) { }
        public void RunScript(string code, ScriptLanguage language, ScriptContext context) { }
        public IScriptEngine? GetEngine(ScriptLanguage language) => null;
        public void RaiseEvent(string name, params string[] args) => Events.Add((name, args));
        public void SendGmcp(string package, string? json = null) { }
        public void Connect(string host, int port) { }
        public void Disconnect() { }
        /// <summary>Actions scheduled by the engine, run by <see cref="RunScheduled"/>.</summary>
        public List<Action> Scheduled { get; } = new();

        public IDisposable Schedule(TimeSpan delay, Action action)
        {
            Scheduled.Add(action);
            return new Nothing();
        }

        public void RunScheduled()
        {
            var due = Scheduled.ToList();
            Scheduled.Clear();
            foreach (var a in due) a();
        }
        public void NotifySettingsChanged(SettingItem? item = null) { }
        public void SetStatus(string text) { }
        public void PlaySound(string? path) { }
        public void Error(string message) => Errors.Add(message);

        private sealed class Nothing : IDisposable
        {
            public void Dispose() { }
        }
    }
}
