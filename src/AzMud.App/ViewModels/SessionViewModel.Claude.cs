using System.Runtime.CompilerServices;
using AzMud.App.Claude;
using AzMud.App.Mapping;
using AzMud.App.Preferences;
using AzMud.App.Services;
using AzMud.Core.Model;
using AzMud.Core.Text;
using AzMud.ZScript;

namespace AzMud.App.ViewModels;

/// <summary>
/// The session tab's side of the Claude assistant: its chat pane (<see cref="ClaudeChat"/>, a dock tool), what Claude may
/// read of the session (<see cref="ClaudeHost.TakeSnapshot"/>: the masked scrollback when the session's
/// <c>ClaudeScrollback</c> preference allows it, the variables, the settings as edited in the package editor), the sandbox
/// copy of the settings, and the live session's one gate for anything Claude wants to run (<see cref="ILiveSessionHost"/>,
/// behind <see cref="ClaudeLiveSession"/>'s Allow / Deny). Lines shown while the MUD had input hidden are remembered so
/// they can be masked.
/// </summary>
public sealed partial class SessionViewModel
{
    private static readonly object PasswordMarker = new();
    private readonly ConditionalWeakTable<StyledLine, object> _passwordLines = new();
    private ClaudeChatViewModel? _claudeChat;
    private ClaudeHost? _claudeHost;

    /// <summary>The Claude pane's conversation.</summary>
    public ClaudeChatViewModel ClaudeChat => _claudeChat ??= new ClaudeChatViewModel(ClaudeHostFor());

    private ClaudeHost ClaudeHostFor() => _claudeHost ??= new ClaudeHost(this);

    /// <summary>Lines appended while the MUD has input hidden (password mode) are marked, for masking.</summary>
    private void MarkPasswordLines(IReadOnlyList<StyledLine> batch)
    {
        if (!Input.IsPasswordMode) return;
        foreach (var line in batch) _passwordLines.AddOrUpdate(line, PasswordMarker);
    }

    /// <summary>
    /// Ask Claude (the package editor, Tools › Claude Assistant) and <c>#CLAUDE [text]</c>: the pane comes to the front with
    /// the keyboard in its message box; <paramref name="classPath"/> and <paramref name="setting"/> become the context; with
    /// <paramref name="text"/> it is sent as the next message. False when Claude Code is not installed. With
    /// <paramref name="besideEditor"/> (the package editor's Ask Claude) a closed pane opens beside the editor (in its
    /// floating window, or split beside it where it is docked).
    /// </summary>
    public bool AskClaude(string? text = null, string? classPath = null, string? setting = null, bool besideEditor = false)
    {
        if (!Shell.Claude.IsAvailable) return false;
        if (classPath is not null || setting is not null) ClaudeChat.SetContext(classPath, setting);
        if (besideEditor)
        {
            ClaudeChat.Refresh();
            Layout.PresentBeside(Layout.Claude, Layout.Editor);
        }
        else ShowClaudePane();
        if (!string.IsNullOrWhiteSpace(text)) _ = ClaudeChat.SendAsync(text);
        ClaudeChat.RequestFocus();
        return true;
    }

    /// <summary>The Claude pane, opened and in front (an Auto Hide pane flies out, a floating one becomes the key window).</summary>
    public void ShowClaudePane()
    {
        ClaudeChat.Refresh();
        Layout.Present(Layout.Claude);
        ClaudeChat.RequestFocus();
    }

    private Profile? ClaudeProfile => _session?.Profile;

    /// <summary>The Claude pane's and the live gate's access to this tab (UI thread).</summary>
    private sealed class ClaudeHost(SessionViewModel owner) : IClaudeChatHost, ILiveSessionHost
    {
        public ClaudeIntegration Claude => owner.Shell.Claude;

