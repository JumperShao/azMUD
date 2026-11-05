using System.Text;
using AzMud.Client.Telnet;

namespace AzMud.Client.Tests.Telnet;

/// <summary>Wraps a <see cref="TelnetSession"/> and records everything it reports.</summary>
internal sealed class TelnetProbe
{
    public const byte IAC = TelnetCommand.IAC, WILL = TelnetCommand.WILL, WONT = TelnetCommand.WONT,
        DO = TelnetCommand.DO, DONT = TelnetCommand.DONT, SB = TelnetCommand.SB, SE = TelnetCommand.SE,
        GA = TelnetCommand.GA, EOR = TelnetCommand.EOR;

    public TelnetProbe(TelnetSessionOptions? options = null, bool secure = false)
    {
        Session = new TelnetSession(options, secure);
        Session.DataReceived += d => Data.AddRange(d.ToArray());
        Session.Output += b => Output.AddRange(b);
        Session.PromptMarkerReceived += c => Events.Add($"prompt:{TelnetCommand.Name(c)}@{Data.Count}");
        Session.CommandReceived += c => Events.Add($"cmd:{TelnetCommand.Name(c)}");
        Session.EchoChanged += e => Events.Add($"echo:{e}");
        Session.GmcpReceived += m => Gmcp.Add(m);
        Session.MsdpReceived += (n, v) => Msdp.Add((n, v));
        Session.MsspReceived += d => Mssp.Add(d);
        Session.CharsetNegotiated += c => Events.Add($"charset:{c}");
        Session.CompressionChanged += c => Events.Add($"compress:{c}");
        Session.ProtocolError += e => Errors.Add(e);
        Session.SubnegotiationReceived += (o, p) => Events.Add($"sb:{o}:{p.Length}");
    }

    public TelnetSession Session { get; }
    public List<byte> Data { get; } = new();
    public List<byte> Output { get; } = new();
    public List<string> Events { get; } = new();
    public List<string> Errors { get; } = new();
    public List<GmcpMessage> Gmcp { get; } = new();
    public List<(string Name, MsdpValue Value)> Msdp { get; } = new();
    public List<IReadOnlyDictionary<string, IReadOnlyList<string>>> Mssp { get; } = new();

    public string Text => Encoding.Latin1.GetString(Data.ToArray());

    public void Receive(params byte[] bytes) => Session.Receive(bytes);

    public void Receive(string text) => Session.Receive(Encoding.Latin1.GetBytes(text));

    /// <summary>Returns and clears the output recorded so far.</summary>
    public byte[] TakeOutput()
    {
        var o = Output.ToArray();
        Output.Clear();
        return o;
    }

    public static byte[] Bytes(params object[] parts)
    {
        var list = new List<byte>();
        foreach (var p in parts)
        {
            switch (p)
            {
                case byte b: list.Add(b); break;
                case int i: list.Add((byte)i); break;
                case string s: list.AddRange(Encoding.Latin1.GetBytes(s)); break;
                case byte[] a: list.AddRange(a); break;
                default: throw new ArgumentException(p.GetType().Name);
            }
        }
        return list.ToArray();
    }
}
