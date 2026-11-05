using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's "Prompt for password": a session with a password and the switch on asks before it is opened or its properties
/// are shown: Touch ID or the system password where there is one, else the session's password in a popup.
/// </summary>
public class SessionProtectionTests
{
    /// <summary>A system check that answers as told and counts the times it was asked.</summary>
    private sealed class FakeAuthenticator(bool? answer) : ISystemAuthenticator
    {
        public List<string> Reasons { get; } = [];
        public string Name => "test";
        public Task<bool?> AuthenticateAsync(string reason)
        {
            Reasons.Add(reason);
            return Task.FromResult(answer);
        }
    }

    private static Profile Protected(string name = "Locked")
    {
        var profile = new Profile { Name = name, Host = name.ToLowerInvariant() + ".invalid", Port = 4000, Character = "bob", Password = "s3cret" };
        SessionProtection.SetEnabled(profile, true);
        return profile;
    }

    [Fact]
    public async Task Only_a_session_with_a_password_and_the_switch_on_asks()
    {
        var open = new Profile { Name = "Open", Password = "x" };
        var asked = 0;
        Task<string?> Ask(string caption)
        {
            asked++;
            return Task.FromResult<string?>("s3cret");
        }
        Assert.True(await SessionProtection.UnlockAsync(open, "x", SessionAccess.Open, null, Ask));
        var noPassword = new Profile { Name = "NoPw" };
        SessionProtection.SetEnabled(noPassword, true);
        Assert.True(await SessionProtection.UnlockAsync(noPassword, null, SessionAccess.Open, null, Ask)); // cMUD: "When a password is set"
        Assert.Equal(0, asked);

        var locked = Protected();
        Assert.True(await SessionProtection.UnlockAsync(locked, "s3cret", SessionAccess.Open, null, Ask));
        Assert.Equal(1, asked);
        Assert.False(await SessionProtection.UnlockAsync(locked, "s3cret", SessionAccess.Open, null, _ => Task.FromResult<string?>("wrong")));
        Assert.False(await SessionProtection.UnlockAsync(locked, "s3cret", SessionAccess.Open, null, _ => Task.FromResult<string?>(null)));

        // Touch ID or the system password, when the system can ask; its answer is final.
        var yes = new FakeAuthenticator(true);
        Assert.True(await SessionProtection.UnlockAsync(locked, "s3cret", SessionAccess.Edit, yes, _ => throw new InvalidOperationException()));
        Assert.Equal(["edit the session “Locked”"], yes.Reasons);
        Assert.False(await SessionProtection.UnlockAsync(locked, "s3cret", SessionAccess.Open, new FakeAuthenticator(false), Ask));
        Assert.Equal(1, asked);
        // A system that cannot ask (no Touch ID, no password): the session's password instead.
        Assert.True(await SessionProtection.UnlockAsync(locked, "s3cret", SessionAccess.Open, new FakeAuthenticator(null), Ask));
        Assert.Equal(2, asked);
    }

    [Fact]
    public void LocalAuthentication_loads_on_macOS()
    {
        var mac = MacLocalAuthentication.TryCreate();
        if (OperatingSystem.IsMacOS()) Assert.Equal("Touch ID or your Mac's password", Assert.IsType<MacLocalAuthentication>(mac).Name);
        else Assert.Null(mac);
    }

    [AvaloniaFact]
    public async Task The_sessions_list_hides_a_protected_sessions_details_and_asks_before_connecting()
    {
        var library = new ProfileLibrary(new MemoryProfileStore());
        var profile = library.Add(Protected());
        var sessions = new SessionsViewModel(library, profile);
        var answers = new Queue<bool>([false, true]);
        var asked = new List<SessionAccess>();
        sessions.Unlock = (_, access) =>
        {
            asked.Add(access);
            return Task.FromResult(answers.Dequeue());
        };
        Profile? connected = null;
        sessions.CloseRequested += p => connected = p;
        Assert.True(sessions.SelectedProfile!.IsLocked);
        Assert.True(sessions.ShowLocked);
        Assert.False(sessions.ShowDetails);

        await sessions.ConnectCommand.ExecuteAsync(null); // denied
        Assert.Null(connected);
        Assert.Equal([SessionAccess.Open], asked);
        await sessions.UnlockSelectedCommand.ExecuteAsync(null); // allowed: the details show
        Assert.Equal([SessionAccess.Open, SessionAccess.Edit], asked);
        Assert.True(sessions.ShowDetails);
        await sessions.ConnectCommand.ExecuteAsync(null); // unlocked while the list is open: no second question
        Assert.Same(profile, connected);
        Assert.Equal(2, asked.Count);
    }

    [AvaloniaFact]
    public void Prompt_for_password_is_a_draft_saved_with_the_session_and_needs_a_password()
    {
        var library = new ProfileLibrary(new MemoryProfileStore());
        var profile = library.Add(new Profile { Name = "Plain", Host = "plain.invalid", Port = 23 });
        var sessions = new SessionsViewModel(library, profile);
        var item = sessions.SelectedProfile!;
        Assert.False(item.CanPromptPassword);
        item.Password = "pw";
        Assert.True(item.CanPromptPassword);
        item.PromptPassword = true;
        Assert.False(SessionProtection.IsEnabled(profile)); // not until Save
        sessions.SaveCommand.Execute(null);
        Assert.True(SessionProtection.IsEnabled(profile));
        Assert.Equal("1", profile.Options[SessionProtection.Key]);
        item.PromptPassword = false;
        sessions.RevertCommand.Execute(null);
        Assert.True(item.PromptPassword);

        using var errors = new BindingErrors();
        var window = new SessionsWindow { DataContext = new SessionsViewModel(library, profile) };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(window.FindControl<StackPanel>("LockedPanel")!.IsVisible);
        Assert.True(window.FindControl<Avalonia.Controls.Button>("UnlockButton")!.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Open_Recent_and_SESSION_ask_for_a_protected_session_first()
    {
        var windows = new FakeWindowService();
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)), windows);
        try
        {
            var profile = vm.Library.Add(Protected());
            SessionPlayTime.SetLastConnected(profile, DateTimeOffset.UtcNow);
            // The session's password in the popup: wrong, then right.
            windows.DialogAnswers.Enqueue("nope");
            await vm.OpenRecentCommand.ExecuteAsync(profile);
            Assert.Null(vm.Active.Session);
            Assert.Contains("is protected", vm.StatusText);
            windows.DialogAnswers.Enqueue("s3cret");
            await vm.OpenRecentCommand.ExecuteAsync(profile);
            Assert.Same(profile, vm.Active.Session?.Profile);

            // #SESSION name, with Touch ID (here a fake that says yes).
            var other = vm.Library.Add(Protected("Other"));
            var system = new FakeAuthenticator(true);
            vm.SystemAuthenticator = system;
            Assert.True(vm.OpenSession("Other", null));
            await Ui.WaitUntil(() => vm.Sessions.Any(s => s.Session?.Profile == other), what: "the protected session");
            Assert.Equal(["open the session “Other”"], system.Reasons);
        }
        finally { vm.Dispose(); }
    }
}
