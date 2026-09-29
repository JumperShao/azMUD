using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using AMud.App.Input;
using AMud.App.Output;
using AMud.App.Services;
using AMud.App.Session;
using AMud.Core.Model;
using AMud.Core.Text;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// One session window: owns the output buffer and command line, attaches to an <see cref="IMudSession"/>
/// (marshalling its events to the UI thread in order, batching output lines) and exposes the menu commands.
/// </summary>
public sealed partial class MainWindowViewModel : ViewModelBase, IDisposable
{
    private static readonly TextStyle LocalStyle = new(new RgbColor(0x4F, 0x9D, 0xDE), RgbColor.Default);
    private static readonly TextStyle LocalErrorStyle = new(new RgbColor(0xE0, 0x5A, 0x5A), RgbColor.Default);

    private readonly ProfileLibrary _library;
    private readonly ISessionFactory _sessionFactory;
    private readonly IWindowService _windows;
    private readonly IImportService _importer;
    private readonly IPreferencesStore _preferencesStore;
    private readonly ConcurrentQueue<SessionEvent> _events = new();
    private int _flushScheduled;
    private IMudSession? _session;
    private SettingsEditorViewModel? _editor;
    private readonly MapperViewModel _mapper = new();
    private CancellationTokenSource? _nawsDebounce;

    public MainWindowViewModel(ProfileLibrary library, ISessionFactory sessionFactory, IWindowService windows,
        IImportService importer, IPreferencesStore preferencesStore)
    {
        _library = library;
        _sessionFactory = sessionFactory;
        _windows = windows;
        _importer = importer;
        _preferencesStore = preferencesStore;
        Preferences = preferencesStore.Load();
        Output = new OutputBuffer(Preferences.ScrollbackLines);
        Input = new CommandInputViewModel(SubmitInput, Preferences.HistorySize);
        MacroHandler = new ProfileKeyMacroHandler(() => _session, () => Preferences.KeypadNavigation);
        ApplyPreferences();
        WriteWelcome();
    }

    public AppPreferences Preferences { get; private set; }

    public OutputBuffer Output { get; }

    public CommandInputViewModel Input { get; }

    public ProfileKeyMacroHandler MacroHandler { get; }

    public IMudSession? Session => _session;

    public ObservableCollection<ButtonBarItemViewModel> Buttons { get; } = [];

    public bool HasButtons => Buttons.Count > 0;

    [ObservableProperty] public partial FontFamily OutputFont { get; set; } = FontFamily.Default;
    [ObservableProperty] public partial double OutputFontSize { get; set; } = 13;
    [ObservableProperty] public partial bool SplitScrollback { get; set; } = true;
    [ObservableProperty] public partial int WrapColumn { get; set; }

