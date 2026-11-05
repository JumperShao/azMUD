using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json.Nodes;
using AzMud.App.Claude;
using AzMud.Core.Model;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>What the Claude pane needs from its session tab.</summary>
public interface IClaudeChatHost
{
    /// <summary>The Claude Code CLI (looked up each time: the app may replace it).</summary>
    ClaudeIntegration Claude { get; }

    /// <summary>Claude Code was found or lost.</summary>
    event EventHandler? AvailabilityChanged;

    /// <summary>What Claude may read this turn (UI thread): the scrollback (unless the preference is off), variables, settings.</summary>
    ClaudeContextSnapshot TakeSnapshot(string selectedClass);

    /// <summary>The sandbox, with a copy of the session's settings as edited (UI thread).</summary>
    ClaudeSimulator CreateSimulator();

    /// <summary>The live session for <c>send_to_mud</c> and <c>run_in_session</c>; null without a session.</summary>
    ILiveSessionHost? Live { get; }

    /// <summary>
    /// Applies accepted proposals in the package editor (opening it): new settings and changes as unsaved drafts, deletions
    /// as unsaved deletions. Returns what it did, for the card.
    /// </summary>
    string ApplyToPackage(IReadOnlyList<ProposedSetting> settings);

    /// <summary>The <c>ClaudeModel</c>, <c>ClaudeEffort</c> and <c>ClaudeScrollback</c> preferences of the session.</summary>
    string? PreferredModel { get; }

    string? PreferredEffort { get; }

    bool ShareScrollback { get; }

    /// <summary>The preference's timeout (minutes without a sign of life).</summary>
    TimeSpan Timeout { get; }

    /// <summary>The <c>ClaudeLanguage</c> preference: the language Claude writes new settings in.</summary>
    ScriptLanguage PreferredLanguage { get; }

    /// <summary>Where the session's conversations are kept (null: not kept between runs).</summary>
    string? ConversationsFile { get; }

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
    /// <summary>azMUD's own note (a card kept from an earlier run, a cancelled turn).</summary>
    Note,
}

/// <summary>An item of the conversation.</summary>
public abstract partial class ChatItemViewModel : ObservableObject
{
    /// <summary>What is kept of the item when the conversation is saved (role and text); null: nothing.</summary>
    internal virtual (ChatRole Role, string Text)? Saved => null;
}

/// <summary>A message: the user's, Claude's (Markdown), Claude's activity, an error or a note.</summary>
public sealed partial class ChatMessageViewModel(ChatRole role, string text) : ChatItemViewModel
{
    public ChatRole Role { get; } = role;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Markdown))]
    public partial string Text { get; set; } = text;

    /// <summary>Claude's text, for the Markdown view (null for the other roles: nothing is rendered for them).</summary>
    public string? Markdown => Role == ChatRole.Assistant ? Text : null;

    public bool IsUser => Role == ChatRole.User;
    public bool IsAssistant => Role == ChatRole.Assistant;
    public bool IsActivity => Role == ChatRole.Activity;
    public bool IsError => Role == ChatRole.Error;
    public bool IsNote => Role == ChatRole.Note;

    internal override (ChatRole Role, string Text)? Saved => Role == ChatRole.Activity ? null : (Role, Text);
}

/// <summary>A proposed setting on a proposal card: a new one, a change (with its before and after) or a deletion.</summary>
public sealed partial class ChatProposedSettingViewModel : ObservableObject
{
    public ChatProposedSettingViewModel(ProposedSetting setting)
    {
        Setting = setting;
        ClassPath = setting.ClassPath;
        if (setting is { Action: ProposalAction.Update, Before: { } before })
        {
            var beforeScript = before is ScriptedSetting bs ? bs.Script : "";
            var afterScript = setting.Item is ScriptedSetting s ? s.Script : "";
            ScriptDiff = beforeScript == afterScript ? [] : ClaudeDiff.Lines(beforeScript, afterScript);
        }
    }

    public ProposedSetting Setting { get; }

    [ObservableProperty] public partial bool IsIncluded { get; set; } = true;

    /// <summary>The class it goes in: Claude's choice, which the user may change before applying.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FieldChanges), nameof(HasFieldChanges))]
    public partial string ClassPath { get; set; }

