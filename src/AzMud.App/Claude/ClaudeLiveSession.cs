namespace AzMud.App.Claude;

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

/// <summary>A probe's watcher as the confirmation card shows it.</summary>
public sealed record LiveWatcher(string Name, string Pattern, string Capture, bool IsRegex);

/// <summary>
/// What a probe adds to its request (<see cref="LiveRequest.Probe"/>): the temporary watchers, when it stops and its
/// longest wait. The commands are the request's actions.
/// </summary>
public sealed record LiveProbe(IReadOnlyList<LiveWatcher> Watchers, string Until, TimeSpan Timeout);

/// <summary>A request to act in the live session, as the user is asked about it.</summary>
/// <param name="Probe">A probe (<c>probe</c>): the actions are its commands, and these watchers read the output meanwhile.</param>
public sealed record LiveRequest(IReadOnlyList<LiveAction> Actions, string? Reason, LiveProbe? Probe = null);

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

    /// <summary>
    /// A probe's tap on the MUD's output (UI thread): <paramref name="onLine"/> gets each line from the MUD as received
    /// (<see cref="AzMud.Client.ClientSession.ObserveLines"/>: a passive observer, not a setting) and
    /// <paramref name="onDisconnected"/> is called if the session disconnects, both on the session's thread. Disposing the
    /// tap (UI thread) removes both. Null when the session cannot be tapped.
    /// </summary>
    ILiveLineTap? Tap(Action<AzMud.Client.ObservedLine> onLine, Action onDisconnected) => null;
}

public interface ILiveCapture : IDisposable
{
    IReadOnlyList<string> Lines { get; }
}

/// <summary>A probe's tap on the session (<see cref="ILiveSessionHost.Tap"/>); disposing it (UI thread) removes it.</summary>
public interface ILiveLineTap : IDisposable
{
    /// <summary>
    /// The lines masked as <c>get_scrollback</c> masks them (what was shown while the MUD asked for a password, the saved
    /// password), with colour names. Any thread: it uses only what was taken when the tap started.
    /// </summary>
    IReadOnlyList<ClaudeScrollbackLine> Mask(IReadOnlyList<(AzMud.Core.Text.StyledLine Line, bool PasswordMode)> lines);
}

