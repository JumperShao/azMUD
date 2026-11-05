using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Core.Model;
using AzMud.Import.Package;
using AzMud.ZScript.Patterns;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD-style AutoLog: the AutoLog class and its #CH/#PW triggers, the login detection on the second connection, the
/// wizard, the five-command limit, migration of the old option and imported packages. Real client sessions (both script
/// engines) against <see cref="LoginMud"/>.
/// </summary>
public class AutoLogTests
{
    private const string Password = "s3cr3t!pw";

    /// <summary>A library saved as JSON files (passwords in a memory credential store) and a main window view model.</summary>
    private sealed class Rig : IAsyncDisposable
    {
        public Rig(Action<Profile>? configure = null)
        {
            Library = new ProfileLibrary(new CredentialProfileStore(new NativeProfileStore(ProfilesDir), Credentials));
            Factory = new ClientSessionFactory { DataDirectory = Dir.Path, TransportFactory = Mud.CreateTransport };
            Vm = new MainWindowViewModel(Library, Factory, Windows, new UnavailableImportService(), new MemoryPreferencesStore());
            var profile = new Profile { Name = "Test Wolf", Host = "wolf.invalid", Port = 4000 };
            configure?.Invoke(profile);
            Profile = Library.Add(profile);
        }

        public TempDir Dir { get; } = new();
        public string ProfilesDir => Path.Combine(Dir.Path, "profiles");
        public LoginMud Mud { get; } = new("Zugg", Password);
        public MemoryCredentialStore Credentials { get; } = new();
        public FakeWindowService Windows { get; } = new();
        public ProfileLibrary Library { get; }
        public ClientSessionFactory Factory { get; }
        public MainWindowViewModel Vm { get; }
        public Profile Profile { get; }
        public SessionViewModel? Tab { get; private set; }

        public ClassFolder? AutoLogClass => AutoLog.FindClass(Profile);

        /// <summary>Connects (the first time) or reconnects the tab, and waits for the connection.</summary>
        public async Task<SessionViewModel> ConnectAsync()
        {
            var connections = Mud.Connections;
            if (Tab is null) Tab = Vm.ConnectTo(Profile);
            else
            {
                if (Tab.IsConnected)
                {
                    Tab.DisconnectCommand.Execute(null);
                    await Ui.WaitUntil(() => !Tab.IsConnected, what: "disconnected");
                }
                Tab.ReconnectCommand.Execute(null);
            }
            await Ui.WaitUntil(() => Mud.Connections == connections + 1 && Tab.Client?.Client.IsConnected == true, what: "connected");
            return Tab;
        }

        public async Task WaitForPrompt(string text, string? what = null)
        {
            try
            {
                await Ui.WaitUntil(() => Tab!.Output.Prompt?.Text.Contains(text, StringComparison.Ordinal) == true, what: what ?? $"prompt \"{text}\"");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new Xunit.Sdk.XunitException($"{ex.Message}\nThe MUD received: {string.Join(" | ", Mud.Received)}\nOutput:\n{string.Join("\n", OutputText())}");
            }
        }

        /// <summary>Types the name and password at the MUD's prompts, then Enter at the MOTD, as a user logging in.</summary>
        public async Task LogInByHandAsync(string name = "Zugg", string password = Password)
        {
            var tab = Tab!;
            await WaitForPrompt("What be thy name");
            tab.Input.Submit(name);
            await WaitForPrompt("Password:");
            await Ui.WaitUntil(() => tab.Input.IsPasswordMode, what: "password mode");
            tab.Input.Submit(password);
            await WaitForPrompt("Press Return");
            tab.Input.Submit("");
            await WaitForPrompt("<100hp");
        }

        /// <summary>The main output of the tab, the prompt included.</summary>
        public List<string> OutputText()
        {
            var lines = TransportHarness.Lines(Tab!);
            if (Tab!.Output.Prompt is { } prompt) lines.Add(prompt.Text);
            return lines;
        }

