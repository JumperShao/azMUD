using System.Text;
using AzMud.Client.Alarms;
using AzMud.Client.Ansi;
using AzMud.Client.Logging;
using AzMud.Client.Mcp;
using AzMud.Client.Mxp;
using AzMud.Client.Net;
using AzMud.Client.Plugins;
using AzMud.Client.Telnet;
using AzMud.Client.Threading;
using AzMud.Client.Triggers;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;

namespace AzMud.Client;

/// <summary>
/// One MUD session: owns the profile, the connection and the telnet → (MXP) → ANSI → trigger pipeline, and
/// implements <see cref="IClientHost"/> for script engines.
/// </summary>
/// <remarks>
/// <para><b>Threading.</b> All session state is owned by the <see cref="Dispatcher"/> ("script thread"). Network
/// I/O runs on background tasks and is marshalled onto it; timers (<see cref="Schedule"/>, alarms, prompt
/// detection) fire onto it; scripts therefore never run concurrently. <see cref="IClientHost"/> members and
/// <see cref="ReceiveData"/> must be called on the script thread. <see cref="SubmitInput"/>,
/// <see cref="ConnectAsync"/>, <see cref="DisconnectAsync"/>, <see cref="SetWindowSize"/> and <see cref="Post"/>
/// are safe from any thread. Events are raised on the script thread; UI handlers must marshal to the UI thread.</para>
/// <para><b>Line pipeline.</b> A completed line becomes a <see cref="LineContext"/>, MSP sound triggers are
/// extracted, triggers run (they may gag or modify it), then it is displayed (<see cref="LineAdded"/>) unless
/// gagged, followed by <see cref="LineContext.InsertAfter"/> lines. A partial line becomes a prompt when IAC GA /
/// IAC EOR arrives or after <see cref="ClientSessionOptions.PromptTimeout"/>: prompt triggers fire and it is shown
/// via <see cref="PromptUpdated"/>; when the line is later completed the UI replaces it with the final line. Passive
/// observers (<see cref="ObserveLines"/>) are then given a copy of each line as the MUD sent it.</para>
/// <para><b>Built-in script events</b> (<see cref="RaiseEvent"/>; handled by <see cref="EventSetting"/> settings and
/// <see cref="EventRaised"/>): <c>onConnect</c> (window/profile name, host, reconnect flag "0"/"1", as in cMUD);
/// <c>onDisconnect</c> (reason); <c>onGMCP</c> (package, json) and
/// <c>gmcp.&lt;Package&gt;</c> (package, json); <c>onMSDP</c> (variable, json); <c>onMSSP</c>;
/// <c>onGA</c> (no arguments, on IAC GA only — IAC EOR still only marks a prompt).</para>
/// </remarks>
public sealed partial class ClientSession : IClientHost, IAsyncDisposable
{
    private readonly IScriptDispatcher _dispatcher;
    private readonly bool _ownsDispatcher;
    private readonly TimeProvider _time;
    private readonly Func<ITransport> _transportFactory;
    private readonly bool _defaultTransport;
    private readonly Dictionary<ScriptLanguage, IScriptEngine> _engines = new();
    private readonly PluginHost _pluginHost;
    private readonly Dictionary<string, MsdpValue> _msdp = new(StringComparer.OrdinalIgnoreCase);
    private readonly AnsiParser _parser;
    private readonly List<StyledLine?> _deferredPromptEchoes = new();
    private readonly List<StyledLine> _recent = new();
    private StyledLine? _localPrompt;       // #ECHOPROMPT text waiting for the rest of its line
    private McpSession _mcp;
    private DateTimeOffset? _connectedAt;
    private FileStream? _debugRaw;
    private StreamWriter? _debugReadable;

    private volatile Connection? _connection; // most recently requested connection
    private Connection? _active;               // connection whose Connected event has been processed (script thread)
    private TransportEndpoint? _lastEndpoint;
    private TelnetSession _telnet;
    private IncrementalTextDecoder _decoder;
    private ColorCodeTranslator? _colorCodes;
    private MxpProcessor? _mxp;
    private Dictionary<string, List<EventSetting>>? _eventHandlers;
    private IReadOnlyDictionary<string, IReadOnlyList<string>> _mssp = new Dictionary<string, IReadOnlyList<string>>();
    private bool _patternCompilerSet;
    private volatile bool _reconnecting;
    private int _cols = 80, _rows = 24;
    private bool _ownsLog;
    private readonly Dictionary<ClassFolder, bool> _classStates = new(ReferenceEqualityComparer.Instance);

    // Prompt state
    private IDisposable? _promptTimer;
    private long _promptVersion = -1;
    private string? _promptRawText;
    private StyledLine? _promptLine;
    private bool _promptGagged;
    private bool _promptShown;

    // Re-entrancy
    private LineContext? _currentContext;
    private int _showDepth;
    private int _scriptNesting;
    private int _inputTriggerDepth;
    private bool _disposed;

    /// <param name="profile">The session profile (settings tree, connection details).</param>
    /// <param name="options">Behavioural options.</param>
    /// <param name="dispatcher">Script-thread dispatcher; a <see cref="ScriptThreadDispatcher"/> is created (and owned) if null.</param>
    /// <param name="timeProvider">Clock for timers, alarms and timestamps (inject a fake one in tests).</param>
    /// <param name="transportFactory">Creates the transport for each connection attempt (default: a <see cref="TcpTransport"/> with
    /// <see cref="ClientSessionOptions.ConnectTimeout"/> and <see cref="ClientSessionOptions.Proxy"/>).</param>
    public ClientSession(
        Profile profile,
        ClientSessionOptions? options = null,
        IScriptDispatcher? dispatcher = null,
        TimeProvider? timeProvider = null,
        Func<ITransport>? transportFactory = null)
    {
        Profile = profile;
        Options = options ?? new ClientSessionOptions();
        _ownsDispatcher = dispatcher is null;
        _dispatcher = dispatcher ?? new ScriptThreadDispatcher($"azMUD script thread ({profile.Name})");
        if (_dispatcher is ScriptThreadDispatcher std && _ownsDispatcher)
            std.UnhandledException += (_, ex) => Error($"Unhandled exception: {ex.Message}");
        _time = timeProvider ?? TimeProvider.System;
        _pluginHost = new PluginHost(this);
        // The default transport reads the options at each attempt, so a changed timeout or proxy applies from the next connect.
        _defaultTransport = transportFactory is null;
        _transportFactory = transportFactory ?? (() => new TcpTransport { ConnectTimeout = Options.ConnectTimeout, Proxy = Options.Proxy });

        Encoding = TextEncodings.Resolve(profile.Encoding);
        _decoder = new IncrementalTextDecoder(Encoding, Options.Latin1Fallback);
        _parser = new AnsiParser(Options.Ansi, localLines: false, _time);
        _parser.LineCompleted += OnLineCompleted;
        _parser.Bell += () => Bell?.Invoke(this, EventArgs.Empty);
        _parser.ScreenChanged += () =>
        {
            ScreenDisplay = _parser.Screen.Snapshot();
            ScreenChanged?.Invoke(this, ScreenDisplay);
        };
        _telnet = CreateTelnet(secure: false);
        // VT100 reports (the cursor position, device attributes) go straight back, as a terminal answers.
        _parser.Reply += reply =>
        {
            if (IsConnected) _telnet.SendData(Encoding.GetBytes(reply));
        };
        _mcp = CreateMcp();

        Triggers = new TriggerProcessor(this, _time, new AnsiEncoder(Options.Ansi.Palette, Options.Ansi.BoldAsBright));
        Alarms = new AlarmScheduler(this, _time);
        Alarms.Start();
        _colorCodes = ColorCodeTranslator.For(profile);
        RunClassScripts(); // records the initial enabled state of classes with OnEnable/OnDisable scripts
    }

    // ================================================================== events (raised on the script thread)

    /// <summary>A line to display in the main output (received, echoed or generated locally).</summary>
    public event EventHandler<StyledLine>? LineAdded;

    /// <summary>The partial (prompt) line to show below the output; null when it has been completed or removed.</summary>
    public event EventHandler<StyledLine?>? PromptUpdated;

    /// <summary>
    /// A line addressed to a named window (MXP &lt;DEST&gt;), raised when there is no <see cref="Ui"/>. If unhandled, see
    /// <see cref="ClientSessionOptions.FallbackUnhandledWindowText"/>.
    /// </summary>
    public event EventHandler<WindowLineEventArgs>? WindowLineAdded;

    /// <summary>The output should be cleared (#CLR).</summary>
    public event System.EventHandler? Cleared;

    public event EventHandler<string>? StatusChanged;

    public event System.EventHandler? Connected;

    public event EventHandler<DisconnectedEventArgs>? Disconnected;

    /// <summary>True when the server has taken over echoing (the user is typing a password: hide input).</summary>
    public event EventHandler<bool>? EchoModeChanged;

    public event System.EventHandler? Bell;

