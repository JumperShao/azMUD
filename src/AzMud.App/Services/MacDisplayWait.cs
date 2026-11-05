using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AzMud.App.Services;

/// <summary>
/// macOS: Avalonia's render timer is a CoreVideo display link, which cannot start while no display is awake (the lid
/// closed, display sleep, a launch at login before the screen wakes): Avalonia then throws "not able to start the
/// RenderTimer" (-6661, kCVReturnInvalidDisplay) and the app would crash at start-up. azMUD waits for a display instead,
/// and if the start still fails that way (a display that slept just after the check), waits again and starts once more
/// in a new process. Plain CoreGraphics calls: safe before Avalonia starts.
/// </summary>
internal static class MacDisplayWait
{
    /// <summary>Set in the new process, so a start that fails again is not retried for ever.</summary>
    internal const string RelaunchedVariable = "AZMUD_DISPLAY_RELAUNCHED";

    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    /// <summary>
    /// A display link can start: there is an online display that is not asleep. Online displays with their sleep state;
    /// none at all (a Mac with no screen attached yet) cannot start one either.
    /// </summary>
    internal static bool CanRender(IReadOnlyList<bool> displaysAsleep) => displaysAsleep.Any(asleep => !asleep);

    /// <summary>Avalonia's start-up failed because no display could drive its render timer.</summary>
    internal static bool IsNoDisplayFailure(Exception ex) =>
        ex is InvalidOperationException && ex.Message.Contains("RenderTimer", StringComparison.Ordinal);

    /// <summary>Blocks until a display is awake (checked every second). Returns at once on other systems.</summary>
    internal static void WaitForDisplay()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var logged = false;
        while (!CanRender(DisplaysAsleep()))
        {
            if (!logged) Console.Error.WriteLine("azMUD: no display is awake; waiting for one before starting.");
            logged = true;
            Thread.Sleep(1000);
        }
    }

    /// <summary>
    /// After a start-up that failed for want of a display: waits for one and starts azMUD again in a new process (once).
    /// False when this process is already the retry, or the new process could not start.
    /// </summary>
    internal static bool RelaunchWhenDisplayWakes(string[] args)
    {
        if (!OperatingSystem.IsMacOS() || Environment.GetEnvironmentVariable(RelaunchedVariable) is { Length: > 0 }) return false;
        WaitForDisplay();
        if (Environment.ProcessPath is not { } exe) return false;
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var a in args) start.ArgumentList.Add(a);
        start.Environment[RelaunchedVariable] = "1";
        try
        {
            return Process.Start(start) is not null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    internal static bool[] DisplaysAsleepForTests() => DisplaysAsleep();

    /// <summary>The online displays' sleep state; empty when CoreGraphics cannot list them.</summary>
    private static bool[] DisplaysAsleep()
    {
        var ids = new uint[32];
        if (CGGetOnlineDisplayList((uint)ids.Length, ids, out var count) != 0) return [];
        return ids.Take((int)Math.Min(count, (uint)ids.Length)).Select(id => CGDisplayIsAsleep(id) != 0).ToArray();
    }

    [DllImport(CoreGraphics)]
    private static extern int CGGetOnlineDisplayList(uint maxDisplays, [Out] uint[] displays, out uint displayCount);

    [DllImport(CoreGraphics)]
    private static extern int CGDisplayIsAsleep(uint display);
}
