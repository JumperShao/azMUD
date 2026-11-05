using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's session features: Open session offline, the session icons and notes of the sessions dialog, composite
/// sessions (File › Save Session As…), and reopening the tabs and the window's bounds at the next start.
/// </summary>
public class SessionsOfflineRestoreTests
{
    /// <summary>An <see cref="IMudSession"/> that counts how it was opened.</summary>
    private sealed class CountingSession(Profile profile) : IMudSession
    {
        public Profile Profile { get; } = profile;
        public bool IsConnected { get; private set; }
        public int Connects { get; private set; }
        public int Offline { get; private set; }
        public event EventHandler<StyledLine>? LineAdded;
        public event EventHandler<StyledLine?>? PromptUpdated;
        public event EventHandler? OutputCleared;
        public event EventHandler? Connected;
        public event EventHandler<string?>? Disconnected;
        public event EventHandler<bool>? EchoModeChanged;
        public event EventHandler<string>? StatusChanged;

        public void Connect(string host, int port)
        {
            Connects++;
            IsConnected = true;
            Connected?.Invoke(this, EventArgs.Empty);
        }

        public void OpenOffline() => Offline++;
        public void Disconnect() => IsConnected = false;
        public void SubmitInput(string text) { }
        public void RunScript(string code, ScriptLanguage language) { }
        public void SetWindowSize(int columns, int rows) { }
        public void NotifySettingsChanged(SettingItem? item = null) { }
        public void Dispose() { }

        public void Unused()
        {
            LineAdded?.Invoke(this, new StyledLine());
            PromptUpdated?.Invoke(this, null);
            OutputCleared?.Invoke(this, EventArgs.Empty);
            Disconnected?.Invoke(this, null);
            EchoModeChanged?.Invoke(this, false);
            StatusChanged?.Invoke(this, "");
        }
    }

