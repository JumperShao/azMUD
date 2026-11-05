using System.Globalization;
using AzMud.App.Preferences;
using Avalonia;
using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>
/// The main window's position and size across launches (cMUD's <c>WindowLeft</c>, <c>WindowTop</c>,
/// <c>WindowWidth</c>, <c>WindowHeight</c>; azMUD's <c>RestoreWindow</c> switches it off): saved as the window closes and
/// applied before it opens. A position no screen shows any more (a disconnected monitor) is not used, so the window
/// never opens off screen.
/// </summary>
public static class WindowPlacement
{
    /// <summary>The saved bounds (pixels: left, top, width, height), or null when there are none.</summary>
    public static (int Left, int Top, int Width, int Height)? Saved(PreferenceService prefs)
    {
        var v = PreferenceCatalog.WindowBoundsIds.Select(id => prefs.GetInt(id, null)).ToArray();
        return v[2] < 200 || v[3] < 150 ? null : (v[0], v[1], v[2], v[3]);
    }

    /// <summary>Applies the saved bounds to <paramref name="window"/> (before it is shown) when <c>RestoreWindow</c> is on.</summary>
    public static bool Restore(Window window, PreferenceService prefs)
    {
        if (!prefs.GetBool("RestoreWindow", null) || Saved(prefs) is not { } b) return false;
        window.Width = Math.Max(window.MinWidth, b.Width);
        window.Height = Math.Max(window.MinHeight, b.Height);
        var position = new PixelPoint(b.Left, b.Top);
        if (IsOnScreen(window, position, b.Width))
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Position = position;
        }
        if (prefs.GetBool("WindowMaximized", null)) window.WindowState = WindowState.Maximized;
        return true;
    }

    /// <summary>Saves <paramref name="window"/>'s bounds (as it closes). A maximised window keeps its normal bounds.</summary>
    public static void Save(Window window, PreferenceService prefs)
    {
        var maximized = window.WindowState is WindowState.Maximized or WindowState.FullScreen;
        var edits = new List<PreferenceEdit> { new(prefs.Definition("WindowMaximized"), null, maximized ? "1" : "0") };
        if (window.WindowState == WindowState.Normal)
        {
            var values = new[] { window.Position.X, window.Position.Y, (int)Math.Round(window.Width), (int)Math.Round(window.Height) };
            for (var i = 0; i < 4; i++)
                edits.Add(new PreferenceEdit(prefs.Definition(PreferenceCatalog.WindowBoundsIds[i]), null, values[i].ToString(CultureInfo.InvariantCulture)));
        }
        prefs.Apply(edits);
    }

    private static bool IsOnScreen(Window window, PixelPoint position, int width)
    {
        var screens = window.Screens?.All;
        if (screens is not { Count: > 0 }) return true; // nothing to check against (headless)
        // The title bar must be on a screen: its middle, a little below the top edge.
        var probe = new PixelPoint(position.X + Math.Max(40, width / 2), position.Y + 10);
        return screens.Any(s => s.WorkingArea.Contains(probe));
    }
}
