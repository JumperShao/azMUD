namespace AMud.App.Claude;

/// <summary>What Claude asks to do in the live session.</summary>
public enum LiveActionKind
{
    /// <summary>Text sent to the MUD as it is (no aliases, no #commands, no input triggers).</summary>
    Send,
    /// <summary>A command line as if the user typed it (aliases, #commands, speedwalks run).</summary>
    Input,
    /// <summary>One of the session's aliases, with arguments.</summary>
    Alias,
    /// <summary>A macro's script (as pressing its key).</summary>
    Macro,
    /// <summary>A button's script (as clicking it).</summary>
    Button,
    /// <summary>A menu item's script.</summary>
    Menu,
    /// <summary>An event raised (#RAISEEVENT): every handler of it runs.</summary>
    Event,
    /// <summary>A user function called (@name(args)).</summary>
    Function,
    /// <summary>A script (zScript or Lua) run in the session.</summary>
    Script,
}

/// <summary>What Claude asked for: the kind, the name (alias, key, caption, event, function) or text, and arguments.</summary>
public sealed record LiveActionRequest(LiveActionKind Kind, string Text, string? Arguments = null, bool Lua = false);

/// <summary>
/// One thing to do in the live session, resolved against the live settings and shown to the user exactly so:
/// <see cref="Description"/> (what), <see cref="Command"/> (the line typed or sent, or the script that runs) and, for a
/// setting, the script it runs (<see cref="Script"/>). What runs is exactly what was shown.
/// </summary>
public sealed record LiveAction(LiveActionKind Kind, string Description, string Command, string? Script = null, bool Lua = false);

/// <summary>A request to act in the live session, as the user is asked about it.</summary>
public sealed record LiveRequest(IReadOnlyList<LiveAction> Actions, string? Reason);

/// <summary>Asks the user whether Claude may do <see cref="LiveRequest.Actions"/>: true for Allow. One request, one answer.</summary>
public interface ILiveConfirmation
{
    Task<bool> ConfirmAsync(LiveRequest request, CancellationToken cancellationToken);
}

/// <summary>What the live session must offer: its state, finding settings, and doing an allowed action (all on the UI thread).</summary>
public interface ILiveSessionHost
{
    bool IsConnected { get; }

    /// <summary>The MUD has input hidden (it asked for a password).</summary>
    bool IsPasswordMode { get; }

    /// <summary>
    /// What <paramref name="request"/> would do in the live session (the alias, macro, button... it names, with its
    /// script), or an error (no such setting).
    /// </summary>
    (LiveAction? Action, string? Error) Resolve(LiveActionRequest request);

    /// <summary>Does one action (already allowed by the user).</summary>
    void Execute(LiveAction action);

    /// <summary>Starts collecting the lines the session shows (masked); disposing stops.</summary>
    ILiveCapture Capture();
}

public interface ILiveCapture : IDisposable
{
    IReadOnlyList<string> Lines { get; }
}

/// <summary>
/// The only way anything Claude asks for runs in the live session: <c>send_to_mud</c> (text to the MUD) and
/// <c>run_in_session</c> (a typed command, an alias, a macro, a button, a menu item, an event, a function or a script)
/// both come here. Each request is resolved against the live settings, shown to the user exactly as it will run, and run
/// only after Allow; Deny, a closed pane, a new chat or a cancelled run refuses it, and nothing of it runs. There is no
/// "always allow": every request is asked about. Requests are refused without asking while the session is not connected
/// or the MUD is asking for a password, and checked again after the answer. Allowed actions run in the order shown and
/// nothing else; then the session's output is collected for a short while for Claude to read.
/// </summary>
/// <remarks>
/// Scripts cannot answer for the user: the answer comes only from <see cref="ILiveConfirmation"/>, which in the app is the
/// chat pane's Allow and Deny buttons. <c>#CLAUDE</c> only sends a message to Claude; it has no way to allow anything.
/// </remarks>
public sealed class ClaudeLiveSession
{
    /// <summary>The most actions one request may hold.</summary>
    public const int MaxActions = 20;

