using System.Runtime.CompilerServices;
using AzMud.App.Services;
using Avalonia;
using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>
/// cMUD's Transparency (each window's system menu; the main window's is <c>%pref(Alpha)</c>): how opaque a whole window
/// is, 0.2–1. On macOS it is the window's <c>alphaValue</c> (<see cref="MacWindows.SetAlpha"/>), title bar included, set
/// once the window has its native window and again whenever it changes. Elsewhere the window's content is drawn at that
/// opacity over a transparent window (not checked on Windows or Linux). The value is kept on the window
/// (<see cref="ValueProperty"/>), where the tests read it.
/// </summary>
public static class WindowOpacity
{
    /// <summary>The lowest opacity applied: a window never becomes invisible.</summary>
    public const double Minimum = 0.2;

    public static readonly AttachedProperty<double> ValueProperty =
        AvaloniaProperty.RegisterAttached<Window, double>("Value", typeof(WindowOpacity), 1.0);

    private static readonly ConditionalWeakTable<Window, object> Hooked = new();

    public static double Get(Window window) => window.GetValue(ValueProperty);

    /// <summary>Sets the window's opacity (clamped to <see cref="Minimum"/>–1) and applies it now or when the window opens.</summary>
    public static void Set(Window window, double opacity)
    {
        opacity = double.IsFinite(opacity) ? Math.Clamp(opacity, Minimum, 1) : 1;
        var changed = Math.Abs(Get(window) - opacity) > 0.001;
        window.SetValue(ValueProperty, opacity);
        if (Hooked.TryAdd(window, new object())) window.Opened += (_, _) => Apply(window);
        if (changed || opacity < 1) Apply(window);
    }

    /// <summary>The opacity of cMUD's <c>Alpha</c> (0–255, 255 opaque).</summary>
    public static double FromAlpha(int alpha) => Math.Clamp(alpha, 0, 255) / 255.0;

    private static void Apply(Window window)
    {
        var opacity = Get(window);
        if (PlatformInfo.IsMacOS)
        {
            MacWindows.SetAlpha(window, opacity); // no native window yet (or headless): Opened applies it
            return;
        }
        window.TransparencyLevelHint = opacity < 1 ? [WindowTransparencyLevel.Transparent] : [];
        window.Opacity = opacity;
    }
}
