using System.Collections.ObjectModel;
using AMud.App.Claude;
using AMud.Core.Model;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>What the Claude pane needs from its session tab.</summary>
public interface IClaudeChatHost
{
    /// <summary>The Claude Code CLI (looked up each time: the app may replace it).</summary>
    ClaudeIntegration Claude { get; }

    /// <summary>Claude Code was found or lost.</summary>
    event EventHandler? AvailabilityChanged;

    /// <summary>What Claude may read this turn (UI thread): the scrollback (unless the preference is off), variables, settings.</summary>
    ClaudeContextSnapshot TakeSnapshot(string targetClass);

    /// <summary>The sandbox, with a copy of the session's settings as edited (UI thread).</summary>
    ClaudeSimulator CreateSimulator();

    /// <summary>The live session for <c>send_to_mud</c> and <c>run_in_session</c>; null without a session.</summary>
    ILiveSessionHost? Live { get; }

    /// <summary>The class paths of the session (the target class choices).</summary>
    IReadOnlyList<string> ClassPaths();

    /// <summary>Adds proposed settings to the package editor as unsaved drafts (opening it); the status text.</summary>
    string AddToPackage(IReadOnlyList<ProposedSetting> settings);

    /// <summary>The <c>ClaudeModel</c>, <c>ClaudeEffort</c> and <c>ClaudeScrollback</c> preferences of the session.</summary>
    string? PreferredModel { get; }

    string? PreferredEffort { get; }

    bool ShareScrollback { get; }

    /// <summary>The preference's timeout (minutes without a sign of life).</summary>
    TimeSpan Timeout { get; }

    /// <summary>Brings the pane to the front.</summary>
    void ShowPane();
}

public enum ChatRole
{
    User,
    Assistant,
    /// <summary>What Claude is doing (its tool calls), one line per turn.</summary>
    Activity,
    Error,
    /// <summary>aMUD's own note (a new chat, the model).</summary>
    Note,
}

/// <summary>An item of the conversation.</summary>
public abstract partial class ChatItemViewModel : ObservableObject;

/// <summary>A message: the user's, Claude's, Claude's activity, an error or a note.</summary>
public sealed partial class ChatMessageViewModel(ChatRole role, string text) : ChatItemViewModel
{
    public ChatRole Role { get; } = role;

    [ObservableProperty] public partial string Text { get; set; } = text;

    public bool IsUser => Role == ChatRole.User;
    public bool IsAssistant => Role == ChatRole.Assistant;
    public bool IsActivity => Role == ChatRole.Activity;
    public bool IsError => Role == ChatRole.Error;
    public bool IsNote => Role == ChatRole.Note;
}

/// <summary>A proposed setting on a proposal card.</summary>
public sealed partial class ChatProposedSettingViewModel(ProposedSetting setting) : ObservableObject
{
    public ProposedSetting Setting { get; } = setting;

    [ObservableProperty] public partial bool IsIncluded { get; set; } = true;

    public SettingKind Kind => Setting.Item.Kind;

    public string KindName => SettingNodeViewModel.KindNameFor(Setting.Item.Kind);

    /// <summary>The name, pattern, key or caption.</summary>
    public string Title => ClaudeContextSnapshot.Describe(Setting.Item, Setting.ClassPath).Name;

    public string ClassText => Setting.ClassPath.Length > 0 ? "in " + Setting.ClassPath : "at the top level";

    public string Script => Setting.Item is ScriptedSetting s ? s.Script : Setting.Item is Variable v ? "= " + v.Value : "";

    public bool HasScript => Script.Length > 0;

    public string Explanation => Setting.Source.Explanation;

    public string Warnings => string.Join("\n", Setting.Warnings);

    public bool HasWarnings => Setting.Warnings.Count > 0;
}

/// <summary>Claude's proposal: the settings, Add to package and Discard.</summary>
public sealed partial class ChatProposalViewModel : ChatItemViewModel
{
    private readonly IClaudeChatHost _host;

