using System.Text;
using AzMud.Client.Net;

namespace AzMud.App.Tests.Support;

/// <summary>
/// A scripted MUD with an Aardwolf-style login, behind an <see cref="InMemoryTransport"/> per connection:
/// <c>What be thy name, adventurer? </c> (GA), then IAC WILL ECHO and <c>Password: </c> (GA), then IAC WONT ECHO, a
/// "welcome back", the MOTD and <c>[ Press Return to continue ]</c> (GA), then the game (<c>&lt;100hp 50mn&gt;</c> prompts; every
/// command is answered with "You typed: …"). A wrong password is refused and the connection closed.
/// </summary>
public sealed class LoginMud
{
    private const byte Iac = 255, Sb = 250, Se = 240, Will = 251, Wont = 252, Do = 253, Dont = 254, Ga = 249, Echo = 1;

    private readonly object _gate = new();
    private readonly List<string> _received = new();

    public LoginMud(string character = "Zugg", string password = "s3cr3t!pw")
    {
        Character = character;
        Password = password;
    }

    public string Character { get; }
    public string Password { get; }

    /// <summary>Connections served so far.</summary>
    public int Connections { get; private set; }

    /// <summary>Successful logins so far.</summary>
    public int Logins { get; private set; }

    /// <summary>The current connection's transport.</summary>
    public InMemoryTransport? Transport { get; private set; }

    /// <summary>Every line received, in order (all connections).</summary>
    public IReadOnlyList<string> Received
    {
        get
        {
            lock (_gate) return _received.ToList();
        }
    }

    /// <summary>Transport factory for the client sessions.</summary>
    public ITransport CreateTransport()
    {
        var transport = new InMemoryTransport();
        Transport = transport;
        Connections++;
        _ = Task.Run(() => ServeAsync(transport));
        return transport;
    }

    private async Task ServeAsync(InMemoryTransport t)
    {
        var reader = new LineReader(t);
        Send(t, "\r\nWelcome to the Test Wolf MUD!\r\n\r\n");
        Prompt(t, "What be thy name, adventurer? ");
        var name = await Next(reader);
        if (name is null) return;
        t.ServerSend([Iac, Will, Echo]);
        Prompt(t, "Password: ");
        var password = await Next(reader);
        if (password is null) return;
        t.ServerSend([Iac, Wont, Echo]);
        if (!string.Equals(name, Character, StringComparison.OrdinalIgnoreCase) || password != Password)
        {
            Send(t, "\r\nWrong password.\r\n");
            await Task.Delay(20);
            t.ServerClose();
            return;
        }
        Logins++;
        Send(t, $"\r\nWelcome back, {Character}. Last login from 127.0.0.1.\r\n");
        Send(t, "There are 2 new notes.\r\n\r\n");
        Prompt(t, "[ Press Return to continue ]");
        if (await Next(reader) is null) return;
        Send(t, "You are standing in the Grand City of Aylor recall room.\r\n");
        Prompt(t, "<100hp 50mn> ");
        while (await Next(reader) is { } command)
        {
            Send(t, $"You typed: {command}\r\n");
            Prompt(t, "<100hp 50mn> ");
        }
    }

    private async Task<string?> Next(LineReader reader)
    {
        var line = await reader.ReadLineAsync();
        if (line is not null)
            lock (_gate) _received.Add(line);
        return line;
    }

    private static void Send(InMemoryTransport t, string text) => t.ServerSend(Encoding.UTF8.GetBytes(text));

    private static void Prompt(InMemoryTransport t, string text) => t.ServerSend([.. Encoding.UTF8.GetBytes(text), Iac, Ga]);

    /// <summary>Reads the client's command lines from what it wrote (telnet negotiation skipped).</summary>
    private sealed class LineReader(InMemoryTransport t)
    {
        private int _consumed, _state; // 0 data, 1 after IAC, 2 option byte, 3 in SB, 4 SB after IAC
        private readonly List<byte> _line = new();

        public async Task<string?> ReadLineAsync()
        {
            while (!t.IsDisposed)
            {
                var written = t.Written;
                for (; _consumed < written.Length; _consumed++)
                {
                    var b = written[_consumed];
                    switch (_state)
                    {
                        case 0:
                            if (b == Iac) _state = 1;
                            else if (b == '\n')
                            {
                                var text = Encoding.UTF8.GetString(_line.ToArray()).TrimEnd('\r');
                                _line.Clear();
                                _consumed++;
                                return text;
                            }
                            else _line.Add(b);
                            break;
                        case 1:
                            _state = b switch { Iac => 0, Sb => 3, Will or Wont or Do or Dont => 2, _ => 0 };
                            if (b == Iac) _line.Add(b);
                            break;
                        case 2:
                            _state = 0;
                            break;
                        case 3:
                            if (b == Iac) _state = 4;
                            break;
                        case 4:
                            _state = b == Se ? 0 : 3;
                            break;
                    }
                }
                await Task.Delay(5);
            }
            return null;
        }
    }
}
