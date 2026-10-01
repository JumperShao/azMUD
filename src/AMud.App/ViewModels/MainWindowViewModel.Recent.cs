using AMud.App.Services;
using AMud.Core.Model;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// File › Open Recent and the Dock icon's menu (macOS), aMUD's stand-in for cMUD's desktop session icons ("drag it to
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

    /// <summary>Open Recent › a session: opens it (connected).</summary>
    [RelayCommand]
    private void OpenRecent(Profile? profile)
    {
        if (profile is null || !Library.Profiles.Contains(profile)) return;
        OpenSession(new SessionChoice(profile));
    }
}