    public ChatProposalViewModel(ProposalResult proposal, IClaudeChatHost host)
    {
        _host = host;
        Summary = proposal.Summary ?? "";
        Settings = proposal.Settings.Select(s => new ChatProposedSettingViewModel(s)).ToList();
        foreach (var s in Settings) s.PropertyChanged += (_, _) => AddToPackageCommand.NotifyCanExecuteChanged();
    }

    public string Summary { get; }

    public bool HasSummary => Summary.Length > 0;

    public IReadOnlyList<ChatProposedSettingViewModel> Settings { get; }

    public string Heading => $"Proposed: {Settings.Count} setting{(Settings.Count == 1 ? "" : "s")}";

    /// <summary>Added or discarded: the buttons are gone, the outcome is said.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPending))]
    [NotifyCanExecuteChangedFor(nameof(AddToPackageCommand), nameof(DiscardCommand))]
    public partial string? Outcome { get; private set; }

    public bool IsPending => Outcome is null;

    private bool CanAct() => Outcome is null && Settings.Any(s => s.IsIncluded);

    /// <summary>The ticked settings become unsaved drafts in the package editor (Save there keeps them).</summary>
    [RelayCommand(CanExecute = nameof(CanAct))]
    public void AddToPackage()
    {
        var chosen = Settings.Where(s => s.IsIncluded).Select(s => s.Setting).ToList();
        if (chosen.Count == 0) return;
        Outcome = _host.AddToPackage(chosen);
    }

    [RelayCommand(CanExecute = nameof(IsPending))]
    public void Discard() => Outcome = "Discarded.";
}

/// <summary>A line of a simulation card.</summary>
public sealed record ChatSimulationLine(SimulationLineKind Kind, string Text)
{
    public string Marker => Kind switch
    {
        SimulationLineKind.FromMud => "MUD",
        SimulationLineKind.Typed => "typed",
        SimulationLineKind.Sent => "would send",
        SimulationLineKind.Window => "window",
        SimulationLineKind.Note => "note",
        _ => "",
    };

    public bool IsSent => Kind == SimulationLineKind.Sent;
    public bool IsInput => Kind is SimulationLineKind.FromMud or SimulationLineKind.Typed;
    public bool IsNote => Kind == SimulationLineKind.Note;
}

/// <summary>A simulation Claude ran: the virtual scrollback, what was fed in and what would have been sent.</summary>
public sealed partial class ChatSimulationViewModel(SimulationResult result) : ChatItemViewModel
{
    public string Title { get; } = result.Title;

    public IReadOnlyList<ChatSimulationLine> Lines { get; } = result.Lines.Select(l => new ChatSimulationLine(l.Kind, l.Text)).ToList();

    public string Note => "Sandbox: nothing was sent to the MUD and your session was not changed.";

    [ObservableProperty] public partial bool IsExpanded { get; set; } = true;
}

/// <summary>An action on a confirmation card.</summary>
public sealed record ChatLiveActionLine(string Description, string Command, string? Script)
{
    public bool HasScript => !string.IsNullOrEmpty(Script) && Script != Command;
}

/// <summary>
/// Claude asks to act in the live session: exactly what would run, why, and Allow / Deny. The tool call waits for the
/// answer; there is no "always allow".
/// </summary>
public sealed partial class ChatConfirmationViewModel : ChatItemViewModel
{
    private readonly TaskCompletionSource<bool> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ChatConfirmationViewModel(LiveRequest request)
    {
        Request = request;
        Actions = request.Actions.Select(a => new ChatLiveActionLine(a.Description, a.Command, a.Script)).ToList();
    }

    public LiveRequest Request { get; }

    public IReadOnlyList<ChatLiveActionLine> Actions { get; }

    public string Heading => Request.Actions.All(a => a.Kind == LiveActionKind.Send)
        ? $"Claude wants to send {(Actions.Count == 1 ? "this" : $"these {Actions.Count} commands")} to the MUD"
        : $"Claude wants to run {(Actions.Count == 1 ? "this" : $"these {Actions.Count} things")} in your session";

