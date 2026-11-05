using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using AzMud.Client.Net;
using AzMud.Core.Model;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;

namespace AzMud.App.Session;

/// <summary>
/// A tiny scripted MUD that runs in-process behind an <see cref="InMemoryTransport"/>, so a real
/// <see cref="AzMud.Client.ClientSession"/> (telnet, GMCP, prompts, the mapper) can be exercised without a network.
/// It offers GMCP, answers movement commands with a room description plus a GMCP <c>Room.Info</c> (Aardwolf shape) and
/// ends every response with a GA-terminated prompt. <see cref="CreateMap"/> writes a matching cMUD map.
/// Used by <c>--loopback</c>, the screenshot tour and the tests.
/// </summary>
public sealed class LoopbackMud
{
    public const string Host = "loopback.azmud.invalid";
    public const string ZoneName = "Loopback Town";

    private const byte Iac = 255, Sb = 250, Se = 240, Will = 251, Wont = 252, Do = 253, Dont = 254, Ga = 249, Gmcp = 201;

    /// <summary>A room of the loopback world. Exits map a direction (n, e, s, w, ne, nw, se, sw, u, d) to a vnum.</summary>
    public sealed record Room(int Vnum, string Name, string Description, int X, int Y, IReadOnlyDictionary<string, int> Exits);

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["n"] = "n", ["north"] = "n", ["s"] = "s", ["south"] = "s", ["e"] = "e", ["east"] = "e", ["w"] = "w", ["west"] = "w",
        ["ne"] = "ne", ["northeast"] = "ne", ["nw"] = "nw", ["northwest"] = "nw", ["se"] = "se", ["southeast"] = "se",
        ["sw"] = "sw", ["southwest"] = "sw", ["u"] = "u", ["up"] = "u", ["d"] = "d", ["down"] = "d",
    };

    private readonly object _gate = new();
    private readonly List<string> _received = new();

    public LoopbackMud(IReadOnlyList<Room>? rooms = null, int startVnum = 1001)
    {
        Rooms = (rooms ?? DefaultWorld()).ToDictionary(r => r.Vnum);
        CurrentVnum = startVnum;
    }

    public IReadOnlyDictionary<int, Room> Rooms { get; }

    /// <summary>The player's room on the server side.</summary>
    public int CurrentVnum { get; private set; }

    /// <summary>The zone name the MUD reports in GMCP Room.Info (default <see cref="ZoneName"/>).</summary>
    public string Zone { get; init; } = ZoneName;

    /// <summary>The banner sent when a client connects.</summary>
    public string Welcome { get; init; } = "\e[1;36mWelcome to Loopback Town\e[0m, a test world inside azMUD.";

    /// <summary>The terrain GMCP Room.Info reports for a room (by vnum; default <c>city</c>).</summary>
    public Func<int, string>? Terrain { get; init; }

    /// <summary>Send GMCP Room.Info (default on).</summary>
    public bool UseGmcp { get; init; } = true;

    /// <summary>Rooms (by vnum) for which no Room.Info is sent, as a maze or a no-map room might (tests).</summary>
    public HashSet<int> NoRoomInfo { get; } = new();

    /// <summary>
    /// Send the room (text and GMCP) when a client connects (default on). Off behaves like Aardwolf when a link-dead
    /// character reconnects: no room.info until the character moves (or a user trigger sends GMCP <c>request room</c>).
    /// </summary>
    public bool SendRoomOnConnect { get; init; } = true;

    /// <summary>The prompt text (default <c>&lt;100hp 80m 120mv&gt; </c>); it is sent with IAC GA after it.</summary>
    public Func<string>? Prompt { get; set; }

    /// <summary>JSON for a GMCP <c>char.vitals</c> message sent before each prompt (Aardwolf shape), or null for none.</summary>
    public Func<string>? Vitals { get; set; }

    /// <summary>GMCP messages received from the client (package and data as sent), in order.</summary>
    public IReadOnlyList<string> GmcpReceived
    {
        get
        {
            lock (_gate) return _gmcpReceived.ToList();
        }
    }

    private readonly List<string> _gmcpReceived = new();

    /// <summary>Delay before each command is answered (to watch a walk in progress).</summary>
    public TimeSpan ResponseDelay { get; set; }

    /// <summary>The current connection's transport.</summary>
    public InMemoryTransport? Transport { get; private set; }

    /// <summary>Command lines received from the client, in order.</summary>
    public IReadOnlyList<string> Received
    {
        get
        {
            lock (_gate) return _received.ToList();
        }
    }

    /// <summary>Raised (on a worker thread) after each command has been answered.</summary>
    public event Action<string>? CommandHandled;

    /// <summary>Transport factory for <see cref="AzMud.Client.ClientSession"/>: each connection gets a fresh transport and server loop.</summary>
    public ITransport CreateTransport()
    {
        var transport = new InMemoryTransport();
        Transport = transport;
        _ = Task.Run(() => ServeAsync(transport));
        return transport;
    }

    /// <summary>A profile that connects to this MUD.</summary>
    public static Profile CreateProfile(string? mapFile = null) =>
        new() { Name = "Loopback Town", Host = Host, Port = 4000, MapFile = mapFile };

    /// <summary>A profile for <c>--loopback</c>: its map lives in <paramref name="directory"/> and is created on first use.</summary>
    public static Profile CreateProfileWithMap(string directory)
    {
        Directory.CreateDirectory(directory);
        var map = Path.Combine(directory, "LoopbackTown.dbm");
        if (!File.Exists(map)) CreateMap(map);
        return CreateProfile(map);
    }

    // ------------------------------------------------------------------ server

    private async Task ServeAsync(InMemoryTransport t)
    {
        // Queued until the client connects and starts reading.
        if (UseGmcp) t.ServerSend([Iac, Will, Gmcp]);
        SendText(t, Welcome + "\r\n");
        if (SendRoomOnConnect) SendRoom(t);
        else SendPrompt(t);

        var consumed = 0;
        var line = new List<byte>();
        var sub = new List<byte>();
        var subOption = 0;
        var state = 0; // 0 data, 1 after IAC, 2 option byte, 3 SB option, 4 SB data after IAC, 5 SB data
        while (!t.IsDisposed)
        {
            var written = t.Written;
            if (written.Length <= consumed)
            {
                await Task.Delay(5);
                continue;
            }
            for (; consumed < written.Length; consumed++)
            {
                var b = written[consumed];
                switch (state)
                {
                    case 0:
                        if (b == Iac) state = 1;
                        else if (b == '\n')
                        {
                            var command = Encoding.UTF8.GetString(line.ToArray()).TrimEnd('\r');
                            line.Clear();
                            if (ResponseDelay > TimeSpan.Zero) await Task.Delay(ResponseDelay);
                            Handle(t, command);
                        }
                        else line.Add(b);
                        break;
                    case 1:
                        state = b switch { Iac => 0, Sb => 3, Will or Wont or Do or Dont => 2, _ => 0 };
                        if (b == Iac) line.Add(b);
                        break;
                    case 2:
                        state = 0;
                        break;
                    case 3:
                        subOption = b;
                        sub.Clear();
                        state = 5;
                        break;
                    case 5:
                        if (b == Iac) state = 4;
                        else sub.Add(b);
                        break;
                    case 4:
                        if (b == Se)
                        {
                            state = 0;
                            if (subOption == Gmcp) HandleGmcp(t, Encoding.UTF8.GetString(sub.ToArray()));
                        }
                        else
                        {
                            if (b == Iac) sub.Add(b);
                            state = 5;
                        }
                        break;
                }
            }
        }
    }

    private void Handle(InMemoryTransport t, string command)
    {
        lock (_gate) _received.Add(command);
        var cmd = command.Trim();
        if (Aliases.TryGetValue(cmd, out var dir))
        {
            if (Rooms[CurrentVnum].Exits.TryGetValue(dir, out var to) && Rooms.ContainsKey(to))
            {
                CurrentVnum = to;
                SendRoom(t);
            }
            else
            {
                SendText(t, "Alas, you cannot go that way.\r\n");
                SendPrompt(t);
            }
        }
        else if (cmd is "l" or "look") SendRoom(t);
        else if (cmd.StartsWith("flood ", StringComparison.OrdinalIgnoreCase) && int.TryParse(cmd[6..], out var n))
        {
            var sb = new StringBuilder();
            for (var i = 1; i <= n; i++)
            {
                sb.Append(CultureInfo.InvariantCulture, $"\e[32mFlood line {i}\e[0m of {n}: the quick brown fox jumps over the lazy dog.\r\n");
                if (sb.Length > 16_000)
                {
                    SendText(t, sb.ToString());
                    sb.Clear();
                }
            }
            SendText(t, sb.ToString());
            SendPrompt(t);
        }
        else if (cmd.Length == 0) SendPrompt(t);
        else
        {
            SendText(t, "Huh?\r\n");
            SendPrompt(t);
        }
        CommandHandled?.Invoke(command);
    }

    /// <summary>A GMCP message from the client. Like Aardwolf, <c>request room</c> (sent by a user's own trigger) resends room.info.</summary>
    private void HandleGmcp(InMemoryTransport t, string message)
    {
        lock (_gate) _gmcpReceived.Add(message);
        if (UseGmcp && message.Trim().Equals("request room", StringComparison.OrdinalIgnoreCase)) SendRoomInfo(t);
    }

    /// <summary>
    /// Sends text as the MUD does between prompts (a channel message, an info line): it starts on a new line and is
    /// followed by the prompt again. Safe from any thread.
    /// </summary>
    public void Broadcast(string text)
    {
        if (Transport is not { IsDisposed: false } t) return;
        SendText(t, "\r\n" + text.Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\n");
        SendPrompt(t);
    }

    private void SendRoom(InMemoryTransport t)
    {
        var room = Rooms[CurrentVnum];
        var exits = string.Join(" ", room.Exits.Keys.Select(LongName));
        SendText(t, $"\e[1;33m{room.Name}\e[0m\r\n{room.Description}\r\n\e[32m[Exits: {exits}]\e[0m\r\n");
        SendRoomInfo(t);
        SendPrompt(t);
    }

    private void SendRoomInfo(InMemoryTransport t)
    {
        var room = Rooms[CurrentVnum];
        if (UseGmcp && !NoRoomInfo.Contains(room.Vnum))
        {
            var json = new JsonObject
            {
                ["num"] = room.Vnum, ["name"] = room.Name, ["zone"] = Zone, ["terrain"] = Terrain?.Invoke(room.Vnum) ?? "city",
                ["exits"] = new JsonObject(room.Exits.Select(e => KeyValuePair.Create(e.Key, (JsonNode?)e.Value))),
            }.ToJsonString();
            SendGmcp(t, "Room.Info " + json);
        }
    }

    private static void SendGmcp(InMemoryTransport t, string message)
    {
        var payload = Encoding.UTF8.GetBytes(message);
        var bytes = new byte[payload.Length + 5];
        bytes[0] = Iac; bytes[1] = Sb; bytes[2] = Gmcp;
        payload.CopyTo(bytes, 3);
        bytes[^2] = Iac; bytes[^1] = Se;
        t.ServerSend(bytes);
    }

    private void SendPrompt(InMemoryTransport t)
    {
        if (UseGmcp && Vitals?.Invoke() is { } vitals) SendGmcp(t, "char.vitals " + vitals);
        SendText(t, Prompt?.Invoke() ?? "\e[35m<100hp 80m 120mv>\e[0m ");
        t.ServerSend([Iac, Ga]);
    }

    private static void SendText(InMemoryTransport t, string text) => t.ServerSend(Encoding.UTF8.GetBytes(text));

    private static string LongName(string dir) => dir switch
    {
        "n" => "north", "s" => "south", "e" => "east", "w" => "west", "ne" => "northeast", "nw" => "northwest",
        "se" => "southeast", "sw" => "southwest", "u" => "up", "d" => "down", _ => dir,
    };

    // ------------------------------------------------------------------ world and map

    /// <summary>The default world: a small town on a grid (vnums 1001...).</summary>
    public static IReadOnlyList<Room> DefaultWorld()
    {
        // name, description, grid x, grid y
        (int Vnum, string Name, int X, int Y, string Desc)[] rooms =
        [
            (1001, "Town Square", 2, 2, "A weathered fountain gurgles in the middle of the cobbled square."),
            (1002, "North Road", 2, 1, "The road climbs gently towards the temple."),
            (1003, "Temple of the Dawn", 2, 0, "Marble columns rise towards a painted ceiling."),
            (1004, "Market Street", 3, 2, "Colourful stalls line both sides of the street."),
            (1005, "Spice Market", 4, 2, "The air is thick with cinnamon and pepper."),
            (1006, "Harbour Walk", 5, 2, "Gulls cry overhead."),
            (1007, "The Docks", 5, 3, "Sailors load crates onto a creaking galleon."),
            (1008, "South Road", 2, 3, "Carts rattle past on their way to the gate."),
            (1009, "South Gate", 2, 4, "A heavy portcullis guards the southern road."),
            (1010, "Tavern Lane", 1, 2, "The smell of ale drifts from the west."),
            (1011, "The Prancing Pony", 0, 2, "A warm fire crackles in the hearth."),
            (1012, "Library", 3, 1, "Dusty shelves stretch up into the gloom."),
            (1013, "Guard Tower", 1, 3, "A narrow stair winds up the tower wall."),
            (1014, "Tower Top", 1, 3, "The whole town is spread out below you."),
            (1015, "Lighthouse", 5, 1, "A great lamp turns slowly above the harbour."),
        ];
        var links = new (int From, string Dir, int To)[]
        {
            (1001, "n", 1002), (1002, "n", 1003), (1001, "e", 1004), (1004, "e", 1005), (1005, "e", 1006), (1006, "s", 1007),
            (1001, "s", 1008), (1008, "s", 1009), (1001, "w", 1010), (1010, "w", 1011), (1004, "n", 1012), (1002, "e", 1012),
            (1008, "w", 1013), (1013, "u", 1014), (1006, "n", 1015),
        };
        var exits = rooms.ToDictionary(r => r.Vnum, _ => new Dictionary<string, int>());
        foreach (var (from, dir, to) in links)
        {
            exits[from][dir] = to;
            exits[to][Reverse(dir)] = from;
        }
        return rooms.Select(r => new Room(r.Vnum, r.Name, r.Desc, r.X, r.Y, exits[r.Vnum])).ToList();
    }

    private static string Reverse(string dir) => dir switch
    {
        "n" => "s", "s" => "n", "e" => "w", "w" => "e", "ne" => "sw", "sw" => "ne", "nw" => "se", "se" => "nw", "u" => "d", "d" => "u", _ => dir,
    };

    /// <summary>Writes a cMUD map of <paramref name="rooms"/> (default world) to <paramref name="path"/>; room vnums are the MUD vnums.</summary>
    public static MapDatabase CreateMap(string path, IReadOnlyList<Room>? rooms = null, string zoneName = ZoneName)
    {
        rooms ??= DefaultWorld();
        var db = MapDatabase.CreateNew();
        var editor = new MapEditor(db) { RecordUndo = false };
        var zone = editor.AddZone(zoneName);
        var keys = new Dictionary<int, MapRoom>();
        foreach (var r in rooms)
        {
            var z = r.Name == "Tower Top" ? 1 : 0;
            var room = editor.AddRoom(zone.Id, r.X * 240, r.Y * 240, z, r.Name, r.Description, r.Vnum);
            room.Flags |= RoomFlags.RealVnum;
            keys[r.Vnum] = room;
        }
        var done = new HashSet<(int, int)>();
        foreach (var r in rooms)
            foreach (var (dir, to) in r.Exits)
            {
                if (!done.Add((Math.Min(r.Vnum, to), Math.Max(r.Vnum, to)))) continue;
                MapDirs.TryParse(dir, out var d);
                editor.LinkRooms(keys[r.Vnum].Id, d, keys[to].Id);
            }
        db.SaveAs(path);
        return db;
    }
}
