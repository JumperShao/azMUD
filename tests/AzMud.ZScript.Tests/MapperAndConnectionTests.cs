using AzMud.Core.Mapping;
using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>Mapper, slow walking, connection, GMCP and miscellaneous commands.</summary>
public sealed class MapperAndConnectionTests : ScriptTestBase
{
    private FakeMap CreateMap()
    {
        var map = new FakeMap();
        map.AddRoom(1, "Temple", (Direction.North, "n", 2), (Direction.East, "e", 3));
        map.AddRoom(2, "Market", (Direction.South, "s", 1), (Direction.North, "n", 4));
        map.AddRoom(3, "Bank", (Direction.West, "w", 1));
        map.AddRoom(4, "Gate", (Direction.South, "s", 2));
        map.CurrentRoomId = 1;
        Host.FakeMap = map;
        return map;
    }

    [Fact]
    public void Teleport_And_Walk()
    {
        var map = CreateMap();
        Run("#TELEPORT 3");
        Assert.Equal(3, map.CurrentRoomId);
        Run("#TE Temple");
        Assert.Equal(1, map.CurrentRoomId);
        Run("#WALK Gate");
        Assert.Equal(["n", "n"], Host.Sent);
        Assert.Equal(["n", "n"], map.Moves);
        Assert.Contains(Host.Events, e => e.Name == "onWalkEnd");
    }

    [Fact]
    public void Move_Map_NoDir()
    {
        // #MOVE north "forces the mapper to move one room to the north"; nothing is sent to the MUD.
        var map = CreateMap();
        Run("#MOVE north");
        Assert.Equal(2, map.CurrentRoomId);
        Assert.Empty(Host.Sent);
        // #MAP adds the direction to the recorded path and moves on the map (clearing the queue unless noclear).
        Input("s");
        Run("#MARK;#MAP north noclear");
        Assert.Equal(4, map.CurrentRoomId);
        Assert.Equal(["s"], map.Queue);
        Run("#NODIR");
        Assert.Equal(1, map.Cancels);
        Assert.Empty(map.Queue);
        Input("e");
        Run("#MAP south");
        Assert.Equal(2, map.CurrentRoomId);
        Assert.Empty(map.Queue);
        Run("#PATH");
        Assert.Equal("Current path: .nes", Host.Echoes.Last()); // #MARK also records the directions sent
    }

    [Fact]
    public void Tag_RaisesMapperEvent()
    {
        Run("#trigger {~[(*)~]} {#TAG name %1}");
        Host.ReceiveLine("[The Temple]");
        var e = Host.Events.Single();
        Assert.Equal("azMUD.MapTag", e.Name);
        Assert.Equal(["name", "The Temple"], e.Args);
        Run("#trigger {(*) ~[(*)~] ~#(%d)} {#TAG name,exit,vnum {%1} {%2} {%3}}");
        Host.ReceiveLine("Market [n,s] #42");
        Assert.Equal(["name,exit,vnum", "Market", "n,s", "42"], Host.Events.Last().Args);
    }

    [Fact]
    public void Describe_And_LMap()
    {
        CreateMap();
        Run("#DESCRIBE");
        Assert.Equal(["Temple", "Temple description", "Exits: n, e"], Host.Echoes);
        Host.EchoLines.Clear();
        // cMUD: the room name, description, exit information "and contents".
        Run("#CALL %roomcontents(1,\"1eq|3mo\");#DESCRIBE 1");
        Assert.Equal(["Temple", "Temple description", "Exits: n, e", "Contents: 1eq|3mo"], Host.Echoes);
        Host.EchoLines.Clear();
        Run("#LMAP \"2n\" {#SHOW %roomname(%i)}");
        Assert.Equal(["Temple", "Market", "Gate"], Host.Shown);
    }

    [Fact]
    public void RecordPathAndBackup()
    {
        Run("#MARK");
        Input("n;n;e;look");
        Run("#PATH shop");
        Assert.Equal("2ne", Profile.All<PathSetting>().Single().Speedwalk);
        Run("#MARK");
        Input("n;w");
        Host.Sent.Clear();
        Run("#BACKUP");
        Assert.Equal(["e"], Host.Sent);
        Run("#PATH");
        Assert.Equal("Current path: .n", Host.Echoes.Last());
    }

    [Fact]
    public void Retrace()
    {
        Run("#PATH magic {.2s2wn}");
        Run("#RE magic");
        Assert.Equal(["s", "e", "e", "n", "n"], Host.Sent);
    }