    public string Reason => Request.Reason is { } r ? "Why: " + r : "";

    public bool HasReason => Request.Reason is not null;

    public Task<bool> Answer => _answer.Task;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPending))]
    [NotifyCanExecuteChangedFor(nameof(AllowCommand), nameof(DenyCommand))]
    public partial string? Outcome { get; private set; }

    public bool IsPending => Outcome is null;

    [RelayCommand(CanExecute = nameof(IsPending))]
    public void Allow() => Settle(true, "Allowed: it ran in your session.");

    [RelayCommand(CanExecute = nameof(IsPending))]
    public void Deny() => Settle(false, "Denied: nothing was sent or run.");

    /// <summary>Refuses without the user (a new chat, Cancel, the pane closed with the session).</summary>
    internal void Expire(string why)
    {
        if (Outcome is null) Settle(false, why);
    }

    private void Settle(bool allowed, string outcome)
    {
        if (Outcome is not null) return;
        Outcome = outcome;
        _answer.TrySetResult(allowed);
    }
}

/// <summary>A model the pane can pick for the chat.</summary>
public sealed record ClaudeModelChoice(string? Value, string Caption)
{
    public override string ToString() => Caption;
}

/// <summary>
/// The Claude pane of a session tab (a dock tool): a conversation with Claude Code about the session's settings. Each
/// message is a turn of one CLI conversation (<c>--session-id</c>, then <c>--resume</c>) until New chat. Claude's text and
/// what it is doing come in as it works; proposals, simulations and requests to act in the live session appear as cards.
/// Proposals become unsaved drafts in the package editor only with Add to package; live actions run only with Allow.
/// </summary>
public sealed partial class ClaudeChatViewModel : ViewModelBase, ILiveConfirmation
{
    private readonly IClaudeChatHost _host;
    private CancellationTokenSource? _run;
    private Guid _sessionId = Guid.NewGuid();
    private bool _started;
    private string? _lastClass;
    private string? _lastSetting;

    /// <summary>The models offered: the CLI's default, then the aliases <c>claude --help</c> names.</summary>
    public static readonly IReadOnlyList<ClaudeModelChoice> ModelAliases =
    [
        new(null, "Default"), new("opus", "Opus"), new("sonnet", "Sonnet"), new("fable", "Fable"),
    ];

