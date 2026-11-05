using AzMud.Core.Model;
using AzMud.Core.Text;

namespace AzMud.App.Session;

/// <summary>
/// The UI-facing view of one MUD session. This is the only thing the UI knows about a connection:
/// the real <c>AzMud.Client</c> session is adapted to it (see README), and <see cref="DemoSession"/>
/// fakes a MUD so the app can run standalone.
/// </summary>
/// <remarks>
/// <para>Threading: events may be raised on any thread; the UI marshals them to the UI thread (in order).
/// Methods are called on the UI thread and must not block (queue work to the session's own thread).</para>
/// <para>Output model: <see cref="LineAdded"/> delivers a completed line (after triggers ran; gagged lines
/// are simply not raised). <see cref="PromptUpdated"/> replaces the current partial/prompt line shown after
/// the last completed line; <c>null</c> removes it. When a partial line is completed, the session raises
/// <see cref="LineAdded"/> with the full line, and the UI drops the partial line automatically.</para>
/// <para>Local echo of typed commands is the session's job (it knows about aliases, #commands and password mode).</para>
/// </remarks>
public interface IMudSession : IDisposable
{
    /// <summary>The profile (connection details + settings tree) this session runs.</summary>
    Profile Profile { get; }

    bool IsConnected { get; }

    /// <summary>A completed output line (MUD output or local echo) is ready for display.</summary>
    event EventHandler<StyledLine>? LineAdded;

    /// <summary>The current prompt / partial line changed. <c>null</c> clears it.</summary>
    event EventHandler<StyledLine?>? PromptUpdated;

    /// <summary>The whole output window should be cleared (#CLR).</summary>
    event EventHandler? OutputCleared;

    event EventHandler? Connected;

    /// <summary>Connection closed. The argument is an optional human-readable reason.</summary>
    event EventHandler<string?>? Disconnected;

    /// <summary>
    /// Telnet echo negotiation changed. <c>true</c> = the server took over echo (IAC WILL ECHO), i.e. the
    /// user is typing a password: mask the input and keep it out of history. <c>false</c> = normal.
    /// </summary>
    event EventHandler<bool>? EchoModeChanged;

    /// <summary>Status text for the status bar (#STATUS, connection progress, script errors summary...).</summary>
    event EventHandler<string>? StatusChanged;

    void Connect(string host, int port);

    /// <summary>
    /// cMUD's "Open session offline": the session is opened (its settings, map and scripts are loaded, onLoad runs) but
    /// not connected. <see cref="Connect"/> connects it later.
    /// </summary>
    void OpenOffline() { }

    void Disconnect();

    /// <summary>
    /// Text typed on the command line (may contain newlines when entered with Shift+Enter).
    /// The session runs it through the command processor (aliases, #commands, speedwalks, separators).
    /// </summary>
    void SubmitInput(string text);

    /// <summary>
    /// Character mode (cMUD's <c>CharMode</c>) and Ctrl-Alt-key: sends keys to the MUD as they are pressed, with nothing
    /// added; <paramref name="localEcho"/> shows the typed characters at once (cMUD's <c>LocalEcho</c>).
    /// </summary>
    void SendKeys(string keys, bool localEcho) { }

    /// <summary>Runs a script body (macro, button, menu action) in the given language.</summary>
    void RunScript(string code, ScriptLanguage language);

    /// <summary>Output window size in character cells, for telnet NAWS. Called (debounced) on resize.</summary>
    void SetWindowSize(int columns, int rows);

    /// <summary>The settings editor changed/added/removed an item (null = many / unknown).</summary>
    void NotifySettingsChanged(SettingItem? item = null);

    /// <summary>ESC: stops every running and waiting script (#WAIT, loops, dialogs). Safe from any thread.</summary>
    void AbortScripts() { }
}

/// <summary>Creates sessions for profiles. The lead swaps <see cref="DemoSessionFactory"/> for one that builds real client sessions.</summary>
public interface ISessionFactory
{
    IMudSession Create(Profile profile);
}
