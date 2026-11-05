using AzMud.App.Mapping;
using AzMud.App.Scripting;
using AzMud.App.Services;
using AzMud.Client;
using AzMud.Client.Mxp;
using AzMud.Client.Net;
using AzMud.Client.Threading;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;

namespace AzMud.App.Session;

/// <summary>Adapts AzMud.Client's <see cref="ClientSession"/> to the UI-facing <see cref="IMudSession"/>.</summary>
public sealed class ClientMudSession : IMudSession
{
    private readonly ClientSession _session;
    private bool _loaded;

    public ClientMudSession(ClientSession session, SessionMapper? mapper = null)
    {
        _session = session;
        Mapper = mapper;
        _session.LineAdded += (_, line) => LineAdded?.Invoke(this, line);
        _session.PromptUpdated += (_, line) => PromptUpdated?.Invoke(this, line);
        // MXP <DEST> text goes to the UI's named windows (ClientSession.Ui); without a UI it is shown in the main window.
        _session.WindowLineAdded += (_, e) => LineAdded?.Invoke(this, e.Line);
        _session.Cleared += (_, _) => OutputCleared?.Invoke(this, EventArgs.Empty);
        _session.Connected += (_, _) => Connected?.Invoke(this, EventArgs.Empty);
        _session.Disconnected += (_, e) => Disconnected?.Invoke(this, e.Error?.Message ?? e.Reason.ToString());
        _session.EchoModeChanged += (_, password) => EchoModeChanged?.Invoke(this, password);
        _session.StatusChanged += (_, text) => StatusChanged?.Invoke(this, text);
    }

    /// <summary>The underlying client session (for engines, mapper and other subsystems).</summary>
    public ClientSession Client => _session;

    /// <summary>The session's mapper (map file, room tracking, walking).</summary>
    public SessionMapper? Mapper { get; }

    /// <summary>Automatic login through the profile's AutoLog class (and its detection), when the factory attached it.</summary>
    public AutoLog? AutoLog { get; init; }

    /// <summary>The session's script engines (zScript, Lua), when the factory attached them.</summary>
    public SessionScripting? Scripting => SessionScripting.For(_session);

    public Profile Profile => _session.Profile;

    public bool IsConnected => _session.IsConnected;

    public event EventHandler<StyledLine>? LineAdded;
    public event EventHandler<StyledLine?>? PromptUpdated;
    public event EventHandler? OutputCleared;
    public event EventHandler? Connected;
    public event EventHandler<string?>? Disconnected;
    public event EventHandler<bool>? EchoModeChanged;
    public event EventHandler<string>? StatusChanged;

    public void Connect(string host, int port)
    {
        RaiseLoad();
        _session.Connect(host, port);
    }

    /// <summary>Open offline: the session's settings are loaded (onLoad runs) without connecting.</summary>
    public void OpenOffline() => RaiseLoad();

    private void RaiseLoad()
    {
        if (_loaded) return;
        // cMUD's onLoad: the session's settings are loaded (raised once, before the first onConnect).
        _loaded = true;
        _session.Post(() => _session.RaiseEvent("onLoad"));
    }

    public void Disconnect() => _session.Disconnect();

    public void SubmitInput(string text)
    {
        // Until a command processor reports moves itself, tell the mapper about typed movement commands.
        if (Mapper is { } mapper) _session.Dispatcher.Run(() => mapper.OnInputSubmitted(text));
        if (AutoLog is { } autoLog) _session.Dispatcher.Run(() => autoLog.OnUserInput(text));
        _session.SubmitInput(text);
    }

    public void SendKeys(string keys, bool localEcho) => _session.SendKeys(keys, localEcho);

    public void RunScript(string code, ScriptLanguage language) =>
        _session.Post(() => _session.RunScript(code, language, new ScriptContext()));

    public void SetWindowSize(int columns, int rows) => _session.Post(() => _session.SetWindowSize(columns, rows));

    public void NotifySettingsChanged(SettingItem? item = null) => _session.Post(() => _session.NotifySettingsChanged(item));