    [ObservableProperty] public partial string Title { get; set; } = "aMUD";
    [ObservableProperty] public partial string SessionName { get; set; } = "No session";
    [ObservableProperty] public partial string StatusText { get; set; } = "Not connected";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionText))]
    [NotifyCanExecuteChangedFor(nameof(DisconnectCommand), nameof(ReconnectCommand))]
    public partial bool IsConnected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TerminalSizeText))]
    public partial int TerminalColumns { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TerminalSizeText))]
    public partial int TerminalRows { get; set; }

    public string TerminalSizeText => TerminalColumns > 0 ? $"{TerminalColumns}×{TerminalRows}" : "";

    public string ConnectionText => IsConnected
        ? $"Connected — {_session?.Profile.Host}:{_session?.Profile.Port}"
        : _session is null ? "No session" : "Disconnected";

    // ------------------------------------------------------------------ startup

    /// <summary>Called once the window is shown. Supports <c>--demo</c> and <c>--connect "Profile name"</c>.</summary>
    public async Task StartupAsync(IReadOnlyList<string> args)
    {
        var connectIndex = args.ToList().FindIndex(a => a is "--connect" or "-c");
        if (args.Contains("--demo"))
        {
            ConnectTo(_library.Profiles.FirstOrDefault(SampleProfiles.IsDemo) ?? _library.Add(SampleProfiles.CreateDemo()));
            return;
        }
        if (connectIndex >= 0 && connectIndex + 1 < args.Count && _library.Find(args[connectIndex + 1]) is { } profile)
        {
            ConnectTo(profile);
            return;
        }
        if (Preferences.ShowSessionsOnStartup) await ShowSessionsAsync();
    }

    // ------------------------------------------------------------------ commands

    [RelayCommand]
    private Task NewSession() => ShowSessionsAsync();

    [RelayCommand]
    private Task Connect() => ShowSessionsAsync();

    private bool CanReconnect() => _session is not null && !IsConnected;

    [RelayCommand(CanExecute = nameof(CanReconnect))]
    private void Reconnect()
    {
        if (_session is null) return;
        LocalLine($"Reconnecting to {_session.Profile.Host}:{_session.Profile.Port}…");
        _session.Connect(_session.Profile.Host, _session.Profile.Port);
    }

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private void Disconnect() => _session?.Disconnect();

    [RelayCommand]
    private async Task ImportSettings()
    {
        var path = await _windows.PickFileAsync("Import zMUD / cMUD settings",
        [
            new FileFilter("zMUD / cMUD settings", "*.mud", "*.pkg", "*.xml", "*.txt"),
            new FileFilter("All files", "*"),
        ]);
        if (path is null) return;
        var profile = _session?.Profile;
        if (profile is null)
        {
            profile = _library.Add(new Profile { Name = Path.GetFileNameWithoutExtension(path) });
        }
        StatusText = await _importer.ImportSettingsAsync(path, profile);
        _library.Save(profile);
        OnSettingsChanged(null);
    }

    [RelayCommand]
    private async Task ImportMap()
    {
        var path = await _windows.PickFileAsync("Import zMUD / cMUD map",
        [
            new FileFilter("zMUD / cMUD maps", "*.mdb", "*.dbm", "*.db"),
            new FileFilter("All files", "*"),
        ]);
        if (path is null) return;
        if (_session?.Profile is not { } profile)
        {
            StatusText = "Open a session before importing a map.";
            return;
        }
        StatusText = await _importer.ImportMapAsync(path, profile);
        _library.Save(profile);
    }

    [RelayCommand]
    private void Quit() => _windows.Quit();

    [RelayCommand]
    private void ShowMapper()
    {
        _mapper.ProfileName = _session?.Profile.Name;
        _windows.ShowMapper(_mapper);
    }

    [RelayCommand]
    private async Task ShowSettingsEditor()
    {
        if (_session?.Profile is not { } profile)
        {
            await ShowSessionsAsync();
            if (_session?.Profile is null) return;
            profile = _session.Profile;
        }
        if (_editor?.Profile != profile)
            _editor = new SettingsEditorViewModel(profile, OnSettingsChanged, () => _library.Save(profile));
        _windows.ShowSettingsEditor(_editor);
    }

    [RelayCommand]
    private async Task ShowPreferences()
    {
        var vm = new PreferencesViewModel(Preferences);
        await _windows.ShowPreferencesAsync(vm);
        if (!vm.Accepted) return;
        Preferences = vm.Result;
        SavePreferences();
        ApplyPreferences();
    }

    [RelayCommand]
    private void ClearOutput() => Output.Clear();

    [RelayCommand]
    private void IncreaseFontSize() => ChangeFontSize(+1);

    [RelayCommand]
    private void DecreaseFontSize() => ChangeFontSize(-1);

    [RelayCommand]
    private void ResetFontSize() => ChangeFontSize(0);

    [RelayCommand]
    private void ToggleSplitScrollback()
    {
        Preferences.SplitScrollback = !Preferences.SplitScrollback;
        SplitScrollback = Preferences.SplitScrollback;
        SavePreferences();
    }

    /// <summary>A link in the output was clicked: URLs open in the browser, anything else is sent as a command (MXP &lt;send&gt;).</summary>
    [RelayCommand]
    private void OpenLink(string? link)
    {
        if (string.IsNullOrWhiteSpace(link)) return;
        if (Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto")
            _windows.OpenUri(uri);
        else if (_session is ClientMudSession client)
        {
            if (client.ActivateLink(link) is { } url && Uri.TryCreate(url, UriKind.Absolute, out var target))
                _windows.OpenUri(target);
        }
        else
            SubmitInput(link);
    }

    [RelayCommand]
    private Task About() => _windows.ShowMessageAsync("About aMUD",
        "aMUD — a modern, cross-platform successor to zMUD and cMUD.\n\nPreview build. Built with .NET and Avalonia.");

    [RelayCommand]
    private void OpenHelp() => _windows.OpenUri(new Uri("https://github.com/"));

    // ------------------------------------------------------------------ session plumbing

    public void ConnectTo(Profile profile)
    {
        if (_session is { } old)
        {
            old.Dispose();
            if (old.IsConnected) LocalLine("--- Session closed ---");
        }
        _session = null;
        IsConnected = false;
        Input.IsPasswordMode = false;

        var session = _sessionFactory.Create(profile);
        _session = session;
        Attach(session);
        MacroHandler.Invalidate();
        RebuildButtons();
        SessionName = profile.Name;
        Title = $"{profile.Name} — aMUD";
        _mapper.ProfileName = profile.Name;
        OnPropertyChanged(nameof(ConnectionText));
        OnPropertyChanged(nameof(Session));
        ReconnectCommand.NotifyCanExecuteChanged();

        LocalLine($"Connecting to {profile.Name} ({profile.Host}:{profile.Port})…");
        session.Connect(profile.Host, profile.Port);
        if (TerminalColumns > 0) session.SetWindowSize(TerminalColumns, TerminalRows);
    }

    private async Task ShowSessionsAsync()
    {
        var profile = await _windows.ShowSessionsAsync();
        if (profile is not null) ConnectTo(profile);
    }

    private void Attach(IMudSession s)
    {
        s.LineAdded += (_, line) => Enqueue(new SessionEvent(s, line, null));
        s.PromptUpdated += (_, prompt) => Enqueue(s, () => Output.SetPrompt(prompt));
        s.OutputCleared += (_, _) => Enqueue(s, Output.Clear);
        s.Connected += (_, _) => Enqueue(s, () =>
        {
            IsConnected = true;
            if (TerminalColumns > 0) s.SetWindowSize(TerminalColumns, TerminalRows);
        });
        s.Disconnected += (_, reason) => Enqueue(s, () =>
        {
            IsConnected = false;
            Input.IsPasswordMode = false;
            LocalLine($"--- Disconnected{(string.IsNullOrEmpty(reason) ? "" : ": " + reason)} ---");
            ReconnectCommand.NotifyCanExecuteChanged();
        });
        s.EchoModeChanged += (_, password) => Enqueue(s, () => Input.IsPasswordMode = password);
        s.StatusChanged += (_, text) => Enqueue(s, () => StatusText = text);
    }

    private readonly record struct SessionEvent(IMudSession Source, StyledLine? Line, Action? Apply);

    private void Enqueue(IMudSession source, Action apply) => Enqueue(new SessionEvent(source, null, apply));

    private void Enqueue(SessionEvent e)
    {
        _events.Enqueue(e);
        if (Interlocked.Exchange(ref _flushScheduled, 1) == 0)
            Dispatcher.UIThread.Post(Flush, DispatcherPriority.Background);
    }

    /// <summary>Applies queued session events in order; consecutive lines are appended as one batch.</summary>
    private void Flush()
    {
        Volatile.Write(ref _flushScheduled, 0);
        var batch = new List<StyledLine>();
        while (_events.TryDequeue(out var e))
        {
            if (!ReferenceEquals(e.Source, _session)) continue; // event from a session we already closed
            if (e.Line is { } line)
            {
                batch.Add(line);
                if (!line.IsLocal) Input.Words.AddText(line.Text);
                continue;
            }
            if (batch.Count > 0)
            {
                Output.AppendRange(batch);
                batch.Clear();
            }
            e.Apply!();
        }
        if (batch.Count > 0) Output.AppendRange(batch);
    }

    private void SubmitInput(string text)
    {
        if (Preferences.ScrollToEndOnInput) Output.RequestScrollToEnd();
        if (_session is null)
        {
            LocalLine(text);
            LocalLine("Not connected — use File › Connect… to open a session.", error: true);
            return;
        }
        _session.SubmitInput(text);
    }

    private void RunScript(string code, ScriptLanguage language)
    {
        if (_session is null) return;
        if (Preferences.ScrollToEndOnInput) Output.RequestScrollToEnd();
        _session.RunScript(code, language);
    }

    private void OnSettingsChanged(SettingItem? item)
    {
        _session?.NotifySettingsChanged(item);
        MacroHandler.Invalidate();
        if (item is null or Button or ClassFolder) RebuildButtons();
    }

    private void RebuildButtons()
    {
        Buttons.Clear();
        if (_session?.Profile is { } profile)
            foreach (var b in profile.Active<Button>())
                Buttons.Add(new ButtonBarItemViewModel(b, RunScript));
        OnPropertyChanged(nameof(HasButtons));
    }

    partial void OnTerminalColumnsChanged(int value) => ScheduleNaws();
    partial void OnTerminalRowsChanged(int value) => ScheduleNaws();

    private async void ScheduleNaws()
    {
        _nawsDebounce?.Cancel();
        var cts = _nawsDebounce = new CancellationTokenSource();
        try { await Task.Delay(250, cts.Token); }
        catch (TaskCanceledException) { return; }
        if (TerminalColumns > 0 && TerminalRows > 0) _session?.SetWindowSize(TerminalColumns, TerminalRows);
    }

    // ------------------------------------------------------------------ preferences

    private void ChangeFontSize(int delta)
    {
        Preferences.FontSize = delta == 0 ? PlatformInfo.DefaultFontSize : Math.Clamp(Preferences.FontSize + delta, 6, 48);
        OutputFontSize = Preferences.FontSize;
        SavePreferences();
    }

    private void ApplyPreferences()
    {
        OutputFont = new FontFamily(Preferences.FontFamily);
        OutputFontSize = Preferences.FontSize;
        SplitScrollback = Preferences.SplitScrollback;
        WrapColumn = Preferences.WrapColumn;
        Output.Capacity = Preferences.ScrollbackLines;
        Input.History.Capacity = Preferences.HistorySize;
        Input.KeepSelected = Preferences.KeepInputSelected;
    }

    private void SavePreferences()
    {
        try { _preferencesStore.Save(Preferences); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { StatusText = $"Could not save preferences: {ex.Message}"; }
    }

    // ------------------------------------------------------------------ local output

    private void LocalLine(string text, bool error = false) =>
        Output.Append(new StyledLine(text, error ? LocalErrorStyle : LocalStyle) { IsLocal = true });

    private void WriteWelcome()
    {
        LocalLine("Welcome to aMUD.");
        LocalLine($"Open a session with File › Connect… ({PlatformInfo.CommandKeyLabel}O). The \"Demo World\" profile runs a built-in fake MUD.");
    }

    public void Dispose()
    {
        _session?.Dispose();
        _session = null;
        if (_editor is { IsDirty: true }) _library.Save(_editor.Profile);
    }
}
