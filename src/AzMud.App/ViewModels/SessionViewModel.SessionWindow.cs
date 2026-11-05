using AzMud.App.Docking;
using AzMud.App.Preferences;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The session's own window (a tab torn off the main window, see <c>MainWindowViewModel.SessionWindows.cs</c>) and where its
/// command line is docked (cMUD's command line is a toolbar: at the bottom of the window by default, or at the top).
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>The session is in a window of its own rather than a tab of the main window (set by the shell).</summary>
    [ObservableProperty] public partial bool IsDetached { get; internal set; }

    /// <summary>
    /// The session's view is the one its window shows: always in a window of its own; in the main window while it is the
    /// main window's tab (<see cref="MainWindowViewModel.MainTab"/>). Its floating panels are shown while it is.
    /// </summary>
    [ObservableProperty] public partial bool IsShown { get; internal set; }

    /// <summary>Where its own window is (screen pixels for the position, DIPs for the size), kept by the view as it moves.</summary>
    public WindowBounds? OwnWindowBounds { get; set; }

    /// <summary>Its own window is maximised (zoomed).</summary>
    public bool OwnWindowMaximized { get; set; }

    /// <summary>The tab's menu: Move to New Window (and the Window menu's).</summary>
    [RelayCommand]
    private void MoveToNewWindow() => Shell.MoveToOwnWindow(this);

    /// <summary>The session window's caption: Merge into Main Window.</summary>
    [RelayCommand]
    private void MergeIntoMainWindow() => Shell.MergeIntoMainWindow(this);

    /// <summary>Its own window, when the layout it opens with (<see cref="LayoutState.SessionWindow"/>) had one.</summary>
    private void RestoreOwnWindow(LayoutState? saved)
    {
        if (saved?.SessionWindow is not { } own || IsDetached) return;
        Shell.MoveToOwnWindow(this, own.Bounds, own.State == "maximized");
    }

    /// <summary>What the saved layout keeps of its own window (null while it is a tab of the main window).</summary>
    internal SessionWindowState? CaptureOwnWindow() => IsDetached
        ? new SessionWindowState { Bounds = OwnWindowBounds ?? new WindowBounds(), State = OwnWindowMaximized ? "maximized" : null }
        : null;

    // ------------------------------------------------------------------ the command line's place

    /// <summary>
    /// The command line is docked at the top of the session's window, above the output (azMUD's <c>CommandLinePosition</c>,
    /// per session with an All sessions default); else at the bottom, as cMUD's is by default.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CommandLineDock))]
    public partial bool IsCommandLineAtTop { get; private set; }

    /// <summary>The command line's edge of the output document.</summary>
    public Avalonia.Controls.Dock CommandLineDock => IsCommandLineAtTop ? Avalonia.Controls.Dock.Top : Avalonia.Controls.Dock.Bottom;

    /// <summary>Docks the command line at the top or the bottom, for this session (for all sessions without one open).</summary>
    public void SetCommandLinePosition(bool top)
    {
        var profile = _session?.Profile;
        Shell.Prefs.Set(CommandLinePositionId, profile, top ? "top" : "bottom");
        IsCommandLineAtTop = top; // the preference change applies it too
    }

    [RelayCommand]
    private void CommandLineToTop() => SetCommandLinePosition(true);

    [RelayCommand]
    private void CommandLineToBottom() => SetCommandLinePosition(false);

    [RelayCommand]
    private void ToggleCommandLinePosition() => SetCommandLinePosition(!IsCommandLineAtTop);

    /// <summary>The command line's toolbar: Enable Triggers (cMUD's trigger button beside the command line).</summary>
    [RelayCommand]
    private void ToggleTriggers() => TriggersEnabled = !TriggersEnabled;

    internal const string CommandLinePositionId = PreferenceCatalog.CommandLinePositionId;

    private void ApplyCommandLinePosition(PreferenceService p, AzMud.Core.Model.Profile? profile) =>
        IsCommandLineAtTop = p.Get(CommandLinePositionId, profile) == "top";
}
