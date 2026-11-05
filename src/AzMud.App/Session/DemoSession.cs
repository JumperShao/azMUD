using System.Text;
using System.Threading.Channels;
using AzMud.Core.Model;
using AzMud.Core.Text;

namespace AzMud.App.Session;

public sealed class DemoSessionFactory : ISessionFactory
{
    public IMudSession Create(Profile profile) => new DemoSession(profile);
}

/// <summary>
/// A fake MUD used while the real client is not wired in. Everything runs on a private worker loop and
/// events are raised from that thread, exactly like a real network session would.
/// Try: look, n/e/s/w, say, who, score, colors, links, spam 5000, login (password mode), quit.
/// </summary>
public sealed class DemoSession : IMudSession
{
    private sealed record Room(string Name, string Description, Dictionary<string, string> Exits);

    private static readonly Dictionary<string, Room> Rooms = new()
    {
        ["square"] = new("Town Square",
            "You stand in the middle of a bustling cobbled square. A weathered fountain gurgles here, its basin " +
            "littered with copper coins tossed by hopeful adventurers. Merchants hawk their wares to the east while " +
            "the smell of ale drifts over from the west.",
            new() { ["north"] = "temple", ["east"] = "market", ["south"] = "gate", ["west"] = "tavern" }),
        ["temple"] = new("Temple of the Dawn",
            "Tall marble columns rise towards a painted ceiling depicting the sunrise. An old priest tends to the " +
            "candles on the altar.",
            new() { ["south"] = "square" }),
        ["market"] = new("Market Street",
            "Colourful stalls line both sides of the street. A \e[1;33mbaker\e[0m waves a loaf of bread at you.",
            new() { ["west"] = "square", ["east"] = "docks" }),
        ["docks"] = new("The Docks",
            "Gulls cry overhead as sailors load crates onto a creaking galleon. The water is \e[34mdark and cold\e[0m.",
            new() { ["west"] = "market" }),
        ["gate"] = new("South Gate",
            "A heavy portcullis guards the southern road. Two bored \e[31mguards\e[0m lean on their halberds.",
            new() { ["north"] = "square" }),
        ["tavern"] = new("The Prancing Pony",
            "A warm fire crackles in the hearth. Patrons huddle over tankards, trading rumours of dragons in the hills.",
            new() { ["east"] = "square" }),
    };

