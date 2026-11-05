using AzMud.App.Services;
using AzMud.Core.Model;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's Last Connected and Total Time (<see cref="SessionPlayTime"/>): the tab records when its session connects and,
/// when the connection ends or the session closes, adds how long it lasted to the profile's total.
/// </summary>
public sealed partial class SessionViewModel
{
    private (Profile Profile, DateTimeOffset Since)? _playing;

    /// <summary>The connection opened or ended (<see cref="IsConnected"/> changed).</summary>
    private void TrackPlayTime(bool connected)
    {
        if (!connected)
        {
            StopPlayTime();
            return;
        }
        if (_session?.Profile is not { } profile) return;
        StopPlayTime();
        var now = Shell.Time.GetUtcNow();
        _playing = (profile, now);
        SessionPlayTime.SetLastConnected(profile, now);
        MarkPlayTimeDirty(profile);
        Shell.NotifyRecentSessionsChanged(); // File › Open Recent, the Dock menu
    }

    /// <summary>Adds the connection's time so far to its profile's total (once; the connection ended or the session closes).</summary>
    private void StopPlayTime()
    {
        if (_playing is not { } playing) return;
        _playing = null;
        SessionPlayTime.Add(playing.Profile, Shell.Time.GetUtcNow() - playing.Since);
        MarkPlayTimeDirty(playing.Profile);
    }

    private void MarkPlayTimeDirty(Profile profile)
    {
        if (Shell.Library.Profiles.Contains(profile)) Shell.Library.MarkDirty(profile);
    }
}