    public ProposalAction Action => Setting.Action;
    public bool IsAdd => Action == ProposalAction.Add;
    public bool IsUpdate => Action == ProposalAction.Update;
    public bool IsDelete => Action == ProposalAction.Delete;

    /// <summary>The class can be changed (not for a deletion).</summary>
    public bool CanEditClass => !IsDelete;

    public string ActionLabel => Action switch { ProposalAction.Update => "Change", ProposalAction.Delete => "Delete", _ => "New" };

    public SettingKind Kind => Setting.Item.Kind;

    public string KindName => SettingNodeViewModel.KindNameFor(Setting.Item.Kind);

    /// <summary>The name, pattern, key or caption.</summary>
    public string Title => ClaudeContextSnapshot.Describe(Setting.Before ?? Setting.Item, Setting.ClassPath).Name;

    /// <summary>A new setting's script (or a variable's value); a deletion's script.</summary>
    public string Script => IsUpdate ? "" : Setting.Item is ScriptedSetting s ? s.Script : Setting.Item is Variable v ? "= " + v.Value : "";

    public bool HasScript => Script.Length > 0;

    /// <summary>An update: the fields it changes (with the class as it is on the card).</summary>
    public IReadOnlyList<FieldChange> FieldChanges =>
        Setting is { Action: ProposalAction.Update, Before: { } before }
            ? ClaudeDiff.Fields(before, Setting.BeforeClassPath ?? "", Setting.Item, ClassPath.Trim().Trim('/'))
            : [];

    public bool HasFieldChanges => FieldChanges.Count > 0;

    /// <summary>An update: its script, line by line (removed, added, kept).</summary>
    public IReadOnlyList<DiffLine> ScriptDiff { get; } = [];

    public bool HasScriptDiff => ScriptDiff.Count > 0;

    public string Explanation => Setting.Source.Explanation;

    public string Warnings => string.Join("\n", Setting.Warnings);

    public bool HasWarnings => Setting.Warnings.Count > 0;

    /// <summary>The setting as the user accepts it (the class as edited on the card).</summary>
    public ProposedSetting Accepted()
    {
        var path = string.Join('/', ClassPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return path == Setting.ClassPath ? Setting : Setting with { ClassPath = path };
    }
}

/// <summary>Claude's proposal: new settings, changes and deletions, with Apply (or Add to package) and Discard.</summary>
public sealed partial class ChatProposalViewModel : ChatItemViewModel
{
    private readonly IClaudeChatHost _host;

    public ChatProposalViewModel(ProposalResult proposal, IClaudeChatHost host)
    {
        _host = host;
        Summary = proposal.Summary ?? "";
        Settings = proposal.Settings.Select(s => new ChatProposedSettingViewModel(s)).ToList();
        foreach (var s in Settings) s.PropertyChanged += (_, _) => ApplyCommand.NotifyCanExecuteChanged();
    }

    public string Summary { get; }

    public bool HasSummary => Summary.Length > 0;

    public IReadOnlyList<ChatProposedSettingViewModel> Settings { get; }

    public string Heading
    {
        get
        {
            var parts = new List<string>();
            int Count(ProposalAction a) => Settings.Count(s => s.Action == a);
            if (Count(ProposalAction.Add) is > 0 and var add) parts.Add($"{add} new");
            if (Count(ProposalAction.Update) is > 0 and var update) parts.Add($"{update} change{(update == 1 ? "" : "s")}");
            if (Count(ProposalAction.Delete) is > 0 and var delete) parts.Add($"{delete} deletion{(delete == 1 ? "" : "s")}");
            return "Proposed: " + string.Join(", ", parts);
        }
    }

    /// <summary>Add to package for new settings only; Apply when it changes or deletes settings.</summary>
    public string ApplyCaption => Settings.All(s => s.IsAdd) ? "Add to package" : "Apply changes";

    /// <summary>Applied or discarded: the buttons are gone, the outcome is said.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPending))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(DiscardCommand))]
    public partial string? Outcome { get; private set; }

    public bool IsPending => Outcome is null;

    private bool CanApply() => Outcome is null && Settings.Any(s => s.IsIncluded);