        public async ValueTask DisposeAsync()
        {
            Vm.Dispose();
            await Task.Delay(20);
            Ui.Drain();
            Dir.Dispose();
        }
    }

    // ------------------------------------------------------------------ the first-run wizard, end to end

    [AvaloniaFact]
    public async Task SecondLogin_IsDetected_TheWizardCreatesTheClass_AndTheThirdConnectionLogsInByItself()
    {
        await using var rig = new Rig();
        rig.Windows.AutoLogAnswers.Enqueue(AutoLogChoice.Create);

        // 1st connection: usually character creation, so nothing is offered (only the "set it up now" link).
        var tab = await rig.ConnectAsync();
        Assert.True(tab.StartLog(Path.Combine(rig.Dir.Path, "session.log")));
        tab.Debugger.IsEnabled = true;
        tab.Debugger.ShowSessionText = true;
        await rig.LogInByHandAsync();
        await Ui.WaitUntil(() => rig.OutputText().Any(l => l.Contains("set it up now")), what: "the detect-now offer");
        Assert.Empty(rig.Windows.AutoLogWizards);
        Assert.Null(rig.AutoLogClass);

        // 2nd connection: detected; the wizard shows what it saw.
        await rig.ConnectAsync();
        await rig.LogInByHandAsync();
        await Ui.WaitUntil(() => rig.Windows.AutoLogWizards.Count == 1, what: "the wizard");
        var wizard = rig.Windows.AutoLogWizards[0];
        Assert.Equal("What be thy name, adventurer?", wizard.NamePrompt);
        Assert.Equal("^What be thy name, adventurer~?", wizard.NamePattern);
        Assert.Equal("Zugg", wizard.Character);
        Assert.Equal("^Password:", wizard.PasswordPattern);
        Assert.Equal(Password, wizard.Password);
        Assert.False(wizard.RevealPassword);

        // Create: the character and password are filled in and the class has the two triggers.
        Ui.Drain();
        var cls = Assert.IsType<ClassFolder>(rig.AutoLogClass);
        Assert.Equal("AutoLog", cls.Name);
        var triggers = cls.Children.OfType<Trigger>().ToList();
        Assert.Equal(["^What be thy name, adventurer~?", "^Password:"], triggers.Select(t => t.Pattern));
        Assert.Equal(["#CH", "#PW"], triggers.Select(t => t.Script));
        Assert.All(triggers, t => Assert.True(t.Has(TriggerFlags.OnPrompt)));
        Assert.Equal("Zugg", rig.Profile.Character);
        Assert.Equal(Password, rig.Profile.Password);
        Assert.True(rig.Profile.SavePassword);
        Assert.Equal(Password, Assert.Single(rig.Credentials.Secrets).Value);
        Assert.Contains(rig.OutputText(), l => l.Contains("Auto-login is set up for Zugg"));

        // 3rd connection: the AutoLog triggers log in (#CH at the name prompt, #PW at the password prompt).
        await rig.ConnectAsync();
        await rig.WaitForPrompt("Press Return", "logged in by the AutoLog triggers");
        Assert.Equal(3, rig.Mud.Logins);
        Assert.True(cls.Enabled);
        Assert.Single(rig.Windows.AutoLogWizards); // not offered again

        // It switches itself off after five command lines.
        foreach (var command in new[] { "", "look", "score", "inventory" }) tab.Input.Submit(command);
        Ui.Drain();
        Assert.True(cls.Enabled);
        tab.Input.Submit("who");
        Ui.Drain();
        Assert.False(cls.Enabled);
        await Ui.WaitUntil(() => rig.Mud.Received.Contains("who"), what: "who sent");

        // The password never reaches the output, the history, the log, the debugger or the profile file.
        Assert.Equal(3, rig.Mud.Received.Count(l => l == Password)); // twice typed, once sent by #PW
        tab.StopLog();
        Ui.Drain();
        Assert.DoesNotContain(rig.OutputText(), l => l.Contains(Password));
        Assert.DoesNotContain(tab.Input.History.Items, h => h.Contains(Password));
        Assert.Contains("Welcome back", File.ReadAllText(Path.Combine(rig.Dir.Path, "session.log")));
        Assert.DoesNotContain(Password, File.ReadAllText(Path.Combine(rig.Dir.Path, "session.log")));
        Assert.DoesNotContain(tab.Debugger.Entries, e => e.Text.Contains(Password));
        rig.Library.Save(rig.Profile);
        var json = string.Concat(Directory.GetFiles(rig.ProfilesDir, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.Contains("#PW", json);
        Assert.Contains("Zugg", json);
        Assert.DoesNotContain(Password, json);
        var reopened = new CredentialProfileStore(new NativeProfileStore(rig.ProfilesDir), rig.Credentials);
        Assert.Equal(Password, reopened.EnsurePassword(reopened.LoadAll().Single(p => p.Name == "Test Wolf"))); // read on demand
    }

    [AvaloniaFact]
    public async Task NotNow_AsksAgain_Never_StopsAsking()
    {
        await using var rig = new Rig();
        rig.Windows.AutoLogAnswers.Enqueue(AutoLogChoice.NotNow);
        rig.Windows.AutoLogAnswers.Enqueue(AutoLogChoice.Never);
        for (var i = 1; i <= 4; i++)
        {
            await rig.ConnectAsync();
            await rig.LogInByHandAsync();
            Ui.Drain();
        }
        await Task.Delay(50);
        Ui.Drain();
        Assert.Equal(2, rig.Windows.AutoLogWizards.Count); // connections 2 (not now) and 3 (never); not 4
        Assert.True(AutoLog.IsNever(rig.Profile));
        Assert.Null(rig.AutoLogClass);
        Assert.Null(rig.Profile.Character);
        Assert.Null(rig.Profile.Password);

        // The sessions list turns detection back on for the next login.
        var list = new SessionsViewModel(rig.Library, rig.Profile);
        var item = list.SelectedProfile!;
        Assert.True(item.CanDetectLogin);
        item.DetectLoginCommand.Execute(null);
        Assert.True(AutoLog.IsNever(rig.Profile)); // saved with Save
        list.SaveCommand.Execute(null);
        Assert.False(AutoLog.IsNever(rig.Profile));
        Assert.Contains("watch your next login", item.AutoLogStatus);
    }

    [AvaloniaFact]
    public async Task DetectNow_OffersTheWizard_OnTheFirstConnection()
    {
        await using var rig = new Rig();
        rig.Windows.EditAutoLogWizard = w =>
        {
            w.RevealPassword = true;
            w.NamePattern = "^What be thy name";
        };
        rig.Windows.AutoLogAnswers.Enqueue(AutoLogChoice.Create);
        var tab = await rig.ConnectAsync();
        await rig.LogInByHandAsync();
        await Ui.WaitUntil(() => rig.OutputText().Any(l => l.Contains("set it up now")), what: "the offer");
        Assert.Empty(rig.Windows.AutoLogWizards);

        // The link in the output (the Settings menu does the same).
        tab.OpenLinkCommand.Execute(AutoLog.DetectNowLink);
        Ui.Drain();
        var wizard = Assert.Single(rig.Windows.AutoLogWizards);
        Assert.Equal("Zugg", wizard.Character);
        Assert.Equal(["^What be thy name", "^Password:"], rig.AutoLogClass!.Children.OfType<Trigger>().Select(t => t.Pattern));
        Assert.DoesNotContain(rig.Mud.Received, l => l.Contains("autolog"));

        // The edited pattern works on the next connection.
        await rig.ConnectAsync();
        await rig.WaitForPrompt("Press Return", "logged in automatically");
        Assert.Equal(2, rig.Mud.Logins);
    }

    [AvaloniaFact]
    public async Task DetectNow_BeforeLoggingIn_WatchesThisLogin()
    {
        await using var rig = new Rig();
        rig.Windows.AutoLogAnswers.Enqueue(AutoLogChoice.Create);
        var tab = await rig.ConnectAsync();
        rig.Vm.DetectLoginCommand.Execute(null); // Settings › Set Up Auto-Login…
        await rig.LogInByHandAsync();
        await Ui.WaitUntil(() => rig.Windows.AutoLogWizards.Count == 1, what: "the wizard on the first connection");
        Assert.Contains(rig.OutputText(), l => l.Contains("azMUD is watching this login"));
        Assert.Equal("Zugg", rig.Profile.Character);
        Assert.Same(tab, rig.Vm.Active);
    }

    [AvaloniaFact]
    public async Task WrongPassword_IsNotOffered_AndTheRetryIs()
    {
        await using var rig = new Rig(p => p.Options[AutoLog.DetectKey] = "1");
        rig.Windows.AutoLogAnswers.Enqueue(AutoLogChoice.NotNow);
        var tab = await rig.ConnectAsync();
        await rig.WaitForPrompt("What be thy name");
        tab.Input.Submit("Zugg");
        await rig.WaitForPrompt("Password:");
        await Ui.WaitUntil(() => tab.Input.IsPasswordMode, what: "password mode");
        tab.Input.Submit("wrong");
        await Ui.WaitUntil(() => !tab.IsConnected, what: "refused");
        Ui.Drain();
        Assert.Empty(rig.Windows.AutoLogWizards);

        // The flag is used up by the first connection; the second is the one detection waits for anyway.
        await rig.ConnectAsync();
        await rig.LogInByHandAsync();
        await Ui.WaitUntil(() => rig.Windows.AutoLogWizards.Count == 1, what: "the wizard");
        Assert.Equal(Password, rig.Windows.AutoLogWizards[0].Password);
    }

    // ------------------------------------------------------------------ the option, migration, imports

    [AvaloniaFact]
    public async Task OldAutoLoginOption_WithCredentials_GetsDefaultTriggers_AndLogsIn()
    {
        await using var rig = new Rig(p =>
        {
            p.Options[AutoLog.OptionKey] = "1";
            p.Character = "Zugg";
            p.Password = Password;
            p.SavePassword = true;
        });
        await rig.ConnectAsync();
        await rig.WaitForPrompt("Press Return", "logged in by the default triggers");
        Assert.Equal(1, rig.Mud.Logins);
        var cls = rig.AutoLogClass!;
        Assert.Equal(["#CH", "#PW"], cls.Children.OfType<Trigger>().Select(t => t.Script));
        Assert.All(cls.Children.OfType<Trigger>(), t => Assert.Equal(TriggerPatternType.Regex, t.PatternType));
        Assert.Empty(rig.Windows.AutoLogWizards);
    }

    [AvaloniaFact]
    public async Task LogInAutomaticallyOff_DisablesTheClass_AndDetection()
    {
        await using var rig = new Rig(p =>
        {
            p.Character = "Zugg";
            p.Password = Password;
            var cls = p.Root.Add(new ClassFolder { Name = "AutoLog" });
            cls.Add(new Trigger { Pattern = "^What be thy name", Flags = TriggerFlags.OnLine | TriggerFlags.OnPrompt, Script = "#CH" });
            cls.Add(new Trigger { Pattern = "^Password:", Flags = TriggerFlags.OnLine | TriggerFlags.OnPrompt, Script = "#PW" });
        });
        var list = new SessionsViewModel(rig.Library, rig.Profile);
        var item = list.SelectedProfile!;
        Assert.True(item.AutoLogin); // on unless turned off, as in cMUD
        Assert.Contains("^What be thy name → #CH", item.AutoLogStatus);
        item.AutoLogin = false;
        list.SaveCommand.Execute(null);
        Assert.Equal("0", rig.Profile.Options[AutoLog.OptionKey]);
        Assert.False(rig.AutoLogClass!.Enabled);

        var tab = await rig.ConnectAsync();
        await rig.WaitForPrompt("What be thy name");
        await Task.Delay(300);
        Ui.Drain();
        Assert.Empty(rig.Mud.Received); // nothing sent by itself
        Assert.False(rig.AutoLogClass.Enabled);
        Assert.False(tab.Client!.AutoLog!.IsDetecting);

        // Back on: the class is enabled at the next connect (not in the middle of this one).
        item.AutoLogin = true;
        list.SaveCommand.Execute(null);
        Assert.False(rig.AutoLogClass.Enabled);
        await rig.ConnectAsync();
        await rig.WaitForPrompt("Press Return", "logged in automatically");
        Assert.True(rig.AutoLogClass.Enabled);
    }

    [AvaloniaFact]
    public async Task ImportedCmudPackage_WithAnAutoLogClass_LogsIn()
    {
        await using var rig = new Rig();
        // A cMUD package with cMUD's own AutoLog class (literal prompts, prompt-only triggers, #T- in the script).
        var source = new Profile();
        var window = source.Root.Add(new ClassFolder { Name = "Test Wolf", ObjectType = ClassObjectType.Window });
        var autolog = window.Add(new ClassFolder { Name = "autolog" });
        autolog.Add(new Trigger { Pattern = "What be thy name, adventurer? ", Flags = TriggerFlags.OnPrompt, Script = "#CH" });
        autolog.Add(new Trigger { Pattern = "Password: ", Flags = TriggerFlags.OnPrompt, Script = "#PW;#T- autolog" });
        var pkg = Path.Combine(rig.Dir.Path, "wolf.pkg");
        CmudPackageWriter.Write(source, pkg);

        var summary = await new CmudImportService().ImportSettingsAsync(pkg, rig.Profile);
        Assert.StartsWith("Imported", summary);
        rig.Profile.Character = "Zugg"; // cMUD keeps these in its session list, not the package
        rig.Profile.Password = Password;
        await rig.ConnectAsync();
        await rig.WaitForPrompt("Press Return", "logged in by the imported class");
        Assert.Equal(1, rig.Mud.Logins);
        var cls = Assert.Single(rig.Profile.All<ClassFolder>(), c => string.Equals(c.Name, "autolog", StringComparison.OrdinalIgnoreCase));
        Assert.False(cls.Enabled); // its own #T- autolog
        Assert.Empty(rig.Windows.AutoLogWizards);
    }

    [AvaloniaFact]
    public void RealAardwolfPackage_HasAnAutoLogClassThatUsesTheCredentials()
    {
        string? path = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && path is null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "testData", "aardwolf", "aardwolf.pkg");
            if (File.Exists(candidate)) path = candidate;
        }
        Assert.SkipWhen(path is null, "testData/aardwolf/aardwolf.pkg is not present");
        var profile = CmudPackageReader.Read(path!).Profile;
        var cls = AutoLog.FindClass(profile);
        Assert.NotNull(cls);
        Assert.True(AutoLog.UsesCredentials(cls));
    }