    /// <summary>
    /// cMUD's VT102 emulation (<see cref="AnsiParserOptions.Vt100"/>): what the output shows of the VT100 screen changed —
    /// the rows outside the MUD's scroll region (its status bar), the alternate screen of a full-screen program, or the
    /// keyboard modes (<see cref="VtDisplay"/>). Raised after the data that changed it, in order with the lines.
    /// </summary>
    public event EventHandler<VtDisplay>? ScreenChanged;

    /// <summary>The VT100 screen as last reported by <see cref="ScreenChanged"/>.</summary>
    public VtDisplay ScreenDisplay { get; private set; } = VtDisplay.Empty;

    /// <summary>The VT100 screen (its size follows <see cref="SetWindowSize"/>). Script thread only.</summary>
    public VtScreen Screen => _parser.Screen;

    /// <summary>A sound was requested by a script (#PLAY / #BEEP; null path = beep).</summary>
    public event EventHandler<string?>? SoundRequested;

    /// <summary>#BEEP with a non-zero value: the number of the Windows event sound to play (cMUD).</summary>
    public event EventHandler<int>? BeepRequested;

    /// <summary>Sound or music requested by MSP or MXP.</summary>
    public event EventHandler<MediaRequest>? MediaRequested;

    public event EventHandler<GmcpMessage>? GmcpReceived;

    public event EventHandler<MsdpEventArgs>? MsdpReceived;

    public event EventHandler<IReadOnlyDictionary<string, IReadOnlyList<string>>>? MsspReceived;

    /// <summary>Every event passed to <see cref="RaiseEvent"/> (built-in or script-raised).</summary>
    public event EventHandler<ScriptEventArgs>? EventRaised;

    /// <summary>The settings tree changed (<see cref="NotifySettingsChanged"/>); argument is the item, if known.</summary>
    public event EventHandler<SettingItem?>? SettingsChanged;

    /// <summary>MXP tags for the UI: IMAGE, GAUGE, STAT, FRAME, DEST, RELOCATE, USER, PASSWORD.</summary>
    public event EventHandler<MxpTagEventArgs>? MxpTagReceived;

    /// <summary>MXP room name / description / exits / number (for the mapper).</summary>
    public event EventHandler<MxpRoomInfoEventArgs>? MxpRoomInfo;

    /// <summary>An MXP variable was set; it has already been stored with <see cref="Profile.GetOrCreateVariable"/>.</summary>
    public event EventHandler<MxpVariableEventArgs>? MxpVariableSet;

    public event EventHandler<MxpEntityChange>? MxpEntityChanged;

    /// <summary>MXP links with this expire name (null = all MXP links) should be disabled. See <see cref="MxpLink.IsExpiredBy"/>.</summary>
    public event EventHandler<string?>? MxpLinksExpired;

    /// <summary>MXP was switched on (true) or off (false).</summary>
    public event EventHandler<bool>? MxpStateChanged;

    /// <summary>Protocol diagnostics (telnet/MXP irregularities), for a debug view.</summary>
    public event EventHandler<string>? Diagnostic;

    // ================================================================== properties

    public Profile Profile { get; }

    public ClientSessionOptions Options { get; }

    /// <summary>The script-thread dispatcher.</summary>
    public IScriptDispatcher Dispatcher => _dispatcher;

    public TimeProvider TimeProvider => _time;

    public TriggerProcessor Triggers { get; }

    public AlarmScheduler Alarms { get; }

    /// <summary>The telnet state of the current connection.</summary>
    public TelnetSession Telnet => _telnet;

    /// <summary>The MXP interpreter, while MXP is active.</summary>
    public MxpProcessor? Mxp => _mxp;

    public bool IsConnected => _active is not null;

    /// <summary>Where the current/last connection goes.</summary>
    public TransportEndpoint? Endpoint => _lastEndpoint;

    /// <summary>True while the server echoes input (password entry).</summary>
    public bool IsPasswordMode { get; private set; }

    /// <summary>The text encoding of the connection (from the profile, or negotiated via CHARSET).</summary>
    public Encoding Encoding { get; private set; }

    public string Status { get; private set; } = "";

    /// <summary>Processes typed input: aliases, #commands, speedwalks. Supplied by the zScript engine; if null input is sent verbatim.</summary>
    public ICommandProcessor? CommandProcessor { get; set; }

    /// <summary>Compiles trigger patterns. Defaults to <see cref="DefaultPatternCompiler"/> until an engine provides one.</summary>
    public IPatternCompiler PatternCompiler
    {
        get => Triggers.PatternCompiler;
        set
        {
            _patternCompilerSet = true;
            Triggers.PatternCompiler = value;
        }
    }

    public IMapService? Map { get; set; }

    /// <summary>The user interface for scripts (named windows, dialogs, status bar, logging); set by the application.</summary>
    public IClientUi? Ui { get; set; }

    /// <summary>Optional session log. The caller owns the writer (see <see cref="StartLog(string, LogFormat)"/> for an owned one).</summary>
    public LogWriter? Log { get; set; }

    /// <summary>
    /// The stored GMCP data by package name (case-insensitive): each package's messages merged, as JSON (see
    /// <see cref="Gmcp"/>).
    /// </summary>
    public IReadOnlyDictionary<string, string> GmcpData => _gmcpStore.Data;

    public IReadOnlyDictionary<string, MsdpValue> MsdpData => _msdp;

    public IReadOnlyDictionary<string, IReadOnlyList<string>> MsspData => _mssp;

    /// <summary>The partial line currently shown as a prompt, if any.</summary>
    public StyledLine? CurrentPrompt => _promptShown ? _promptLine : null;

    // ================================================================== engines

    /// <summary>
    /// Registers a script engine (replacing any for the same language) and initializes it. An engine that also
    /// implements <see cref="ICommandProcessor"/> or <see cref="IPatternCompiler"/> becomes the session's command
    /// processor / pattern compiler unless one was set explicitly.
    /// </summary>
    public void RegisterEngine(IScriptEngine engine)
    {
        _engines[engine.Language] = engine;
        engine.Initialize(this);
        if (CommandProcessor is null && engine is ICommandProcessor processor) CommandProcessor = processor;
        if (!_patternCompilerSet && engine is IPatternCompiler compiler) Triggers.PatternCompiler = compiler;
    }

    public IScriptEngine? GetEngine(ScriptLanguage language) => _engines.GetValueOrDefault(language);

    public void RunScript(string code, ScriptLanguage language, ScriptContext context) => _ = RunScriptAsync(code, language, context);

    public Task RunScriptAsync(string code, ScriptLanguage language, ScriptContext context)
    {
        if (string.IsNullOrWhiteSpace(code)) return Task.CompletedTask;
        var engine = GetEngine(language);
        if (engine is null)
        {
            Error($"No {language} script engine is available{DescribeSource(context.Source)}.");
            return Task.CompletedTask;
        }
        // A stack overflow cannot be caught and ends the application, so a script that keeps starting itself through
        // the session (#RAISE in its own event, #FIRE in its own trigger...) is stopped here instead.
        if (_scriptNesting >= Options.MaxScriptNesting || !System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            Error($"Script nesting too deep{DescribeSource(context.Source)}: a trigger, event or class script keeps starting itself; it was stopped.");
            return Task.CompletedTask;
        }
        _scriptNesting++;
        try
        {
            return engine.ExecuteAsync(code, context);
        }
        catch (Exception ex)
        {
            Error($"Script error{DescribeSource(context.Source)}: {ex.Message}");
            return Task.CompletedTask;
        }
        finally
        {
            _scriptNesting--;
        }
    }

    private static string DescribeSource(SettingItem? source) => source switch
    {
        null => "",
        Trigger t => $" in trigger \"{(t.Name.Length > 0 ? t.Name : t.Pattern)}\"",
        Alarm a => $" in alarm \"{(a.Name.Length > 0 ? a.Name : a.TimeSpec)}\"",
        EventSetting e => $" in event \"{(e.EventName.Length > 0 ? e.EventName : e.Name)}\"",
        _ => $" in {source.Kind.ToString().ToLowerInvariant()} \"{source.Name}\"",
    };

    // ================================================================== connection