    /// <summary>
    /// The ticked settings, in the package editor: new ones and changes become unsaved drafts, deletions unsaved deletions
    /// (Save keeps them, Revert or Undo takes them back). Nothing happens before this click.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    public void Apply()
    {
        var chosen = Settings.Where(s => s.IsIncluded).Select(s => s.Accepted()).ToList();
        if (chosen.Count == 0) return;
        Outcome = _host.ApplyToPackage(chosen);
    }

    [RelayCommand(CanExecute = nameof(IsPending))]
    public void Discard() => Outcome = "Discarded.";

    internal override (ChatRole Role, string Text)? Saved =>
        (ChatRole.Note, $"{Heading}: {string.Join(", ", Settings.Select(s => $"{s.ActionLabel.ToLowerInvariant()} {s.KindName.ToLowerInvariant()} {s.Title}"))}. {Outcome ?? "Not applied."}");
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

    internal override (ChatRole Role, string Text)? Saved =>
        (ChatRole.Note, $"{Title} in the sandbox: {Lines.Count(l => l.IsSent)} command{(Lines.Count(l => l.IsSent) == 1 ? "" : "s")} would have been sent.");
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
        var actions = request.Actions.Select(a => new ChatLiveActionLine(a.Description, a.Command, a.Script)).ToList();
        if (request.Probe is { } probe)
        {
            // A probe: its commands, then what reads the output meanwhile and when it stops, all under one Allow.
            foreach (var w in probe.Watchers)
            {
                var keeps = w.Capture switch
                {
                    "first" => "the first matching line",
                    "values" => "what matching lines capture",
                    _ => "matching lines",
                };
                actions.Add(new ChatLiveActionLine($"Watch the output for {w.Name} (temporary; keeps {keeps})", (w.IsRegex ? "regex: " : "") + w.Pattern, null));
            }
            actions.Add(new ChatLiveActionLine($"Stop reading at {probe.Until}, or after {probe.Timeout.TotalSeconds:0.#} s at most",
                probe.Until, null));
        }
        Actions = actions;
    }

    public LiveRequest Request { get; }

    public IReadOnlyList<ChatLiveActionLine> Actions { get; }

    /// <summary>A probe: commands sent and the output read by temporary watchers.</summary>
    public bool IsProbe => Request.Probe is not null;

    public string Heading => IsProbe
        ? $"Claude wants to send {(Request.Actions.Count == 1 ? "this command" : $"these {Request.Actions.Count} commands")} and read the MUD's reply"
        : Request.Actions.All(a => a.Kind == LiveActionKind.Send)
            ? $"Claude wants to send {(Actions.Count == 1 ? "this" : $"these {Actions.Count} commands")} to the MUD"
            : $"Claude wants to run {(Actions.Count == 1 ? "this" : $"these {Actions.Count} things")} in your session";

    /// <summary>The small print under the actions.</summary>
    public string Notice => IsProbe
        ? "The commands are sent to your real session. The watchers are temporary: they only read the MUD's output until the " +
          "probe stops, change and run nothing, are not settings, and are removed afterwards. Nothing is saved. Claude waits " +
          "for your answer; nothing is sent or watched unless you allow it."
        : "This runs in your real session. Claude waits for your answer; nothing runs unless you allow it.";

    public string Reason => Request.Reason is { } r ? "Why: " + r : "";

    public bool HasReason => Request.Reason is not null;

    public Task<bool> Answer => _answer.Task;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPending))]
    [NotifyCanExecuteChangedFor(nameof(AllowCommand), nameof(DenyCommand))]
    public partial string? Outcome { get; private set; }

    public bool IsPending => Outcome is null;

    [RelayCommand(CanExecute = nameof(IsPending))]
    public void Allow() => Settle(true, IsProbe ? "Allowed: the commands were sent; the watchers are removed when the probe ends." : "Allowed: it ran in your session.");

    [RelayCommand(CanExecute = nameof(IsPending))]
    public void Deny() => Settle(false, IsProbe ? "Denied: nothing was sent or watched." : "Denied: nothing was sent or run.");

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

    internal override (ChatRole Role, string Text)? Saved =>
        (ChatRole.Note, $"{Heading}: {string.Join("; ", Request.Actions.Select(a => a.Command))}" +
                        (Request.Probe is { } probe && probe.Watchers.Count > 0 ? $" (watching: {string.Join("; ", probe.Watchers.Select(w => w.Pattern))})" : "") +
                        $". {Outcome ?? "Not answered."}");
}