    [Fact]
    public void SlowWalk()
    {
        Run("#SLOW .n2es");
        Assert.Equal(["n"], Host.Sent);
        Assert.Equal("0", EvalText("%walkconfirm()"));
        Run("#OK");
        Assert.Equal(["n", "e"], Host.Sent);
        Run("#PAUSE");
        Run("#OK");
        Assert.Equal(["n", "e"], Host.Sent);
        Run("#STEP");
        Assert.Equal(["n", "e", "e"], Host.Sent);
        Run("#STOP");
        Run("#STEP");
        Assert.Equal(["n", "e", "e", "e"], Host.Sent); // the unconfirmed step is repeated
        Run("#OK;#OK");
        Assert.Equal(["n", "e", "e", "e", "s"], Host.Sent);
        Assert.Contains(Host.Events, e => e.Name == "onWalkEnd");
    }

    [Fact]
    public void Step_WithPath_TakesALeadingSpeedwalkChar()
    {
        // As #SLOW: a path written as a speedwalk (.2n) is the same path.
        Run("#STEP .2ne");
        Assert.Equal(["n"], Host.Sent);
        Run("#OK;#OK");
        Assert.Equal(["n", "n", "e"], Host.Sent);
    }

    [Fact]
    public void Connection()
    {
        Run("#CONNECT");
        Assert.Equal(1, Host.Disconnects);
        Assert.Equal(("mud.example.org", 4000), Host.Connects.Single());
        Run("#DISCONNECT;#ZAP");
        Assert.Equal(3, Host.Disconnects);
        Run("#SESSION other.org 23");
        Assert.Equal(("other.org", 23), Host.Connects.Last());
        Run("#CH;#HOST;#PW");
        Assert.Equal(["Zugg", "other.org".Replace("other.org", "mud.example.org")], Host.Sent);
        Assert.Equal(["secret\r\n"], Host.SentRaw);
    }

    [Fact]
    public void SendGmcp()
    {
        Run("#SENDGMCP Char.Items.Inv");
        Assert.Equal(("Char.Items.Inv", (string?)null), Host.Gmcp.Last());
        Run("#SENDGMCP Char.Skills.Get {group=elemancy|name=firelash}");
        Assert.Equal("{\"group\":\"elemancy\",\"name\":\"firelash\"}", Host.Gmcp.Last().Json);
        Run("list = {a|b};#SENDGMCP core.supports.set @list");
        Assert.Equal("[\"a\",\"b\"]", Host.Gmcp.Last().Json);
        Run("#GMCP Core.Ping 5");
        Assert.Equal("5", Host.Gmcp.Last().Json);
        Run("#SENDGMCP Comm.Say \"hello\"");
        Assert.Equal("\"hello\"", Host.Gmcp.Last().Json);
        // Plain text becomes an escaped JSON string.
        SetVar("msg", "a\\b <c>");
        Run("#SENDGMCP Comm.Say @msg");
        Assert.Equal("\"a\\\\b \\u003Cc\\u003E\"", Host.Gmcp.Last().Json);
    }

    [Fact]
    public void DefaultAndNoDef()
    {
        Run("#DEFAULT {xx$}");
        Assert.Equal('$', Profile.Syntax.VariableChar);
        Run("#NODEF");
        Assert.Equal('@', Profile.Syntax.VariableChar);
    }

    [Fact]
    public void LuaAndOtherWindows()
    {
        Run("#LUA {a=1;print(\"value is\",a)}");
        Assert.Equal(("a=1;print(\"value is\",a)", ScriptLanguage.Lua), Host.ForeignScripts.Single());
        // Tells is a named window of this session (no other session of that name): #SAY goes to that window.
        Run("#EXECWIN Tells {#say in window};#ALL {look}");
        Assert.Empty(Host.Echoes);
        Assert.Contains(Host.Events, e => e.Name == ZScriptEvents.WindowText && e.Args is ["Tells", "in window"]);
        Assert.Equal(["look"], Host.Sent);
    }

    [Fact]
    public void SuspendAndResumeAlarmsAndTriggers()
    {
        Run("#ALARM \"ex\" {+5} {#ECHO 5 seconds elapsed};#SUSPEND ex;#RESUME ex");
        Assert.Equal(["suspend ex", "resume ex"], Host.AlarmCalls);
        Run("#TRIGGER \"w\" {x} {y};#SUSPEND w;#RESUME w");
        Assert.Contains("suspend w", Host.TriggerCalls);
        Assert.Contains("resume w", Host.TriggerCalls);
    }

    [Fact]
    public void UiEvents()
    {
        Run("#INPUT {get @item};#URL \"http://www.zuggsoft.com/\";#CMD aliases");
        Assert.Equal(["azMUD.CommandLine", "azMUD.OpenUrl", "azMUD.UiCommand"], Host.Events.Select(e => e.Name));
        Assert.Equal("get ", Host.Events[0].Args[0]);
        Assert.Equal("http://www.zuggsoft.com/", Host.Events[1].Args[0]);
    }
}
