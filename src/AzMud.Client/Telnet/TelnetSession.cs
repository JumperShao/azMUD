using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace AzMud.Client.Telnet;

/// <summary>
/// Sans-IO telnet protocol engine. Feed received bytes to <see cref="Receive"/>; application data,
/// prompt markers and out-of-band messages are reported through events (in stream order), and bytes
/// that must be transmitted are reported through <see cref="Output"/>.
/// </summary>
/// <remarks>
/// Handles IAC escaping, RFC 1143 option negotiation, ECHO, SGA, NAWS, TTYPE/MTTS, CHARSET, EOR/GA,
/// MCCP2 and legacy MCCP1 (inbound compression, including a compressed stream that begins or ends
/// mid-buffer; v2 is preferred when both are offered),
/// MCCP3 (outbound compression), GMCP, MSDP and MSSP. Not thread-safe: use from one thread.
/// </remarks>
public sealed class TelnetSession : IDisposable
{
    private enum State : byte { Data, Iac, Negotiate, SubOption, SubData, SubIac }

    private const byte TtypeIs = 0, TtypeSend = 1;
    private const byte CharsetRequest = 1, CharsetAccepted = 2, CharsetRejected = 3;
    private static readonly byte[] EscapedIac = [TelnetCommand.IAC];
    private const byte Gt = (byte)'>', Space = (byte)' ';
    private const byte Esc = 0x1B, Bracket = (byte)'[';

    private readonly TelnetSessionOptions _options;
    private readonly bool _isSecure;
    private readonly List<byte> _sub = new();
    private readonly ByteSpanHandler _parseDecompressed;

    private State _state;
    private byte _verb;
    private byte _subOption;
    private bool _subOverflow;
    private bool _startCompression;
    private ZlibInflater? _inflater;
    private byte _compressionOption;
    private ZlibDeflater? _deflater;
    private int _ttypeIndex;
    // A trailing "> " (and any ANSI SGR codes that follow it) withheld from DataReceived until we see what follows.
    private readonly byte[] _held = new byte[64];
    private int _heldCount;
    private int _heldMarkerLength; // bytes of _held that are the marker itself; the rest is trailing ANSI to keep
    private bool _disposed;

    public TelnetSession(TelnetSessionOptions? options = null, bool isSecure = false)
    {
        _options = options ?? new TelnetSessionOptions();
        _isSecure = isSecure;
        Negotiator = new TelnetOptionNegotiator(Accept, SendNegotiation, OnOptionChanged);
        Negotiator.ProtocolError += m => ProtocolError?.Invoke(m);
        _parseDecompressed = span => Parse(span, fromCompressedStream: true);
        GmcpSupports = [.. _options.GmcpSupports];
    }

    /// <summary>
    /// The GMCP packages announced by the handshake (<c>"Package version"</c>, Core.Supports.Set). After the handshake
    /// it follows what was sent: <see cref="SendGmcp"/> of <c>Core.Supports.Set</c>, <c>.Add</c> or <c>.Remove</c>
    /// updates it, so it always lists what the server was told.
    /// </summary>
    public List<string> GmcpSupports { get; set; }

    /// <summary>
    /// Called when the server enables GMCP, before the default handshake (Core.Hello, Core.Supports.Set). Returning true
    /// means the handshake was done by someone else (cMUD: a "Trigger on Prompt" GMCP trigger on <c>core.hello</c>)
    /// and the default one is not sent.
    /// </summary>
    public Func<bool>? OverrideGmcpHandshake { get; set; }

    /// <summary>
    /// Consulted when the server offers (WILL, <see cref="OptionSide.Remote"/>) or asks for (DO,
    /// <see cref="OptionSide.Local"/>) an option with no built-in handling that is not in
    /// <see cref="TelnetSessionOptions.ExtraOptions"/>; true agrees to it. <see cref="ClientSession"/> uses it to accept an
    /// option that an enabled Telnet trigger listens to. Not consulted while
    /// <see cref="TelnetSessionOptions.EnableNegotiation"/> is off.
    /// </summary>
    public Func<byte, OptionSide, bool>? AcceptUnknownOption { get; set; }

