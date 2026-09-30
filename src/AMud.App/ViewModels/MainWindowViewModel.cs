using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using AMud.App.Input;
using AMud.App.Mapping;
using AMud.App.Output;
using AMud.App.Scripting;
using AMud.App.Services;
using AMud.App.Session;
using AMud.Client;
using AMud.Client.Logging;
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
    private readonly MapperViewModel _mapper;
    private SessionMapper? _sessionMapper;
    private bool _ownsSessionMapper;
    private CancellationTokenSource? _nawsDebounce;
    private ClientSession? _scriptedClient;
    private bool _statusRefreshQueued;
    private readonly DispatcherTimer _statusTimer;
    private CancellationTokenSource? _messageHide;

    public MainWindowViewModel(ProfileLibrary library, ISessionFactory sessionFactory, IWindowService windows,
        IImportService importer, IPreferencesStore preferencesStore, IScriptDialogService? dialogs = null)
    {
        _library = library;
        _sessionFactory = sessionFactory;
        _windows = windows;
        _importer = importer;
        _preferencesStore = preferencesStore;
        Dialogs = dialogs ?? windows as IScriptDialogService;
        Preferences = preferencesStore.Load();
        Output = new OutputBuffer(Preferences.ScrollbackLines);
        Input = new CommandInputViewModel(SubmitInput, Preferences.HistorySize);
        MacroHandler = new ProfileKeyMacroHandler(() => _session, () => Preferences.KeypadNavigation, Input);
        NamedWindows.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNamedWindows));
        StatusStrip.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StatusStripViewModel.HasContent)) OnPropertyChanged(nameof(HasStatusStrip));
        };
        // Fallback refresh of the gauges and status items (variables normally trigger a refresh themselves).
        _statusTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => RefreshStatusStrip());
        _mapper = new MapperViewModel(windows.ShowRoomPropertiesAsync)
        {
            OpenMapCommand = OpenMapCommand,
            NewMapCommand = NewMapCommand,
            Dialogs = windows as IMapperDialogs,
        };
        IsMapperDocked = Preferences.MapperDocked;
        MapperPanelWidth = Preferences.MapperPanelWidth;
        ApplyPreferences();
        WriteWelcome();
    }

    public AppPreferences Preferences { get; private set; }

    public OutputBuffer Output { get; }

    public CommandInputViewModel Input { get; }

    public ProfileKeyMacroHandler MacroHandler { get; }

    public IMudSession? Session => _session;

    /// <summary>Dialogs for scripts (#PROMPT, #PICK, #YESNO); null when there is no UI to show them.</summary>
    public IScriptDialogService? Dialogs { get; }

    /// <summary>Named output windows (#WIN, #CAPTURE, MXP &lt;DEST&gt;), shown as tabs below the output.</summary>
    public ObservableCollection<NamedWindowViewModel> NamedWindows { get; } = [];

    public bool HasNamedWindows => NamedWindows.Count > 0;

    [ObservableProperty] public partial NamedWindowViewModel? SelectedNamedWindow { get; set; }

    /// <summary>Gauges and status-bar items (#GAUGE, #STATUS) under the output.</summary>
    public StatusStripViewModel StatusStrip { get; } = new();

    public bool HasStatusStrip => StatusStrip.HasContent;

    /// <summary>The #MESSAGE popup text (shown while <see cref="IsMessageVisible"/>).</summary>
    [ObservableProperty] public partial string MessageText { get; set; } = "";

    [ObservableProperty] public partial bool IsMessageVisible { get; set; }

    /// <summary>The session is being logged (File › Log…, #LOG).</summary>
    [ObservableProperty] public partial bool IsLogging { get; set; }

    /// <summary>The file being logged to.</summary>
    public string? LogPath { get; private set; }

    /// <summary>The mapper panel (docked side panel and detached mapper window share it).</summary>
    public MapperViewModel Mapper => _mapper;

    /// <summary>The current session's mapper (or a standalone one for a map opened without a client session).</summary>
    public SessionMapper? SessionMapper => _sessionMapper;

    /// <summary>View › Mapper Panel: the map is docked at the right of the output.</summary>
    [ObservableProperty] public partial bool IsMapperDocked { get; set; }

    /// <summary>Width of the docked mapper panel.</summary>
    [ObservableProperty] public partial double MapperPanelWidth { get; set; } = 380;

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
        if (args.Contains("--loopback"))
        {
            ConnectTo(LoopbackMud.CreateProfileWithMap(Path.Combine(AppPaths.DataDirectory, "loopback")));
            return;
        }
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
        var path = await _windows.PickFileAsync("Import cMUD settings",
        [
            new FileFilter("cMUD packages, exports and sessions", "*.pkg", "*.xml", "*.txt", "*.ini", "*.json"),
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

    private static readonly FileFilter[] MapFilters =
    [
        new FileFilter("cMUD maps", "*.dbm"),
        new FileFilter("All files", "*"),
    ];

    [RelayCommand]
    private async Task ImportMap()
    {
        var path = await _windows.PickFileAsync("Import cMUD map", MapFilters);
        if (path is null) return;
        if (_session?.Profile is not { } profile)
        {
            StatusText = "Open a session before importing a map.";
            return;
        }
        StatusText = await _importer.ImportMapAsync(path, profile);
        _library.Save(profile);
        // Open it right away for the running session.
        if (profile.MapFile is { Length: > 0 } file && _sessionMapper is { } mapper && ReferenceEquals(mapper.Profile, profile))
            await OpenMapFileAsync(file);
    }

    [RelayCommand]
    private async Task OpenMap()
    {
        var path = await _windows.PickFileAsync("Open map", MapFilters);
        if (path is not null) await OpenMapFileAsync(path);
    }

    /// <summary>Opens a map file for the current session (or standalone without one) and makes it the profile's map.</summary>
    public async Task<bool> OpenMapFileAsync(string path)
    {
        var mapper = EnsureSessionMapper();
        if (!await mapper.OpenAsync(path)) return false;
        SaveMapperProfile(mapper);
        if (!IsMapperDocked) ShowMapper();
        return true;
    }

    [RelayCommand]
    private async Task NewMap()
    {
        var mapper = EnsureSessionMapper();
        var name = string.Join("_", mapper.Profile.Name.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        var path = await _windows.PickSaveFileAsync("New map", (name.Length > 0 ? name : "map") + ".dbm", MapFilters);
        if (path is null) return;
        if (!path.EndsWith(".dbm", StringComparison.OrdinalIgnoreCase)) path += ".dbm";
        if (!mapper.CreateNew(path)) return;
        SaveMapperProfile(mapper);
        if (!IsMapperDocked) ShowMapper();
    }

    private bool CanSaveMap() => _sessionMapper?.Map is not null;

    [RelayCommand(CanExecute = nameof(CanSaveMap))]
    private void SaveMap()
    {
        if (_sessionMapper?.Map is null)
        {
            StatusText = "No map is open.";
            return;
        }
        if (_sessionMapper.Save()) StatusText = $"Map saved ({Path.GetFileName(_sessionMapper.Map.Database.FilePath)}).";
    }

    [RelayCommand]
    private void ToggleMapperPanel() => IsMapperDocked = !IsMapperDocked;

    partial void OnIsMapperDockedChanged(bool value)
    {
        if (Preferences.MapperDocked == value) return;
        Preferences.MapperDocked = value;
        SavePreferences();
    }

    /// <summary>Called by the view when the user resized the docked panel.</summary>
    public void CommitMapperPanelWidth(double width)
    {
        if (width < 120 || Math.Abs(Preferences.MapperPanelWidth - width) < 1) return;
        MapperPanelWidth = width;
        Preferences.MapperPanelWidth = width;
        SavePreferences();
    }

    [RelayCommand]
    private void Quit() => _windows.Quit();

    [RelayCommand]
    private void ShowMapper() => _windows.ShowMapper(_mapper);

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
        $"aMUD {AppInfo.DisplayVersion}\n\nA modern, cross-platform successor to zMUD and cMUD.\n\n"
        + $"Preview build. Built with .NET {Environment.Version.ToString(3)} and Avalonia.");

    [RelayCommand]
    private void OpenHelp() => _windows.OpenUri(new Uri("https://github.com/"));

    // ------------------------------------------------------------------ session plumbing

    public void ConnectTo(Profile profile)
    {
        CloseSession();
        _session = null;
        IsConnected = false;
        Input.IsPasswordMode = false;

        var session = _sessionFactory.Create(profile);
        _session = session;
        Attach(session);
        AttachMapper(session);
        AttachScripting(session);
        MacroHandler.Invalidate();
        RebuildButtons();
        SessionName = profile.Name;
        Title = $"{profile.Name} — aMUD";
        OnPropertyChanged(nameof(ConnectionText));
        OnPropertyChanged(nameof(Session));
        ReconnectCommand.NotifyCanExecuteChanged();

        LocalLine($"Connecting to {profile.Name} ({profile.Host}:{profile.Port})…");
        session.Connect(profile.Host, profile.Port);
        if (TerminalColumns > 0) session.SetWindowSize(TerminalColumns, TerminalRows);
    }

    /// <summary>Closes the current session: detaches the mapper (saving the view state and the map) and saves the profile.</summary>
    private void CloseSession()
    {
        DetachScripting();
        _mapper.Attach(null);
        var mapper = _sessionMapper;
        if (mapper is not null) mapper.StatusChanged -= OnMapperStatus;
        if (_ownsSessionMapper) mapper?.Dispose();
        _sessionMapper = null;
        _ownsSessionMapper = false;
        if (_session is { } old)
        {
            old.Dispose(); // a client session saves and closes its map here
            if (old.IsConnected) LocalLine("--- Session closed ---");
            if (_library.Profiles.Contains(old.Profile)) _library.Save(old.Profile);
        }
        else if (mapper is not null) SaveMapperProfile(mapper);
        SaveMapCommand.NotifyCanExecuteChanged();
    }

    private void AttachMapper(IMudSession session)
    {
        var mapper = (session as ClientMudSession)?.Mapper;
        _ownsSessionMapper = mapper is null;
        mapper ??= new SessionMapper(session.Profile);
        SetSessionMapper(mapper);
        if (mapper.Profile.MapFile is { Length: > 0 }) _ = OpenProfileMapAsync(mapper);
    }

    private void SetSessionMapper(SessionMapper mapper)
    {
        _sessionMapper = mapper;
        mapper.StatusChanged += OnMapperStatus;
        mapper.MapChanged += (_, _) => SaveMapCommand.NotifyCanExecuteChanged();
        _mapper.Attach(mapper);
        SaveMapCommand.NotifyCanExecuteChanged();
    }

    private async Task OpenProfileMapAsync(SessionMapper mapper)
    {
        await mapper.OpenProfileMapAsync();
        SaveMapCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The session mapper, creating a standalone one (no tracking) when no session is open.</summary>
    private SessionMapper EnsureSessionMapper()
    {
        if (_sessionMapper is { } existing) return existing;
        _ownsSessionMapper = true;
        var mapper = new SessionMapper(new Profile { Name = "Map" });
        SetSessionMapper(mapper);
        return mapper;
    }

    private void SaveMapperProfile(SessionMapper mapper)
    {
        if (_library.Profiles.Contains(mapper.Profile)) _library.Save(mapper.Profile);
    }

    private void OnMapperStatus(object? sender, string message) => StatusText = message;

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

    /// <summary>How long one flush may run before yielding the UI thread (input and rendering go first).</summary>
    internal static TimeSpan FlushTimeSlice { get; set; } = TimeSpan.FromMilliseconds(8);

    /// <summary>Longest flush so far, in milliseconds (diagnostics for the flood measurements).</summary>
    internal static double LongestFlushMs { get; set; }

    /// <summary>
    /// Applies queued session events in order; consecutive lines are appended as one batch. A flush stops after
    /// <see cref="FlushTimeSlice"/> and re-posts itself for the rest, so a flood never blocks the UI thread for long.
    /// </summary>
    private void Flush()
    {
        Volatile.Write(ref _flushScheduled, 0);
        var deadline = System.Diagnostics.Stopwatch.GetTimestamp() +
                       (long)(FlushTimeSlice.TotalSeconds * System.Diagnostics.Stopwatch.Frequency);
        var batch = new List<StyledLine>();
        var count = 0;
        while (_events.TryDequeue(out var e))
        {
            if (!ReferenceEquals(e.Source, _session)) continue; // event from a session we already closed
            if (e.Line is { } line)
            {
                batch.Add(line);
                if (!line.IsLocal) Input.Words.AddText(line.Text);
            }
            else
            {
                if (batch.Count > 0)
                {
                    Output.AppendRange(batch);
                    batch.Clear();
                }
                e.Apply!();
            }
            if ((++count & 255) == 0 && System.Diagnostics.Stopwatch.GetTimestamp() > deadline) break;
        }
        if (batch.Count > 0) Output.AppendRange(batch);
        var ms = (System.Diagnostics.Stopwatch.GetTimestamp() - deadline) * 1000.0 / System.Diagnostics.Stopwatch.Frequency + FlushTimeSlice.TotalMilliseconds;
        if (ms > LongestFlushMs) LongestFlushMs = ms;
        if (!_events.IsEmpty && Interlocked.Exchange(ref _flushScheduled, 1) == 0)
            Dispatcher.UIThread.Post(Flush, DispatcherPriority.Background);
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
        if (item is null or Button or ClassFolder or MenuItem) RebuildButtons();
        if (item is null or Gauge or StatusBarItem or ClassFolder) ScheduleStatusRefresh();
    }

    private void RebuildButtons()
    {
        Buttons.Clear();
        if (_session?.Profile is { } profile)
            foreach (var b in profile.Active<Button>())
            {
                if (b.Type == ButtonType.Gauge) continue; // gauges are drawn in the status strip
                Buttons.Add(new ButtonBarItemViewModel(b, RunScript));
            }
        OnPropertyChanged(nameof(HasButtons));
    }

    // ------------------------------------------------------------------ scripting (IClientUi)

    private void AttachScripting(IMudSession session)
    {
        NamedWindows.Clear();
        StatusStrip.Clear();
        if (session is not ClientMudSession client) return;
        client.Client.Ui = new SessionUi(this, client);
        if (client.Scripting is null) return;
        _scriptedClient = client.Client;
        _scriptedClient.SettingsChanged += OnClientSettingsChanged;
        _scriptedClient.Disconnected += OnClientDisconnected;
        RefreshStatusStrip();
        _statusTimer.Start();
    }

    private void DetachScripting()
    {
        _statusTimer.Stop();
        if (_scriptedClient is { } client)
        {
            client.SettingsChanged -= OnClientSettingsChanged;
            client.Disconnected -= OnClientDisconnected;
        }
        _scriptedClient = null;
        if (IsLogging) StopLog();
    }

    private void OnClientSettingsChanged(object? sender, SettingItem? item)
    {
        ScheduleStatusRefresh();
        if (item is null or Button or ClassFolder or MenuItem)
            Dispatcher.UIThread.Post(() =>
            {
                MacroHandler.Invalidate();
                RebuildButtons();
            }, DispatcherPriority.Background);
        else if (item is Macro) MacroHandler.Invalidate();
    }

    private void OnClientDisconnected(object? sender, AMud.Client.Net.DisconnectedEventArgs e) =>
        Dispatcher.UIThread.Post(() => IsLogging = _scriptedClient?.Log is not null);

    /// <summary>Coalesces refreshes: a flood of variable changes costs one evaluation per UI cycle.</summary>
    private void ScheduleStatusRefresh()
    {
        if (_statusRefreshQueued) return;
        _statusRefreshQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _statusRefreshQueued = false;
            RefreshStatusStrip();
        }, DispatcherPriority.Background);
    }

    /// <summary>Re-evaluates the gauges and status items of the session's profile (script thread = UI thread).</summary>
    public void RefreshStatusStrip()
    {
        if ((_session as ClientMudSession)?.Scripting is not { } scripting) return;
        StatusStrip.Refresh(_session!.Profile, scripting.TryExpand, scripting.TryEvaluate);
    }

    /// <summary>ESC: stops every running script of the session.</summary>
    public void AbortScripts()
    {
        _session?.AbortScripts();
        _sessionMapper?.EndWalk();
    }

    /// <summary>Shows a line in a named window, creating it (and selecting its tab) on first use.</summary>
    public void WindowText(string window, StyledLine? line)
    {
        var name = window.Trim();
        if (name.Length == 0) name = "main";
        var named = NamedWindows.FirstOrDefault(w => string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase));
        if (named is null)
        {
            named = new NamedWindowViewModel(name, Math.Min(Preferences.ScrollbackLines, 5000), CloseNamedWindow);
            NamedWindows.Add(named);
            SelectedNamedWindow ??= named;
        }
        if (line is not null) named.Output.Append(line);
    }

    /// <summary>The named window called <paramref name="name"/> (case-insensitive), or null.</summary>
    public NamedWindowViewModel? FindNamedWindow(string name) =>
        NamedWindows.FirstOrDefault(w => string.Equals(w.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Closes a named window by name (#CLOSE); unknown names are ignored.</summary>
    public void CloseNamedWindow(string name)
    {
        if (FindNamedWindow(name) is { } window) CloseNamedWindow(window);
    }

    private void CloseNamedWindow(NamedWindowViewModel window)
    {
        var index = NamedWindows.IndexOf(window);
        NamedWindows.Remove(window);
        if (ReferenceEquals(SelectedNamedWindow, window) || SelectedNamedWindow is null)
            SelectedNamedWindow = NamedWindows.Count == 0 ? null : NamedWindows[Math.Clamp(index, 0, NamedWindows.Count - 1)];
    }

    /// <summary>#MESSAGE: a popup over the output that hides itself after <paramref name="duration"/> (or a click).</summary>
    public async void ShowMessage(string text, TimeSpan duration)
    {
        _messageHide?.Cancel();
        var cts = _messageHide = new CancellationTokenSource();
        MessageText = text;
        IsMessageVisible = true;
        if (duration <= TimeSpan.Zero) duration = TimeSpan.FromSeconds(5);
        try { await Task.Delay(duration, cts.Token); }
        catch (TaskCanceledException) { return; }
        IsMessageVisible = false;
    }

    [RelayCommand]
    private void DismissMessage()
    {
        _messageHide?.Cancel();
        IsMessageVisible = false;
    }

    /// <summary>#URL: opens a web or mail link in the browser.</summary>
    public void OpenUrl(string url)
    {
        url = url.Trim();
        if (url.Length == 0) return;
        if (!url.Contains("://", StringComparison.Ordinal) && !url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) url = "http://" + url;
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto") _windows.OpenUri(uri);
        else StatusText = $"Not a web address: {url}";
    }

    /// <summary>
    /// #CMD / the execute form of #MENU: runs one of cMUD's internal commands (names from the cMUD help, case and
    /// spaces ignored). Returns false for names aMUD does not know.
    /// </summary>
    public bool ExecuteUiCommand(string command)
    {
        var name = new string(command.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        Action? action = name switch
        {
            "reconnect" => () => ReconnectCommand.Execute(null),
            "disconnect" or "close" => () => DisconnectCommand.Execute(null),
            "open" or "newsession" or "connect" or "sessions" => () => _ = ShowSessionsAsync(),
            "log" => () => _ = ToggleLogAsync(),
            "newlog" => () => StartLog(null, append: false),
            "appendlog" => () => StartLog(null, append: true),
            "closelog" => StopLog,
            "clear" or "clearwindow" or "emptyscrollback" => Output.Clear,
            "settings" or "editor" or "classes" or "aliases" or "variables" or "paths" or "triggers" or "macros" or "buttons"
                or "directions" or "menus" or "tabcompletion" or "statusbars" or "packagelibrary" => () => _ = ShowSettingsEditor(),
            "automapper" or "mapper" => ShowMapper,
            "savesession" or "save" => SaveProfile,
            "about" => () => _ = About(),
            "help" or "helpsearch" or "helpreference" => OpenHelp,
            "exit" => Quit,
            _ when name.StartsWith("pref", StringComparison.Ordinal) => () => _ = ShowPreferences(),
            _ => null,
        };
        if (action is null) return false;
        action();
        return true;
    }

    /// <summary>#SAVE: saves the session's profile now.</summary>
    public void SaveProfile()
    {
        if (_session?.Profile is not { } profile) return;
        if (!_library.Profiles.Contains(profile)) _library.Profiles.Add(profile);
        _library.Save(profile);
        StatusText = $"Settings of {profile.Name} saved.";
    }

    // ------------------------------------------------------------------ logging

    /// <summary>File › Log…: stops the log, or asks for a file and starts logging to it.</summary>
    [RelayCommand]
    private async Task ToggleLog()
    {
        if (IsLogging)
        {
            StopLog();
            return;
        }
        if (_session is not ClientMudSession)
        {
            StatusText = "Open a session before logging.";
            return;
        }
        var suggested = DefaultLogName();
        var path = await _windows.PickSaveFileAsync("Log session to", suggested,
            [new FileFilter("Text log", "*.txt"), new FileFilter("HTML log", "*.html"), new FileFilter("ANSI log", "*.ans")]);
        if (path is not null) StartLog(path, append: true);
    }

    private Task ToggleLogAsync() => ToggleLogCommand.ExecuteAsync(null);

    private string DefaultLogName()
    {
        var name = string.Join("_", (_session?.Profile.Name ?? "session").Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        return $"{(name.Length > 0 ? name : "session")}-{DateTime.Now:yyyy-MM-dd}.txt";
    }

    /// <summary>
    /// Starts logging the session (#LOG file [new], File › Log…). A relative path or null (a dated file) goes into the
    /// profile's log folder. The format follows the extension: <c>.htm(l)</c> HTML, <c>.ans</c>/<c>.ansi</c> ANSI, else
    /// plain text. Returns false (and reports why) if the file cannot be opened.
    /// </summary>
    public bool StartLog(string? path, bool append = true)
    {
        if (_session is not ClientMudSession client) return false;
        var folder = client.Scripting?.LogDirectory ?? Path.Combine(AppPaths.DataDirectory, "logs");
        path = string.IsNullOrWhiteSpace(path) ? Path.Combine(folder, DefaultLogName()) : path.Trim();
        if (!Path.IsPathRooted(path)) path = Path.Combine(folder, path);
        var format = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".htm" or ".html" => LogFormat.Html,
            ".ans" or ".ansi" => LogFormat.Ansi,
            _ => LogFormat.PlainText,
        };
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!append && File.Exists(path)) File.Delete(path);
            client.Client.StartLog(path, format);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            StatusText = $"Could not start the log: {ex.Message}";
            return false;
        }
        LogPath = path;
        IsLogging = true;
        StatusText = $"Logging to {path}";
        return true;
    }

    /// <summary>Stops logging (#LOG without arguments while logging, File › Log…).</summary>
    public void StopLog()
    {
        if (_session is ClientMudSession client) client.Client.StopLog();
        else if (_scriptedClient is { } c) c.StopLog();
        if (IsLogging && LogPath is not null) StatusText = $"Log closed: {LogPath}";
        IsLogging = false;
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
        _statusTimer.Stop();
        CloseSession();
        _session = null;
        if (_editor is { IsDirty: true }) _library.Save(_editor.Profile);
    }
}