    public ClaudeChatViewModel(IClaudeChatHost host)
    {
        _host = host;
        host.AvailabilityChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsAvailable));
            SendCommand.NotifyCanExecuteChanged();
        };
        ResetModel();
    }

    public ObservableCollection<ChatItemViewModel> Items { get; } = [];

    /// <summary>The session tab behind the pane (tests).</summary>
    internal IClaudeChatHost Host => _host;

    public bool IsAvailable => _host.Claude.IsAvailable;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string InputText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand), nameof(CancelCommand))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsBusy { get; private set; }

    public bool IsIdle => !IsBusy;

    /// <summary>What Claude is doing now (under the conversation while busy).</summary>
    [ObservableProperty] public partial string StatusText { get; private set; } = "";

    /// <summary>The model Claude Code reported for the last turn.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModelCaption))]
    public partial string? ModelInUse { get; private set; }

    public ObservableCollection<ClaudeModelChoice> ModelChoices { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModelCaption))]
    public partial ClaudeModelChoice? SelectedModel { get; set; }

    public string ModelCaption =>
        ModelInUse is { } m ? $"Model: {m}" + (_host.PreferredEffort is { } e ? $" · effort {e}" : "")
        : $"Model: {SelectedModel?.Caption ?? "default"}" + (_host.PreferredEffort is { } e2 ? $" · effort {e2}" : "");

    /// <summary>Where new settings go: a class path ("" = the top level).</summary>
    [ObservableProperty] public partial string TargetClass { get; set; } = "";

    public ObservableCollection<string> ClassChoices { get; } = [];

    /// <summary>The setting selected in the package editor when Ask Claude was chosen (context for the next message).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedSetting))]
    public partial string? SelectedSetting { get; set; }

    public bool HasSelectedSetting => SelectedSetting is not null;

    public string PrivacyNote => _host.ShareScrollback
        ? "Your messages, the session's recent output (passwords hidden), variables and settings are sent to Claude (Anthropic) through Claude Code. Preferences › Agents turns the output off."
        : "Your messages, the session's variables and settings are sent to Claude (Anthropic) through Claude Code. The output is not (Preferences › Agents).";

    /// <summary>The view should put the keyboard focus in the message box.</summary>
    public event EventHandler? FocusInputRequested;

    /// <summary>
    /// The message box should take the keyboard as soon as it can: kept until a view does it (the pane's view may only be
    /// built after Ask Claude opened the pane).
    /// </summary>
    public bool IsFocusRequested { get; private set; }

    /// <summary>Asks the view for the focus in the message box (Ask Claude, #CLAUDE).</summary>
    public void RequestFocus()
    {
        IsFocusRequested = true;
        FocusInputRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The view gave the message box the keyboard.</summary>
    public void FocusDone() => IsFocusRequested = false;

    /// <summary>The class choices and the default model, read again (the pane opened).</summary>
    public void Refresh()
    {
        var target = TargetClass;
        ClassChoices.Clear();
        ClassChoices.Add("");
        foreach (var c in _host.ClassPaths()) ClassChoices.Add(c);
        if (!ClassChoices.Contains(target)) ClassChoices.Add(target);
        TargetClass = target;
        OnPropertyChanged(nameof(PrivacyNote));
    }

    /// <summary>The package editor's Ask Claude: the class and setting it had selected become the context.</summary>
    public void SetContext(string? classPath, string? selectedSetting)
    {
        Refresh();
        if (classPath is not null)
        {
            if (!ClassChoices.Contains(classPath)) ClassChoices.Add(classPath);
            TargetClass = classPath;
        }
        SelectedSetting = selectedSetting;
    }

    [RelayCommand]
    private void ClearSelectedSetting() => SelectedSetting = null;

    private void ResetModel()
    {
        ModelChoices.Clear();
        foreach (var m in ModelAliases) ModelChoices.Add(m);
        var preferred = _host.PreferredModel;
        var match = ModelChoices.FirstOrDefault(m => string.Equals(m.Value, preferred, StringComparison.OrdinalIgnoreCase));
        if (match is null && preferred is { Length: > 0 })
        {
            match = new ClaudeModelChoice(preferred, preferred);
            ModelChoices.Add(match);
        }
        SelectedModel = match ?? ModelChoices[0];
    }

    private bool CanSend() => !IsBusy && IsAvailable && InputText.Trim().Length > 0;

    /// <summary>Sends <see cref="InputText"/> as the next message.</summary>
    [RelayCommand(CanExecute = nameof(CanSend))]
    private Task Send() => SendAsync(InputText);

    /// <summary>
    /// Sends <paramref name="text"/> as the next message (#CLAUDE text). While Claude is answering it waits in the message
    /// box instead.
    /// </summary>
    public async Task SendAsync(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        if (!IsAvailable)
        {
            Items.Add(new ChatMessageViewModel(ChatRole.Error, "Claude Code is not installed (the claude command was not found)."));
            return;
        }
        if (IsBusy)
        {
            InputText = text;
            StatusText = "Claude is still answering: your message is in the box; send it when it is done.";
            return;
        }
        if (_host.Claude.Runner is not { } runner)
        {
            Items.Add(new ChatMessageViewModel(ChatRole.Error, "Claude Code is not available."));
            return;
        }
        InputText = "";
        Items.Add(new ChatMessageViewModel(ChatRole.User, text));
        var first = !_started;
        var classContext = first || TargetClass != _lastClass ? TargetClass : null;
        var settingContext = SelectedSetting is { } s && (first || s != _lastSetting) ? s : null;
        _lastClass = TargetClass;
        _lastSetting = SelectedSetting;
        var prompt = ClaudePrompts.Turn(text, classContext, settingContext, first);

        var run = new CancellationTokenSource();
        _run = run;
        IsBusy = true;
        StatusText = "Starting Claude…";
        var activity = new ChatMessageViewModel(ChatRole.Activity, "");
        var tools = new List<string>();
        var gotText = false;
        try
        {
            var target = TargetClass;
            var snapshot = Timed(() => _host.TakeSnapshot(target));
            var simulator = _host.CreateSimulator();
            var live = _host.Live is { } liveHost
                ? new ClaudeLiveSession(liveHost, this, a => Dispatcher.UIThread.InvokeAsync(a).GetTask())
                : null;
            var server = new AmudMcpServer(snapshot, null, simulator, live, run.Token);
            server.SimulationRan += result => Dispatcher.UIThread.Post(() => Items.Add(new ChatSimulationViewModel(result)));
            var progress = new UiProgress(e =>
            {
                switch (e.Kind)
                {
                    case ClaudeEventKind.Started:
                        ModelInUse = e.Model;
                        StatusText = "Claude is thinking…";
                        if (e.Text != "connected")
                            Items.Add(new ChatMessageViewModel(ChatRole.Error, $"aMUD's tools did not connect to Claude ({e.Text}); Claude cannot see the session."));
                        break;
                    case ClaudeEventKind.Text:
                        gotText = true;
                        Items.Add(new ChatMessageViewModel(ChatRole.Assistant, e.Text.Trim()));
                        break;
                    case ClaudeEventKind.ToolUse:
                        tools.Add(ToolCaption(e.Text));
                        activity.Text = string.Join(" · ", tools.Distinct());
                        if (!Items.Contains(activity)) Items.Add(activity);
                        StatusText = ToolCaption(e.Text) + "…";
                        break;
                }
            });
            var request = new ClaudeRequest(prompt, ClaudePrompts.System, _sessionId, Resume: !first, server, SelectedModel?.Value, _host.PreferredEffort,
                _host.Timeout);
            // Off the UI thread: starting the process, the bridge's socket and files, reading the stream.
            var result = await Task.Run(() => runner.RunAsync(request, progress, run.Token));
            progress.FlushNow(); // whatever came last
            if (result.Success || gotText) _started = true;
            if (server.Proposal is { } proposal) Items.Add(new ChatProposalViewModel(proposal, _host));
            else if (server.LastProposalErrors.Count > 0)
                Items.Add(new ChatMessageViewModel(ChatRole.Error, "Claude's last proposal was not valid:\n- " + string.Join("\n- ", server.LastProposalErrors)));
            if (!result.Success)
            {
                if (run.IsCancellationRequested) Items.Add(new ChatMessageViewModel(ChatRole.Note, "Cancelled."));
                else
                {
                    Items.Add(new ChatMessageViewModel(ChatRole.Error, result.Error ?? "Claude did not answer."));
                    if (result.Error?.Contains("No conversation found", StringComparison.OrdinalIgnoreCase) == true) NewConversation();
                }
            }
            else if (!gotText && result.ResultText is { Length: > 0 } final) Items.Add(new ChatMessageViewModel(ChatRole.Assistant, final.Trim()));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Items.Add(new ChatMessageViewModel(ChatRole.Error, "Claude could not be run: " + ex.Message));
        }
        finally
        {
            foreach (var pending in Items.OfType<ChatConfirmationViewModel>().Where(c => c.IsPending)) pending.Expire("Not answered: Claude stopped.");
            if (ReferenceEquals(_run, run)) _run = null;
            run.Dispose();
            IsBusy = false;
            StatusText = "";
            RequestFocus();
        }
    }

    private static string ToolCaption(string tool) => tool switch
    {
        "get_reference" => "Reading the reference",
        "get_session_info" => "Looking at the session",
        "get_scrollback" => "Reading the output",
        "get_variables" => "Reading the variables",
        "list_settings" or "get_setting" => "Reading your settings",
        "check_script" => "Checking a script",
        "check_pattern" => "Checking a pattern",
        "simulate" => "Testing in the sandbox",
        "send_to_mud" => "Asking to send to the MUD",
        "run_in_session" => "Asking to run something in your session",
        "propose_settings" => "Writing the proposal",
        var other => other,
    };

    private bool CanCancel() => IsBusy;

    /// <summary>Stops Claude (kills the CLI); a pending live action is denied.</summary>
    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        foreach (var pending in Items.OfType<ChatConfirmationViewModel>().Where(c => c.IsPending)) pending.Expire("Denied: the run was cancelled.");
        _run?.Cancel();
    }

    /// <summary>A new conversation: Claude forgets this one (pending live actions are denied).</summary>
    [RelayCommand]
    private void NewChat()
    {
        Cancel();
        Items.Clear();
        NewConversation();
        ResetModel();
        ModelInUse = null;
        RequestFocus();
    }

    private void NewConversation()
    {
        _sessionId = Guid.NewGuid();
        _started = false;
        _lastClass = null;
        _lastSetting = null;
    }

    /// <summary>
    /// <see cref="ILiveConfirmation"/>: the confirmation card in the conversation; the answer is the user's click (Allow
    /// or Deny). Cancelling the run denies.
    /// </summary>
    public Task<bool> ConfirmAsync(LiveRequest request, CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(() =>
        {
            var card = new ChatConfirmationViewModel(request);
            Items.Add(card);
            StatusText = "Waiting for you: Allow or Deny.";
            _host.ShowPane();
            var registration = cancellationToken.Register(() => Dispatcher.UIThread.Post(() => card.Expire("Denied: the run was cancelled.")));
            card.Answer.ContinueWith(t =>
            {
                registration.Dispose();
                tcs.TrySetResult(t.Result);
            }, TaskScheduler.Default);
        });
        return tcs.Task;
    }

    /// <summary>The longest the UI thread was busy with Claude's work (taking a snapshot, copying the settings), in ms.</summary>
    public static double LongestUiThreadMs { get; private set; }

    /// <summary>Runs <paramref name="f"/> (on the UI thread) and keeps <see cref="LongestUiThreadMs"/>.</summary>
    internal static T Timed<T>(Func<T> f)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            return f();
        }
        finally
        {
            var ms = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (ms > LongestUiThreadMs) LongestUiThreadMs = ms;
        }
    }

    /// <summary>
    /// Progress shown on the UI thread, in order, coalesced: what arrives within <see cref="Batch"/> is applied in one go
    /// (at most about 30 updates a second, however fast Claude reports).
    /// </summary>
    private sealed class UiProgress(Action<ClaudeEvent> report) : IProgress<ClaudeEvent>
    {
        private static readonly TimeSpan Batch = TimeSpan.FromMilliseconds(33);
        private readonly System.Collections.Concurrent.ConcurrentQueue<ClaudeEvent> _queue = new();
        private int _scheduled;

        public void Report(ClaudeEvent value)
        {
            _queue.Enqueue(value);
            if (Interlocked.Exchange(ref _scheduled, 1) == 1) return;
            _ = Task.Delay(Batch).ContinueWith(_ => Dispatcher.UIThread.Post(Flush), TaskScheduler.Default);
        }

        private void Flush()
        {
            Volatile.Write(ref _scheduled, 0);
            Timed(() =>
            {
                while (_queue.TryDequeue(out var e)) report(e);
                return 0;
            });
        }

        /// <summary>Applies what is queued now (the end of a turn).</summary>
        public void FlushNow()
        {
            while (_queue.TryDequeue(out var e)) report(e);
        }
    }
}