    /// <summary>The default GMCP handshake (Core.Hello, Core.Supports.Set) was sent.</summary>
    public event Action? GmcpHandshakeSent;

    /// <summary>Application data (already unescaped and decompressed). The span is only valid during the call.</summary>
    public event ByteSpanHandler? DataReceived;

    /// <summary>IAC GA or IAC EOR was received: the text since the last newline is a prompt. Argument is the command byte.</summary>
    public event Action<byte>? PromptMarkerReceived;

    /// <summary>Any other telnet command (NOP, AYT, BRK, ...).</summary>
    public event Action<byte>? CommandReceived;

    /// <summary>The server started (true) or stopped (false) echoing: true means the user is typing a password.</summary>
    public event Action<bool>? EchoChanged;

    /// <summary>An option was enabled or disabled on a side.</summary>
    public event Action<byte, OptionSide, bool>? OptionChanged;

    public event Action<GmcpMessage>? GmcpReceived;

    /// <summary>One top-level MSDP variable and its value.</summary>
    public event Action<string, MsdpValue>? MsdpReceived;

    public event Action<IReadOnlyDictionary<string, IReadOnlyList<string>>>? MsspReceived;

    /// <summary>A character set was agreed via the CHARSET option. Argument is the charset name as offered.</summary>
    public event Action<string>? CharsetNegotiated;

    /// <summary>Inbound (MCCP2/MCCP1) compression started (true) or ended (false).</summary>
    public event Action<bool>? CompressionChanged;

    /// <summary>A subnegotiation for an option this class does not interpret (e.g. MXP, NEW-ENVIRON).</summary>
    public event Action<byte, byte[]>? SubnegotiationReceived;

    /// <summary>Bytes to write to the network, in order.</summary>
    public event Action<byte[]>? Output;

    /// <summary>A malformed or unexpected sequence was received (diagnostic only; parsing continues).</summary>
    public event Action<string>? ProtocolError;

    public TelnetOptionNegotiator Negotiator { get; }

    /// <summary>True while the server echoes our input (password mode).</summary>
    public bool ServerEchoes => Negotiator.IsEnabled(TelnetOption.Echo, OptionSide.Remote);

    /// <summary>True while inbound data is MCCP-compressed.</summary>
    public bool IsCompressing => _inflater is not null;

    /// <summary>True while outbound data is MCCP3-compressed.</summary>
    public bool IsOutboundCompressed => _deflater is not null;

    public int WindowWidth { get; private set; } = 80;
    public int WindowHeight { get; private set; } = 24;

    public bool IsEnabled(byte option, OptionSide side) => Negotiator.IsEnabled(option, side);

    /// <summary>The MTTS bit vector reported to the server.</summary>
    public int MttsValue => (int)(_options.Mtts | (_isSecure ? MttsFlags.Ssl : 0) | (_options.EnableNewEnviron ? MttsFlags.Mnes : 0));

    // ------------------------------------------------------------------ receive