/// <summary>A model or effort level the pane can pick for the chat.</summary>
public sealed record ClaudeChoice(string? Value, string Caption)
{
    public override string ToString() => Caption;
}

/// <summary>
/// One conversation with Claude: its messages and cards, its title (from the first message) and the CLI conversation it
/// is (<see cref="Id"/>: <c>--session-id</c>, then <c>--resume</c>). Kept with the session (text only: the cards of an
/// earlier run come back as notes).
/// </summary>
public sealed partial class ClaudeConversation : ObservableObject
{
    public const string UntitledTitle = "New conversation";

    public Guid Id { get; set; } = Guid.NewGuid();

    [ObservableProperty] public partial string Title { get; set; } = UntitledTitle;

    public ObservableCollection<ChatItemViewModel> Items { get; } = [];

    /// <summary>The CLI has this conversation (later messages resume it).</summary>
    public bool Started { get; set; }

    /// <summary>
    /// This conversation's probe results (<c>get_probe_results</c>): in memory only, never saved, its own (another
    /// conversation cannot read them); cleared when the conversation is deleted.
    /// </summary>
    internal ClaudeProbeStore Probes { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WhenText))]
    public partial DateTime Updated { get; set; } = DateTime.Now;

    /// <summary>The package editor's selection last sent with a message (it is sent again only when it changes).</summary>
    internal string? LastClass { get; set; }

    internal string? LastSetting { get; set; }

    public bool IsEmpty => Items.Count == 0;

    /// <summary>When it was last used, briefly (the conversations menu).</summary>
    public string WhenText
    {
        get
        {
            var d = DateTime.Now - Updated;
            return d.TotalMinutes < 1 ? "now" : d.TotalHours < 1 ? $"{(int)d.TotalMinutes} min ago" : d.TotalDays < 1 ? Updated.ToString("HH:mm", CultureInfo.CurrentCulture)
                : Updated.ToString("d MMM", CultureInfo.CurrentCulture);
        }
    }

    /// <summary>A title from the first message: its first line, cut at a word.</summary>
    public static string TitleFrom(string message)
    {
        var line = message.Trim().Split('\n')[0].Trim();
        if (line.Length <= 48) return line;
        var cut = line.LastIndexOf(' ', 47);
        return (cut > 20 ? line[..cut] : line[..47]) + "…";
    }
}

/// <summary>
/// The Claude pane of a session tab (a dock tool, also docked in the package editor): conversations with Claude Code
/// about the session's settings. Each message is a turn of the current conversation (one CLI conversation:
/// <c>--session-id</c>, then <c>--resume</c>); New conversation starts another and keeps this one in the list, to come
/// back to. Claude's text (Markdown) and what it is doing come in as it works; proposals (new settings, changes with their
/// before and after, deletions), simulations and requests to act in the live session appear as cards. Proposals reach
/// the package editor only with Apply; live actions run only with Allow. Claude chooses the class of new settings itself
/// (the card shows it, and it can be changed there); the package editor's selection is sent as context.
/// </summary>
public sealed partial class ClaudeChatViewModel : ViewModelBase, ILiveConfirmation
{
    /// <summary>The most conversations kept per session, and messages per conversation.</summary>
    public const int MaxConversations = 30;

    public const int MaxSavedItems = 400;

    private readonly IClaudeChatHost _host;
    private CancellationTokenSource? _run;

    /// <summary>The models offered: Claude Code's default, then the aliases <c>claude --help</c> names.</summary>
    public static readonly IReadOnlyList<ClaudeChoice> ModelAliases =
    [
        new(null, "Default"), new("opus", "Opus"), new("sonnet", "Sonnet"), new("fable", "Fable"),
    ];

    /// <summary>The effort levels <c>--effort</c> takes, after Claude Code's default.</summary>
    public static readonly IReadOnlyList<ClaudeChoice> EffortLevels =
        [new(null, "Default"), .. ClaudeArguments.EffortLevels.Select(l => new ClaudeChoice(l, l == "xhigh" ? "Extra high" : char.ToUpperInvariant(l[0]) + l[1..]))];

