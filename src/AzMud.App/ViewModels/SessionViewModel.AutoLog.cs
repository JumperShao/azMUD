using AzMud.App.Session;
using AzMud.Core.Text;

namespace AzMud.App.ViewModels;

/// <summary>A tab's side of AutoLog (<see cref="AutoLog"/>): the wizard after a detected login, and "set it up now".</summary>
public sealed partial class SessionViewModel
{
    private AutoLog? _autoLog;

    /// <summary>The AutoLog wizard while it is shown (tests).</summary>
    public AutoLogWizardViewModel? AutoLogWizard { get; private set; }

    private void AttachAutoLog(ClientMudSession client)
    {
        if (client.AutoLog is not { } autoLog) return;
        _autoLog = autoLog;
        autoLog.LoginDetected += OnLoginDetected;
        autoLog.LoginObserved += OnLoginObserved;
    }

    private void DetachAutoLog()
    {
        if (_autoLog is { } autoLog)
        {
            autoLog.LoginDetected -= OnLoginDetected;
            autoLog.LoginObserved -= OnLoginObserved;
        }
        _autoLog = null;
    }

    /// <summary>"Set it up now" (the link in the output, Options › Set Up Auto-Login): detect this login now.</summary>
    public void DetectLoginNow()
    {
        if (_autoLog is not { } autoLog)
        {
            StatusText = "Auto-login needs a session (File › Open Session…).";
            return;
        }
        if (!AutoLog.HasBlankCredentials(autoLog.Profile))
        {
            Info($"{autoLog.Profile.Name} already has a character and password, which its AutoLog class sends. Clear them in the sessions list to detect the login again.");
            return;
        }
        if (autoLog.Observed is not null) autoLog.DetectNow(); // shows the wizard
        else if (autoLog.DetectNow()) Info("azMUD is watching this login: type your name and password when the MUD asks for them.");
        else Info("azMUD will watch your next login and offer to log you in automatically.");
    }

    /// <summary>An information line that leaves the MUD's prompt in place (the user may be answering it).</summary>
    private void Info(string text) =>
        Output.AppendRange([new StyledLine(text, LocalStyle) { IsLocal = true }], clearPrompt: false);

    private async void OnLoginDetected(object? sender, AutoLogDetection detection) => await ShowAutoLogWizardAsync(detection);

    /// <summary>The first connection's login was seen: offer to set up auto-login now instead of at the next connection.</summary>
    private void OnLoginObserved(object? sender, AutoLogDetection detection)
    {
        var line = new StyledLine { IsLocal = true };
        line.Append($"azMUD saw you log in as {detection.Character}. It will offer to log you in automatically the next time you connect, or ", LocalStyle);
        line.Append("set it up now", LocalStyle with { Attributes = LocalStyle.Attributes | TextAttributes.Underline, Link = AutoLog.DetectNowLink });
        line.Append(".", LocalStyle);
        EnqueueAfterOutput(() => Output.AppendRange([line], clearPrompt: false));
    }

    /// <summary>Shows the AutoLog wizard for a detected login and applies the choice. Returns the choice.</summary>
    public async Task<AutoLogChoice> ShowAutoLogWizardAsync(AutoLogDetection detection)
    {
        if (AutoLogWizard is not null || _session?.Profile is not { } profile || Shell.Windows is not IAutoLogDialogs dialogs)
            return AutoLogChoice.NotNow;
        var wizard = new AutoLogWizardViewModel(detection, profile.Name, Shell.Library.Credentials?.IsAvailable == true);
        AutoLogWizard = wizard;
        AutoLogChoice choice;
        try { choice = await dialogs.ShowAutoLogWizardAsync(wizard); }
        finally { AutoLogWizard = null; }
        if (!ReferenceEquals(_session?.Profile, profile)) return AutoLogChoice.NotNow; // the tab moved on meanwhile
        switch (choice)
        {
            case AutoLogChoice.Create:
                var cls = AutoLog.CreateClass(profile, wizard.NamePattern, wizard.Character, wizard.PasswordPattern, wizard.Password);
                _session.NotifySettingsChanged(cls);
                Info($"Auto-login is set up for {profile.Character}: the AutoLog class logs you in from the next connection.");
                break;
            case AutoLogChoice.Never:
                AutoLog.SetNever(profile);
                Info("azMUD will not offer auto-login for this session again (the sessions list can turn it back on).");
                break;
        }
        if (choice != AutoLogChoice.NotNow && Shell.Library.Profiles.Contains(profile)) Shell.Library.Save(profile);
        return choice;
    }
}
