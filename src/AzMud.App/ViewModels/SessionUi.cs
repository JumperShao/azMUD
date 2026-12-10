using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using Avalonia.Threading;

namespace AzMud.App.ViewModels;

/// <summary>
/// The app's <see cref="IClientUi"/> for one client session (<see cref="AzMud.Client.ClientSession.Ui"/>): every member,
/// provided by the session's tab (<see cref="SessionViewModel"/>) and, for the other sessions (#ALL, #EXECWIN,
/// <c>name:command</c>, #SESSION), the main window (<see cref="MainWindowViewModel"/>).
/// </summary>
/// <remarks>
/// Scripts call it on the session's script thread, which in the app is the UI thread. Calls from another thread (a
/// session with its own script thread) are marshalled; dialogs are awaited by the script without blocking. Calls for a
/// session the tab no longer shows are ignored. <see cref="IClientUi.LockAsync"/> (#AFK) keeps the interface's default,
/// a password prompt repeated until the password matches.
/// </remarks>
internal sealed class SessionUi(SessionViewModel owner, ClientMudSession session) : IClientUi
{
    /// <summary>How far back (in lines of the output) #PSUB/#GAG -n look for a line already shown.</summary>
    private const int SearchLines = 5000;

    /// <summary>The session this UI serves.</summary>
    public ClientMudSession Session { get; } = session;

    private bool Current => ReferenceEquals(owner.Session, Session);

    private MainWindowViewModel Shell => owner.Shell;

    // ------------------------------------------------------------------ windows and output

    public void WindowText(string window, StyledLine? line) => OnUi(() => owner.WindowText(window, line));

    public void OpenWindow(string window, IReadOnlyDictionary<string, string> options) => OnUi(() => owner.OpenWindow(window, options));

    public void CloseWindow(string window) => OnUi(() => owner.CloseNamedWindow(window));

    public void ClearWindow(string window) => OnUi(() => owner.FindNamedWindow(window)?.Output.Clear());

    public void RedirectOutput(string? window) => OnUi(() => owner.RedirectWindow = string.IsNullOrWhiteSpace(window) ? null : window.Trim());

    /// <summary>Every session window's name (this one first), then this session's named windows.</summary>
    public IReadOnlyList<string> WindowNames =>
    [
        owner.WindowName,
        .. Shell.Sessions.Where(s => !ReferenceEquals(s, owner) && s.HasSession).Select(s => s.WindowName),
        .. owner.NamedWindows.Select(w => w.Name),
    ];

    public void ShowMessage(string text, TimeSpan duration) => OnUi(() => owner.ShowMessage(text, duration));

    public void SetCommandLine(string text, bool select) => OnUi(() => owner.Input.SetText(text, select));

    public void OpenUrl(string url) => OnUi(() => owner.OpenUrl(url));

    public bool ExecuteCommand(string command) => Current && Dispatcher.UIThread.CheckAccess() && owner.ExecuteUiCommand(command);

    // ------------------------------------------------------------------ dialogs

    public Task<string?> PromptAsync(string caption, string? defaultValue = null, bool password = false) =>
        owner.Dialogs is { } d && Current ? OnUiAsync(() => d.PromptAsync(caption, defaultValue, password)) : Task.FromResult<string?>(null);

    public Task<IReadOnlyList<int>?> PickAsync(string? caption, IReadOnlyList<PickItem> items, bool multiple) =>
        owner.Dialogs is { } d && Current ? OnUiAsync(() => d.PickAsync(caption, items, multiple)) : Task.FromResult<IReadOnlyList<int>?>(null);

    public Task<int?> YesNoAsync(string question, IReadOnlyList<DialogButton> buttons) =>
        owner.Dialogs is { } d && Current ? OnUiAsync(() => d.YesNoAsync(question, buttons)) : Task.FromResult<int?>(null);

    // ------------------------------------------------------------------ status bar, gauges, logging

    public void SetStatusItem(string id, string text) => OnUi(() => owner.StatusStrip.SetItem(id, text));

    public void UpdateGauge(string id, string caption, double value, double max, string? color) =>
        OnUi(() => owner.StatusStrip.UpdateGauge(id, caption, value, max, color));

    public bool IsLogging => Session.Client.Log is not null;

    public bool StartLog(string? path, bool append = true) => Current && owner.StartLog(path, append);

    public void StopLog() => OnUi(owner.StopLog);