    private static (MainWindowViewModel Vm, List<CountingSession> Sessions) Shell(MemoryPreferencesStore? prefs = null, MemoryProfileStore? store = null,
        FakeWindowService? windows = null)
    {
        var sessions = new List<CountingSession>();
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p =>
        {
            var s = new CountingSession(p);
            sessions.Add(s);
            return s;
        }), windows, prefs, store);
        return (vm, sessions);
    }

    [AvaloniaFact]
    public void Open_offline_loads_the_session_without_connecting_and_Reconnect_connects_it()
    {
        var (vm, sessions) = Shell();
        using var _ = vm;
        var profile = vm.Library.Add(new Profile { Name = "Aard", Host = "aardmud.org", Port = 4000 });
        var tabs = vm.OpenSession(new SessionChoice(profile, Offline: true));
        var tab = Assert.Single(tabs);
        Ui.Drain();
        Assert.Equal((0, 1), (sessions[0].Connects, sessions[0].Offline));
        Assert.True(tab.IsOffline);
        Assert.False(tab.IsConnected);
        Assert.Equal("Offline", tab.StatusText);
        Assert.Contains(TransportHarness.Lines(tab), l => l.Contains("is open offline", StringComparison.Ordinal));
        Assert.True(tab.ReconnectCommand.CanExecute(null)); // File › Reconnect connects it
        tab.ReconnectCommand.Execute(null);
        Ui.Drain();
        Assert.Equal(1, sessions[0].Connects);
        Assert.True(tab.IsConnected);
        Assert.False(tab.IsOffline);
    }

    [AvaloniaFact]
    public async Task Offline_client_sessions_run_onLoad_and_have_their_scripts()
    {
        await using var h = TransportHarness.Create();
        var profile = new Profile { Name = "Offline", Host = "offline.invalid", Port = 4000 };
        profile.Root.Add(new EventSetting { EventName = "onLoad", Script = "#VAR loaded yes" });
        profile.Root.Add(new Alias { Name = "hi", Script = "#VAR said hi" });
        var tab = h.ViewModel.ConnectTo(profile, connect: false);
        await Ui.WaitUntil(() => profile.FindVariable("loaded")?.Value == "yes", what: "onLoad");
        tab.Input.Submit("hi"); // the scripts work without a connection
        await Ui.WaitUntil(() => profile.FindVariable("said")?.Value == "hi", what: "the alias");
        Assert.False(tab.Client!.Client.IsConnected);
    }

    [AvaloniaFact]
    public async Task The_sessions_dialog_opens_offline_and_the_window_service_reports_it()
    {
        var library = new ProfileLibrary(new MemoryProfileStore());
        var profile = library.Add(new Profile { Name = "Aard", Host = "aardmud.org", Port = 4000 });
        var sessions = new SessionsViewModel(library, profile);
        SessionChoice? closedWith = null;
        sessions.CloseRequested += _ => closedWith = sessions.Choice;
        Assert.True(sessions.OpenOfflineCommand.CanExecute(null));
        await sessions.OpenOfflineCommand.ExecuteAsync(null);
        Assert.Equal(new SessionChoice(profile, true), closedWith);
        Assert.True(sessions.OpenOfflineRequested);
    }

    [AvaloniaFact]
    public void Icons_and_notes_are_drafts_saved_with_the_session()
    {
        using var dir = new TempDir();
        var png = dir.File("sword.png");
        using (var bitmap = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(32, 32), new Avalonia.Vector(96, 96)))
            bitmap.Save(png, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        var library = new ProfileLibrary(new MemoryProfileStore());
        var profile = library.Add(new Profile { Name = "Aard", Host = "aardmud.org", Port = 4000, SessionIcon = "cmudicon" });
        profile.Options["cmud.description"] = "Imported notes";
        var sessions = new SessionsViewModel(library, profile);
        var item = sessions.SelectedProfile!;
        Assert.False(item.HasIconImage); // cMUD's built-in image names have no picture here: the initial shows
        Assert.Equal("A", item.Initial);
        Assert.Equal("Imported notes", item.Notes); // an imported session's description
        item.SessionIcon = png;
        item.Notes = "Level 50 warrior.\nRemember to buy potions.";
        Assert.True(item.HasChanges);
        Assert.True(item.HasIconImage);
        sessions.SaveCommand.Execute(null);
        Assert.Equal(png, profile.SessionIcon);
        Assert.Equal("Level 50 warrior.\nRemember to buy potions.", profile.Options[SessionNotes.Key]);
        item.Notes = "changed";
        sessions.RevertCommand.Execute(null);
        Assert.Equal("Level 50 warrior.\nRemember to buy potions.", item.Notes);
    }

    [AvaloniaFact]
    public void The_sessions_window_shows_icons_notes_and_open_offline()
    {
        var library = new ProfileLibrary(new MemoryProfileStore());
        var profile = library.Add(new Profile { Name = "Aard", Host = "aardmud.org", Port = 4000 });
        SessionNotes.Set(profile, "My notes");
        using var errors = new BindingErrors();
        var window = new SessionsWindow { DataContext = new SessionsViewModel(library, profile) };
        window.Show();
        Ui.Drain();
        Assert.True(window.FindControl<Border>("NotesPanel")!.IsVisible);
        Assert.True(window.FindControl<Avalonia.Controls.Button>("OfflineButton")!.IsEnabled);
        Assert.Equal("My notes", window.FindControl<TextBox>("NotesBox")!.Text);
        window.Close();
        Assert.Empty(errors.Errors);
    }

    [AvaloniaFact]
    public void Save_session_as_makes_a_composite_that_opens_the_sessions_together()
    {
        var (vm, sessions) = Shell();
        using var _ = vm;
        var aard = vm.Library.Add(new Profile { Name = "Aard", Host = "aardmud.org", Port = 4000 });
        var achaea = vm.Library.Add(new Profile { Name = "Achaea", Host = "achaea.com", Port = 23 });
        vm.ConnectTo(aard);
        vm.ConnectTo(achaea, connect: false);
        Ui.Drain();
        var composite = vm.SaveComposite("Both")!;
        Assert.True(MainWindowViewModel.IsComposite(composite));
        Assert.Equal([("Aard", false), ("Achaea", true)], MainWindowViewModel.CompositeMembers(composite));
        Assert.Null(vm.SaveComposite("Aard")); // not over a real session

        // In the sessions list it can be connected like a session and says what it opens.
        var list = new SessionsViewModel(vm.Library, composite);
        Assert.True(list.SelectedProfile!.IsComposite);
        Assert.Equal("Opens Aard, Achaea (offline)", list.SelectedProfile.Address);
        Assert.True(list.ConnectCommand.CanExecute(null));

        // Opening it opens each member in its own tab (the offline one offline).
        foreach (var tab in vm.Sessions.ToList()) vm.CloseSessionCommand.Execute(tab);
        sessions.Clear();
        var opened = vm.OpenSession(new SessionChoice(composite));
        Assert.Equal(["Aard", "Achaea"], opened.Select(t => t.SessionName));
        Assert.Equal([(1, 0), (0, 1)], sessions.Select(s => (s.Connects, s.Offline)));
        Assert.Same(opened[0], vm.Active);
    }

    [AvaloniaFact]
    public async Task Save_session_as_asks_for_the_name()
    {
        var windows = new FakeWindowService();
        var (vm, _) = Shell(windows: windows);
        using var _vm = vm;
        vm.ConnectTo(vm.Library.Add(new Profile { Name = "One", Host = "one.invalid" }));
        vm.ConnectTo(vm.Library.Add(new Profile { Name = "Two", Host = "two.invalid" }));
        windows.DialogAnswers.Enqueue("Both of them");
        await vm.SaveSessionAsCommand.ExecuteAsync(null);
        Assert.Equal(("prompt", "One + Two"), (windows.Dialogs[0].Kind, windows.Dialogs[0].Details));
        Assert.True(MainWindowViewModel.IsComposite(vm.Library.Find("Both of them")!));
    }

    [AvaloniaFact]
    public async Task The_open_tabs_are_reopened_at_the_next_start_when_RestoreSessions_is_on()
    {
        var prefs = new MemoryPreferencesStore();
        var store = new MemoryProfileStore();
        var (vm, _) = Shell(prefs, store);
        var aard = vm.Library.Add(new Profile { Name = "Aard", Host = "aardmud.org", Port = 4000 });
        var achaea = vm.Library.Add(new Profile { Name = "Achaea", Host = "achaea.com", Port = 23 });
        vm.Prefs.Set("RestoreSessions", null, "1");
        vm.ConnectTo(aard);
        var second = vm.ConnectTo(achaea, connect: false);
        vm.Activate(second);
        Ui.Drain();
        vm.Dispose(); // quitting records the tabs
        Assert.Equal(["Aard", "Achaea\toffline"], prefs.Current.OpenSessions);
        Assert.Equal(1, prefs.Current.ActiveSession);

        // The next start: the same library (profiles are loaded from the store), the tabs open again.
        var library = new ProfileLibrary(store);
        foreach (var p in new[] { aard, achaea }) if (library.Find(p.Name) is null) library.Add(p);
        var sessions = new List<CountingSession>();
        var next = new MainWindowViewModel(library, new FakeSessionFactory(p =>
        {
            var s = new CountingSession(p);
            sessions.Add(s);
            return s;
        }), new FakeWindowService(), new UnavailableImportService(), prefs) { Layouts = new AzMud.App.Docking.MemoryLayoutStore() };
        using var _ = next;
        await next.StartupAsync([]);
        Assert.Equal(["Aard", "Achaea"], next.Sessions.Select(s => s.SessionName));
        Assert.Equal([(1, 0), (0, 1)], sessions.Select(s => (s.Connects, s.Offline)));
        Assert.Equal("Achaea", next.Active.SessionName);
    }

    [AvaloniaFact]
    public async Task Without_RestoreSessions_the_start_shows_the_sessions_list_as_before()
    {
        var prefs = new MemoryPreferencesStore { Current = new AppPreferences { ShowSessionsOnStartup = true, OpenSessions = ["Aard"] } };
        var windows = new FakeWindowService();
        var (vm, sessions) = Shell(prefs, windows: windows);
        using var _ = vm;
        vm.Library.Add(new Profile { Name = "Aard", Host = "aardmud.org", Port = 4000 });
        await vm.StartupAsync([]);
        Assert.Empty(sessions);
        Assert.Equal(1, windows.SessionsShown);
    }

    [AvaloniaFact]
    public void The_window_opens_where_it_was()
    {
        var (vm, _) = Shell();
        using var _vm = vm;
        var window = new Window { Width = 700, Height = 500 };
        window.Show();
        window.Position = new Avalonia.PixelPoint(120, 80);
        window.Width = 1000;
        window.Height = 700;
        WindowPlacement.Save(window, vm.Prefs);
        window.Close();
        Assert.Equal([120, 80, 1000, 700], AzMud.App.Preferences.PreferenceCatalog.WindowBoundsIds.Select(id => vm.Prefs.GetInt(id, null)));
        Assert.Equal("1000", vm.Prefs.Script(null, "WindowWidth", null)); // cMUD's %pref IDs read them back

        var next = new Window();
        Assert.True(WindowPlacement.Restore(next, vm.Prefs));
        Assert.Equal((1000, 700), (next.Width, next.Height));
        Assert.Equal(WindowStartupLocation.Manual, next.WindowStartupLocation);
        Assert.Equal(new Avalonia.PixelPoint(120, 80), next.Position);

        vm.Prefs.Set("RestoreWindow", null, "0");
        Assert.False(WindowPlacement.Restore(new Window(), vm.Prefs));
    }
}
