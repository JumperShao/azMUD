namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's "Update main icon with status" (<c>Activity</c>): the app's icon follows the sessions' activity. On macOS the
/// Dock icon's badge counts the sessions with new text not seen yet (<see cref="DockBadgeText"/>); elsewhere the window
/// icon shows the active tab's state (<see cref="SessionViewModel.EffectiveIconState"/>).
/// </summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>azMUD is the active application (set by the main window; tests set it).</summary>
    public Func<bool> IsAppInFront { get; set; } = () => true;

    /// <summary>Raised when a tab's activity changed (new text, connecting, connected or not).</summary>
    public event EventHandler? ActivityChanged;

    /// <summary>The sessions with new text not seen yet.</summary>
    public int UnreadSessions => Sessions.Count(s => s.HasUnread);

    /// <summary>The Dock icon's badge: the number of sessions with new text ("" for none, or with <c>Activity</c> off).</summary>
    public string DockBadgeText => Prefs.GetBool("Activity", null) && UnreadSessions is > 0 and var n ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";

    internal void OnActivityChanged()
    {
        ActivityChanged?.Invoke(this, EventArgs.Empty);
        IconStateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>azMUD came to the front: the tabs shown now are seen.</summary>
    public void OnAppActivated()
    {
        if (!IsAppInFront()) return;
        foreach (var session in Sessions.ToList())
            if (session.IsShown) session.MarkSeen();
    }
}