    [AvaloniaFact]
    public async Task BlankCredentials_KeepACredentialClassOff_SoNothingEmptyIsSent()
    {
        await using var rig = new Rig(p =>
        {
            var cls = p.Root.Add(new ClassFolder { Name = "AutoLog" });
            cls.Add(new Trigger { Pattern = "^What be thy name", Flags = TriggerFlags.OnLine | TriggerFlags.OnPrompt, Script = "#CH" });
        });
        var tab = await rig.ConnectAsync();
        await rig.WaitForPrompt("What be thy name");
        await Task.Delay(300);
        Ui.Drain();
        Assert.Empty(rig.Mud.Received);
        Assert.False(rig.AutoLogClass!.Enabled);
        Assert.True(tab.Client!.AutoLog!.IsDetecting);
    }

    // ------------------------------------------------------------------ units

    [Theory]
    [InlineData("What be thy name, adventurer? ", "^What be thy name, adventurer~?")]
    [InlineData("Password: ", "^Password:")]
    [InlineData("Login (or 'new'):", "^Login ~(or 'new'~):")]
    [InlineData("  50% [done] {ok} $5 @you ~ ^ *|*", "^  50~% ~[done~] ~{ok~} ~$5 ~@you ~~ ~^ ~*~|~*")]
    public void ToPattern_EscapesAndAnchors(string prompt, string expected)
    {
        var pattern = AutoLog.ToPattern(prompt);
        Assert.Equal(expected, pattern);
        var regex = new PatternCompiler().Compile(pattern, regexMode: false, caseSensitive: false);
        Assert.Matches(regex, prompt);
        Assert.DoesNotMatch(regex, "x" + prompt);
    }

