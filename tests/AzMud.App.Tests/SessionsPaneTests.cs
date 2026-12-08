using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Logging;
using Avalonia.LogicalTree;

namespace AzMud.App.Tests;

/// <summary>
/// The sessions list opens when no session is open (at startup and when the last session tab is closed) and closes when
/// a session is launched from it; a session the MUD disconnected keeps its tab and does not bring it back.
/// </summary>
public class SessionsPaneTests
{
    private static (MainWindowViewModel Vm, FakeWindowService Windows, List<FakeMudSession> Sessions) Create(bool showSessions = true)
    {
        var sessions = new List<FakeMudSession>();
        var windows = new FakeWindowService();
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p =>
        {
            var s = new FakeMudSession(p) { IsConnected = true };
            sessions.Add(s);
            return s;
        }), windows, new MemoryPreferencesStore { Current = new AppPreferences { ShowSessionsOnStartup = showSessions } });
        return (vm, windows, sessions);
    }

    private static Profile NewProfile(string name) => new() { Name = name, Host = name.ToLowerInvariant() + ".invalid", Port = 4000 };

    [AvaloniaFact]
    public async Task Startup_WithNoSession_ShowsTheList_AndConnectingFromItOpensTheSession()
    {
        var (vm, windows, sessions) = Create();
        var profile = NewProfile("One");
        windows.SessionsAnswers.Enqueue(profile);
        await vm.StartupAsync([]);
        Assert.Equal(1, windows.SessionsShown);
        Assert.False(vm.IsSessionsListOpen); // closed by connecting
        Assert.Same(profile, vm.Active.Session!.Profile);
        Assert.Single(sessions);
        vm.Dispose();
    }

    [AvaloniaFact]
    public async Task Startup_WithASession_OrThePreferenceOff_DoesNotShowTheList()
    {
        var (vm, windows, _) = Create();
        vm.Library.Add(NewProfile("Startup"));
        await vm.StartupAsync(["--connect", "Startup"]);
        Assert.Equal(0, windows.SessionsShown);
        Assert.True(vm.Active.HasSession);
        vm.Dispose();

        var (off, offWindows, _) = Create(showSessions: false);
        await off.StartupAsync([]);
        Assert.Equal(0, offWindows.SessionsShown);
        off.Dispose();
    }

    [AvaloniaFact]
    public void ClosingTheLastSession_OpensTheList()
    {
        var (vm, windows, _) = Create();
        var tab = vm.ConnectTo(NewProfile("One"));
        vm.CloseSessionCommand.Execute(tab);
        Assert.Equal(1, windows.SessionsShown);
        Assert.Single(vm.Sessions);
        Assert.False(vm.Active.HasSession);

        // ⌘W on the only session, and the tab's ×, the same.
        vm.ConnectTo(NewProfile("Two"));
        vm.CloseSessionCommand.Execute(null);
        Assert.Equal(2, windows.SessionsShown);
        vm.ConnectTo(NewProfile("Three")).CloseTabCommand.Execute(null);
        Assert.Equal(3, windows.SessionsShown);
        vm.Dispose();
    }

    [AvaloniaFact]
    public void ClosingASession_WhileOthersRemain_DoesNotOpenTheList()
    {
        var (vm, windows, _) = Create();
        var one = vm.ConnectTo(NewProfile("One"));
        var two = vm.ConnectTo(NewProfile("Two"));
        var three = vm.ConnectTo(NewProfile("Three"));
        vm.CloseSessionCommand.Execute(two);
        vm.CloseSessionCommand.Execute(one);
        Assert.Equal(0, windows.SessionsShown);
        vm.CloseSessionCommand.Execute(three);
        Assert.Equal(1, windows.SessionsShown);
        vm.Dispose();
    }

    [AvaloniaFact]
    public void RemoteDisconnect_KeepsTheTab_AndDoesNotOpenTheList()
    {
        var (vm, windows, sessions) = Create();
        var one = vm.ConnectTo(NewProfile("One"));
        var two = vm.ConnectTo(NewProfile("Two"));
        sessions[0].IsConnected = false;
        sessions[0].RaiseDisconnected("connection closed by the MUD");
        Ui.Drain();
        Assert.False(one.IsConnected);
        Assert.Contains(TransportHarness.Lines(one), l => l.Contains("Disconnected"));
        Assert.Equal(0, windows.SessionsShown);
        Assert.Equal([one, two], vm.Sessions);

        // Closing the other tab leaves the disconnected one open (it can still be read and reconnected).
        vm.CloseSessionCommand.Execute(two);
        Assert.Equal(0, windows.SessionsShown);
        Assert.True(one.ReconnectCommand.CanExecute(null));

        // Closing that one too: now nothing is open.
        vm.CloseSessionCommand.Execute(one);
        Assert.Equal(1, windows.SessionsShown);
        vm.Dispose();
    }

    [AvaloniaFact]
    public void ThePreferenceOff_KeepsTheListClosed_WhenTheLastSessionCloses()
    {
        var (vm, windows, _) = Create(showSessions: false);
        vm.CloseSessionCommand.Execute(vm.ConnectTo(NewProfile("One")));
        Assert.Equal(0, windows.SessionsShown);
        vm.Dispose();
    }

    [AvaloniaFact]
    public async Task TheRealDialog_ClosesOnConnect_AndReopensWhenTheSessionTabIsClosed()
    {
        var sink = new BindingErrorSink();
        var previous = Logger.Sink;
        Logger.Sink = sink;
        try
        {
            var library = new ProfileLibrary(new MemoryProfileStore());
            var profile = library.Add(NewProfile("Aardwolf"));
            var window = new MainWindow { Width = 900, Height = 600 };
            var service = new WindowService(window, library);
            var vm = new MainWindowViewModel(library, new FakeSessionFactory(p => new FakeMudSession(p) { IsConnected = true }), service,
                new UnavailableImportService(), new MemoryPreferencesStore { Current = new AppPreferences { ShowSessionsOnStartup = true } });
            window.DataContext = vm;
            window.Show();
            Ui.Drain();

            var startup = vm.StartupAsync([]);
            Ui.Drain();
            var dialog = Assert.IsType<SessionsWindow>(Assert.Single(window.OwnedWindows));
            Assert.True(vm.IsSessionsListOpen);
            var list = (SessionsViewModel)dialog.DataContext!;
            list.SelectedProfile = list.Profiles.Single(p => ReferenceEquals(p.Profile, profile));
            await vm.ConnectCommand.ExecuteAsync(null); // a second request while it is open does nothing
            Assert.Single(window.OwnedWindows);
            list.ConnectCommand.Execute(null);
            await startup;
            Ui.Drain();
            Assert.Empty(window.OwnedWindows);
            Assert.False(dialog.IsVisible);
            Assert.Same(profile, vm.Active.Session!.Profile);

            // Closing the session tab brings the list back.
            vm.Active.CloseTabCommand.Execute(null);
            Ui.Drain();
            dialog = Assert.IsType<SessionsWindow>(Assert.Single(window.OwnedWindows));
            ((SessionsViewModel)dialog.DataContext!).CloseCommand.Execute(null);
            Ui.Drain();
            Assert.Empty(window.OwnedWindows);
            Assert.False(vm.IsSessionsListOpen);
            vm.Dispose();
            window.Close();
        }
        finally
        {
            Logger.Sink = previous;
        }
        Assert.True(sink.Errors.Count == 0, string.Join("\n", sink.Errors.Distinct()));
    }

    [AvaloniaFact]
    public async Task TheRealAutoLogWizard_ShowsTheFields_AndReturnsTheChoice()
    {
        var sink = new BindingErrorSink();
        var previous = Logger.Sink;
        Logger.Sink = sink;
        try
        {
            var window = new Window { Width = 600, Height = 400 };
            window.Show();
            var service = new WindowService(window, new ProfileLibrary(new MemoryProfileStore()));
            var wizard = new AutoLogWizardViewModel(new AutoLogDetection("What be thy name, adventurer?", "Zugg", "Password:", "pw!"), "Aardwolf");
            var shown = service.ShowAutoLogWizardAsync(wizard);
            Ui.Drain();
            var dialog = Assert.IsType<AutoLogWindow>(Assert.Single(window.OwnedWindows));
            var boxes = dialog.GetLogicalDescendants().OfType<TextBox>().ToList();
            Assert.Contains(boxes, b => b.Text == "^What be thy name, adventurer~?");
            var password = boxes.Single(b => b.Name == "PasswordBox");
            Assert.Equal("pw!", password.Text);
            Assert.Equal('•', password.PasswordChar);
            Assert.False(password.RevealPassword);
            wizard.RevealPassword = true;
            Ui.Drain();
            Assert.True(password.RevealPassword);
            boxes.Single(b => b.Name == "CharacterBox").Text = "";
            Ui.Drain();
            Assert.False(wizard.CreateCommand.CanExecute(null)); // a name is needed
            boxes.Single(b => b.Name == "CharacterBox").Text = "Zuggy";
            Ui.Drain();
            Assert.Equal("Zuggy", wizard.Character);
            wizard.CreateCommand.Execute(null);
            Assert.Equal(AutoLogChoice.Create, await shown);
            Ui.Drain();
            Assert.Empty(window.OwnedWindows);

            // Closing the window is "Not now".
            var again = service.ShowAutoLogWizardAsync(new AutoLogWizardViewModel(new AutoLogDetection("Name:", "a", "Password:", "b"), "X"));
            Ui.Drain();
            Assert.Single(window.OwnedWindows).Close();
            Assert.Equal(AutoLogChoice.NotNow, await again);
            window.Close();
        }
        finally
        {
            Logger.Sink = previous;
        }
        Assert.True(sink.Errors.Count == 0, string.Join("\n", sink.Errors.Distinct()));
    }

    [AvaloniaFact]
    public void SessionsDialog_Renders_TheAutoLogSection()
    {
        var sink = new BindingErrorSink();
        var previous = Logger.Sink;
        Logger.Sink = sink;
        try
        {
            var library = new ProfileLibrary(new MemoryProfileStore());
            library.Add(NewProfile("Blank"));
            var vm = new SessionsViewModel(library, library.Profiles[^1]);
            var window = new SessionsWindow { DataContext = vm };
            window.Show();
            Ui.Drain();
            var button = window.GetLogicalDescendants().OfType<Avalonia.Controls.Button>().Single(b => Equals(b.Content, "Detect My Next Login"));
            Assert.True(button.IsVisible);
            Assert.Contains("second login", vm.SelectedProfile!.AutoLogStatus);
            vm.SelectedProfile.DetectLoginCommand.Execute(null);
            Ui.Drain();
            Assert.False(button.IsVisible);
            vm.SelectedProfile.Character = "Zugg";
            Assert.Contains("usual name and password prompts", vm.SelectedProfile.AutoLogStatus);
            window.Close();
        }
        finally
        {
            Logger.Sink = previous;
        }
        Assert.True(sink.Errors.Count == 0, string.Join("\n", sink.Errors.Distinct()));
    }

    private sealed class BindingErrorSink : ILogSink
    {
        public List<string> Errors { get; } = [];

        public bool IsEnabled(LogEventLevel level, string area) =>
            level >= LogEventLevel.Warning && area is LogArea.Binding or LogArea.Property;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
            Log(level, area, source, messageTemplate, []);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            if (IsEnabled(level, area))
                lock (Errors) Errors.Add($"[{area}] {messageTemplate} ({string.Join(", ", propertyValues)}) on {source}");
        }
    }
}
