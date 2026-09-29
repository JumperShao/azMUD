using AMud.App.Session;
using AMud.Core.Scripting;
using AMud.Core.Text;
using Avalonia.Threading;

namespace AMud.App.ViewModels;

/// <summary>
/// The app's <see cref="IClientUi"/> for one client session (<see cref="AMud.Client.ClientSession.Ui"/>): named windows,
/// <c>#MESSAGE</c> popups, the command line, URLs, UI commands, script dialogs, the status strip, logging and saving,
/// all provided by the owning <see cref="MainWindowViewModel"/>.
/// </summary>
/// <remarks>
/// Scripts call it on the session's script thread, which in the app is the UI thread. Calls from another thread (a
/// session with its own script thread) are marshalled; dialogs are awaited by the script without blocking.
/// </remarks>
internal sealed class SessionUi(MainWindowViewModel owner, ClientMudSession session) : IClientUi
{
    /// <summary>The session this UI serves; calls for a session the window no longer shows are ignored.</summary>
    public ClientMudSession Session { get; } = session;

    private bool Current => ReferenceEquals(owner.Session, Session);

    public void WindowText(string window, StyledLine? line) => OnUi(() => owner.WindowText(window, line));

    // Named-window members added to IClientUi for zScript's #MAKEWINDOW/#CLOSE/%window (the rest keep their defaults).

    public void OpenWindow(string window, IReadOnlyDictionary<string, string> options) => OnUi(() => owner.WindowText(window, null));

    public void CloseWindow(string window) => OnUi(() => owner.CloseNamedWindow(window));

    public void ClearWindow(string window) => OnUi(() => owner.FindNamedWindow(window)?.Output.Clear());

    public IReadOnlyList<string> WindowNames => [Session.Profile.Name, .. owner.NamedWindows.Select(w => w.Name)];

    public void ShowMessage(string text, TimeSpan duration) => OnUi(() => owner.ShowMessage(text, duration));

    public void SetCommandLine(string text, bool select) => OnUi(() => owner.Input.SetText(text, select));

    public void OpenUrl(string url) => OnUi(() => owner.OpenUrl(url));

    public bool ExecuteCommand(string command) => Current && Dispatcher.UIThread.CheckAccess() && owner.ExecuteUiCommand(command);

    public Task<string?> PromptAsync(string caption, string? defaultValue = null, bool password = false) =>
        owner.Dialogs is { } d && Current ? OnUiAsync(() => d.PromptAsync(caption, defaultValue, password)) : Task.FromResult<string?>(null);

    public Task<IReadOnlyList<int>?> PickAsync(string? caption, IReadOnlyList<PickItem> items, bool multiple) =>
        owner.Dialogs is { } d && Current ? OnUiAsync(() => d.PickAsync(caption, items, multiple)) : Task.FromResult<IReadOnlyList<int>?>(null);

    public Task<int?> YesNoAsync(string question, IReadOnlyList<DialogButton> buttons) =>
        owner.Dialogs is { } d && Current ? OnUiAsync(() => d.YesNoAsync(question, buttons)) : Task.FromResult<int?>(null);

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

    private void OnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            if (Current) action();
        }
        else Dispatcher.UIThread.Post(() => { if (Current) action(); });
    }

    private static Task<T> OnUiAsync<T>(Func<Task<T>> show) =>
        Dispatcher.UIThread.CheckAccess() ? show() : Dispatcher.UIThread.InvokeAsync(show);
}