    /// <summary>Connects to <paramref name="host"/>:<paramref name="port"/> (defaults: the profile's). Safe from any thread.
    /// Failures are reported through <see cref="Error"/> and <see cref="Disconnected"/> rather than thrown.</summary>
    public async Task ConnectAsync(string? host = null, int? port = null, bool? useTls = null, CancellationToken cancellationToken = default)
    {
        var endpoint = new TransportEndpoint(
            host ?? Profile.Host,
            port ?? Profile.Port,
            useTls ?? (Profile.UseTls || Options.UseTls || IsTrue(Profile.Options.GetValueOrDefault("UseTls"))),
            Profile.AllowInvalidCertificates || Options.AllowInvalidCertificates);
        _lastEndpoint = endpoint;

        var connection = new Connection(_transportFactory);
        connection.Connected += (_, _) => Post(() => OnConnected(connection));
        connection.DataReceived += (_, data) => PostData(connection, data);
        connection.Disconnected += (_, e) => Post(() => OnDisconnected(connection, e));

        var previous = Interlocked.Exchange(ref _connection, connection);
        if (previous is not null) await previous.DisposeAsync().ConfigureAwait(false);

        var via = _defaultTransport && Options.Proxy is { IsEnabled: true } proxy ? $" via {proxy.Describe()}" : "";
        Post(() => SetStatus($"Connecting to {endpoint}{via}..."));
        try
        {
            await connection.ConnectAsync(endpoint, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Post(() =>
            {
                if (_connection == connection) Error($"Could not connect to {endpoint}: {ex.Message}");
            });
        }
    }

    /// <summary>Reconnects to the last endpoint.</summary>
    public Task ReconnectAsync(CancellationToken cancellationToken = default)
    {
        _reconnecting = true;
        var e = _lastEndpoint;
        return e is null
            ? ConnectAsync(cancellationToken: cancellationToken)
            : ConnectAsync(e.Host, e.Port, e.UseTls, cancellationToken);
    }

    public async Task DisconnectAsync()
    {
        var connection = _connection;
        if (connection is not null) await connection.DisconnectAsync().ConfigureAwait(false);
    }

    /// <summary>Connects to host:port (fire-and-forget; see <see cref="ConnectAsync"/>).</summary>
    public void Connect(string host, int port) => _ = ConnectAsync(host, port);

    /// <summary>Disconnects (fire-and-forget; see <see cref="DisconnectAsync"/>).</summary>
    public void Disconnect() => _ = DisconnectAsync();

    private void OnConnected(Connection connection)
    {
        if (_connection != connection) return; // superseded by a newer attempt
        _active = connection;

        _telnet.Dispose();
        _telnet = CreateTelnet(connection.IsSecure);
        _decoder = new IncrementalTextDecoder(Encoding = TextEncodings.Resolve(Profile.Encoding), Options.Latin1Fallback);
        DeactivateMxp();
        // Loose MXP: servers that emit MXP markup without the Telnet handshake never reach the paths in
        // CreateTelnet that activate it. Mount it up front so those tags are parsed from the very first byte;
        // a normal handshake (if any) is idempotent because ActivateMxp is a no-op when already active.
        if (Options.LooseMxp) ActivateMxp();
        _parser.ResetStyle();
        _parser.ResetScreen(); // a new terminal: no scroll region, the main screen
        ResetGmcp();
        _msdp.Clear();
        _colorCodes = ColorCodeTranslator.For(Profile);
        ResetPromptState();
        _mcp = CreateMcp();
        _connectedAt = _time.GetUtcNow();
        Statistics.Connections++;

        ApplyConnectClassFlags();
        Alarms.SetConnected(_time.GetLocalNow());
        SetStatus($"Connected to {connection.Endpoint}");
        Connected?.Invoke(this, EventArgs.Empty);
        var reconnect = _reconnecting;
        _reconnecting = false;
        RaiseEvent("onConnect", Profile.Name, connection.Endpoint?.Host ?? "", reconnect ? "1" : "0");
    }

    /// <summary>
    /// Posts a read from the network for processing, in pieces of at most <see cref="ClientSessionOptions.ReceiveSliceBytes"/>
    /// (network thread; the pieces are posted one after another, so they are processed in order, and the read's array is
    /// not changed after it is handed over). The decoders keep partial sequences and characters between pieces, as they
    /// do between reads.
    /// </summary>
    private void PostData(Connection connection, byte[] data)
    {
        var slice = Options.ReceiveSliceBytes;
        if (slice <= 0 || data.Length <= slice)
        {
            Post(() => OnData(connection, data));
            return;
        }
        for (var offset = 0; offset < data.Length; offset += slice)
        {
            var piece = new ReadOnlyMemory<byte>(data, offset, Math.Min(slice, data.Length - offset));
            Post(() => OnData(connection, piece));
        }
    }

    private void OnData(Connection connection, ReadOnlyMemory<byte> data) =>
        // Held while a script is paused in the middle of running (see HoldIncomingData).
        RunOrHold(() =>
        {
            if (_active == connection) ReceiveData(data.Span);
        });

    private void OnDisconnected(Connection connection, DisconnectedEventArgs e) =>
        RunOrHold(() => ProcessDisconnected(connection, e)); // after any data held before it

    private void ProcessDisconnected(Connection connection, DisconnectedEventArgs e)
    {
        if (e.Reason == DisconnectReason.ConnectFailed)
        {
            if (_connection == connection)
            {
                SetStatus("Not connected");
                Disconnected?.Invoke(this, e);
            }
            return;
        }
        if (_active != connection) return;

        var tail = _decoder.Flush();
        if (tail.Length > 0) _parser.Feed(tail);
        _parser.CompletePartialLine();
        CancelPromptTimer();
        if (_promptShown)
        {
            _promptShown = false;
            PromptUpdated?.Invoke(this, null);
        }
        ResetPromptState();

        _active = null;
        _connectedAt = null;
        StopGmcpPing();
        Alarms.SetConnected(null);
        if (IsPasswordMode)
        {
            IsPasswordMode = false;
            EchoModeChanged?.Invoke(this, false);
        }
        if (e.Error is not null && e.Reason == DisconnectReason.Error) Error($"Connection lost: {e.Error.Message}");
        SetStatus("Disconnected");
        Disconnected?.Invoke(this, e);
        RaiseEvent("onDisconnect", e.Reason.ToString());
    }

    private void ApplyConnectClassFlags()
    {
        var changed = false;
        foreach (var cls in Profile.All<ClassFolder>())
        {
            if ((cls.Flags & ClassFlags.EnableOnConnect) != 0 && !cls.Enabled) { cls.Enabled = true; changed = true; }
            if ((cls.Flags & ClassFlags.DisableOnConnect) != 0 && cls.Enabled) { cls.Enabled = false; changed = true; }
        }
        if (changed) NotifySettingsChanged();
    }

    private static bool IsTrue(string? value) =>
        value is not null && (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1" || value.Equals("yes", StringComparison.OrdinalIgnoreCase));

    // ================================================================== telnet wiring

    private TelnetSession CreateTelnet(bool secure)
    {
        var t = new TelnetSession(TelnetOptionsFor(Profile), secure);
        t.DataReceived += OnTelnetData;
        t.PromptMarkerReceived += command =>
        {
            HandlePrompt(marker: true);
            if (command == TelnetCommand.GA) RaiseEvent("onGA");
        };
        t.EchoChanged += serverEchoes =>
        {
            if (IsPasswordMode == serverEchoes) return;
            IsPasswordMode = serverEchoes;
            EchoModeChanged?.Invoke(this, serverEchoes);
        };
        t.GmcpReceived += OnGmcp;
        t.OverrideGmcpHandshake = OverrideGmcpHandshake;
        t.AcceptUnknownOption = (option, _) => HasTelnetTrigger(option);
        t.GmcpHandshakeSent += OnGmcpHandshakeSent;
        t.GmcpSupports = GmcpModulesFor(Profile);
        t.MsdpReceived += OnMsdp;
        t.MsspReceived += OnMssp;
        t.CharsetNegotiated += name => SetEncoding(TextEncodings.Resolve(name));
        t.Output += bytes =>
        {
            if (_debugReadable is not null) WriteDebug(bytes, incoming: false);
            if (RawData is not null) ReportRaw(bytes, incoming: false);
            if (_active?.Send(bytes) == true) Statistics.BytesSent += bytes.Length;
        };
        t.ProtocolError += message => Diagnostic?.Invoke(this, message);
        t.OptionChanged += (option, side, enabled) =>
        {
            if (option != TelnetOption.Mxp) return;
            if (enabled) ActivateMxp();
            else if (!t.IsEnabled(TelnetOption.Mxp, OptionSide.Local) && !t.IsEnabled(TelnetOption.Mxp, OptionSide.Remote)) DeactivateMxp();
        };
        t.SubnegotiationReceived += (option, data) =>
        {
            if (option == TelnetOption.Mxp) ActivateMxp(); // IAC SB MXP IAC SE: start MXP
            Triggers.ProcessTelnet(option, System.Text.Encoding.Latin1.GetString(data));
        };
        AttachDebugEvents(t);
        t.SetWindowSize(_cols, _rows);
        return t;
    }

    /// <summary>
    /// True when an enabled trigger has a Telnet state (its own type or a condition's) for <paramref name="option"/>:
    /// the option is then agreed to when the server offers or asks for it, so the trigger receives its subnegotiations
    /// (cMUD: <c>#TRIGGER {Char.Name (%w)} {...} "" {telnet|param=200}</c> for ATCP).
    /// </summary>
    private bool HasTelnetTrigger(byte option)
    {
        foreach (var trigger in Profile.All<Trigger>())
        {
            if (trigger.Parent is null || !trigger.IsEffectivelyEnabled) continue;
            if (trigger.TriggerType == TriggerConditionType.Telnet && trigger.Param == option) return true;
            foreach (var condition in trigger.Conditions)
                if (condition.ConditionType == TriggerConditionType.Telnet && condition.Param == option) return true;
        }
        return false;
    }

    private void OnTelnetData(ReadOnlySpan<byte> bytes)
    {
        Statistics.TextBytesReceived += bytes.Length;
        var text = _decoder.Decode(bytes);
        if (_colorCodes is not null) text = _colorCodes.Translate(text);
        if (text.Length > 0) _parser.Feed(text);
    }

    /// <summary>
    /// Processes bytes as though received from the server (telnet → decoding → MXP/ANSI → triggers).
    /// Used by the connection, and directly by tests and log replay. Script thread only.
    /// </summary>
    public void ReceiveData(ReadOnlySpan<byte> data)
    {
        if (_debugRaw is not null || _debugReadable is not null) WriteDebug(data, incoming: true);
        if (RawData is not null) ReportRaw(data, incoming: true);
        Statistics.BytesReceived += data.Length;
        CancelPromptTimer();
        _telnet.Receive(data);
        if (Options.PromptTimeout > TimeSpan.Zero && _parser.HasPartialLine && _parser.PartialLineVersion != _promptVersion)
        {
            _promptTimer = Schedule(Options.PromptTimeout, () =>
            {
                _promptTimer = null;
                RunOrHold(() => HandlePrompt(marker: false));
            });
        }
    }

    /// <summary>Changes the text encoding (takes effect for subsequent data).</summary>
    public void SetEncoding(Encoding encoding)
    {
        Encoding = encoding;
        _decoder.Encoding = encoding;
    }

    /// <summary>Updates the window size reported via NAWS, and the VT100 screen's size. Safe from any thread.</summary>
    public void SetWindowSize(int columns, int rows)
    {
        _cols = columns;
        _rows = rows;
        _dispatcher.Run(() =>
        {
            _parser.ResizeScreen(columns, rows);
            _telnet.SetWindowSize(columns, rows);
        });
    }


    private void OnMsdp(string variable, MsdpValue value)
    {
        _msdp[variable] = value;
        MsdpReceived?.Invoke(this, new MsdpEventArgs(variable, value));
        RaiseEvent("onMSDP", variable, value.ToJson());
    }

    private void OnMssp(IReadOnlyDictionary<string, IReadOnlyList<string>> data)
    {
        _mssp = data;
        MsspReceived?.Invoke(this, data);
        RaiseEvent("onMSSP");
    }


    /// <summary>Sends an MSDP command, e.g. ("REPORT", "HEALTH").</summary>
    public bool SendMsdp(string variable, params string[] values) => _telnet.SendMsdp(variable, values);

    // ================================================================== MXP

    private void ActivateMxp()
    {
        if (!Options.EnableMxp || _mxp is not null) return;
        var m = new MxpProcessor(new MxpOptions
        {
            ClientName = "azMUD",
            ClientVersion = Options.Telnet.ClientVersion,
            Palette = Options.Ansi.Palette,
            Display = Options.Mxp,
            Loose = Options.LooseMxp,
            BypassPkuxkxImage = Options.BypassPkuxkxMxpImage,
        });
        m.Reply += text => SendRaw(text + "\r\n");
        m.TagReceived += OnMxpTag;
        m.RoomInfo += (kind, text) => MxpRoomInfo?.Invoke(this, new MxpRoomInfoEventArgs(kind, text));
        m.VariableSet += SetMxpVariable;
        m.EntityChanged += change =>
        {
            MxpEntityChanged?.Invoke(this, change);
            if (change is { IsPublished: true, Value: not null }) SetMxpVariable(change.Name, change.Value);
        };
        m.LinksExpired += name => MxpLinksExpired?.Invoke(this, name);
        m.MediaRequested += request => MediaRequested?.Invoke(this, request);
        m.WindowLine += OnWindowLine;
        m.ElementClosed += e => Triggers.ProcessMxp(e.Name, e.Attributes, e.Text); // #MXPTRIG
        m.ElementOpening += e => Triggers.ProcessMxpOpening(e.Name, e.Attributes); // #MXPTRIG ... "Prompt|NoCr"
        m.Disabled += () => Post(DeactivateMxp); // not while the parser is mid-feed
        m.Diagnostic += message => Diagnostic?.Invoke(this, message);
        _mxp = m;
        _parser.Mxp = m;
        MxpStateChanged?.Invoke(this, true);
    }

    private void DeactivateMxp()
    {
        if (_mxp is null) return;
        _parser.Mxp = null;
        _mxp = null;
        MxpStateChanged?.Invoke(this, false);
    }

    /// <summary>Switches MXP on or off manually (e.g. for servers that use MXP without negotiating it).</summary>
    public void SetMxpEnabled(bool enabled)
    {
        if (enabled) ActivateMxp();
        else DeactivateMxp();
    }

    private void OnMxpTag(MxpTagEventArgs tag)
    {
        switch (tag.Tag)
        {
            case "USER" when !string.IsNullOrEmpty(Profile.Character):
                SendRaw(Profile.Character + "\r\n");
                break;
            case "PASSWORD" when !string.IsNullOrEmpty(Profile.Password):
                SendRaw(Profile.Password + "\r\n");
                break;
        }
        MxpTagReceived?.Invoke(this, tag);
    }

    private void SetMxpVariable(string name, string value)
    {
        var variable = Profile.GetOrCreateVariable(name);
        variable.Value = value;
        NotifySettingsChanged(variable);
        MxpVariableSet?.Invoke(this, new MxpVariableEventArgs(name, value));
    }

    private void OnWindowLine(string window, StyledLine line)
    {
        if (Ui is { } ui) ui.WindowText(window, line);
        else if (WindowLineAdded is not null) WindowLineAdded(this, new WindowLineEventArgs(window, line));
        else if (Options.FallbackUnhandledWindowText) Display(line);
    }

    // ================================================================== line pipeline

    private void OnLineCompleted(StyledLine raw)
    {
        CancelPromptTimer();
        var line = raw;
        var excludePromptTriggers = false;
        var gagged = false;
        if (_promptRawText is not null)
        {
            if (raw.Text == _promptRawText)
            {
                // The prompt was completed without new text: keep what prompt triggers did to it.
                line = _promptLine!;
                excludePromptTriggers = true;
                gagged = _promptGagged;
            }
            ResetPromptState();
        }
        if (_promptShown)
        {
            _promptShown = false;
            PromptUpdated?.Invoke(this, null);
        }
        // Observers see the line as received; a prompt completed without new text was reported as a prompt already.
        var observed = excludePromptTriggers ? null : CopyForObservers(raw);
        ProcessIncomingLine(line, excludePromptTriggers, gagged, received: raw);
        NotifyObservers(observed, isPrompt: false);
    }

    // received: the line as the MUD sent it, when `line` is a copy prompt triggers already changed (for
    // LogAfterTriggers off); null: `line` itself, before the triggers run.
    private void ProcessIncomingLine(StyledLine line, bool excludePromptTriggers, bool gagged, StyledLine? received = null)
    {
        if (Options.EnableMcp && line.Text.StartsWith("#$", StringComparison.Ordinal))
        {
            switch (_mcp.Process(line.Text))
            {
                case McpLineResult.Consumed:
                    return; // an out-of-band MCP message
                case McpLineResult.Quoted:
                    line.Replace(0, 3, "", line.StyleAt(0));
                    break;
            }
        }
        if (Options.EnableMsp && ExtractMsp(line)) gagged = true;
        if (Options.DetectPueblo && Options.EnablePueblo && !IsPuebloActive && line.Text.Contains("Pueblo", StringComparison.OrdinalIgnoreCase)
            && PuebloBanner.IsMatch(line.Text))
            StartPueblo();
        Statistics.LinesReceived++;
        // cMUD's LogAfterTrig off: the log gets the line before the triggers change it.
        var beforeTriggers = Options.LogAfterTriggers || Log is null || gagged ? null : (received ?? line).Clone();
        var ctx = new LineContext(line) { Gagged = gagged };
        var inGagBlock = Triggers.GagBlock; // #GAGBLOCK gags the lines after the one that started it
        var gagNext = Triggers.GagNextLines > 0; // #GAG n: the lines after the one that set it
        var gagBlank = Triggers.GagBlankLines; // #GAGSPACE: the blank lines that follow
        RunTriggers(ctx, excludePromptTriggers);
        if (gagNext)
        {
            ctx.Gagged = true;
            Triggers.GagNextLines--;
        }
        if (gagBlank)
        {
            if (line.Text.Trim().Length == 0) ctx.Gagged = true;
            else Triggers.GagBlankLines = false;
        }
        if (Triggers.GagLevel > 0) ctx.Gagged = true; // #GAGON
        if (inGagBlock)
        {
            if (line.Text.Trim().Length == 0) Triggers.GagBlock = false; // the blank line ends the block and is shown
            else ctx.Gagged = true;
        }
        if (ctx.Gagged) Statistics.LinesGagged++;
        Output(ctx, beforeTriggers);
    }

    private void RunTriggers(LineContext ctx, bool excludePromptTriggers)
    {
        var previous = _currentContext;
        _currentContext = ctx;
        var original = LineChanged is null ? null : ctx.Line.Text;
        var originalStyle = original is null ? "" : StyleSignature(ctx.Line);
        try
        {
            Triggers.ProcessLine(ctx, excludePromptTriggers);
        }
        catch (Exception ex)
        {
            Error($"Trigger processing failed: {ex.Message}");
        }
        finally
        {
            _currentContext = previous;
        }
        if (original is not null) ReportLineChange(original, originalStyle, ctx);
    }

    /// <summary>Removes MSP triggers from the line and raises <see cref="MediaRequested"/>; true if nothing else was on the line.</summary>
    private bool ExtractMsp(StyledLine line)
    {
        var text = line.Text;
        if (!MspParser.MayContain(text)) return false;
        var found = MspParser.Extract(text);
        // Without inline MSP only a line that starts with a trigger counts (the original MSP rule).
        if (!Options.InlineMsp && found.Count > 0 && text[..found[0].Start].Trim().Length > 0) return false;
        if (found.Count == 0) return false;
        if (!Options.EchoMsp)
            for (var i = found.Count - 1; i >= 0; i--) line.Replace(found[i].Start, found[i].Length, "");
        foreach (var (request, _, _) in found) MediaRequested?.Invoke(this, request);
        return line.Text.Trim().Length == 0;
    }

    private void Output(LineContext ctx, StyledLine? beforeTriggers = null)
    {
        if (beforeTriggers is not null)
        {
            // Logged as received (LogAfterTrig off): a trigger's #GAG does not keep it out of the log, #GAGLOG does.
            if (!ctx.ExcludeFromLog) WriteLog(beforeTriggers);
            if (!ctx.Gagged) Display(ctx.Line, log: false);
        }
        else if (!ctx.Gagged) Display(ctx.Line, log: !ctx.ExcludeFromLog);
        else if (Options.LogGaggedLines && !ctx.ExcludeFromLog) WriteLog(ctx.Line);
        foreach (var extra in ctx.InsertAfter) DisplayInserted(extra);
    }

    private void Display(StyledLine line, bool log = true)
    {
        if (_localPrompt is { } prefix)
        {
            // #ECHOPROMPT text continues with the next line shown.
            _localPrompt = null;
            var joined = new StyledLine { IsLocal = line.IsLocal, Timestamp = line.Timestamp };
            foreach (var run in prefix.Runs.Concat(line.Runs)) joined.Append(run.Text, run.Style);
            line = joined;
            if (!_promptShown) PromptUpdated?.Invoke(this, null);
        }
        if (log && (Options.LogCommands || !_echoLines.TryGetValue(line, out _))) WriteLog(line);
        if (Options.RecentLineCount > 0)
        {
            _recent.Add(line);
            if (_recent.Count > Options.RecentLineCount + 64) _recent.RemoveRange(0, _recent.Count - Options.RecentLineCount);
        }
        LineAdded?.Invoke(this, line);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The newest lines of the list kept (which runs up to 64 lines over, so it is trimmed once per 64 lines rather than
    /// for each), seen through a window instead of copied: #CAPTURE and %line read it for every line of a flood. Like
    /// the list it shows, it is for use at once (on the script thread), not to keep.
    /// </remarks>
    public IReadOnlyList<StyledLine> RecentLines =>
        _recent.Count > Options.RecentLineCount ? new RecentWindow(_recent, _recent.Count - Math.Max(0, Options.RecentLineCount)) : _recent;

    /// <summary>The lines of <paramref name="lines"/> from <paramref name="start"/> on, without copying them.</summary>
    private sealed class RecentWindow(List<StyledLine> lines, int start) : IReadOnlyList<StyledLine>
    {
        private readonly int _count = lines.Count - start;

        public int Count => _count;

        public StyledLine this[int index] =>
            (uint)index < (uint)_count ? lines[start + index] : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<StyledLine> GetEnumerator()
        {
            for (var i = 0; i < _count; i++) yield return lines[start + i];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>
    /// #ECHOPROMPT/#SAYPROMPT: shows local text as a prompt (<see cref="PromptUpdated"/>) without ending the line; the
    /// next line shown starts with it. Consecutive calls add to it.
    /// </summary>
    public void EchoPrompt(StyledLine line)
    {
        _localPrompt ??= new StyledLine { IsLocal = true, Timestamp = _time.GetLocalNow().DateTime };
        foreach (var run in line.Runs) _localPrompt.Append(run.Text, run.Style);
        if (!_promptShown) PromptUpdated?.Invoke(this, _localPrompt);
    }

    /// <summary>
    /// #SHOWPROMPT: processes text as a prompt from the MUD: prompt triggers fire on its last line, which is then shown
    /// as a prompt (<see cref="EchoPrompt"/>); earlier lines are processed as lines.
    /// </summary>
    public void ShowPrompt(string text)
    {
        var lines = ParseLocal(text, local: false, secureMxp: false);
        for (var i = 0; i < lines.Count - 1; i++) ProcessIncomingLine(lines[i], excludePromptTriggers: false, gagged: false);
        if (lines.Count == 0) return;
        var ctx = new LineContext(lines[^1], isPrompt: true);
        RunTriggers(ctx, excludePromptTriggers: false);
        if (!ctx.Gagged && Triggers.GagLevel == 0) EchoPrompt(ctx.Line);
        foreach (var extra in ctx.InsertAfter) DisplayInserted(extra);
    }

    /// <inheritdoc />
    public bool SendSubnegotiation(int option, string data)
    {
        if (!IsConnected || option is < 0 or > 255) return false;
        _telnet.SendSubnegotiation((byte)option, System.Text.Encoding.Latin1.GetBytes(data));
        return true;
    }

    /// <inheritdoc />
    public bool ReplayData(byte[] data)
    {
        ReceiveData(data);
        return true;
    }

    /// <summary>Raised for #MEDIA commands (play, pause, resume, stop, close, next, prev, rewind...).</summary>
    public event EventHandler<string>? MediaCommand;

    /// <inheritdoc />
    public void ControlMedia(string command) => MediaCommand?.Invoke(this, command);

    /// <summary>True once Pueblo emulation is on for this connection (detected, or #PUEBLO).</summary>
    public bool IsPuebloActive => _mxp is { Pueblo: true };

    /// <summary>
    /// #PUEBLO and the detection of "This world is Pueblo … enhanced": sends <c>PUEBLOCLIENT 2.01</c> and turns Pueblo
    /// emulation on (MXP's engine reads Pueblo's tags from then on), unless <c>DoPueblo</c> or <c>DoMXP</c> is off.
    /// </summary>
    public void StartPueblo()
    {
        SendRaw(PuebloReply.Text());
        if (!Options.EnablePueblo) return;
        ActivateMxp();
        if (_mxp is null) return;
        _mxp.Pueblo = true;
        _mxp.PuebloPopups = Options.PuebloPopups;
        Diagnostic?.Invoke(this, "Pueblo emulation on");
    }

    /// <summary>cMUD's Pueblo detection trigger: "This world is Pueblo * enhanced" (the version optional).</summary>
    private static readonly System.Text.RegularExpressions.Regex PuebloBanner =
        new(@"^\s*This world is Pueblo\b.*\benhanced", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> MxpEntities => _mxp?.Entities ?? new Dictionary<string, string>();

    /// <inheritdoc />
    public DateTimeOffset? ConnectedAt => _connectedAt;

    /// <inheritdoc />
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> McpData => _mcp.Data;

    /// <summary>
    /// The server sent text to edit (MCP <c>dns-org-mud-moo-simpleedit</c>); answer with <see cref="SendMcpEdit"/>, or
    /// do nothing to discard it. Raised on the thread that reads from the network.
    /// </summary>
    public event EventHandler<McpEditRequest>? McpEditRequested;

    /// <summary>Sends edited text back to the server (MCP <c>dns-org-mud-moo-simpleedit-set</c>).</summary>
    public void SendMcpEdit(McpEditRequest request, string content)
    {
        if (IsConnected) _mcp.SendSimpleEdit(request, content);
    }

    private McpSession CreateMcp()
    {
        var mcp = new McpSession(line => SendRaw(line + "\r\n"));
        mcp.EditRequested += request => McpEditRequested?.Invoke(this, request);
        return mcp;
    }

    /// <summary>
    /// #DEBUGFILE: logs incoming data as received to <paramref name="rawPath"/> (replay it with <see cref="ReplayData"/>)
    /// and a readable record of incoming and outgoing packets to <paramref name="readablePath"/>. Both null stops.
    /// </summary>
    public bool SetDebugFiles(string? rawPath, string? readablePath)
    {
        _debugRaw?.Dispose();
        _debugReadable?.Dispose();
        _debugRaw = null;
        _debugReadable = null;
        try
        {
            if (rawPath is not null) _debugRaw = new FileStream(rawPath, FileMode.Create, FileAccess.Write, FileShare.Read);
            if (readablePath is not null) _debugReadable = new StreamWriter(readablePath, append: false) { AutoFlush = true };
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _debugRaw?.Dispose();
            _debugRaw = null;
            Error($"Cannot open the debug file: {ex.Message}");
            return false;
        }
    }

    private void WriteDebug(ReadOnlySpan<byte> data, bool incoming)
    {
        try
        {
            if (incoming) _debugRaw?.Write(data);
            _debugRaw?.Flush();
            _debugReadable?.WriteLine((incoming ? "<- " : "-> ") + DebugText(data));
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            SetDebugFiles(null, null);
        }
    }

    /// <summary>Bytes as readable text: telnet commands and control characters as &lt;IAC&gt;, &lt;SB&gt;, &lt;ESC&gt;, &lt;13&gt;...</summary>
    internal static string DebugText(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder(data.Length);
        foreach (var b in data)
        {
            sb.Append(b switch
            {
                255 => "<IAC>", 254 => "<DONT>", 253 => "<DO>", 252 => "<WONT>", 251 => "<WILL>", 250 => "<SB>", 249 => "<GA>",
                240 => "<SE>", 239 => "<EOR>", 27 => "<ESC>", 10 => "<LF>\n", 13 => "<CR>",
                < 32 or >= 127 => $"<{b}>",
                _ => ((char)b).ToString(),
            });
        }
        return sb.ToString().TrimEnd('\n');
    }

    private void WriteLog(StyledLine line)
    {
        var log = Log;
        if (log is null) return;
        try
        {
            log.WriteLine(line);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            Log = null;
            Error($"Logging stopped: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ prompts

    private void HandlePrompt(bool marker)
    {
        if (!_parser.HasPartialLine) return;
        if (_parser.PartialLineVersion != _promptVersion) ProcessPrompt();
        if (!_parser.HasPartialLine || _promptLine is null) return; // committed by a trigger's command

        if (marker && Options.PromptMarkerEndsLine)
        {
            var raw = _parser.TakePartialLine();
            var line = _promptLine;
            var gagged = _promptGagged;
            ResetPromptState();
            if (_promptShown)
            {
                _promptShown = false;
                PromptUpdated?.Invoke(this, null);
            }
            ProcessIncomingLine(line, excludePromptTriggers: true, gagged, received: raw);
            return;
        }

        if (_promptGagged)
        {
            if (_promptShown)
            {
                _promptShown = false;
                PromptUpdated?.Invoke(this, null);
            }
            return;
        }
        _promptShown = true;
        PromptUpdated?.Invoke(this, _promptLine);
    }

    /// <summary>Runs prompt triggers on the current partial line and records the result.</summary>
    private void ProcessPrompt()
    {
        CancelPromptTimer();
        var raw = _parser.PeekPartialLine();
        var rawText = raw.Text;
        var observed = CopyForObservers(raw);
        var ctx = new LineContext(raw, isPrompt: true);
        _deferredPromptEchoes.Clear();
        RunTriggers(ctx, excludePromptTriggers: false);
        NotifyObservers(observed, isPrompt: true);

        _promptVersion = _parser.PartialLineVersion;
        _promptRawText = rawText;
        _promptLine = ctx.Line;
        _promptGagged = ctx.Gagged || Triggers.GagLevel > 0;
        foreach (var extra in ctx.InsertAfter) DisplayInserted(extra);

        if (_deferredPromptEchoes.Count > 0)
        {
            // Prompt triggers sent commands (e.g. auto-login): show them on the prompt line, zMUD style.
            var echoes = _deferredPromptEchoes.ToList();
            _deferredPromptEchoes.Clear();
            if (!Options.EchoOnPromptLine || !CommitPrompt(echoes[0]))
            {
                if (echoes[0] is { } first) Display(first);
            }
            foreach (var echo in echoes.Skip(1))
                if (echo is not null) Display(echo);
        }
    }

    /// <summary>Finishes the partial line (prompt) because the user sent a command, appending the echo.</summary>
    private bool CommitPrompt(StyledLine? echo)
    {
        if (!_parser.HasPartialLine) return false;
        if (_parser.PartialLineVersion != _promptVersion)
        {
            ProcessPrompt();
            if (!_parser.HasPartialLine) return false;
        }

        var raw = _parser.TakePartialLine();
        var line = _promptLine!;
        var gagged = _promptGagged;
        ResetPromptState();
        if (_promptShown)
        {
            _promptShown = false;
            PromptUpdated?.Invoke(this, null);
        }
        _parser.SuppressNextLineBreak(); // the server's newline after our command would leave an empty line

        if (!Options.LogAfterTriggers)
        {
            // LogAfterTrig off: the prompt as the MUD sent it (with the command, if commands are logged).
            if (Log is not null)
            {
                var logged = raw.Clone();
                if (echo is not null && Options.LogCommands) AppendStyled(logged, echo);
                WriteLog(logged);
            }
            if (echo is not null) AppendStyled(line, echo);
            if (!gagged) Display(line, log: false);
            else if (echo is not null) Display(echo, log: false);
            return true;
        }
        if (echo is not null && !Options.LogCommands && !gagged)
        {
            // The prompt goes to the log without the command (LogCommands off).
            WriteLog(line.Clone());
            AppendStyled(line, echo);
            Display(line, log: false);
            return true;
        }
        if (echo is not null) AppendStyled(line, echo);
        if (!gagged) Display(line);
        else if (echo is not null) Display(echo);
        return true;
    }

    /// <summary>Appends an echo line's styled runs to <paramref name="line"/> (keeping their colours).</summary>
    private static void AppendStyled(StyledLine line, StyledLine echo)
    {
        for (var i = 0; i < echo.SpanCount; i++)
        {
            var span = echo.SpanAt(i);
            line.Append(echo.Text.Substring(span.Start, span.Length), span.Style);
        }
    }

    private void ResetPromptState()
    {
        _promptVersion = -1;
        _promptRawText = null;
        _promptLine = null;
        _promptGagged = false;
    }

    private void CancelPromptTimer()
    {
        _promptTimer?.Dispose();
        _promptTimer = null;
    }

    // ================================================================== input / output (IClientHost)

    /// <summary>Queues typed input for processing on the script thread (UI entry point). Safe from any thread.</summary>
    public void SubmitInput(string input) => _dispatcher.Run(() => Guard(() => ExecuteInput(input)));

    public void ExecuteInput(string input, ScriptContext? context = null)
    {
        if (CommandProcessor is { } processor)
        {
            try
            {
                processor.ProcessInput(input, context);
            }
            catch (Exception ex)
            {
                Error($"Command error: {ex.Message}");
            }
            return;
        }
        Send(input);
    }

    /// <summary>Data queued for the MUD and not yet written to the connection (0 when not connected).</summary>
    public int PendingWrites => _connection?.PendingWrites ?? 0;

    public void Send(string text)
    {
        foreach (var line in text.Split('\n')) SendLine(line.TrimEnd('\r'));
    }

    private void SendLine(string command)
    {
        if (!IsConnected)
        {
            Error("Not connected.");
            return;
        }

        var hideEcho = false;
        if (_inputTriggerDepth == 0)
        {
            var ctx = new LineContext(new StyledLine(command) { IsLocal = true }, LineKind.Input);
            _inputTriggerDepth++;
            try
            {
                Triggers.ProcessInput(ctx);
            }
            catch (Exception ex)
            {
                Error($"Input trigger failed: {ex.Message}");
            }
            finally
            {
                _inputTriggerDepth--;
            }
            // cMUD: #NOINPUT stops the command being sent; #GAG only hides its echo (KB 2739, "#GAG in #ONINPUT").
            if (ctx.NoInput)
            {
                // No command is sent, so no echo line reaches Output(). Flush #SAY/print lines
                // queued by input triggers here or they would stay in InsertAfter forever.
                foreach (var extra in ctx.InsertAfter) DisplayInserted(extra);
                return;
            }
            hideEcho = ctx.Gagged;
            command = ctx.Line.Text;
        }

        if (AntiSpamBreak(command) is { } breaker)
        {
            EchoCommand(breaker);
            _telnet.SendData(Encoding.GetBytes(breaker + "\r\n"));
        }
        EchoCommand(command, hideEcho);
        var secret = IsPasswordMode;
        _sendingSecret = secret;
        try { _telnet.SendData(Encoding.GetBytes(command + "\r\n")); }
        finally { _sendingSecret = false; }
        if (CommandSent is not null) ReportSent(command, secret);
        Statistics.CommandsSent++;
        LastSentCommand = command;
        LastSentAt = _time.GetUtcNow();
    }

    private string? _spamLast;
    private int _spamCount;

    /// <summary>
    /// cMUD's anti-spam: when <paramref name="command"/> would be sent more than <see cref="ClientSessionOptions.SpamLimit"/>
    /// times in a row, the <see cref="ClientSessionOptions.SpamCommand"/> to send first (and the count starts again);
    /// else null. Commands shorter than <see cref="ClientSessionOptions.SpamMinLength"/> are not counted.
    /// </summary>
    private string? AntiSpamBreak(string command)
    {
        var limit = Options.SpamLimit;
        var breaker = Options.SpamCommand.Trim();
        if (limit <= 0 || breaker.Length == 0 || command.Length < Math.Max(1, Options.SpamMinLength)) return null;
        if (string.Equals(command, _spamLast, StringComparison.Ordinal)) _spamCount++;
        else
        {
            _spamLast = command;
            _spamCount = 1;
        }
        if (_spamCount <= limit) return null;
        _spamCount = 1;
        return string.Equals(breaker, command, StringComparison.Ordinal) ? null : breaker;
    }

    /// <summary>The last command line sent to the MUD (after the command-input triggers), or null.</summary>
    public string? LastSentCommand { get; private set; }

    /// <summary>When <see cref="LastSentCommand"/> was sent.</summary>
    public DateTimeOffset? LastSentAt { get; private set; }

    private void EchoCommand(string command, bool hidden = false)
    {
        var echo = Options.LocalEcho && !IsPasswordMode && !hidden ? EchoLine(command) : null;
        switch (_currentContext)
        {
            case { IsPrompt: true }:
                _deferredPromptEchoes.Add(echo);
                return;
            case { } line:
                if (echo is not null) line.InsertAfter.Add(echo); // after the line that triggered it
                return;
        }
        if (Options.EchoOnPromptLine && CommitPrompt(echo)) return;
        if (echo is not null) Display(echo);
    }

    private StyledLine EchoLine(string text)
    {
        var now = _time.GetLocalNow().DateTime;
        var formatter = Options.CommandEchoTimeFormatter ?? (t => t.ToString("HH:mm:ss"));
        var line = EchoFormat.Render(Options.CommandEchoFormat, text, now, Options.LocalEchoStyle, formatter,
            Options.CommandEchoVariableResolver);
        if (line is null)
        {
            line = new StyledLine { IsLocal = true, Timestamp = now };
            line.Append(text, Options.LocalEchoStyle);
        }
        _echoLines.AddOrUpdate(line, EchoMarker);
        return line;
    }

    /// <summary>The command echo lines (kept out of the log when <see cref="ClientSessionOptions.LogCommands"/> is off).</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<StyledLine, object> _echoLines = new();

    private static readonly object EchoMarker = new();

    public void SendRaw(string text)
    {
        if (!IsConnected) return;
        var secret = (RawData is not null || CommandSent is not null) && IsPassword(text);
        _sendingSecret = secret;
        try { _telnet.SendData(Encoding.GetBytes(text)); }
        finally { _sendingSecret = false; }
        if (CommandSent is not null) ReportSent(text.TrimEnd('\r', '\n'), secret);
    }

    /// <summary>
    /// Character mode (cMUD's <c>CharMode</c>, and its "Ctrl-Alt-key sends Ctrl-key"): sends keys to the MUD as they are
    /// pressed, IAC escaped and nothing added (no newline, no command processing, not reported as commands). With
    /// <paramref name="localEcho"/> (cMUD's <c>LocalEcho</c>) the characters typed are shown at once, as a line that
    /// Enter (CR LF) completes; Backspace (DEL or BS) takes back the last one. Control codes and escape sequences are
    /// not shown.
    /// </summary>
    public void SendKeys(string keys, bool localEcho = false)
    {
        if (!IsConnected || keys.Length == 0) return;
        _telnet.SendData(Encoding.GetBytes(keys));
        if (localEcho) EchoKeys(keys);
    }

    private int _echoedKeys; // the characters of _localPrompt that character mode's local echo put there

    private void EchoKeys(string keys)
    {
        switch (keys)
        {
            case "\r\n" or "\r" or "\n":
                _echoedKeys = 0;
                Display(new StyledLine { IsLocal = true, Timestamp = _time.GetLocalNow().DateTime });
                return;
            case "\x7f" or "\b":
                if (_echoedKeys == 0 || _localPrompt is not { Length: > 0 } typed) return;
                typed.Replace(typed.Length - 1, 1, "");
                _echoedKeys--;
                if (typed.Length == 0) _localPrompt = null;
                if (!_promptShown) PromptUpdated?.Invoke(this, _localPrompt);
                return;
        }
        if (keys[0] == '\x1b') return; // an escape sequence (arrows, F-keys)
        var text = new string(keys.Where(c => !char.IsControl(c)).ToArray());
        if (text.Length == 0) return;
        _echoedKeys += text.Length;
        EchoPrompt(new StyledLine(text, Options.LocalEchoStyle));
    }

    /// <summary>Displays local text. ANSI codes and open MXP tags (e.g. &lt;color red&gt;) are interpreted, as in cMUD's #ECHO.</summary>
    public void Echo(string text)
    {
        foreach (var line in ParseLocal(text, local: true, secureMxp: false)) Display(line);
    }

    public void Echo(StyledLine line) => Display(line);

    /// <summary>Lua print/echo: local text with #SAY timing, parsed like other locally generated output.</summary>
    public void Say(string text, LineContext? trigger)
    {
        foreach (var line in ParseLocal(text, local: true, secureMxp: false)) Say(line, trigger);
    }

    /// <summary>
    /// #SAY/#ECHO: local text that line triggers see (cMUD: "the particular buffer is still triggerable, but only
    /// recognizes display type codes"), then shown. In a trigger it is tested and shown after the triggering line.
    /// </summary>
    public void Say(StyledLine line, LineContext? trigger = null)
    {
        if (trigger is not null)
        {
            trigger.InsertAfter.Add(line);
            _sayLines.AddOrUpdate(line, EchoMarker);
            return;
        }
        ProcessLocalLine(line);
    }

    /// <summary>The #SAY/#ECHO lines waiting in a line's <see cref="LineContext.InsertAfter"/>, to be run through triggers when shown.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<StyledLine, object> _sayLines = new();

    /// <summary>A line inserted after a trigger's line: #SAY text goes through the triggers first.</summary>
    private void DisplayInserted(StyledLine line)
    {
        if (_sayLines.Remove(line)) ProcessLocalLine(line);
        else Display(line);
    }

    private void ProcessLocalLine(StyledLine line)
    {
        if (_showDepth >= Options.MaxShowDepth)
        {
            Error("#SAY nested too deeply (trigger loop?).");
            return;
        }
        _showDepth++;
        try
        {
            var ctx = new LineContext(line);
            RunTriggers(ctx, excludePromptTriggers: false);
            Output(ctx);
        }
        finally
        {
            _showDepth--;
        }
    }

    /// <summary>Processes text as if received from the MUD, so triggers fire (#SHOW). Open MXP tags are interpreted.</summary>
    public void Show(string text) => ShowCore(text, secureMxp: false);

    /// <summary>Like <see cref="Show"/> but secure MXP tags (&lt;send&gt;, &lt;a&gt;, ...) are allowed (cMUD #MXP).</summary>
    public void ShowMxp(string text) => ShowCore(text, secureMxp: true);

    private void ShowCore(string text, bool secureMxp)
    {
        if (_showDepth >= Options.MaxShowDepth)
        {
            Error("#SHOW nested too deeply (trigger loop?).");
            return;
        }
        _showDepth++;
        try
        {
            foreach (var line in ParseLocal(text, local: false, secureMxp))
                ProcessIncomingLine(line, excludePromptTriggers: false, gagged: false);
        }
        finally
        {
            _showDepth--;
        }
    }

    /// <summary>Parses locally generated text (ANSI, plus MXP unless disabled) into complete lines.</summary>
    private List<StyledLine> ParseLocal(string text, bool local, bool secureMxp)
    {
        // MUD-style $TOKEN$ colour aliases in script output (Lua print/Print, #SHOW, ...).
        // Server lines never reach here — they go through AnsiParser directly — so they stay untouched.
        text = MudColorAliases.Parse(text);
        var parser = new AnsiParser(Options.Ansi, local, _time) { EmulateVt100 = false }; // not a terminal's text
        var lines = new List<StyledLine>();
        parser.LineCompleted += lines.Add;
        if (Options.EnableMxp && (secureMxp || text.Contains('<') || text.Contains('&')))
        {
            // #MXP keeps what it defines (<!ELEMENT>, <!ENTITY>): cMUD's "User" elements and entities.
            MxpProcessor mxp;
            if (secureMxp)
            {
                mxp = _userMxp ??= NewLocalMxp();
                mxp.Reset(clearDefinitions: false);
            }
            else mxp = NewLocalMxp();
            parser.Mxp = mxp;
            if (secureMxp) parser.Feed("\x1B[6z"); // lock secure mode for the whole text
        }
        parser.Feed(text);
        // Terminate the last line through the pipeline so that unfinished MXP markup is flushed as text.
        if (text.Length > 0 && !text.EndsWith('\n')) parser.Feed("\n");
        parser.Mxp = null;
        return lines;
    }

    private MxpProcessor? _userMxp;

    private MxpProcessor NewLocalMxp()
    {
        var mxp = new MxpProcessor(new MxpOptions { Palette = Options.Ansi.Palette, SuppressMarkupOnlyLines = false, Display = Options.Mxp });
        mxp.WindowLine += OnWindowLine;
        mxp.VariableSet += SetMxpVariable;
        mxp.MediaRequested += request => MediaRequested?.Invoke(this, request);
        return mxp;
    }

    /// <summary>
    /// The MXP tag table (cMUD's Elements page): the MUD's elements (while MXP is on), the ones #MXP defined (User) and the
    /// built-in ones.
    /// </summary>
    public IReadOnlyList<MxpElementSummary> DescribeMxpElements()
    {
        var mud = _mxp?.DescribeElements() ?? new MxpProcessor().DescribeElements();
        var user = _userMxp?.DescribeElements().Where(e => e.Origin == MxpElementOrigin.Mud).Select(e => e with { Origin = MxpElementOrigin.User }).ToList() ?? [];
        return [.. mud.Where(e => e.Origin == MxpElementOrigin.Mud), .. user, .. mud.Where(e => e.Origin == MxpElementOrigin.System)];
    }

    /// <summary>The MXP entities (cMUD's Entities page): the MUD's, the ones #MXP defined (User) and the standard ones.</summary>
    public IReadOnlyList<MxpEntitySummary> DescribeMxpEntities()
    {
        var mud = _mxp?.DescribeEntities() ?? new MxpProcessor().DescribeEntities();
        var user = _userMxp?.DescribeEntities().Where(e => e.Origin == MxpElementOrigin.Mud).Select(e => e with { Origin = MxpElementOrigin.User }).ToList() ?? [];
        return [.. mud.Where(e => e.Origin == MxpElementOrigin.Mud), .. user, .. mud.Where(e => e.Origin == MxpElementOrigin.System)];
    }

    public void Error(string message)
    {
        var line = new StyledLine { IsLocal = true, Timestamp = _time.GetLocalNow().DateTime };
        line.Append(Options.ErrorPrefix + message, Options.ErrorStyle);
        Display(line);
    }

    public void SetStatus(string text)
    {
        Status = text;
        StatusChanged?.Invoke(this, text);
    }

    public void PlaySound(string? path) => SoundRequested?.Invoke(this, path);

    /// <summary>#BEEP value (see <see cref="BeepRequested"/>).</summary>
    public void Beep(int sound) => BeepRequested?.Invoke(this, sound);

    /// <summary>Asks the UI to clear the output window (#CLR).</summary>
    public void Clear() => Cleared?.Invoke(this, EventArgs.Empty);

    /// <inheritdoc />
    public void ClearScreen() => Clear();

    /// <inheritdoc />
    public ITriggerControl TriggerControl => Triggers;

    /// <inheritdoc />
    public IAlarmControl AlarmControl => Alarms;

    /// <summary>Aborts every running and waiting script in every engine (the ESC key). Safe from any thread.</summary>
    public void AbortScripts()
    {
        foreach (var engine in _engines.Values.ToList()) engine.Abort();
    }

    // ================================================================== events & settings

    public void RaiseEvent(string name, params string[] args)
    {
        if (HandlersFor(name) is { } handlers)
        {
            var all = new string[args.Length + 1];
            all[0] = string.Join(' ', args);
            args.CopyTo(all, 1);
            // The list is never changed: a handler that changes the settings makes HandlersFor build new lists.
            foreach (var handler in handlers)
            {
                if (!handler.IsEffectivelyEnabled || handler.Parent is null) continue;
                // Raised while a line's triggers run (a trigger's #RAISEEVENT): the handlers run on that line, as in cMUD, so
                // their #SUB, #GAG, #COLOR change the line that raised it.
                var context = handler.Parameters.Count == 0
                    ? new ScriptContext { Args = all, Source = handler, Line = _currentContext }
                    : new ScriptContext { Args = all, Named = NamedParameters(handler, args), Source = handler, Line = _currentContext };
                RunScript(handler.Script, handler.Language, context);
            }
        }
        EventRaised?.Invoke(this, new ScriptEventArgs(name, args));
    }

    /// <summary>An event handler's declared parameters bound to the event's arguments by position (missing ones are empty).</summary>
    private static Dictionary<string, string> NamedParameters(EventSetting handler, string[] args)
    {
        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < handler.Parameters.Count; i++)
            named[handler.Parameters[i].TrimStart('$', '%', '@')] = i < args.Length ? args[i] : "";
        return named;
    }

    private List<EventSetting>? HandlersFor(string name)
    {
        _eventHandlers ??= Profile.Active<EventSetting>()
            .GroupBy(h => h.EventName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        return _eventHandlers.GetValueOrDefault(name);
    }

    public void NotifySettingsChanged(SettingItem? item = null)
    {
        if (item is Variable variable)
        {
            // Patterns embedding @variable are recompiled; expression triggers and states are re-tested.
            Triggers.OnVariableChanged(variable);
        }
        else
        {
            Triggers.Invalidate(item);
            _eventHandlers = null;
            Alarms.Refresh();
        }
        foreach (var engine in _engines.Values.ToList())
        {
            try
            {
                engine.SettingsChanged(item);
            }
            catch (Exception ex)
            {
                Error($"{engine.Language} engine failed to refresh its caches: {ex.Message}");
            }
        }
        SettingsChanged?.Invoke(this, item);
        if (item is null or ClassFolder) RunClassScripts();
    }

    /// <summary>
    /// Runs <see cref="ClassFolder.OnEnableScript"/>/<see cref="ClassFolder.OnDisableScript"/> of classes whose effective
    /// enabled state changed since the last check (the first check only records the states).
    /// </summary>
    private void RunClassScripts()
    {
        List<(ClassFolder Class, bool Enabled)>? changed = null;
        var seen = new HashSet<ClassFolder>(ReferenceEqualityComparer.Instance);
        foreach (var cls in Profile.All<ClassFolder>())
        {
            if (cls.OnEnableScript.Length == 0 && cls.OnDisableScript.Length == 0) continue;
            seen.Add(cls);
            var now = cls.IsEffectivelyEnabled;
            if (_classStates.TryGetValue(cls, out var was) && was != now) (changed ??= new()).Add((cls, now));
            _classStates[cls] = now;
        }
        foreach (var gone in _classStates.Keys.Where(k => !seen.Contains(k)).ToList()) _classStates.Remove(gone);
        if (changed is null) return;
        foreach (var (cls, enabled) in changed)
            RunScript(enabled ? cls.OnEnableScript : cls.OnDisableScript, cls.ScriptLanguage, new ScriptContext { Source = cls });
    }

    // ================================================================== external C# plugins

    /// <summary>The session's external C# plugin host (see <c>#CSLOAD</c> and <c>%cs()</c>).</summary>
    public IPluginHost PluginHost => _pluginHost;

    // ================================================================== scheduling

    public IDisposable Schedule(TimeSpan delay, Action action)
    {
        var op = new ScheduledAction(this, action);
        op.Start(delay < TimeSpan.Zero ? TimeSpan.Zero : delay);
        return op;
    }

    /// <summary>Queues work on the script thread, reporting any exception through <see cref="Error"/>. Safe from any thread.</summary>
    public void Post(Action action) => _dispatcher.Post(() => Guard(action));

    private void Guard(Action action)
    {
        if (_disposed) return;
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Error($"Internal error: {ex.Message}");
        }
    }

    private sealed class ScheduledAction(ClientSession session, Action action) : IDisposable
    {
        private ITimer? _timer;
        private volatile bool _cancelled;

        public void Start(TimeSpan delay) =>
            _timer = session._time.CreateTimer(static s => ((ScheduledAction)s!).Elapsed(), this, delay, Timeout.InfiniteTimeSpan);

        private void Elapsed() => session.Post(() =>
        {
            if (_cancelled) return;
            _cancelled = true;
            _timer?.Dispose();
            action();
        });

        public void Dispose()
        {
            _cancelled = true;
            _timer?.Dispose();
        }
    }

    // ================================================================== logging & disposal

    /// <summary>Starts logging to a file (closing any session-owned log).</summary>
    public void StartLog(string path, LogFormat format) => StartLog(path, format, timestamps: false);

    /// <summary>Starts logging to <paramref name="path"/>; <paramref name="timestamps"/> prefixes each line with its time.</summary>
    public void StartLog(string path, LogFormat format, bool timestamps)
    {
        StopLog();
        Log = LogWriter.Create(path, format, Options.Ansi.Palette, timestamps);
        _ownsLog = true;
    }

    /// <summary>Stops logging (closing the file if it was opened by <see cref="StartLog(string, LogFormat)"/>).</summary>
    public void StopLog()
    {
        if (_ownsLog) Log?.Dispose();
        _ownsLog = false;
        Log = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        var connection = _connection;
        if (connection is not null) await connection.DisposeAsync().ConfigureAwait(false);
        void Cleanup()
        {
            _pluginHost.UnloadAll();
            CancelPromptTimer();
            Alarms.Stop();
            Triggers.ResetAll();
            StopLog();
            SetDebugFiles(null, null);
            _telnet.Dispose();
            _disposed = true;
        }

        if (_dispatcher.CheckAccess())
        {
            Cleanup();
        }
        else
        {
            try
            {
                await _dispatcher.InvokeAsync(Cleanup).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                _disposed = true; // the dispatcher is not being pumped; drop further work
            }
        }
        if (_ownsDispatcher && _dispatcher is IDisposable d) d.Dispose();
    }
}
