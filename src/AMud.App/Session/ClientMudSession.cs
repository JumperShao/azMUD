using AMud.App.Mapping;
using AMud.App.Services;
using AMud.Client;
using AMud.Client.Mxp;
using AMud.Client.Net;
using AMud.Client.Threading;
using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.Core.Text;

namespace AMud.App.Session;

/// <summary>Adapts AMud.Client's <see cref="ClientSession"/> to the UI-facing <see cref="IMudSession"/>.</summary>
public sealed class ClientMudSession : IMudSession
{
    private readonly ClientSession _session;

    public ClientMudSession(ClientSession session, SessionMapper? mapper = null)
    {
        _session = session;
        Mapper = mapper;
        _session.LineAdded += (_, line) => LineAdded?.Invoke(this, line);
        _session.PromptUpdated += (_, line) => PromptUpdated?.Invoke(this, line);
        // Until the UI has named windows, MXP <DEST> text is shown in the main window.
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

    public Profile Profile => _session.Profile;

    public bool IsConnected => _session.IsConnected;

    public event EventHandler<StyledLine>? LineAdded;
    public event EventHandler<StyledLine?>? PromptUpdated;
    public event EventHandler? OutputCleared;
    public event EventHandler? Connected;
    public event EventHandler<string?>? Disconnected;
    public event EventHandler<bool>? EchoModeChanged;
    public event EventHandler<string>? StatusChanged;

    public void Connect(string host, int port) => _session.Connect(host, port);

    public void Disconnect() => _session.Disconnect();

    public void SubmitInput(string text)
    {
        // Until a command processor reports moves itself, tell the mapper about typed movement commands.
        if (Mapper is { } mapper) _session.Dispatcher.Run(() => mapper.OnInputSubmitted(text));
        _session.SubmitInput(text);
    }

    public void RunScript(string code, ScriptLanguage language) =>
        _session.Post(() => _session.RunScript(code, language, new ScriptContext()));

    public void SetWindowSize(int columns, int rows) => _session.Post(() => _session.SetWindowSize(columns, rows));

    public void NotifySettingsChanged(SettingItem? item = null) => _session.Post(() => _session.NotifySettingsChanged(item));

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
        if (Mapper is { } mapper) _session.Dispatcher.Run(mapper.Dispose); // saves and closes the map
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

    /// <summary>Called for every new session, in order, before it is handed to the UI.</summary>
    public List<Action<ClientSession>> Configure { get; } = new();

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
        var mapper = new SessionMapper(profile, session);
        foreach (var configure in Configure) configure(session);
        return new ClientMudSession(session, mapper);
    }
}