    public ClaudeChatViewModel(IClaudeChatHost host)
    {
        _host = host;
        host.AvailabilityChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsAvailable));
            SendCommand.NotifyCanExecuteChanged();
        };
        Load();
        if (Conversations.Count == 0) Conversations.Add(new ClaudeConversation());
        Current = Conversations[0];
        ResetChoices();
    }

    /// <summary>The conversations, the most recent first.</summary>
    public ObservableCollection<ClaudeConversation> Conversations { get; } = [];

    /// <summary>The conversation shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Items), nameof(Title))]
    public partial ClaudeConversation Current { get; private set; }

    partial void OnCurrentChanged(ClaudeConversation oldValue, ClaudeConversation newValue)
    {
        if (oldValue is not null) oldValue.PropertyChanged -= OnCurrentPropertyChanged;
        newValue.PropertyChanged += OnCurrentPropertyChanged;
    }

    private void OnCurrentPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ClaudeConversation.Title)) OnPropertyChanged(nameof(Title));
    }

    /// <summary>The current conversation's items.</summary>
    public ObservableCollection<ChatItemViewModel> Items => Current.Items;

    /// <summary>The current conversation's title (the header's conversations button).</summary>
    public string Title => Current.Title;

    /// <summary>The session tab behind the pane (tests).</summary>
    internal IClaudeChatHost Host => _host;

    public bool IsAvailable => _host.Claude.IsAvailable;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string InputText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand), nameof(CancelCommand), nameof(OpenConversationCommand), nameof(DeleteConversationCommand))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsBusy { get; private set; }

    public bool IsIdle => !IsBusy;

    /// <summary>What Claude is doing now (under the conversation while busy).</summary>
    [ObservableProperty] public partial string StatusText { get; private set; } = "";

    /// <summary>The model Claude Code reported for the last turn.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModelCaption))]
    public partial string? ModelInUse { get; private set; }

    public ObservableCollection<ClaudeChoice> ModelChoices { get; } = [];

    /// <summary>The model for this chat (the ⋯ menu; Preferences › Agents sets the default).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModelCaption))]
    public partial ClaudeChoice? SelectedModel { get; set; }

    /// <summary>The effort for this chat (the ⋯ menu).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModelCaption))]
    public partial ClaudeChoice? SelectedEffort { get; set; }

    /// <summary>The caption under the message box: the model in use (as Claude Code reported it) and the effort.</summary>
    public string ModelCaption =>
        (ModelInUse ?? (SelectedModel?.Value is null ? "Claude Code's default model" : SelectedModel.Caption))
        + (SelectedEffort?.Value is { } e ? $" · {SelectedEffort.Caption.ToLowerInvariant()} effort" : "");

    /// <summary>The class selected in the package editor when Ask Claude was chosen (context, not where settings must go).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasContext), nameof(ContextText))]
    public partial string? SelectedClass { get; set; }

    /// <summary>The setting selected in the package editor when Ask Claude was chosen (context for the next message).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasContext), nameof(ContextText))]
    public partial string? SelectedSetting { get; set; }

    public bool HasContext => !string.IsNullOrEmpty(SelectedSetting) || !string.IsNullOrEmpty(SelectedClass);

    public string ContextText => SelectedSetting is { Length: > 0 } s ? "About: " + s : SelectedClass is { Length: > 0 } c ? "In class: " + c : "";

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

    /// <summary>The pane opened: the small print follows the preferences.</summary>
    public void Refresh() => OnPropertyChanged(nameof(PrivacyNote));

    /// <summary>The package editor's Ask Claude: the class and setting it had selected become the context.</summary>
    public void SetContext(string? classPath, string? selectedSetting)
    {
        Refresh();
        SelectedClass = string.IsNullOrEmpty(classPath) ? null : classPath;
        SelectedSetting = selectedSetting;
    }

    [RelayCommand]
    private void ClearContext()
    {
        SelectedSetting = null;
        SelectedClass = null;
    }

    [RelayCommand]
    private void ChooseModel(ClaudeChoice? choice)
    {
        if (choice is not null) SelectedModel = choice;
    }

    [RelayCommand]
    private void ChooseEffort(ClaudeChoice? choice)
    {
        if (choice is not null) SelectedEffort = choice;
    }

    /// <summary>The model and effort for a new conversation: the preferences'.</summary>
    private void ResetChoices()
    {
        ModelChoices.Clear();
        foreach (var m in ModelAliases) ModelChoices.Add(m);
        var preferred = _host.PreferredModel;
        var match = ModelChoices.FirstOrDefault(m => string.Equals(m.Value, preferred, StringComparison.OrdinalIgnoreCase));
        if (match is null && preferred is { Length: > 0 })
        {
            match = new ClaudeChoice(preferred, preferred);
            ModelChoices.Add(match);
        }
        SelectedModel = match ?? ModelChoices[0];
        SelectedEffort = EffortLevels.FirstOrDefault(e => string.Equals(e.Value, _host.PreferredEffort, StringComparison.OrdinalIgnoreCase)) ?? EffortLevels[0];
    }

    private bool CanSend() => !IsBusy && IsAvailable && InputText.Trim().Length > 0;

    /// <summary>Sends <see cref="InputText"/> as the next message.</summary>
    [RelayCommand(CanExecute = nameof(CanSend))]
    private Task Send() => SendAsync(InputText);

    /// <summary>
    /// Sends <paramref name="text"/> as the next message of the current conversation (#CLAUDE text). While Claude is
    /// answering it waits in the message box instead.
    /// </summary>
    public async Task SendAsync(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        var conversation = Current;
        var items = conversation.Items;
        if (!IsAvailable)
        {
            items.Add(new ChatMessageViewModel(ChatRole.Error, "Claude Code is not installed (the claude command was not found)."));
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
            items.Add(new ChatMessageViewModel(ChatRole.Error, "Claude Code is not available."));
            return;
        }
        InputText = "";
        if (conversation.IsEmpty) conversation.Title = ClaudeConversation.TitleFrom(text);
        items.Add(new ChatMessageViewModel(ChatRole.User, text));
        conversation.Updated = DateTime.Now;
        MoveToTop(conversation);
        var first = !conversation.Started;
        var classContext = SelectedClass != conversation.LastClass ? SelectedClass : null;
        var settingContext = SelectedSetting != conversation.LastSetting ? SelectedSetting : null;
        conversation.LastClass = SelectedClass;
        conversation.LastSetting = SelectedSetting;
        var prompt = ClaudePrompts.Turn(text, classContext, settingContext);

        var run = new CancellationTokenSource();
        _run = run;
        IsBusy = true;
        StatusText = "Starting Claude…";
        var activity = new ChatMessageViewModel(ChatRole.Activity, "");
        var tools = new List<string>();
        var gotText = false;
        try
        {
            var selectedClass = SelectedClass ?? "";
            var snapshot = Timed(() => _host.TakeSnapshot(selectedClass));
            var simulator = _host.CreateSimulator();
            var live = _host.Live is { } liveHost
                ? new ClaudeLiveSession(liveHost, new Confirmation(this, items), a => Dispatcher.UIThread.InvokeAsync(a).GetTask())
                : null;
            var server = new AzMudMcpServer(snapshot, null, simulator, live, run.Token, conversation.Probes);
            server.SimulationRan += result => Dispatcher.UIThread.Post(() => items.Add(new ChatSimulationViewModel(result)));
            var progress = new UiProgress(e =>
            {
                switch (e.Kind)
                {
                    case ClaudeEventKind.Started:
                        ModelInUse = e.Model;
                        StatusText = "Claude is thinking…";
                        if (e.Text != "connected")
                            items.Add(new ChatMessageViewModel(ChatRole.Error, $"azMUD's tools did not connect to Claude ({e.Text}); Claude cannot see the session."));
                        break;
                    case ClaudeEventKind.Text:
                        gotText = true;
                        items.Add(new ChatMessageViewModel(ChatRole.Assistant, e.Text.Trim()));
                        break;
                    case ClaudeEventKind.ToolUse:
                        tools.Add(ToolCaption(e.Text));
                        activity.Text = string.Join(" · ", tools.Distinct());
                        if (!items.Contains(activity)) items.Add(activity);
                        StatusText = ToolCaption(e.Text) + "…";
                        break;
                }
            });
            var request = new ClaudeRequest(prompt, ClaudePrompts.SystemFor(_host.PreferredLanguage), conversation.Id, Resume: !first, server, SelectedModel?.Value,
                SelectedEffort?.Value, _host.Timeout);
            // Off the UI thread: starting the process, the bridge's socket and files, reading the stream.
            var result = await Task.Run(() => runner.RunAsync(request, progress, run.Token));
            progress.FlushNow(); // whatever came last
            if (result.Success || gotText) conversation.Started = true;
            if (server.Proposal is { } proposal) items.Add(new ChatProposalViewModel(proposal, _host));
            else if (server.LastProposalErrors.Count > 0)
                items.Add(new ChatMessageViewModel(ChatRole.Error, "Claude's last proposal was not valid:\n- " + string.Join("\n- ", server.LastProposalErrors)));
            if (!result.Success)
            {
                if (run.IsCancellationRequested) items.Add(new ChatMessageViewModel(ChatRole.Note, "Cancelled."));
                else
                {
                    items.Add(new ChatMessageViewModel(ChatRole.Error, result.Error ?? "Claude did not answer."));
                    if (result.Error?.Contains("No conversation found", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        // Claude Code no longer has it: the next message starts it again (the messages here stay).
                        conversation.Id = Guid.NewGuid();
                        conversation.Started = false;
                    }
                }
            }
            else if (!gotText && result.ResultText is { Length: > 0 } final) items.Add(new ChatMessageViewModel(ChatRole.Assistant, final.Trim()));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            items.Add(new ChatMessageViewModel(ChatRole.Error, "Claude could not be run: " + ex.Message));
        }
        finally
        {
            foreach (var pending in items.OfType<ChatConfirmationViewModel>().Where(c => c.IsPending)) pending.Expire("Not answered: Claude stopped.");
            if (ReferenceEquals(_run, run)) _run = null;
            run.Dispose();
            IsBusy = false;
            StatusText = "";
            conversation.Updated = DateTime.Now;
            Save();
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
        "probe" => "Asking to probe the MUD",
        "get_probe_results" => "Reading a probe's results",
        "search_settings" => "Searching your settings",
        "propose_settings" => "Writing the proposal",
        var other => other,
    };

    /// <summary>
    /// The session tab is closing: a running turn is stopped (a pending live action denied, a probe ended and its watchers
    /// removed) before the session goes.
    /// </summary>
    internal void SessionClosing()
    {
        if (IsBusy) Cancel();
    }

    private bool CanCancel() => IsBusy;

    /// <summary>Stops Claude (kills the CLI); a pending live action is denied.</summary>
    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        foreach (var pending in Items.OfType<ChatConfirmationViewModel>().Where(c => c.IsPending)) pending.Expire("Denied: the run was cancelled.");
        _run?.Cancel();
    }

    /// <summary>
    /// A new conversation; the current one stays in the list (the conversations menu goes back to it). While Claude is
    /// answering, it is stopped first. An empty conversation is reused.
    /// </summary>
    [RelayCommand]
    private void NewChat()
    {
        if (IsBusy) Cancel();
        if (!Current.IsEmpty)
        {
            var fresh = new ClaudeConversation();
            Conversations.Insert(0, fresh);
            Current = fresh;
            Trim();
            Save();
        }
        // A new conversation starts with the preferences' model and effort.
        ResetChoices();
        ModelInUse = null;
        RequestFocus();
    }

    private bool CanSwitch(ClaudeConversation? conversation) => !IsBusy && conversation is not null;

    /// <summary>Goes back to an earlier conversation (the next message continues it).</summary>
    [RelayCommand(CanExecute = nameof(CanSwitch))]
    private void OpenConversation(ClaudeConversation? conversation)
    {
        if (conversation is null || IsBusy) return;
        // An empty conversation left behind is dropped.
        if (Current.IsEmpty && !ReferenceEquals(Current, conversation)) Conversations.Remove(Current);
        Current = conversation;
        ModelInUse = null;
        RequestFocus();
    }

    /// <summary>Removes a conversation from the list (the current one: the next one is shown, or a new one).</summary>
    [RelayCommand(CanExecute = nameof(CanSwitch))]
    private void DeleteConversation(ClaudeConversation? conversation)
    {
        if (conversation is null || IsBusy) return;
        Conversations.Remove(conversation);
        conversation.Probes.Clear();
        if (Conversations.Count == 0) Conversations.Add(new ClaudeConversation());
        if (ReferenceEquals(Current, conversation)) Current = Conversations[0];
        Save();
    }

    private void MoveToTop(ClaudeConversation conversation)
    {
        var index = Conversations.IndexOf(conversation);
        if (index > 0) Conversations.Move(index, 0);
    }

    private void Trim()
    {
        while (Conversations.Count > MaxConversations) Conversations.RemoveAt(Conversations.Count - 1);
    }

    // ------------------------------------------------------------------ kept with the session

    /// <summary>Reads the session's conversations (their messages; cards of earlier runs come back as notes).</summary>
    private void Load()
    {
        if (_host.ConversationsFile is not { } path || !File.Exists(path)) return;
        try
        {
            if (JsonNode.Parse(File.ReadAllText(path))?["conversations"] is not JsonArray list) return;
            foreach (var c in list.OfType<JsonObject>().Take(MaxConversations))
            {
                if (!Guid.TryParse(ClaudeProposals.Text(c["id"]), out var id)) continue;
                var conversation = new ClaudeConversation
                {
                    Id = id,
                    Title = ClaudeProposals.Text(c["title"]) ?? ClaudeConversation.UntitledTitle,
                    Started = ClaudeProposals.Text(c["started"]) == "true",
                    Updated = DateTime.TryParse(ClaudeProposals.Text(c["updated"]), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.Now,
                };
                foreach (var m in (c["messages"] as JsonArray)?.OfType<JsonObject>() ?? [])
                    if (Enum.TryParse<ChatRole>(ClaudeProposals.Text(m["role"]), out var role) && ClaudeProposals.Text(m["text"]) is { } text)
                        conversation.Items.Add(new ChatMessageViewModel(role, text));
                if (conversation.Items.Count > 0) Conversations.Add(conversation);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
    }

    /// <summary>Writes the conversations (not the empty one): their titles, ids and messages, the cards as notes.</summary>
    internal void Save()
    {
        if (_host.ConversationsFile is not { } path) return;
        try
        {
            var list = new JsonArray();
            foreach (var c in Conversations.Where(c => !c.IsEmpty).Take(MaxConversations))
            {
                var messages = new JsonArray();
                foreach (var saved in c.Items.Select(i => i.Saved).OfType<(ChatRole Role, string Text)>().TakeLast(MaxSavedItems))
                    messages.Add((JsonNode)new JsonObject { ["role"] = saved.Role.ToString(), ["text"] = saved.Text });
                list.Add((JsonNode)new JsonObject
                {
                    ["id"] = c.Id.ToString(), ["title"] = c.Title, ["started"] = c.Started,
                    ["updated"] = c.Updated.ToString("o", CultureInfo.InvariantCulture), ["messages"] = messages,
                });
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            AzMud.App.Services.AppPaths.WriteAllTextAtomic(path, new JsonObject { ["conversations"] = list }.ToJsonString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // ------------------------------------------------------------------ live confirmations

    /// <summary>The same as <see cref="Confirmation"/> for the current conversation (tests and callers outside a turn).</summary>
    public Task<bool> ConfirmAsync(LiveRequest request, CancellationToken cancellationToken) =>
        new Confirmation(this, Items).ConfirmAsync(request, cancellationToken);

    /// <summary>
    /// <see cref="ILiveConfirmation"/> for a turn: the confirmation card in the turn's conversation; the answer is the
    /// user's click (Allow or Deny). Cancelling the run denies.
    /// </summary>
    private sealed class Confirmation(ClaudeChatViewModel owner, ObservableCollection<ChatItemViewModel> items) : ILiveConfirmation
    {
        public Task<bool> ConfirmAsync(LiveRequest request, CancellationToken cancellationToken)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Dispatcher.UIThread.Post(() =>
            {
                var card = new ChatConfirmationViewModel(request);
                items.Add(card);
                owner.StatusText = "Waiting for you: Allow or Deny.";
                owner._host.ShowPane();
                var registration = cancellationToken.Register(() => Dispatcher.UIThread.Post(() => card.Expire("Denied: the run was cancelled.")));
                card.Answer.ContinueWith(t =>
                {
                    registration.Dispose();
                    tcs.TrySetResult(t.Result);
                }, TaskScheduler.Default);
            });
            return tcs.Task;
        }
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
