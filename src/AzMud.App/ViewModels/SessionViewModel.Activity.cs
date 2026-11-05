using AzMud.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's tab icons: new text (green) in a tab you are not looking at, disconnected (red), reconnected (yellow) and
/// connecting (a bolt); and, with cMUD's "Update main icon with status" (<c>Activity</c>), the same on the app's icon
/// (<see cref="MainWindowViewModel.DockBadgeText"/>, <see cref="EffectiveIconState"/>).
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>A connection is being made (the tab shows a bolt until it connects or fails).</summary>
    [ObservableProperty] public partial bool IsConnecting { get; private set; }

    /// <summary>The MUD sent text that has not been seen: the tab was not shown, or azMUD was not in front.</summary>
    [ObservableProperty] public partial bool HasUnread { get; private set; }

    /// <summary>The session's connection is gone (not offline, not connecting): cMUD's red tab icon.</summary>
    public bool IsConnectionLost => _session is not null && !IsConnected && !IsConnecting && !IsOffline;

    /// <summary>The tab dot's hint: what it shows.</summary>
    public string ActivityText =>
        IsConnecting ? "Connecting…"
        : _session is null ? "No session"
        : IsOffline ? "Offline"
        : !IsConnected ? "Disconnected"
        : HasUnread ? "New text"
        : WasAutoReconnected ? "Reconnected on its own" : "Connected";

    /// <summary>
    /// The state the window icon shows: the script's <c>%iconstate</c> (2–4) first; else, with <c>Activity</c> on, cMUD's
    /// 2 (green) for new text, 3 (red) when the connection is gone, 4 (yellow) after an automatic reconnect; else 1.
    /// </summary>
    public int EffectiveIconState =>
        IconState is >= 2 and <= 4 ? IconState
        : !Shell.Prefs.GetBool("Activity", null) ? 1
        : IsConnectionLost ? 3
        : !IsConnected ? 1
        : HasUnread ? 2
        : WasAutoReconnected ? 4 : 1;

    /// <summary>A connection attempt starts (the bolt).</summary>
    private void BeginConnecting() => IsConnecting = true;

    /// <summary>The attempt ended: connected or not.</summary>
    private void EndConnecting() => IsConnecting = false;

    /// <summary>Lines reached the output: text from the MUD the user is not looking at makes the tab unread.</summary>
    private void NoteActivity(IReadOnlyList<StyledLine> batch)
    {
        if (HasUnread || IsShown && Shell.IsAppInFront()) return;
        foreach (var line in batch)
        {
            if (line.IsLocal) continue;
            HasUnread = true;
            return;
        }
    }

    /// <summary>The tab is seen (shown while azMUD is in front): its new text is read.</summary>
    internal void MarkSeen() => HasUnread = false;

    partial void OnIsShownChanged(bool value)
    {
        if (value && Shell.IsAppInFront()) MarkSeen();
    }

    partial void OnIsConnectingChanged(bool value) => RaiseActivity();

    partial void OnHasUnreadChanged(bool value) => RaiseActivity();

    partial void OnIsOfflineChanged(bool value) => RaiseActivity();

    partial void OnWasAutoReconnectedChanged(bool value) => RaiseActivity();

    /// <summary>The tab's dot and the app's icon follow a change of activity.</summary>
    private void RaiseActivity()
    {
        OnPropertyChanged(nameof(ActivityText));
        OnPropertyChanged(nameof(IsConnectionLost));
        Shell.OnActivityChanged();
    }
}