    /// <summary>The longest Claude may wait for the MUD's answer, and the most lines it gets.</summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(5);

    public static readonly TimeSpan DefaultWait = TimeSpan.FromMilliseconds(1500);

    public const int MaxResponseLines = 100;

    private readonly ILiveSessionHost _host;
    private readonly ILiveConfirmation _confirmation;
    private readonly Func<Action, Task> _onUiThread;

    /// <param name="onUiThread">Runs an action on the UI thread (the session's methods are UI-thread only).</param>
    public ClaudeLiveSession(ILiveSessionHost host, ILiveConfirmation confirmation, Func<Action, Task> onUiThread)
    {
        _host = host;
        _confirmation = confirmation;
        _onUiThread = onUiThread;
    }

    /// <summary>Requests the user was asked about, and allowed (tests).</summary>
    public int Asked { get; private set; }

    public int Allowed { get; private set; }

    /// <summary>A request is waiting for the user (the run's inactivity timeout does not count this time).</summary>
    public bool IsWaitingForUser { get; private set; }

    /// <summary>
    /// Resolves the requests, asks the user, then (when allowed) runs them in order and returns what the session showed in
    /// the <paramref name="wait"/> after. The message is for Claude.
    /// </summary>
    public async Task<(bool Done, string Message)> RunAsync(IReadOnlyList<LiveActionRequest> requests, string? reason, TimeSpan wait,
        CancellationToken cancellationToken)
    {
        if (requests.Count == 0) return (false, "Nothing to run.");
        if (requests.Count > MaxActions) return (false, $"At most {MaxActions} actions at once.");
        var actions = new List<LiveAction>();
        var errors = new List<string>();
        var state = (Connected: false, Password: false);
        await _onUiThread(() =>
        {
            state = (_host.IsConnected, _host.IsPasswordMode);
            foreach (var r in requests)
            {
                var (action, error) = _host.Resolve(r);
                if (action is not null) actions.Add(action);
                else errors.Add(error ?? $"cannot run {r.Kind} {r.Text}");
            }
        }).ConfigureAwait(false);
        if (!state.Connected) return (false, "Refused: the session is not connected to the MUD. Use simulate to test instead.");
        if (state.Password) return (false, "Refused: the MUD is asking for a password. Nothing may be sent now.");
        if (errors.Count > 0) return (false, "Nothing was asked or run:\n- " + string.Join("\n- ", errors));

        Asked++;
        bool allowed;
        IsWaitingForUser = true;
        try
        {
            allowed = await _confirmation.ConfirmAsync(new LiveRequest(actions, string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            allowed = false;
        }
        finally
        {
            IsWaitingForUser = false;
        }
        if (!allowed || cancellationToken.IsCancellationRequested)
            return (false, "The user denied this. Nothing was sent or run. Do not ask again for the same thing; use simulate, or say in your answer what they could try themselves.");

        Allowed++;
        ILiveCapture? capture = null;
        await _onUiThread(() =>
        {
            // Again: the user may have taken a while to answer.
            if (!_host.IsConnected || _host.IsPasswordMode) return;
            capture = _host.Capture();
            foreach (var action in actions) _host.Execute(action);
        }).ConfigureAwait(false);
        if (capture is null) return (false, "Not run: the session disconnected, or the MUD asked for a password, while the user was deciding.");

        var waited = wait <= TimeSpan.Zero ? DefaultWait : wait > MaxWait ? MaxWait : wait;
        try
        {
            await Task.Delay(waited, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        IReadOnlyList<string> lines = [];
        await _onUiThread(() =>
        {
            lines = capture.Lines.ToList();
            capture.Dispose();
        }).ConfigureAwait(false);
        var shown = lines.Count > MaxResponseLines ? lines.Skip(lines.Count - MaxResponseLines).ToList() : lines;
        return (true, $"Done: the user allowed it and {actions.Count} action{(actions.Count == 1 ? "" : "s")} ran. " +
                      $"In the next {waited.TotalSeconds:0.#} s the session showed {shown.Count} line{(shown.Count == 1 ? "" : "s")}:\n" + string.Join('\n', shown));
    }
}