    [Theory]
    [InlineData("By what name do you wish to be known? ")]
    [InlineData("What be thy name, adventurer? ")]
    [InlineData("What is your name, traveller?")]
    [InlineData("Login: ")]
    [InlineData("Name: ")]
    [InlineData("Enter your character name:")]
    public void DefaultNamePattern_MatchesUsualPrompts(string prompt) =>
        Assert.Matches(new PatternCompiler().Compile(AutoLog.DefaultNamePattern, regexMode: true, caseSensitive: false), prompt);

    [Theory]
    [InlineData("Password: ", true)]
    [InlineData("Enter your password:", true)]
    [InlineData("Wrong password.", false)]
    [InlineData("Your name is now Bob.", false)]
    public void DefaultPasswordPattern_MatchesPasswordPrompts(string text, bool match) =>
        Assert.Equal(match, new PatternCompiler().Compile(AutoLog.DefaultPasswordPattern, regexMode: true, caseSensitive: false).IsMatch(text));

    [Fact]
    public void Detector_FollowsTheLogin_ThroughReconnectAndMotd()
    {
        var d = new AutoLogDetector();
        AutoLogDetection? seen = null;
        d.LoginDetected += r => seen = r;
        d.OnText("Welcome to the MUD!", false, false);
        d.OnText("By what name do you wish to be known? ", true, false);
        d.OnInput("Zugg", false);
        d.OnText("By what name do you wish to be known? Zugg", false, false); // the prompt committed with the echo
        d.OnText("Password: ", true, true);
        d.OnInput("pw1", true);
        d.OnText("Password: ", false, true); // committed without an echo
        d.OnText("Wrong password.", false, false);
        d.OnText("Password: ", true, true);
        d.OnInput("pw2", true);
        d.OnText("Reconnect to your old body? (y/n)", false, false);
        Assert.Null(seen);
        d.OnInput("y", false);
        d.OnText("Reconnecting.", false, false);
        d.OnText("You have mail.", false, false);
        Assert.Null(seen);
        d.OnText("<100hp 50mn>", true, false);
        Assert.NotNull(seen);
        Assert.Equal(("By what name do you wish to be known?", "Zugg", "Password:", "pw2"),
            (seen.NamePrompt, seen.Character, seen.PasswordPrompt, seen.Password));
        Assert.DoesNotContain("pw2", seen.ToString());
    }