        public event EventHandler? AvailabilityChanged
        {
            add
            {
                _availabilityChanged += value;
                if (!_subscribed)
                {
                    _subscribed = true;
                    owner.Shell.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName is nameof(MainWindowViewModel.IsClaudeAvailable) or nameof(MainWindowViewModel.Claude))
                            _availabilityChanged?.Invoke(this, EventArgs.Empty);
                    };
                }
            }
            remove => _availabilityChanged -= value;
        }

        private EventHandler? _availabilityChanged;
        private bool _subscribed;

        private Profile? Profile => owner.ClaudeProfile;

        public string? PreferredModel => PreferenceCatalog.ClaudeModel(owner.Shell.Prefs, Profile);

        public string? PreferredEffort => PreferenceCatalog.ClaudeEffort(owner.Shell.Prefs, Profile);

        public bool ShareScrollback => owner.Shell.Prefs.GetBool(PreferenceCatalog.ClaudeScrollbackId, Profile);

        public TimeSpan Timeout => TimeSpan.FromMinutes(Math.Max(1, owner.Shell.Prefs.GetInt(PreferenceCatalog.ClaudeTimeoutId, Profile)));

        public ScriptLanguage PreferredLanguage => PreferenceCatalog.ClaudeLanguage(owner.Shell.Prefs, Profile);

        /// <summary>The session folder's <c>claude-conversations.json</c> (none without a session).</summary>
        public string? ConversationsFile => Profile is { } p ? Path.Combine(AzMud.App.Services.AppPaths.SessionDirectory(p), "claude-conversations.json") : null;

        public void ShowPane() => owner.ShowClaudePane();

        public ILiveSessionHost? Live => owner._session is null ? null : this;

        public IReadOnlyList<string> ClassPaths() =>
            owner._editor is { } editor && ReferenceEquals(editor.Profile, Profile) ? editor.ClaudeClassPaths()
            : Profile?.All<ClassFolder>().Select(c => c.FullPath).Where(p => p.Length > 0).ToList() ?? [];

        /// <summary>
        /// The map as Claude sees it: the mapper mode, whether the map may be changed, the current room and the map's room
        /// types (number, name, colour), so scripts that set <c>%roomkind</c> can be checked against the map.
        /// </summary>
        private static string MapInfo(SessionMapper? mapper)
        {
            if (mapper?.Map is not { } map) return "";
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"Map file: {System.IO.Path.GetFileName(map.Database.FilePath ?? "(unsaved)")}, {map.NumRooms} rooms");
            sb.AppendLine($"Mapper mode: {mapper.Mode} (Off, Follow or Map; Map mode makes rooms as you move and turns Edit map on)");
            sb.AppendLine($"Edit map: {(map.Locked ? "off (%maplocked() = 1: scripts cannot change the map, but for portal state)" : "on (%maplocked() = 0)")}");
            if (map.Tracker.CurrentRoom is { } room)
                sb.AppendLine($"Current room: key {room.Id}, vnum {room.Vnum}, {room.Name}, type {room.KindId}");
            sb.AppendLine("Room types (%roomkind number: name, colour); %roomkind also takes the name:");
            foreach (var kind in map.Database.RoomKinds.OrderBy(k => k.Id))
                sb.AppendLine($"  {kind.Id}: {kind.Name}{(kind.Color.IsNone ? "" : $", #{kind.Color.Value:X6} (BGR)")}");
            return sb.ToString();
        }

        public ClaudeContextSnapshot TakeSnapshot(string targetClass)
        {
            var profile = Profile;
            var client = owner.Client?.Client;
            var gmcp = client?.GmcpData.Take(60).Select(kv => new KeyValuePair<string, string>(kv.Key, kv.Value)).ToList() ?? [];
            var session = profile is null
                ? ClaudeSessionInfo.Offline(owner.SessionName)
                : new ClaudeSessionInfo(owner.SessionName, profile.Host, profile.Port, owner.IsConnected, client?.IsGmcpActive == true, gmcp,
                    owner.IsMapperVisible, profile.Syntax.CommandChar, profile.Syntax.SeparatorChar, profile.Syntax.VariableChar,
                    ZScriptEngine.IsZMudCompatible(profile), MapInfo(owner._sessionMapper));
            var editor = owner._editor is { } e && ReferenceEquals(e.Profile, profile) ? e : null;
            var variables = profile?.All<Variable>().Select(v => new ClaudeVariableInfo(v.Name,
                ClaudeContextSnapshot.IsSecretName(v.Name) ? "(hidden)" : v.Value, v.Type.ToString(), v.ClassPath, ClaudeContextSnapshot.PackageOf(v))).ToList() ?? [];
            return new ClaudeContextSnapshot
            {
                Session = session,
                ScrollbackSource = ShareScrollback ? ScrollbackSource(owner.Output.FirstIndex) : () => null,
                Variables = variables,
                Settings = editor?.ClaudeSettings()
                           ?? profile?.Root.Descendants().Where(i => i is not ClassFolder)
                               .Select(i => ClaudeContextSnapshot.DescribeWithItem(i.Clone(newIds: false), i.ClassPath, ClaudeContextSnapshot.PackageOf(i))).ToList()
                           ?? [],
                Classes = ClassPaths(),
                Packages = profile?.Root.Children.OfType<ClassFolder>().Where(ClaudeContextSnapshot.IsPackage).Select(c => c.Name).ToList() ?? [],
                TargetClass = targetClass,
                DefaultLanguage = PreferredLanguage,
            };
        }

        /// <summary>
        /// The output from <paramref name="from"/> (at most the newest <see cref="ScrollbackMasker.MaxLines"/>): the lines
        /// are copied now (UI thread: lines already shown can change, #PSUB), the masking runs when Claude asks for them
        /// (off the UI thread).
        /// </summary>
        private Func<IReadOnlyList<ClaudeScrollbackLine>?> ScrollbackSource(long from)
        {
            var output = owner.Output;
            var start = Math.Max(Math.Max(from, output.FirstIndex), output.EndIndex - ScrollbackMasker.MaxLines);
            var lines = new List<(StyledLine, bool)>((int)Math.Max(0, output.EndIndex - start) + 1);
            for (var i = start; i < output.EndIndex; i++)
            {
                var line = output[i];
                lines.Add((Copy(line), owner._passwordLines.TryGetValue(line, out _)));
            }
            if (output.Prompt is { } prompt) lines.Add((Copy(prompt), owner.Input.IsPasswordMode));
            var palette = owner.Client?.Client.Options.Ansi.Palette is { } p ? Enumerable.Range(0, 16).Select(i => p[i]).ToList() : null;
            string?[] secrets = [Profile?.Password];
            return () => ScrollbackMasker.Prepare(lines, secrets, c => ScrollbackMasker.ColorName(c, palette));

            static StyledLine Copy(StyledLine line)
            {
                var copy = new StyledLine { IsLocal = line.IsLocal };
                foreach (var run in line.Runs) copy.Runs.Add(new TextRun(run.Text, run.Style));
                return copy;
            }
        }

        /// <summary>
        /// The sandbox: its copy of the settings (as edited) is made on the UI thread, briefly, only when the first
        /// simulation of the turn needs it.
        /// </summary>
        public ClaudeSimulator CreateSimulator()
        {
            var profile = Profile;
            var scripts = owner.Client?.Scripting?.Paths.Scripts;
            return new ClaudeSimulator(() => OnUi(() =>
            {
                var editor = owner._editor is { } e && ReferenceEquals(e.Profile, profile) ? e : null;
                return editor?.ClaudeSandboxProfile() ?? ClaudeSimulator.CopyForSandbox(profile ?? new Profile { Name = owner.SessionName });
            }), scripts, [profile?.Password], AppPaths.CommonDirectory);
        }

        /// <summary>Runs <paramref name="f"/> on the UI thread (waiting for it from another thread), timed.</summary>
        private T OnUi<T>(Func<T> f)
        {
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) return ClaudeChatViewModel.Timed(f);
            return Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => ClaudeChatViewModel.Timed(f)).GetAwaiter().GetResult();
        }

        public string ApplyToPackage(IReadOnlyList<ProposedSetting> settings)
        {
            if (owner.OpenSettingsEditor() is not { } editor) return "There is no session to change: open one first.";
            return editor.ApplyClaudeChanges(settings);
        }

        // ------------------------------------------------------------------ the live session (behind Allow / Deny)

        public bool IsConnected => owner._session?.IsConnected == true;

        public bool IsPasswordMode => owner.Input.IsPasswordMode;

        public (LiveAction? Action, string? Error) Resolve(LiveActionRequest request)
        {
            var profile = Profile;
            if (profile is null) return (null, "There is no session.");
            var name = request.Text.Trim();
            var args = request.Arguments?.Trim() is { Length: > 0 } a ? a : null;
            static bool Is(string? a, string b) => string.Equals(a?.Trim(), b, StringComparison.OrdinalIgnoreCase);
            switch (request.Kind)
            {
                case LiveActionKind.Send:
                    return (new LiveAction(LiveActionKind.Send, "Send to the MUD", request.Text), null);
                case LiveActionKind.Input:
                    return (new LiveAction(LiveActionKind.Input, "Type as a command (aliases and #commands run)", request.Text), null);
                case LiveActionKind.Alias:
                    return profile.FindAlias(name) is { } alias
                        ? (new LiveAction(LiveActionKind.Alias, $"Run the alias {alias.Name}" + (args is null ? "" : $" with “{args}”"),
                            args is null ? alias.Name : $"{alias.Name} {args}", alias.Script, alias.Language == ScriptLanguage.Lua), null)
                        : (null, $"There is no enabled alias \"{name}\".");
                case LiveActionKind.Macro:
                    return profile.Active<Macro>().FirstOrDefault(m => Is(m.Key, name)) is { } macro
                        ? (new LiveAction(LiveActionKind.Macro, $"Press the macro key {macro.Key}", macro.Script, macro.Script, macro.Language == ScriptLanguage.Lua), null)
                        : (null, $"There is no enabled macro on \"{name}\".");
                case LiveActionKind.Button:
                    return profile.Active<Button>().FirstOrDefault(b => Is(b.Caption, name) || Is(b.Name, name)) is { } button
                        ? (new LiveAction(LiveActionKind.Button, $"Click the button {(button.Caption.Length > 0 ? button.Caption : button.Name)}", button.Script,
                            button.Script, button.Language == ScriptLanguage.Lua), null)
                        : (null, $"There is no enabled button \"{name}\".");
                case LiveActionKind.Menu:
                    return profile.Active<AzMud.Core.Model.MenuItem>().FirstOrDefault(m => Is(m.Caption, name) || Is(m.Name, name)) is { } menu
                        ? (new LiveAction(LiveActionKind.Menu, $"Choose the menu item {(menu.Caption.Length > 0 ? menu.Caption : menu.Name)}", menu.Script,
                            menu.Script, menu.Language == ScriptLanguage.Lua), null)
                        : (null, $"There is no enabled menu item \"{name}\".");
                case LiveActionKind.Event:
                {
                    var handlers = profile.Active<EventSetting>().Where(h => Is(h.EventName, name)).ToList();
                    if (handlers.Count == 0) return (null, $"No enabled handler handles the event \"{name}\".");
                    return (new LiveAction(LiveActionKind.Event, $"Raise the event {name} ({handlers.Count} handler{(handlers.Count == 1 ? "" : "s")})",
                        $"#RAISEEVENT {name}" + (args is null ? "" : " " + args), string.Join("\n——\n", handlers.Select(h => h.Script))), null);
                }
                case LiveActionKind.Function:
                    return profile.FindFunction(name) is { } function
                        ? (new LiveAction(LiveActionKind.Function, $"Call the function @{function.Name}", $"#SHOW @{function.Name}({args})", function.Script,
                            false), null)
                        : (null, $"There is no enabled function \"{name}\".");
                case LiveActionKind.Script:
                    return (new LiveAction(LiveActionKind.Script, request.Lua ? "Run this Lua script" : "Run this script", request.Text, null, request.Lua), null);
                default:
                    return (null, $"azMUD cannot run {request.Kind}.");
            }
        }

        public void Execute(LiveAction action)
        {
            if (owner._session is not { } session) return;
            owner.LocalLine($"✦ Claude, allowed by you: {action.Description}: {action.Command.ReplaceLineEndings(" ⏎ ")}");
            switch (action.Kind)
            {
                case LiveActionKind.Send:
                    if (owner.Client is { } client) client.Client.SendRaw(action.Command + "\r\n");
                    else session.SubmitInput("`" + action.Command); // a fake session: the verbatim line
                    break;
                case LiveActionKind.Input or LiveActionKind.Alias:
                    session.SubmitInput(action.Command);
                    break;
                default:
                    session.RunScript(action.Command, action.Lua ? ScriptLanguage.Lua : ScriptLanguage.ZScript);
                    break;
            }
        }

        public ILiveCapture Capture() => new OutputCapture(this, owner.Output.EndIndex);

        /// <summary>
        /// A probe's tap: a passive observer on the client session's lines (<see cref="AzMud.Client.ClientSession.ObserveLines"/>)
        /// and its disconnect, added and removed on the session's thread (the UI thread in the app; posted there otherwise,
        /// ahead of any reply to the commands sent after it). The password and the palette are taken now, for masking.
        /// </summary>
        public ILiveLineTap? Tap(Action<AzMud.Client.ObservedLine> onLine, Action onDisconnected)
        {
            if (owner.Client?.Client is not { } client) return null;
            var palette = client.Options.Ansi.Palette is { } p ? Enumerable.Range(0, 16).Select(i => p[i]).ToList() : null;
            return new LineTap(client, onLine, onDisconnected, [Profile?.Password], palette);
        }

        private sealed class LineTap : ILiveLineTap
        {
            private readonly AzMud.Client.ClientSession _client;
            private readonly EventHandler<AzMud.Client.Net.DisconnectedEventArgs> _disconnected;
            private readonly string?[] _secrets;
            private readonly IReadOnlyList<RgbColor>? _palette;
            private IDisposable? _observer;
            private bool _disposed;

            public LineTap(AzMud.Client.ClientSession client, Action<AzMud.Client.ObservedLine> onLine, Action onDisconnected, string?[] secrets,
                IReadOnlyList<RgbColor>? palette)
            {
                _client = client;
                _secrets = secrets;
                _palette = palette;
                _disconnected = (_, _) => onDisconnected();
                AzMud.Client.Threading.ScriptDispatcherExtensions.Run(client.Dispatcher, () =>
                {
                    if (_disposed) return;
                    _observer = client.ObserveLines(onLine);
                    client.Disconnected += _disconnected;
                });
            }

            public IReadOnlyList<ClaudeScrollbackLine> Mask(IReadOnlyList<(StyledLine Line, bool PasswordMode)> lines) =>
                ScrollbackMasker.Prepare(lines, _secrets, c => ScrollbackMasker.ColorName(c, _palette), maxLines: int.MaxValue);

            public void Dispose() => AzMud.Client.Threading.ScriptDispatcherExtensions.Run(_client.Dispatcher, () =>
            {
                if (_disposed) return;
                _disposed = true;
                _observer?.Dispose();
                _observer = null;
                _client.Disconnected -= _disconnected;
            });
        }

        private sealed class OutputCapture(ClaudeHost host, long start) : ILiveCapture
        {
            public IReadOnlyList<string> Lines => host.ScrollbackSource(start)()?.Select(l => l.Text).ToList() ?? [];

            public void Dispose() { }
        }
    }
}
