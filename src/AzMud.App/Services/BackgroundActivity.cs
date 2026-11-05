using System.Runtime.InteropServices;
using System.Text;

namespace AzMud.App.Services;

/// <summary>
/// Keeps azMUD running at full speed while a session is connected. macOS App Nap throttles an app whose windows are not
/// in front: its timers and dispatcher work are delayed by seconds, so triggers, alarms, <c>#WAIT</c>, prompt timeouts
/// and the mapper would lag while azMUD is in the background. While at least one session is connected this holds an
/// <c>NSProcessInfo</c> activity (user initiated, idle system sleep still allowed); it is released when the last one
/// disconnects. Other platforms have nothing to do (<see cref="IBackgroundActivityHost"/> is null there).
/// </summary>
/// <remarks>The bundle's Info.plist also sets <c>NSAppSleepDisabled</c>, which covers the packaged app before any
/// session connects. Call from the UI thread.</remarks>
public sealed class BackgroundActivity
{
    private readonly IBackgroundActivityHost? _host;
    private readonly HashSet<object> _connected = new(ReferenceEqualityComparer.Instance);
    private object? _token;

    public BackgroundActivity(IBackgroundActivityHost? host) => _host = host;

    /// <summary>The app's instance: the macOS activity on macOS, nothing elsewhere.</summary>
    public static BackgroundActivity Shared { get; set; } = new(OperatingSystem.IsMacOS() ? new MacProcessActivity() : null);

    /// <summary>True while the activity is held.</summary>
    public bool IsHeld => _token is not null;

    /// <summary>The reason given to the system (shown by <c>pmset -g assertions</c>).</summary>
    public const string Reason = "azMUD: a MUD session is connected";

    /// <summary>Reports whether <paramref name="owner"/> (a session) is connected.</summary>
    public void SetConnected(object owner, bool connected)
    {
        if (connected) _connected.Add(owner);
        else _connected.Remove(owner);
        if (_connected.Count > 0 && _token is null && _host is not null)
        {
            try { _token = _host.Begin(Reason); }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
            {
                System.Diagnostics.Trace.WriteLine($"azMUD: could not disable App Nap: {ex.Message}");
            }
        }
        else if (_connected.Count == 0 && _token is { } token)
        {
            _token = null;
            _host?.End(token);
        }
    }
}

/// <summary>The platform side of <see cref="BackgroundActivity"/> (a fake in tests).</summary>
public interface IBackgroundActivityHost
{
    /// <summary>Starts an activity; returns its token.</summary>
    object Begin(string reason);

    /// <summary>Ends the activity started with <paramref name="token"/>.</summary>
    void End(object token);
}

/// <summary>
/// <c>[[NSProcessInfo processInfo] beginActivityWithOptions:NSActivityUserInitiatedAllowingIdleSystemSleep reason:…]</c>
/// through the Objective-C runtime (plain <c>objc_msgSend</c> calls with blittable arguments, so it is trim- and
/// AOT-safe).
/// </summary>
internal sealed class MacProcessActivity : IBackgroundActivityHost
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    // NSActivityUserInitiated (0x00FFFFFF, which includes NSActivityIdleSystemSleepDisabled = 1 << 20) without the
    // system-sleep bit: App Nap and timer coalescing are off, but the Mac may still sleep when idle.
    private const ulong UserInitiatedAllowingIdleSystemSleep = 0x00FFFFFFUL & ~(1UL << 20);

    public object Begin(string reason)
    {
        var processInfo = Send(Class("NSProcessInfo"), Selector("processInfo"));
        var text = Utf8(reason);
        var nsReason = SendPtr(Class("NSString"), Selector("stringWithUTF8String:"), text);
        var token = SendULongPtr(processInfo, Selector("beginActivityWithOptions:reason:"), UserInitiatedAllowingIdleSystemSleep, nsReason);
        if (token == IntPtr.Zero) throw new MarshalDirectiveException("beginActivityWithOptions:reason: returned nil");
        Send(token, Selector("retain")); // the result is autoreleased; keep it until End
        return token;
    }

    public void End(object token)
    {
        if (token is not IntPtr activity || activity == IntPtr.Zero) return;
        var processInfo = Send(Class("NSProcessInfo"), Selector("processInfo"));
        SendPtrVoid(processInfo, Selector("endActivity:"), activity);
        Send(activity, Selector("release"));
    }

    private static byte[] Utf8(string text)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(text) + 1];
        Encoding.UTF8.GetBytes(text, bytes);
        return bytes;
    }

    private static IntPtr Class(string name) => objc_getClass(Utf8(name));

    private static IntPtr Selector(string name) => sel_registerName(Utf8(name));

    [DllImport(ObjC)]
    private static extern IntPtr objc_getClass(byte[] name);

    [DllImport(ObjC)]
    private static extern IntPtr sel_registerName(byte[] name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendPtr(IntPtr receiver, IntPtr selector, byte[] utf8);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendULongPtr(IntPtr receiver, IntPtr selector, ulong options, IntPtr reason);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void SendPtrVoid(IntPtr receiver, IntPtr selector, IntPtr argument);
}