    [Fact]
    public void Detector_NeedsAPasswordPrompt_AndAnAnsweredPrompt()
    {
        var d = new AutoLogDetector();
        var fired = 0;
        d.LoginDetected += _ => fired++;
        // No password prompt: an ordinary game.
        d.OnText("What is your quest?", false, false);
        d.OnInput("to seek the grail", false);
        for (var i = 0; i < 10; i++) d.OnText($"line {i}", false, false);
        d.OnText("<prompt>", true, false);
        Assert.Equal(0, fired);

        // A password without a name typed before it.
        d.Reset();
        d.OnText("Password:", true, true);
        d.OnInput("pw", true);
        for (var i = 0; i < 10; i++) d.OnText($"line {i}", false, false);
        Assert.Equal(0, fired);

        // Lines after the password confirm it too (no game prompt).
        d.Reset();
        d.OnText("Login:", false, false);
        d.OnInput("bob", false);
        d.OnText("Enter your password", false, false);
        d.OnInput("pw", false);
        for (var i = 0; i < AutoLogDetector.LinesAfterPassword; i++) d.OnText($"motd {i}", false, false);
        Assert.Equal(1, fired);
        Assert.Equal(("Login:", "bob", "Enter your password"), (d.Result!.NamePrompt, d.Result.Character, d.Result.PasswordPrompt));
    }
}