    public void WriteLog(string text)
    {
        if (Session.Client.Log is not { } log) return;
        try { log.WriteLine(new StyledLine(text) { IsLocal = true }); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { Session.Client.Error($"Logging failed: {ex.Message}"); }
    }

    public void SaveSettings() => OnUi(owner.SaveProfile);

    // ------------------------------------------------------------------ sessions (#ALL, #EXECWIN, name:command, #SESSION, #NAME)

    /// <summary>
    /// #EXECWIN / <c>name:command</c>: runs the commands in the session window called <paramref name="window"/> as though
    /// typed there (this session's own name runs them here). False when no session has that name: the engine then
    /// treats it as a named window of this session.
    /// </summary>
    public bool ExecuteInWindow(string window, string commands, bool focus)
    {
        if (Shell.FindSession(window) is not { } target) return false;
        OnUi(() =>
        {
            target.ExecuteCommands(commands);
            if (focus) Shell.Activate(target);
        }, requireCurrent: false);
        return true;
    }

    /// <summary>#ALL: runs the commands in every open session, this one included; false with only this session.</summary>
    public bool ExecuteInAllSessions(string commands)
    {
        var sessions = Shell.Sessions.Where(s => s.HasSession).ToList();
        if (sessions.Count <= 1) return false;
        OnUi(() =>
        {
            foreach (var s in sessions) s.ExecuteCommands(commands);
        }, requireCurrent: false);
        return true;
    }

    /// <summary>#SESSION: opens a new session tab for a saved session (by name or character) or a host and port.</summary>
    public bool OpenSession(string hostOrSession, int? port)
    {
        if (Dispatcher.UIThread.CheckAccess()) return Shell.OpenSession(hostOrSession, port);
        Dispatcher.UIThread.Post(() => Shell.OpenSession(hostOrSession, port));
        return true;
    }

    public void RenameWindow(string name) => OnUi(() => owner.WindowName = name.Trim());

    /// <summary><c>::command</c> (null: back to this session's window) or a session/named window by name.</summary>
    public void FocusWindow(string? window) => OnUi(() =>
    {
        if (window is null || string.Equals(window, owner.WindowName, StringComparison.OrdinalIgnoreCase))
        {
            Shell.Activate(owner);
            Shell.RequestInputFocus();
        }
        else if (Shell.FindSession(window) is { } other) Shell.Activate(other);
        else if (owner.FindNamedWindow(window) is { } named) owner.SelectedNamedWindow = named;
    }, requireCurrent: false);

    public int? AutoHide(string window, int? newState) => Dispatcher.UIThread.CheckAccess() && Current ? owner.AutoHide(window, newState) : null;

    // ------------------------------------------------------------------ user-interface state

    /// <summary>%curwin: null while this session's tab is the active one, else the active session's window name.</summary>
    public string? ActiveWindow => ReferenceEquals(Shell.Active, owner) ? null : Shell.Active.WindowName;

    public int SessionNumber => owner.Number;

    public string SelectedText => owner.SelectedTextProvider?.Invoke() ?? "";

    public string ClickedLine => owner.LastClick?.Line ?? "";

    public string ClickedWord => owner.LastClick?.Word ?? "";

    public int ClickedColumn => owner.LastClick?.Column ?? 0;

    public string MenuCaption => owner.MenuCaption;

    public bool EditSetting(SettingItem item) => Current && Dispatcher.UIThread.CheckAccess() && owner.EditSetting(item);

    public void SetFrozen(bool frozen) => OnUi(() => owner.SetFrozen(frozen));

    public void SetWordWrap(bool enabled, int column) => OnUi(() => owner.SetWordWrap(enabled, column));

    public void ShowImage(string? path) => OnUi(() => owner.ShowImage(path));

    public void ShowPicture(string path) => OnUi(() => owner.ShowPicture(path));

    public void InsertPicture(string source) => OnUi(() => owner.InsertPicture(source));

    public void PkuFullme(string filename) => OnUi(() => owner.PkuFullme(filename));

    public void SetIconState(int state) => OnUi(() =>
    {
        owner.IconState = state is >= 1 and <= 4 ? state : 1;
        Shell.OnIconStateChanged();
    });

    public string? ClipboardText
    {
        get => Dispatcher.UIThread.CheckAccess() ? Shell.Clipboard?.GetText() : null;
        set
        {
            if (value is not null) OnUi(() => Shell.Clipboard?.SetText(value), requireCurrent: false);
        }
    }

    /// <summary>#LAUNCH: opens a document, folder or URL with the system's default handler; programs are never run.</summary>
    public bool LaunchProgram(string commandLine)
    {
        if (ProgramLauncher.Resolve(commandLine, owner.ProfileDirectory) is not { } target) return false;
        OnUi(() => Shell.Windows.OpenUri(target), requireCurrent: false);
        return true;
    }

    public string? Preference(string id, string? newValue) => Dispatcher.UIThread.CheckAccess() ? owner.Preference(id, newValue) : null;

    public bool ShowHelp(string? topic)
    {
        OnUi(() => owner.ShowHelp(topic), requireCurrent: false);
        return true;
    }

    /// <summary>#CLAUDE: the Claude pane (and the message), when Claude Code is installed. It can only post a message.</summary>
    public bool AskClaude(string? text)
    {
        if (!owner.Shell.IsClaudeAvailable) return false;
        OnUi(() => owner.AskClaude(text), requireCurrent: false);
        return true;
    }

    public void SetSystemStyle(int style, IReadOnlyDictionary<string, string> definition) => OnUi(() => owner.SetSystemStyle(style, definition));

    /// <summary>
    /// #PSUB/#PCOL on a line already shown: the line (<see cref="IClientHost.RecentLines"/>[^linesBack]) takes the new
    /// text and colours in place, so later edits and <c>%line</c> see them, and the output redraws it.
    /// </summary>
    public void ReplaceLine(int linesBack, StyledLine line)
    {
        var recent = Session.Client.RecentLines;
        if (linesBack < 1 || linesBack > recent.Count) return;
        var original = recent[^linesBack];
        if (!ReferenceEquals(original, line))
        {
            original.Runs.Clear();
            foreach (var run in line.Runs) original.Runs.Add(new TextRun(run.Text, run.Style));
        }
        OnUi(() => owner.EnqueueAfterOutput(() =>
        {
            var index = owner.Output.IndexOf(original, SearchLines);
            if (index >= 0) owner.Output.Replace(index, original);
        }));
    }

    /// <summary>#ECHO from a session whose window does not have the focus: the line goes to the focused session window.</summary>
    public bool EchoToFocusedWindow(StyledLine line)
    {
        var active = Shell.Active;
        if (ReferenceEquals(active, owner) || active.Client?.Client is not { } client) return false;
        OnUi(() => client.Say(line), requireCurrent: false);
        return true;
    }

    /// <summary>#GAG outside a trigger: removes one line shown (<see cref="IClientHost.RecentLines"/>[^linesBack]) from the output.</summary>
    public void RemoveLine(int linesBack)
    {
        var recent = Session.Client.RecentLines;
        if (linesBack < 1 || linesBack > recent.Count) return;
        var line = recent[^linesBack];
        OnUi(() => owner.EnqueueAfterOutput(() =>
        {
            var index = owner.Output.IndexOf(line, SearchLines);
            if (index >= 0) owner.Output.Remove([index]);
        }));
    }

    /// <summary>#GAG -n: removes the <paramref name="count"/> most recent lines shown from the output.</summary>
    public void RemoveLines(int count)
    {
        var recent = Session.Client.RecentLines;
        if (count <= 0 || recent.Count == 0) return;
        var lines = recent.Skip(Math.Max(0, recent.Count - count)).ToList();
        OnUi(() => owner.EnqueueAfterOutput(() =>
        {
            var indices = lines.Select(l => owner.Output.IndexOf(l, SearchLines)).Where(i => i >= 0).ToList();
            owner.Output.Remove(indices);
        }));
    }

    // ------------------------------------------------------------------ packages

    public bool LoadPackage(string path) => Current && Dispatcher.UIThread.CheckAccess() && owner.LoadPackage(path);

    public bool UnloadPackage(string name) => Current && Dispatcher.UIThread.CheckAccess() && owner.UnloadPackage(name);

    public IReadOnlyList<string>? GetPackages(string? window) => Target(window)?.GetPackages();

    public bool SetPackages(string? window, IReadOnlyList<string> packages) =>
        Dispatcher.UIThread.CheckAccess() && Target(window) is { } target && target.SetPackages(packages);

    private SessionViewModel? Target(string? window) =>
        string.IsNullOrWhiteSpace(window) || string.Equals(window, owner.WindowName, StringComparison.OrdinalIgnoreCase) ? owner : Shell.FindSession(window);

    // ------------------------------------------------------------------ debugger

    public void ShowDebugger(bool? show) => OnUi(() => owner.ShowDebugger(show));

    public void DebugMessage(string text) => OnUi(() => owner.DebugMessage(text));

    // ------------------------------------------------------------------ helpers

    private void OnUi(Action action, bool requireCurrent = true)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            if (!requireCurrent || Current) action();
        }
        else Dispatcher.UIThread.Post(() => { if (!requireCurrent || Current) action(); });
    }

    private static Task<T> OnUiAsync<T>(Func<Task<T>> show) =>
        Dispatcher.UIThread.CheckAccess() ? show() : Dispatcher.UIThread.InvokeAsync(show);
}