/// <summary>
/// The only way anything Claude asks for runs in the live session: <c>send_to_mud</c> (text to the MUD) and
/// <c>run_in_session</c> (a typed command, an alias, a macro, a button, a menu item, an event, a function or a script)
/// both come here. Each request is resolved against the live settings, shown to the user exactly as it will run, and run
/// only after Allow; Deny, a closed pane, a new chat or a cancelled run refuses it, and nothing of it runs. There is no
/// "always allow": every request is asked about. Requests are refused without asking while the session is not connected
/// or the MUD is asking for a password, and checked again after the answer. Allowed actions run in the order shown and
/// nothing else; then the session's output is collected for a short while for Claude to read. <c>probe</c> comes here too
/// (<see cref="ProbeAsync"/>): one request, one answer, for its commands and its temporary watchers.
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

    /// <summary>
    /// A probe (<c>probe</c>): one Allow covers sending <see cref="ProbeSpec.Commands"/> and reading the output with
    /// <see cref="ProbeSpec.Watchers"/>. Denied, nothing is sent and nothing is installed. Allowed, a passive tap goes on
    /// the session's output (<see cref="ILiveSessionHost.Tap"/>: not a trigger, not a setting, nothing saved), the
    /// commands are sent, the lines are collected until the stop condition, the timeout, <see cref="ProbeSpec.MaxLines"/>,
    /// a disconnect or the run's cancellation, and the tap is removed (always, in a <c>finally</c>). Then the lines are
    /// masked and matched off the UI thread. The result is null when nothing ran; the message is for Claude.
    /// </summary>
    /// <remarks>
    /// The hand-off: the session's thread only appends to the <see cref="ProbeCollector"/> (one lock) and completes its
    /// stop; this method waits on that, its own clock and the token. Installing, sending and removing happen on the UI
    /// thread (the session's thread in the app), in that order.
    /// </remarks>
    public async Task<(bool Done, string Message, ProbeResult? Result)> ProbeAsync(ProbeSpec spec, string id, CancellationToken cancellationToken)
    {
        var requests = spec.Commands.Select(c => new LiveActionRequest(spec.Typed ? LiveActionKind.Input : LiveActionKind.Send, c)).ToList();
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
                else errors.Add(error ?? $"cannot send {r.Text}");
            }
        }).ConfigureAwait(false);
        if (!state.Connected) return (false, "Refused: the session is not connected to the MUD. Use simulate with watch to test patterns instead.", null);
        if (state.Password) return (false, "Refused: the MUD is asking for a password. Nothing may be sent now.", null);
        if (errors.Count > 0) return (false, "Nothing was asked or sent:\n- " + string.Join("\n- ", errors), null);

        var probe = new LiveProbe(spec.Watchers.Select(w => new LiveWatcher(w.Name, w.Pattern, w.CaptureName, w.IsRegex)).ToList(),
            spec.Until.Describe(spec.Commands.Count), spec.Timeout);
        Asked++;
        bool allowed;
        IsWaitingForUser = true;
        try
        {
            allowed = await _confirmation.ConfirmAsync(new LiveRequest(actions, spec.Reason, probe), cancellationToken).ConfigureAwait(false);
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
            return (false, "The user denied this probe. Nothing was sent and no watcher was installed. Do not ask again for the same thing; " +
                           "use simulate, or say in your answer what they could try themselves.", null);

        Allowed++;
        var collector = new ProbeCollector(spec);
        ILiveLineTap? tap = null;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        ProbeOutcome outcome;
        try
        {
            await _onUiThread(() =>
            {
                // Again: the user may have taken a while to answer.
                if (!_host.IsConnected || _host.IsPasswordMode) return;
                tap = _host.Tap(collector.Add, collector.Disconnected);
                if (tap is null) return;
                collector.Started();
                foreach (var action in actions) _host.Execute(action);
            }).ConfigureAwait(false);
            if (tap is null)
                return (false, "Not run: the session disconnected, or the MUD asked for a password, while the user was deciding (or this session cannot be probed). Nothing was sent.", null);
            outcome = await WaitAsync(collector, spec, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            collector.Close();
            if (tap is { } installed)
            {
                try
                {
                    await _onUiThread(installed.Dispose).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException) { }
            }
        }

        var observed = collector.Lines();
        var masked = tap!.Mask(observed.Select(l => (l.Line, l.PasswordMode)).ToList());
        var lines = masked.Select((l, i) => new ProbeLine(i + 1, l.Text, l.Colored, observed[i].IsPrompt)).ToList();
        var result = new ProbeResult(id, spec, outcome, lines, ClaudeProbe.Match(spec.Watchers, lines),
            System.Diagnostics.Stopwatch.GetElapsedTime(started), observed.Count(l => l.IsPrompt));
        return (true, result.ToText(), result);
    }

    /// <summary>Waits for the collector's stop, the quiet time, the timeout or the token, whichever comes first.</summary>
    private static async Task<ProbeOutcome> WaitAsync(ProbeCollector collector, ProbeSpec spec, CancellationToken cancellationToken)
    {
        var deadline = System.Diagnostics.Stopwatch.GetTimestamp();
        var step = TimeSpan.FromMilliseconds(25);
        while (true)
        {
            if (collector.Stopped.IsCompleted) return await collector.Stopped.ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested) return ProbeOutcome.Cancelled;
            if (System.Diagnostics.Stopwatch.GetElapsedTime(deadline) >= spec.Timeout) return ProbeOutcome.Timeout;
            if (spec.Until.Kind == ProbeStopKind.Quiet && collector.SinceLastLine >= spec.Until.Quiet) return ProbeOutcome.Quiet;
            try
            {
                await Task.WhenAny(collector.Stopped, Task.Delay(step, cancellationToken)).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
        }
    }
}