    private static readonly Dictionary<string, string> DirAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["n"] = "north", ["e"] = "east", ["s"] = "south", ["w"] = "west",
        ["north"] = "north", ["east"] = "east", ["south"] = "south", ["west"] = "west",
    };

    private static readonly string[] Ambient =
    [
        "A cool breeze drifts through the area.",
        "\e[36mA seagull\e[0m squawks loudly somewhere above you.",
        "\e[1;35mGandalf\e[0m tells you, '\e[35mHave you seen my hat?\e[0m'",
        "\e[32m[Gossip]\e[0m Aragorn: \e[1;32manyone want to group for the dragon?\e[0m",
        "The church bells ring in the distance.",
        "\e[33mYou feel a little hungry.\e[0m",
    ];

    private readonly Channel<Func<Task>> _work = Channel.CreateUnbounded<Func<Task>>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _cts = new();
    private readonly Random _rng = new();
    private Timer? _ambientTimer;
    private string _room = "square";
    private int _hp = 100, _mana = 80, _moves = 120;
    private bool _awaitingPassword;
    private int _columns = 80, _rows = 24;
    private volatile bool _connected;
    private StyledLine? _pendingPrompt;

    public DemoSession(Profile profile)
    {
        Profile = profile;
        _ = Task.Run(WorkerLoop);
    }

    public Profile Profile { get; }
    public bool IsConnected => _connected;

    public event EventHandler<StyledLine>? LineAdded;
    public event EventHandler<StyledLine?>? PromptUpdated;
    public event EventHandler? OutputCleared;
    public event EventHandler? Connected;
    public event EventHandler<string?>? Disconnected;
    public event EventHandler<bool>? EchoModeChanged;
    public event EventHandler<string>? StatusChanged;

    public void Connect(string host, int port) => Enqueue(async () =>
    {
        if (_connected) return;
        Status($"Connecting to {host}:{port} (demo)…");
        await Task.Delay(400, _cts.Token);
        _connected = true;
        Connected?.Invoke(this, EventArgs.Empty);
        Status($"Connected to {host}:{port} (demo world)");
        Banner();
        Look();
        Prompt();
        _ambientTimer = new Timer(_ => Enqueue(AmbientTick), null, TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(9));
    });

    public void Disconnect() => Enqueue(() =>
    {
        DoDisconnect("Disconnected by user.");
        return Task.CompletedTask;
    });

    public void SubmitInput(string text) => Enqueue(() => HandleInput(text));

    public void RunScript(string code, ScriptLanguage language) => Enqueue(async () =>
    {
        Echo($"\e[2;36m[{language} script]\e[0m\e[36m {code.ReplaceLineEndings(" ")}\e[0m");
        if (language == ScriptLanguage.ZScript)
            await HandleInput(code.Replace(';', '\n'));
    });

    public void SetWindowSize(int columns, int rows) => Enqueue(() =>
    {
        _columns = columns;
        _rows = rows;
        Status($"NAWS {columns}x{rows}");
        return Task.CompletedTask;
    });

    public void NotifySettingsChanged(SettingItem? item = null) => Enqueue(() =>
    {
        Status(item is null ? "Settings changed" : $"Setting changed: {item.Kind} {item.Name}");
        return Task.CompletedTask;
    });

    public void Dispose()
    {
        _ambientTimer?.Dispose();
        _connected = false;
        _cts.Cancel();
        _work.Writer.TryComplete();
    }

    private void Enqueue(Func<Task> action) => _work.Writer.TryWrite(action);

    private async Task WorkerLoop()
    {
        try
        {
            await foreach (var item in _work.Reader.ReadAllAsync(_cts.Token))
            {
                try { await item(); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { Echo($"\e[1;31m[demo error] {ex.Message}\e[0m"); }
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task HandleInput(string text)
    {
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var cmd = raw.Trim();
            if (_awaitingPassword)
            {
                _awaitingPassword = false;
                EchoModeChanged?.Invoke(this, false);
                Line("");
                Echo(cmd == "secret" ? "\e[1;32mWelcome back, adventurer!\e[0m" : "\e[31mWrong password (hint: secret).\e[0m");
                Prompt();
                continue;
            }

            // Local command echo, appended to the pending prompt like a real terminal would show it.
            var echo = _pendingPrompt?.Clone() ?? new StyledLine { IsLocal = true }; // never mutate a line the UI already has
            _pendingPrompt = null;
            echo.Append(cmd, new TextStyle(new RgbColor(229, 229, 16), RgbColor.Default));
            LineAdded?.Invoke(this, echo);
            if (!_connected)
            {
                Echo("\e[1;31mNot connected.\e[0m Use File › Open Session… to open a session.");
                continue;
            }
            await Execute(cmd);
        }
    }

    private async Task Execute(string cmd)
    {
        var space = cmd.IndexOf(' ');
        var verb = (space < 0 ? cmd : cmd[..space]).ToLowerInvariant();
        var arg = space < 0 ? "" : cmd[(space + 1)..].Trim();

        if (DirAliases.TryGetValue(verb, out var dir))
        {
            if (Rooms[_room].Exits.TryGetValue(dir, out var target))
            {
                _room = target;
                _moves = Math.Max(0, _moves - 1);
                Look();
            }
            else Line("Alas, you cannot go that way.");
            Prompt();
            return;
        }

        switch (verb)
        {
            case "":
                break;
            case "l" or "look":
                Look();
                break;
            case "say":
                Echo($"\e[1;36mYou say, '{arg}'\e[0m");
                break;
            case "who":
                Echo("\e[1;37m-=-=-=-=-=-=- Players Online -=-=-=-=-=-=-\e[0m");
                Echo("\e[32m[ 50 Wizard ]\e[0m Gandalf the Grey \e[2m(AFK)\e[0m");
                Echo("\e[32m[ 42 Ranger ]\e[0m Aragorn, heir of Isildur");
                Echo("\e[32m[  3 Hobbit ]\e[0m Frodo \e[5;31m<PK>\e[0m");
                Echo("3 players online.");
                break;
            case "score":
                Echo($"\e[1mHit points:\e[0m \e[32m{_hp}\e[0m/100   \e[1mMana:\e[0m \e[34m{_mana}\e[0m/80   \e[1mMoves:\e[0m \e[33m{_moves}\e[0m/120");
                Echo($"Your terminal is {_columns}x{_rows}.");
                break;
            case "colors" or "colours":
                Colors();
                break;
            case "links":
                Links();
                break;
            case "spam":
                var n = int.TryParse(arg, out var v) ? Math.Clamp(v, 1, 200_000) : 1000;
                for (var i = 1; i <= n; i++)
                    Echo($"\e[3{i % 7 + 1}mSpam line {i,6}\e[0m of {n}: the quick brown fox jumps over the lazy dog {i % 97} times.");
                break;
            case "clear":
                OutputCleared?.Invoke(this, EventArgs.Empty);
                break;
            case "login" or "password":
                PromptText("Password: ");
                _awaitingPassword = true;
                EchoModeChanged?.Invoke(this, true);
                return;
            case "slow":
                // partial line updated in place, then completed
                for (var i = 0; i <= 5; i++)
                {
                    PromptUpdated?.Invoke(this, DemoAnsi.Parse($"\e[36mLoading{new string('.', i)}\e[0m"));
                    _pendingPrompt = null;
                    await Task.Delay(300, _cts.Token);
                }
                Echo("\e[36mLoading..... done.\e[0m");
                break;
            case "help":
                Help();
                break;
            case "quit":
                Line("Goodbye! Come back soon.");
                DoDisconnect("Connection closed by foreign host.");
                return;
            default:
                Line("Huh? (type 'help' for a list of commands)");
                break;
        }
        Prompt();
    }

    private void Banner()
    {
        Echo("");
        Echo("\e[1;33m      ___  ___  _   _______   \e[0m");
        Echo("\e[1;33m     / _ \\|  \\/  || | | |  _  \\\e[0m");
        Echo("\e[1;33m    / /_\\ \\ .  . || | | | | | |\e[0m    \e[1;37mThe azMUD Demo World\e[0m");
        Echo("\e[1;33m    |  _  | |\\/| || | | | | | |\e[0m    \e[2mNo network involved — this is a fake MUD.\e[0m");
        Echo("\e[1;33m    | | | | |  | || |_| | |/ / \e[0m");
        Echo("\e[1;33m    \\_| |_|_|  |_/ \\___/|___/  \e[0m");
        Echo("");
        Help();
    }

    private void Help()
    {
        var line = DemoAnsi.Parse("\e[1mCommands:\e[0m ");
        foreach (var c in new[] { "look", "north", "east", "south", "west", "who", "score", "colors", "links", "spam 5000", "slow", "login", "clear", "quit" })
        {
            line.Append(c, new TextStyle(new RgbColor(59, 142, 234), RgbColor.Default, TextAttributes.Underline) { Link = c });
            line.Append(" ", TextStyle.Default);
        }
        Emit(line);
    }

    private void Look()
    {
        var room = Rooms[_room];
        Echo($"\e[1;36m{room.Name}\e[0m");
        Echo("   " + room.Description);
        var line = DemoAnsi.Parse("\e[32m[Exits:");
        foreach (var exit in room.Exits.Keys)
        {
            line.Append(" ", new TextStyle(new RgbColor(13, 188, 121), RgbColor.Default));
            line.Append(exit, new TextStyle(new RgbColor(35, 209, 139), RgbColor.Default, TextAttributes.Bold) { Link = exit });
        }
        line.Append("]", new TextStyle(new RgbColor(13, 188, 121), RgbColor.Default));
        Emit(line);
        if (_room == "square") Echo("\e[1;37mA marble fountain\e[0m bubbles cheerfully here.");
    }

    private void Colors()
    {
        var sb = new StringBuilder();
        for (var i = 0; i < 8; i++) sb.Append($"\e[3{i}m 3{i} \e[1;3{i}m1;3{i}\e[0m");
        Echo(sb.ToString());
        sb.Clear();
        for (var i = 0; i < 8; i++) sb.Append($"\e[4{i};37m 4{i} \e[0m");
        Echo(sb.ToString());
        Echo("\e[1mbold\e[0m \e[3mitalic\e[0m \e[4munderline\e[0m \e[9mstrike\e[0m \e[7mreverse\e[0m \e[2mfaint\e[0m \e[5mblink\e[0m \e[1;3;4mall three\e[0m");
        for (var row = 0; row < 6; row++)
        {
            sb.Clear();
            for (var c = 0; c < 36; c++) sb.Append($"\e[48;5;{16 + row * 36 + c}m  ");
            sb.Append("\e[0m");
            Echo(sb.ToString());
        }
        sb.Clear();
        for (var c = 0; c < 64; c++) sb.Append($"\e[38;2;{255 - c * 4};{c * 4};128m█");
        Echo(sb.Append("\e[0m 24-bit").ToString());
    }

    private void Links()
    {
        var line = new StyledLine("Links: ");
        line.Append("https://github.com", new TextStyle(new RgbColor(59, 142, 234), RgbColor.Default, TextAttributes.Underline) { Link = "https://github.com" });
        line.Append("  and a send-link: ", TextStyle.Default);
        line.Append("[look]", new TextStyle(new RgbColor(229, 229, 16), RgbColor.Default) { Link = "look" });
        Emit(line);
    }

    private Task AmbientTick()
    {
        if (!_connected) return Task.CompletedTask;
        _hp = Math.Min(100, _hp + _rng.Next(0, 3));
        Echo(Ambient[_rng.Next(Ambient.Length)]);
        Prompt();
        return Task.CompletedTask;
    }

    private void DoDisconnect(string reason)
    {
        if (!_connected) return;
        _connected = false;
        _ambientTimer?.Dispose();
        _ambientTimer = null;
        _pendingPrompt = null;
        PromptUpdated?.Invoke(this, null);
        Disconnected?.Invoke(this, reason);
        Status(reason);
    }

    private void Prompt() =>
        PromptText($"\e[32m<\e[1;32m{_hp}hp \e[1;34m{_mana}m \e[1;33m{_moves}mv\e[0;32m>\e[0m ");

    private void PromptText(string ansi)
    {
        _pendingPrompt = DemoAnsi.Parse(ansi);
        PromptUpdated?.Invoke(this, _pendingPrompt);
    }

    private void Line(string text) => Emit(new StyledLine(text));

    private void Echo(string ansi) => Emit(DemoAnsi.Parse(ansi));

    private void Emit(StyledLine line)
    {
        // A MUD prompt is not newline-terminated; new output completes it and it stays in the scrollback.
        if (_pendingPrompt is { } prompt)
        {
            _pendingPrompt = null;
            LineAdded?.Invoke(this, prompt);
        }
        LineAdded?.Invoke(this, line);
    }

    private void Status(string text) => StatusChanged?.Invoke(this, text);
}
