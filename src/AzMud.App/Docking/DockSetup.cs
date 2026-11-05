using Dock.Controls.DeferredContentControl;
using Dock.Settings;

namespace AzMud.App.Docking;

/// <summary>App-wide Dock settings (called once at startup, by <see cref="App"/>).</summary>
public static class DockSetup
{
    public static void Configure()
    {
        // Floating windows are real OS windows owned by the main window (they stay in front of it, close with it).
        DockSettings.UseManagedWindows = false;
        DockSettings.UseOwnerForFloatingWindows = true;
        DockSettings.EnableWindowMagnetism = true;
        // Tool views appear at once (no fade-in and no batching): a MUD client has a handful of panels, and the
        // screenshot tour and the tests read them right after a layout change.
        DeferredContentPresentationSettings.RevealDuration = TimeSpan.Zero;
        DeferredContentPresentationSettings.InitialDelay = TimeSpan.Zero;
        DeferredContentPresentationSettings.FollowUpDelay = TimeSpan.Zero;
        DeferredContentPresentationSettings.MaxPresentationsPerPass = 64;
    }
}
