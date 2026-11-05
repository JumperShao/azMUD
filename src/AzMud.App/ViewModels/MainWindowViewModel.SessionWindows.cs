using System.Collections.ObjectModel;
using AzMud.App.Docking;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// Sessions in windows of their own (cMUD's session windows float and dock): a tab torn off the main window's tab strip
/// (drag it out, double-click it, or Move to New Window) is shown in a session window with its own output, command line,
/// status bar and floating panels, and goes back with Merge into Main Window (or dragged onto the tab strip, or its
/// caption double-clicked). The main window shows <see cref="MainTabs"/> and one of them, <see cref="MainTab"/>; the menus act
/// on <see cref="Active"/>, the session whose window was activated last.
/// </summary>
/// <remarks>
/// The main window always has a tab: tearing off its last one leaves an empty (welcome) tab there, and merging a session
/// back removes a welcome tab that never had a session.
/// </remarks>
public sealed partial class MainWindowViewModel
{
    private SessionViewModel _mainTab = null!;

    /// <summary>The tabs of the main window (the sessions not in a window of their own), in <see cref="Sessions"/>' order.</summary>
    public ObservableCollection<SessionViewModel> MainTabs { get; } = [];

    /// <summary>The tab the main window shows (<see cref="Active"/> while the main window is the active one).</summary>
    public SessionViewModel MainTab => _mainTab;

    /// <summary>A session moved into a window of its own or back into the main window (<see cref="SessionViewModel.IsDetached"/>).</summary>
    public event EventHandler<SessionViewModel>? SessionPlacementChanged;

    /// <summary>The active session is in a window of its own (the Window menu offers Merge into Main Window).</summary>
    public bool IsActiveDetached => _active.IsDetached;

    /// <summary>The main window shows <paramref name="tab"/> (one of <see cref="MainTabs"/>).</summary>
    private void SetMainTab(SessionViewModel tab)
    {
        if (ReferenceEquals(tab, _mainTab) || tab.IsDetached) return;
        var old = _mainTab;
        _mainTab = tab;
        if (old is { IsDetached: false }) old.IsShown = false;
        tab.IsShown = true;
        OnPropertyChanged(nameof(MainTab));
    }

    /// <summary>Keeps <see cref="MainTabs"/> the sessions not in a window of their own, in order, moving as few as it can.</summary>
    private void SyncMainTabs()
    {
        var wanted = Sessions.Where(s => !s.IsDetached).ToList();
        for (var i = MainTabs.Count - 1; i >= 0; i--)
            if (!wanted.Contains(MainTabs[i])) MainTabs.RemoveAt(i);
        for (var i = 0; i < wanted.Count; i++)
        {
            if (i < MainTabs.Count && ReferenceEquals(MainTabs[i], wanted[i])) continue;
            var at = MainTabs.IndexOf(wanted[i]);
            if (at >= 0) MainTabs.Move(at, i);
            else MainTabs.Insert(i, wanted[i]);
        }
    }

    /// <summary>A tab can be torn off: it has a session and is in the main window.</summary>
    public bool CanMoveToNewWindow(SessionViewModel session) => session is { HasSession: true, IsDetached: false } && Sessions.Contains(session);

    /// <summary>
    /// Moves <paramref name="session"/> (the active one when null) into a window of its own, at <paramref name="bounds"/>
    /// when given (else where it was last, or beside the main window), and makes it the active session. The main window
    /// shows its neighbour, or an empty tab when it was the last one there. False when it cannot be torn off.
    /// </summary>
    public bool MoveToOwnWindow(SessionViewModel? session = null, WindowBounds? bounds = null, bool maximized = false)
    {
        session ??= _active;
        if (!CanMoveToNewWindow(session)) return false;
        if (bounds is not null) session.OwnWindowBounds = bounds;
        session.OwnWindowMaximized = maximized;
        var index = MainTabs.IndexOf(session);
        if (MainTabs.Count == 1)
        {
            // The main window keeps a tab: an empty one, as when its last tab closes.
            var fresh = NewTab();
            Sessions.Insert(Sessions.IndexOf(session) + 1, fresh);
        }
        session.IsDetached = true;
        SyncMainTabs();
        if (ReferenceEquals(_mainTab, session)) SetMainTab(MainTabs[Math.Clamp(index, 0, MainTabs.Count - 1)]);
        session.IsShown = true;
        SessionPlacementChanged?.Invoke(this, session);
        if (!ReferenceEquals(session, _active)) Activate(session);
        OnPropertyChanged(nameof(IsActiveDetached));
        return true;
    }

    /// <summary>
    /// Puts <paramref name="session"/> (the active one when null) back into the main window as a tab, shown and active;
    /// an empty welcome tab there goes. False when it is not in a window of its own.
    /// </summary>
    public bool MergeIntoMainWindow(SessionViewModel? session = null)
    {
        session ??= _active;
        if (!session.IsDetached || !Sessions.Contains(session)) return false;
        session.IsDetached = false;
        SyncMainTabs();
        SessionPlacementChanged?.Invoke(this, session);
        SetMainTab(session);
        if (!ReferenceEquals(session, _active)) Activate(session);
        foreach (var spare in MainTabs.Where(t => !ReferenceEquals(t, session) && !t.HasSession && !t.HasUnsavedEdits).ToList())
        {
            spare.SaveAndFreezeLayout();
            Sessions.Remove(spare);
            spare.Dispose();
        }
        OnPropertyChanged(nameof(IsActiveDetached));
        return true;
    }

    /// <summary>Layout › Command Line at Top: the active session's command line is docked above its output.</summary>
    public bool IsCommandLineAtTop => _active.IsCommandLineAtTop;

    [RelayCommand]
    private void ToggleCommandLinePosition() => _active.SetCommandLinePosition(!_active.IsCommandLineAtTop);

    [RelayCommand]
    private void MoveToNewWindow(SessionViewModel? session) => MoveToOwnWindow(session);

    [RelayCommand]
    private void MergeIntoMain(SessionViewModel? session) => MergeIntoMainWindow(session);
}
