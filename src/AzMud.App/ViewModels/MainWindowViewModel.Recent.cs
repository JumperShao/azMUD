using AzMud.App.Services;
using AzMud.Core.Model;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// File › Open Recent and the Dock icon's menu (macOS), azMUD's stand-in for cMUD's desktop session icons ("drag it to
/// your Windows Desktop ... to launch the selected session directly"): the sessions connected most recently (cMUD's
/// Last Connected, <see cref="SessionPlayTime"/>), newest first. Choosing one opens it as the sessions list would.
/// </summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>How many sessions Open Recent lists.</summary>
    public const int RecentSessionCount = 10;

    /// <summary>A session connected (its Last Connected changed): Open Recent and the Dock menu are rebuilt.</summary>
    public event EventHandler? RecentSessionsChanged;

    internal void NotifyRecentSessionsChanged() => RecentSessionsChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>The saved sessions that have connected, the most recent first.</summary>
    public IReadOnlyList<Profile> RecentSessions() =>
        Library.Profiles
            .Select(p => (Profile: p, Last: SessionPlayTime.LastConnected(p)))
            .Where(p => p.Last is not null)
            .OrderByDescending(p => p.Last)
            .Take(RecentSessionCount)
            .Select(p => p.Profile)
            .ToList();

    /// <summary>Open Recent › a session: opens it (connected), asking first when it has "Prompt for password".</summary>
    [RelayCommand]
    private async Task OpenRecent(Profile? profile)
    {
        if (profile is null || !Library.Profiles.Contains(profile)) return;
        await OpenSessionAsync(new SessionChoice(profile));
    }

    // ------------------------------------------------------------------ Prompt for password

    /// <summary>Touch ID or the system password for protected sessions (macOS); null: the session's password is asked.</summary>
    public ISystemAuthenticator? SystemAuthenticator { get; set; }

    /// <summary>
    /// cMUD's "Prompt for password": true when <paramref name="profile"/> may be opened or edited (it is not protected, or
    /// the user authenticated: Touch ID or the system password, else the session's password in a popup).
    /// </summary>
    public async Task<bool> ConfirmSessionAccessAsync(Profile profile, SessionAccess access)
    {
        var password = Library.EnsurePassword(profile);
        if (!SessionProtection.IsProtected(profile, password)) return true;
        var allowed = await SessionProtection.UnlockAsync(profile, password, access, SystemAuthenticator,
            Dialogs is { } dialogs ? caption => dialogs.PromptAsync(caption, null, password: true) : null);
        if (!allowed) StatusText = $"{profile.Name} is protected: it was not {(access == SessionAccess.Open ? "opened" : "unlocked")}.";
        return allowed;
    }

    /// <summary>
    /// Opens what the sessions list (or Open Recent, the Dock menu) chose, asking first for each protected session in it
    /// (<paramref name="unlocked"/>: the one the sessions list already unlocked). A composite opens the members allowed.
    /// </summary>
    public async Task<IReadOnlyList<SessionViewModel>> OpenSessionAsync(SessionChoice choice, Profile? unlocked = null)
    {
        var members = IsComposite(choice.Profile)
            ? CompositeMembers(choice.Profile).Select(m => Library.Find(m.Name)).OfType<Profile>().ToList()
            : [choice.Profile];
        var denied = new HashSet<Profile>(ReferenceEqualityComparer.Instance);
        foreach (var member in members)
            if (!ReferenceEquals(member, unlocked) && !await ConfirmSessionAccessAsync(member, SessionAccess.Open)) denied.Add(member);
        if (_disposed || denied.Count == members.Count && members.Count > 0) return [];
        return OpenSession(choice, p => !denied.Contains(p));
    }
}