    /// <summary>ESC: stops every running and waiting script (all engines). Safe from any thread.</summary>
    public void AbortScripts() => _session.AbortScripts();

    /// <summary>
    /// Handles a clicked output link that is not a plain web URL: MXP send links run their first command,
    /// other text is sent as a command. Returns the URL to open instead, for MXP &lt;A&gt; links.
    /// </summary>
    public string? ActivateLink(string link)
    {
        if (!link.StartsWith("mxp:", StringComparison.OrdinalIgnoreCase))
        {
            SubmitInput(link);
            return null;
        }
        var mxp = MxpLink.Parse(link);
        if (mxp.Kind == MxpLinkKind.Url) return mxp.Url;
        if (mxp.Commands.Count > 0) SubmitInput(mxp.Commands[0]);
        return null;
    }

    // Fire-and-forget: disposal disconnects and drains the script thread, which must not block the UI thread.
    public void Dispose()
    {
        _session.Dispatcher.Run(() =>
        {
            if (Scripting is { } scripting)
            {
                if (_loaded) _session.RaiseEvent("onExit"); // cMUD: the session window closes
                scripting.Dispose();
            }
            Mapper?.Dispose(); // saves and closes the map
            _session.Ui = null;
        });
        _ = _session.DisposeAsync();
    }
}

/// <summary>
/// Creates real client sessions. The "Demo World" sample profile keeps using <see cref="DemoSession"/>; profiles for
/// <see cref="LoopbackMud.Host"/> connect to <see cref="Loopback"/> in-process.
/// Every session runs on the UI thread (<see cref="Dispatcher"/>, see <see cref="AvaloniaScriptDispatcher"/>) and gets a
/// <see cref="SessionMapper"/>. <see cref="Configure"/> hooks attach script engines and other subsystems.
/// </summary>
public sealed class ClientSessionFactory : ISessionFactory
{
    private readonly DemoSessionFactory _demo = new();

    /// <param name="scripting">Attach the zScript and Lua engines to every session (<see cref="SessionScripting"/>).</param>
    public ClientSessionFactory(bool scripting = true)
    {
        if (scripting) Configure.Add(session => SessionScripting.Attach(session, DataDirectory));
    }

    /// <summary>Called for every new session, in order, before it is handed to the UI.</summary>
    public List<Action<ClientSession>> Configure { get; } = new();

    /// <summary>
    /// The data root whose <c>sessions/</c> folder holds the session folders (Lua scripts, zScript files, logs, new maps):
    /// <see cref="AppPaths.Home"/> by default. A profile saved by the profile store keeps the folder the store gave it.
    /// </summary>
    public string DataDirectory { get; set; } = AppPaths.Home;

    /// <summary>The script thread of new sessions: the UI thread by default (cMUD's model).</summary>
    public IScriptDispatcher Dispatcher { get; init; } = AvaloniaScriptDispatcher.Shared;

    /// <summary>Transport override (tests); null = TCP, or the loopback MUD for its host.</summary>
    public Func<ITransport>? TransportFactory { get; init; }

    /// <summary>The in-process test MUD used for profiles whose host is <see cref="LoopbackMud.Host"/>.</summary>
    public LoopbackMud Loopback { get; set; } = new();

    public IMudSession Create(Profile profile)
    {
        if (SampleProfiles.IsDemo(profile)) return _demo.Create(profile);
        var transport = TransportFactory
                        ?? (string.Equals(profile.Host, LoopbackMud.Host, StringComparison.OrdinalIgnoreCase) ? Loopback.CreateTransport : null);
        var session = new ClientSession(profile, dispatcher: Dispatcher, transportFactory: transport);
        var mapper = new SessionMapper(profile, session) { SessionDirectory = SessionScripting.ProfileDirectoryFor(DataDirectory, profile) };
        foreach (var configure in Configure) configure(session);
        return new ClientMudSession(session, mapper) { AutoLog = new AutoLog(session) };
    }
}
