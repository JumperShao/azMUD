using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AzMud.App.Views;

/// <summary>
/// Whether azMUD is the active application: one of its windows is active. Stay on Top windows are topmost only while it
/// is, so a pinned floating window stays above azMUD's own windows but not above other applications'
/// (<see cref="ToolHostWindow"/>).
/// </summary>
/// <remarks>
/// Moving between azMUD's windows deactivates one before the next activates, so a deactivation counts only when no azMUD
/// window has become active shortly after it (<see cref="Grace"/>); an activation counts at once.
/// </remarks>
public static class AppActivation
{
    /// <summary>How long azMUD may have no active window before it counts as in the background.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMilliseconds(200);

    private static readonly HashSet<Window> ActiveWindows = [];
    private static IDisposable? _pending;
    private static bool _isActive = true;

    static AppActivation()
    {
        WindowBase.IsActiveProperty.Changed.AddClassHandler<Window>((window, _) =>
        {
            if (window.IsActive) ActiveWindows.Add(window);
            else ActiveWindows.Remove(window);
            Evaluate();
        });
        Window.WindowClosedEvent.AddClassHandler<Window>((window, _) =>
        {
            if (ActiveWindows.Remove(window)) Evaluate();
        });
    }

    /// <summary>
    /// azMUD is in front (one of its windows is active, or none has been activated yet: a window shown at start-up is on
    /// top before the OS reports it active).
    /// </summary>
    public static bool IsActive => _isActive;

    /// <summary>Raised on the UI thread when <see cref="IsActive"/> changes.</summary>
    public static event EventHandler? Changed;

    /// <summary>Starts following the windows' activation (the static constructor runs once).</summary>
    public static void Ensure() { }

    private static void Evaluate()
    {
        if (ActiveWindows.Count > 0)
        {
            _pending?.Dispose();
            _pending = null;
            Set(true);
            return;
        }
        if (!_isActive || _pending is not null) return;
        _pending = DispatcherTimer.RunOnce(() =>
        {
            _pending = null;
            if (ActiveWindows.Count == 0) Set(false);
        }, Grace);
    }

    /// <summary>Sets <see cref="IsActive"/> (tests; the windows' activation sets it otherwise).</summary>
    public static void Set(bool active)
    {
        if (_isActive == active) return;
        _isActive = active;
        Changed?.Invoke(null, EventArgs.Empty);
    }
}