    /// <summary>Processes bytes received from the network.</summary>
    public void Receive(ReadOnlySpan<byte> data)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        while (!data.IsEmpty)
        {
            if (_inflater is null)
            {
                data = data[Parse(data, fromCompressedStream: false)..];
                continue;
            }

            int consumed;
            try
            {
                consumed = _inflater.Inflate(data, _parseDecompressed);
            }
            catch (InvalidDataException ex)
            {
                ProtocolError?.Invoke($"MCCP decompression failed: {ex.Message}");
                EndCompression();
                Negotiator.Request(_compressionOption, OptionSide.Remote, enable: false);
                return; // the rest of this buffer is undecodable
            }
            data = data[consumed..];
            if (_inflater.IsFinished) EndCompression();
        }
    }

    /// <summary>Parses raw telnet bytes; returns the number consumed (stops early when compression starts).</summary>
    private int Parse(ReadOnlySpan<byte> data, bool fromCompressedStream)
    {
        var runStart = -1;
        for (var i = 0; i < data.Length; i++)
        {
            var b = data[i];
            switch (_state)
            {
                case State.Data:
                    if (b == TelnetCommand.IAC)
                    {
                        FlushRun(data, ref runStart, i);
                        _state = State.Iac;
                    }
                    else if (runStart < 0)
                    {
                        runStart = i;
                    }
                    break;

                case State.Iac:
                    _state = State.Data;
                    switch (b)
                    {
                        case TelnetCommand.IAC:
                            FlushHeld();
                            DataReceived?.Invoke(EscapedIac);
                            break;
                        case TelnetCommand.WILL or TelnetCommand.WONT or TelnetCommand.DO or TelnetCommand.DONT:
                            FlushHeld();
                            _verb = b;
                            _state = State.Negotiate;
                            break;
                        case TelnetCommand.SB:
                            FlushHeld();
                            _state = State.SubOption;
                            break;
                        case TelnetCommand.GA or TelnetCommand.EOR:
                            if (b == TelnetCommand.GA && _heldMarkerLength > 0)
                                DropHeldMarker(); // "> " before IAC GA: drop it, keep the ANSI codes that followed it
                            else
                                FlushHeld();
                            PromptMarkerReceived?.Invoke(b);
                            break;
                        case TelnetCommand.SE:
                            FlushHeld();
                            ProtocolError?.Invoke("Stray IAC SE");
                            break;
                        default:
                            FlushHeld();
                            CommandReceived?.Invoke(b);
                            break;
                    }
                    break;

                case State.Negotiate:
                    _state = State.Data;
                    if (_options.EnableNegotiation) Negotiator.Receive(_verb, b); // off: parsed and ignored (cMUD "Telnet Options")
                    break;

                case State.SubOption:
                    _subOption = b;
                    _sub.Clear();
                    _subOverflow = false;
                    _state = State.SubData;
                    break;

                case State.SubData:
                    if (b == TelnetCommand.IAC)
                    {
                        _state = State.SubIac;
                    }
                    else if (b == TelnetCommand.SE && _subOption == TelnetOption.Mccp1 && _sub is [TelnetCommand.WILL])
                    {
                        // MCCP v1's start marker is the malformed "IAC SB 85 WILL SE" (no IAC before SE).
                        _state = State.Data;
                        if (FinishSubnegotiation(fromCompressedStream)) return i + 1;
                    }
                    else
                    {
                        AppendSub(b);
                    }
                    break;

                case State.SubIac:
                    if (b == TelnetCommand.IAC)
                    {
                        AppendSub(b);
                        _state = State.SubData;
                    }
                    else if (b == TelnetCommand.SE)
                    {
                        _state = State.Data;
                        if (FinishSubnegotiation(fromCompressedStream)) return i + 1;
                    }
                    else
                    {
                        // IAC <command> inside a subnegotiation: the SB was never terminated. Abandon it
                        // and process the command normally.
                        ProtocolError?.Invoke($"Unterminated subnegotiation for {TelnetOption.Name(_subOption)}");
                        _state = State.Iac;
                        i--;
                    }
                    break;
            }
        }
        FlushRun(data, ref runStart, data.Length);
        return data.Length;
    }

    /// <summary>Handles a completed subnegotiation; returns true if inbound compression starts after it.</summary>
    private bool FinishSubnegotiation(bool fromCompressedStream)
    {
        HandleSubnegotiation();
        if (!_startCompression) return false;
        _startCompression = false;
        if (fromCompressedStream) return false; // cannot nest compressed streams
        StartCompression();
        return true;
    }

    private void FlushRun(ReadOnlySpan<byte> data, ref int runStart, int end)
    {
        if (runStart < 0) return;
        EmitData(data[runStart..end]);
        runStart = -1;
    }

    /// <summary>Sends bytes held back from the previous data run before anything that follows them.</summary>
    private void FlushHeld()
    {
        if (_heldCount == 0) return;
        DataReceived?.Invoke(_held.AsSpan(0, _heldCount));
        _heldCount = 0;
        _heldMarkerLength = 0;
    }

    /// <summary>IAC GA arrived: emit the held bytes except the leading "&gt; " marker.</summary>
    private void DropHeldMarker()
    {
        if (_heldCount > _heldMarkerLength)
            DataReceived?.Invoke(_held.AsSpan(_heldMarkerLength, _heldCount - _heldMarkerLength));
        _heldCount = 0;
        _heldMarkerLength = 0;
    }

    /// <summary>
    /// Emits application data. With <see cref="TelnetSessionOptions.StripGaPromptMarker"/> on, a trailing "&gt; " is
    /// withheld: IAC GA drops it, anything else (including EOR) sends it on. ANSI SGR codes directly after the marker
    /// (e.g. "&gt; \u001b[0m") are held with it and sent back on GA, so a coloured marker is stripped too. Holding
    /// across <see cref="Receive"/> calls also catches a prompt split between packets.
    /// </summary>
    private void EmitData(ReadOnlySpan<byte> data)
    {
        if (!_options.StripGaPromptMarker)
        {
            if (!data.IsEmpty) DataReceived?.Invoke(data);
            return;
        }
        FlushHeld(); // a held marker was not followed by GA

        // Look at the tail of this run: skip any trailing ANSI SGR sequences, then see if a "> " sits before them.
        var tail = data.Length;
        while (tail > 0 && data[tail - 1] == (byte)'m') // SGR ends in 'm'
        {
            var esc = tail - 1;
            while (esc > 0 && data[esc - 1] != Esc) esc--;
            if (esc == 0 || esc >= tail - 1 || data[esc] != Bracket || esc + 2 > tail - 1) break;
            tail = esc - 1; // move the end before this ESC[...m sequence
        }
        if (tail >= 2 && data[tail - 2] == Gt && data[tail - 1] == Space)
        {
            var keep = data[tail..]; // ANSI codes after the marker (re-emitted on GA)
            var heldLen = 2 + keep.Length;
            if (heldLen <= _held.Length)
            {
                _held[0] = Gt;
                _held[1] = Space;
                keep.CopyTo(_held.AsSpan(2));
                _heldCount = heldLen;
                _heldMarkerLength = 2;
                data = data[..(tail - 2)];
            }
            // If the tail is larger than the buffer, leave the data untouched rather than truncate it.
        }
        if (!data.IsEmpty) DataReceived?.Invoke(data);
    }

    private void AppendSub(byte b)
    {
        if (_sub.Count < _options.MaxSubnegotiationLength) _sub.Add(b);
        else if (!_subOverflow)
        {
            _subOverflow = true;
            ProtocolError?.Invoke($"Subnegotiation for {TelnetOption.Name(_subOption)} exceeded {_options.MaxSubnegotiationLength} bytes; truncated");
        }
    }

    private void HandleSubnegotiation()
    {
        var payload = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_sub);
        switch (_subOption)
        {
            case TelnetOption.TerminalType when payload.Length > 0 && payload[0] == TtypeSend:
                if (IsEnabled(TelnetOption.TerminalType, OptionSide.Local)) SendTerminalType();
                break;
            case TelnetOption.NewEnviron when payload.Length > 0 && payload[0] == EnvSend:
                if (IsEnabled(TelnetOption.NewEnviron, OptionSide.Local)) SendEnvironment(payload[1..]);
                break;
            case TelnetOption.Charset when payload.Length > 0 && _options.EnableNegotiation:
                HandleCharset(payload);
                break;
            case TelnetOption.Mccp2 or TelnetOption.Mccp1:
                if (IsEnabled(_subOption, OptionSide.Remote) && _inflater is null) _startCompression = true;
                break;
            case TelnetOption.Gmcp:
                GmcpReceived?.Invoke(GmcpMessage.Parse(payload));
                break;
            case TelnetOption.Msdp:
                foreach (var (name, value) in MsdpCodec.Parse(payload))
                    MsdpReceived?.Invoke(name, value);
                break;
            case TelnetOption.Mssp:
                MsspReceived?.Invoke(MsspCodec.Parse(payload));
                break;
            default:
                SubnegotiationReceived?.Invoke(_subOption, payload.ToArray());
                break;
        }
    }

    private void HandleCharset(ReadOnlySpan<byte> payload)
    {
        if (payload[0] != CharsetRequest) return; // ACCEPTED/REJECTED replies to requests we never make
        var body = payload[1..];
        var ttable = "[TTABLE]"u8;
        if (body.StartsWith(ttable)) body = body.Length > ttable.Length ? body[(ttable.Length + 1)..] : [];
        if (body.IsEmpty)
        {
            SendSubnegotiation(TelnetOption.Charset, [CharsetRejected]);
            return;
        }

        var separator = (char)body[0];
        var offered = Encoding.ASCII.GetString(body[1..]).Split(separator, StringSplitOptions.RemoveEmptyEntries);
        string? chosen = null;
        foreach (var wanted in _options.AcceptedCharsets)
        {
            chosen = offered.FirstOrDefault(o => CharsetEquals(o, wanted));
            if (chosen is not null) break;
        }

        if (chosen is null)
        {
            SendSubnegotiation(TelnetOption.Charset, [CharsetRejected]);
            return;
        }

        var reply = new byte[1 + chosen.Length];
        reply[0] = CharsetAccepted;
        Encoding.ASCII.GetBytes(chosen, reply.AsSpan(1));
        SendSubnegotiation(TelnetOption.Charset, reply);
        CharsetNegotiated?.Invoke(chosen);
    }

    private static bool CharsetEquals(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string name) => name.Trim().Replace("-", "").Replace("_", "");

    // ------------------------------------------------------------------ compression

    private void StartCompression()
    {
        _compressionOption = _subOption;
        _inflater = new ZlibInflater();
        CompressionChanged?.Invoke(true);
    }

    private void EndCompression()
    {
        if (_inflater is null) return;
        _inflater.Dispose();
        _inflater = null;
        CompressionChanged?.Invoke(false);
    }

    // ------------------------------------------------------------------ negotiation policy

    /// <summary>
    /// True for options with built-in handling: <see cref="AcceptBuiltIn"/> (and the options' <c>Enable*</c> switches)
    /// decides for them on both sides; <see cref="TelnetSessionOptions.ExtraOptions"/> and
    /// <see cref="AcceptUnknownOption"/> only apply to the others.
    /// </summary>
    public static bool HasBuiltInHandling(byte option) => option is TelnetOption.Echo or TelnetOption.SuppressGoAhead
        or TelnetOption.TerminalType or TelnetOption.NewEnviron or TelnetOption.Naws or TelnetOption.Charset or TelnetOption.EndOfRecord
        or TelnetOption.Mccp1 or TelnetOption.Mccp2 or TelnetOption.Mccp3 or TelnetOption.Gmcp or TelnetOption.Msdp
        or TelnetOption.Mssp or TelnetOption.Msp or TelnetOption.Mxp;

    private bool Accept(byte option, OptionSide side) => HasBuiltInHandling(option)
        ? AcceptBuiltIn(option, side)
        : _options.ExtraOptions.Contains(option) || AcceptUnknownOption?.Invoke(option, side) == true;

    private bool AcceptBuiltIn(byte option, OptionSide side) => side == OptionSide.Remote
        ? option switch
        {
            TelnetOption.Echo or TelnetOption.SuppressGoAhead => true,
            TelnetOption.EndOfRecord => _options.EnableEndOfRecord,
            TelnetOption.Mccp2 => _options.EnableMccp2,
            // v1 only when v2 is not (being) negotiated; see OnOptionChanged for the reverse order.
            TelnetOption.Mccp1 => _options.EnableMccp1 && !IsEnabled(TelnetOption.Mccp2, OptionSide.Remote),
            TelnetOption.Mccp3 => _options.EnableMccp3,
            TelnetOption.Gmcp => _options.EnableGmcp,
            TelnetOption.Msdp => _options.EnableMsdp,
            TelnetOption.Mssp => _options.EnableMssp,
            TelnetOption.Charset => _options.EnableCharset,
            TelnetOption.Mxp => _options.EnableMxp,
            TelnetOption.Msp => _options.EnableMsp,
            _ => false,
        }
        : option switch
        {
            TelnetOption.SuppressGoAhead => true,
            TelnetOption.TerminalType => _options.EnableTerminalType,
            TelnetOption.NewEnviron => _options.EnableNewEnviron,
            TelnetOption.Naws => _options.EnableNaws,
            TelnetOption.Charset => _options.EnableCharset,
            TelnetOption.Mxp => _options.EnableMxp,
            _ => false,
        };

    private void OnOptionChanged(byte option, OptionSide side, bool enabled)
    {
        switch (option, side)
        {
            case (TelnetOption.Echo, OptionSide.Remote):
                EchoChanged?.Invoke(enabled);
                break;
            case (TelnetOption.Naws, OptionSide.Local) when enabled:
                SendWindowSize();
                break;
            case (TelnetOption.TerminalType, OptionSide.Local):
                _ttypeIndex = 0;
                break;
            case (TelnetOption.Mccp2, OptionSide.Remote) when enabled && IsEnabled(TelnetOption.Mccp1, OptionSide.Remote):
                Negotiator.Request(TelnetOption.Mccp1, OptionSide.Remote, enable: false); // prefer v2
                break;
            case (TelnetOption.Gmcp, OptionSide.Remote) when enabled:
                SendGmcpHandshake();
                break;
            case (TelnetOption.Mccp3, OptionSide.Remote):
                if (enabled && _deflater is null)
                {
                    SendSubnegotiation(TelnetOption.Mccp3, []);
                    _deflater = new ZlibDeflater();
                }
                else if (!enabled && _deflater is not null)
                {
                    var tail = _deflater.Finish();
                    _deflater = null;
                    if (tail.Length > 0) Output?.Invoke(tail);
                }
                break;
        }
        OptionChanged?.Invoke(option, side, enabled);
    }

    private const byte EnvIs = 0, EnvSend = 1, EnvVar = 0, EnvValue = 1, EnvEsc = 2, EnvUserVar = 3;

    /// <summary>The variables MNES defines, as azMUD reports them.</summary>
    internal IReadOnlyList<(string Name, string Value)> EnvironmentVariables() =>
    [
        ("CLIENT_NAME", _options.ClientName),
        ("CLIENT_VERSION", _options.ClientVersion),
        ("TERMINAL_TYPE", _options.TerminalType),
        ("MTTS", MttsValue.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ("CHARSET", (_options.Mtts & MttsFlags.Utf8) != 0 ? "UTF-8" : "ASCII"),
    ];

    /// <summary>
    /// NEW-ENVIRON SEND: <c>IS</c> with the variables asked for (all of them when the list is empty). A name azMUD does not
    /// know is answered with no value, as RFC 1572 says.
    /// </summary>
    private void SendEnvironment(ReadOnlySpan<byte> request)
    {
        var known = EnvironmentVariables();
        var asked = new List<(byte Kind, string Name)>();
        for (var i = 0; i < request.Length;)
        {
            var kind = request[i++];
            if (kind is not (EnvVar or EnvUserVar)) continue;
            var name = new StringBuilder();
            while (i < request.Length && request[i] is not (EnvVar or EnvUserVar))
            {
                if (request[i] == EnvEsc && i + 1 < request.Length) i++;
                name.Append((char)request[i++]);
            }
            asked.Add((kind, name.ToString()));
        }
        var reply = new List<byte> { EnvIs };
        void Add(byte kind, string name, string? value)
        {
            reply.Add(kind);
            AddEscaped(name);
            if (value is null) return;
            reply.Add(EnvValue);
            AddEscaped(value);
        }
        void AddEscaped(string text)
        {
            foreach (var b in Encoding.UTF8.GetBytes(text))
            {
                if (b is EnvVar or EnvValue or EnvEsc or EnvUserVar) reply.Add(EnvEsc);
                reply.Add(b);
            }
        }
        if (asked.Count == 0 || asked.All(a => a.Name.Length == 0))
            foreach (var (name, value) in known) Add(EnvVar, name, value);
        else
            foreach (var (kind, name) in asked)
                Add(kind, name, known.FirstOrDefault(k => string.Equals(k.Name, name, StringComparison.Ordinal)).Value);
        SendSubnegotiation(TelnetOption.NewEnviron, reply.ToArray());
    }

    private void SendTerminalType()
    {
        var name = Math.Min(_ttypeIndex, 2) switch
        {
            0 => _options.ClientName.ToUpperInvariant(), // MTTS: the client name in upper case
            1 => _options.TerminalType,
            _ => $"MTTS {MttsValue}",
        };
        // Sequence: client, terminal, MTTS, MTTS (repeat = end of list), then start over.
        _ttypeIndex = _ttypeIndex >= 3 ? 0 : _ttypeIndex + 1;
        var payload = new byte[1 + name.Length];
        payload[0] = TtypeIs;
        Encoding.ASCII.GetBytes(name, payload.AsSpan(1));
        SendSubnegotiation(TelnetOption.TerminalType, payload);
    }

    /// <summary>The Core.Hello payload: <c>{"client":"azMUD","version":"0.1.0"}</c>.</summary>
    public string GmcpHelloJson => Json(w =>
    {
        w.WriteStartObject();
        w.WriteString("client", _options.ClientName);
        w.WriteString("version", _options.ClientVersion);
        w.WriteEndObject();
    });

    /// <summary>A JSON array of strings (the payload of Core.Supports.Set/Add/Remove).</summary>
    public static string JsonArray(IEnumerable<string> items) => Json(w =>
    {
        w.WriteStartArray();
        foreach (var s in items) w.WriteStringValue(s);
        w.WriteEndArray();
    });

    private void SendGmcpHandshake()
    {
        var supports = GmcpSupports.ToList();
        GmcpSupports = []; // from now on: what the server was told (an override's own Core.Supports.Set, say)
        if (OverrideGmcpHandshake?.Invoke() == true) return;
        SendGmcp("Core.Hello", GmcpHelloJson);
        if (supports.Count > 0) SendGmcp("Core.Supports.Set", JsonArray(supports));
        GmcpHandshakeSent?.Invoke();
    }

    /// <summary>Keeps <see cref="GmcpSupports"/> in step with a Core.Supports message being sent.</summary>
    private void TrackGmcpSupports(string package, string? json)
    {
        var verb = package.Trim();
        if (!verb.StartsWith("Core.Supports.", StringComparison.OrdinalIgnoreCase)) return;
        verb = verb["Core.Supports.".Length..];
        var items = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(json ?? "[]");
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
                foreach (var e in doc.RootElement.EnumerateArray())
                    if (e.ValueKind == JsonValueKind.String && e.GetString()?.Trim() is { Length: > 0 } item) items.Add(item);
        }
        catch (JsonException)
        {
            return;
        }
        if (verb.Equals("Set", StringComparison.OrdinalIgnoreCase)) GmcpSupports = AzMud.Client.Gmcp.GmcpModules.Merge([], items, []);
        else if (verb.Equals("Add", StringComparison.OrdinalIgnoreCase)) GmcpSupports = AzMud.Client.Gmcp.GmcpModules.Merge(GmcpSupports, items, []);
        else if (verb.Equals("Remove", StringComparison.OrdinalIgnoreCase)) GmcpSupports = AzMud.Client.Gmcp.GmcpModules.Merge(GmcpSupports, [], items);
    }

    private static string Json(Action<Utf8JsonWriter> write)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms)) write(w);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    // ------------------------------------------------------------------ send

    /// <summary>Sends application data, escaping IAC bytes.</summary>
    public void SendData(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) return;
        var iacs = data.Count(TelnetCommand.IAC);
        if (iacs == 0)
        {
            Transmit(data.ToArray());
            return;
        }
        var escaped = new byte[data.Length + iacs];
        var j = 0;
        foreach (var b in data)
        {
            escaped[j++] = b;
            if (b == TelnetCommand.IAC) escaped[j++] = TelnetCommand.IAC;
        }
        Transmit(escaped);
    }

    /// <summary>Sends IAC &lt;command&gt; (e.g. NOP, AYT, GA).</summary>
    public void SendCommand(byte command) => Transmit([TelnetCommand.IAC, command]);

    /// <summary>Sends IAC SB option payload IAC SE, escaping IAC bytes within the payload.</summary>
    public void SendSubnegotiation(byte option, ReadOnlySpan<byte> payload)
    {
        var buffer = new List<byte>(payload.Length + 6) { TelnetCommand.IAC, TelnetCommand.SB, option };
        foreach (var b in payload)
        {
            buffer.Add(b);
            if (b == TelnetCommand.IAC) buffer.Add(TelnetCommand.IAC);
        }
        buffer.Add(TelnetCommand.IAC);
        buffer.Add(TelnetCommand.SE);
        Transmit(buffer.ToArray());
    }

    /// <summary>
    /// Requests that <paramref name="option"/> be enabled or disabled on a side (RFC 1143 semantics). Returns false (and
    /// sends nothing) while <see cref="TelnetSessionOptions.EnableNegotiation"/> is off.
    /// </summary>
    public bool RequestOption(byte option, OptionSide side, bool enable) =>
        _options.EnableNegotiation && Negotiator.Request(option, side, enable);

    /// <summary>Sends a GMCP message. Returns false (and sends nothing) unless GMCP is enabled.</summary>
    public bool SendGmcp(string package, string? json = null)
    {
        if (!IsEnabled(TelnetOption.Gmcp, OptionSide.Remote)) return false;
        SendSubnegotiation(TelnetOption.Gmcp, new GmcpMessage(package, json).ToBytes());
        TrackGmcpSupports(package, json);
        return true;
    }

    /// <summary>Sends an MSDP command such as <c>("REPORT", "HEALTH", "MANA")</c> or <c>("LIST", "COMMANDS")</c>.</summary>
    public bool SendMsdp(string variable, params string[] values)
    {
        if (!IsEnabled(TelnetOption.Msdp, OptionSide.Remote)) return false;
        SendSubnegotiation(TelnetOption.Msdp, MsdpCodec.Encode(variable, values));
        return true;
    }

    /// <summary>Updates the window size, sending NAWS if it is enabled and the size changed.</summary>
    public void SetWindowSize(int width, int height)
    {
        width = Math.Clamp(width, 1, ushort.MaxValue);
        height = Math.Clamp(height, 1, ushort.MaxValue);
        if (width == WindowWidth && height == WindowHeight) return;
        WindowWidth = width;
        WindowHeight = height;
        if (IsEnabled(TelnetOption.Naws, OptionSide.Local)) SendWindowSize();
    }

    private void SendWindowSize()
    {
        Span<byte> payload = stackalloc byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(payload, (ushort)WindowWidth);
        BinaryPrimitives.WriteUInt16BigEndian(payload[2..], (ushort)WindowHeight);
        SendSubnegotiation(TelnetOption.Naws, payload);
    }

    private void SendNegotiation(byte verb, byte option) => Transmit([TelnetCommand.IAC, verb, option]);

    private void Transmit(byte[] bytes)
    {
        if (_deflater is not null) bytes = _deflater.Compress(bytes);
        Output?.Invoke(bytes);
    }

    public void Dispose()
    {
        if (_disposed) return;
        FlushHeld(); // do not lose a trailing "> " that never got its GA
        _disposed = true;
        _inflater?.Dispose();
        _deflater?.Dispose();
    }
}
