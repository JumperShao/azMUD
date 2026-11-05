using System.Runtime.InteropServices;
using System.Text;

namespace AzMud.App.Services;

/// <summary>
/// Touch ID or the Mac's login password for "Prompt for password" (<see cref="SessionProtection"/>): LocalAuthentication's
/// <c>LAContext</c> with <c>LAPolicyDeviceOwnerAuthentication</c> (biometrics, or the password when there are none or they
/// fail), through the Objective-C runtime as <see cref="AzMud.App.Views.MacWindows"/> does. The reply comes in an
/// Objective-C block: a global block (no captured state) whose invoke function completes the one pending request.
/// </summary>
public sealed class MacLocalAuthentication : ISystemAuthenticator
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string Framework = "/System/Library/Frameworks/LocalAuthentication.framework/LocalAuthentication";
    private const nint DeviceOwnerAuthentication = 2; // LAPolicyDeviceOwnerAuthentication
    private const int BlockIsGlobal = 1 << 28;

    [DllImport(ObjC, EntryPoint = "objc_getClass")]
    private static extern IntPtr GetClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjC, EntryPoint = "sel_registerName")]
    private static extern IntPtr Selector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendUtf8(IntPtr receiver, IntPtr selector, byte[] utf8);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CanEvaluate(IntPtr receiver, IntPtr selector, nint policy, IntPtr error);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void Evaluate(IntPtr receiver, IntPtr selector, nint policy, IntPtr reason, IntPtr reply);

    [StructLayout(LayoutKind.Sequential)]
    private struct BlockDescriptor
    {
        public ulong Reserved, Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlockLiteral
    {
        public IntPtr Isa;
        public int Flags, Reserved;
        public IntPtr Invoke, Descriptor;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ReplyHandler(IntPtr block, byte success, IntPtr error);

    private static readonly ReplyHandler Handler = OnReply; // kept alive: AppKit calls it
    private static IntPtr _block;
    private static TaskCompletionSource<bool>? _pending;
    private static IntPtr _context;
    private static readonly object Gate = new();

    private MacLocalAuthentication() { }

    public string Name => "Touch ID or your Mac's password";

    /// <summary>The authenticator, or null when this is not macOS or LocalAuthentication cannot be loaded.</summary>
    public static MacLocalAuthentication? TryCreate()
    {
        if (!PlatformInfo.IsMacOS || !NativeLibrary.TryLoad(Framework, out _)) return null;
        try
        {
            if (GetClass("LAContext") == IntPtr.Zero) return null;
            if (_block == IntPtr.Zero)
            {
                var libSystem = NativeLibrary.Load("/usr/lib/libSystem.B.dylib");
                var descriptor = Marshal.AllocHGlobal(Marshal.SizeOf<BlockDescriptor>());
                Marshal.StructureToPtr(new BlockDescriptor { Size = (ulong)Marshal.SizeOf<BlockLiteral>() }, descriptor, false);
                var block = Marshal.AllocHGlobal(Marshal.SizeOf<BlockLiteral>());
                Marshal.StructureToPtr(new BlockLiteral
                {
                    Isa = NativeLibrary.GetExport(libSystem, "_NSConcreteGlobalBlock"),
                    Flags = BlockIsGlobal,
                    Invoke = Marshal.GetFunctionPointerForDelegate(Handler),
                    Descriptor = descriptor,
                }, block, false);
                _block = block;
            }
            return new MacLocalAuthentication();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException)
        {
            return null;
        }
    }

    public Task<bool?> AuthenticateAsync(string reason)
    {
        TaskCompletionSource<bool> pending;
        lock (Gate)
        {
            if (_pending is not null) return Task.FromResult<bool?>(false); // one request at a time
            var context = Send(Send(GetClass("LAContext"), Selector("alloc")), Selector("init"));
            if (context == IntPtr.Zero) return Task.FromResult<bool?>(null);
            if (!CanEvaluate(context, Selector("canEvaluatePolicy:error:"), DeviceOwnerAuthentication, IntPtr.Zero))
            {
                Send(context, Selector("release"));
                return Task.FromResult<bool?>(null); // no Touch ID and no password: ask for the session's own
            }
            _context = context;
            _pending = pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var text = SendUtf8(GetClass("NSString"), Selector("stringWithUTF8String:"), Encoding.UTF8.GetBytes(reason + "\0"));
            Evaluate(context, Selector("evaluatePolicy:localizedReason:reply:"), DeviceOwnerAuthentication, text, _block);
        }
        return Await(pending.Task);

        static async Task<bool?> Await(Task<bool> task) => await task;
    }

    /// <summary>The block's invoke function: LocalAuthentication's reply, on a queue of its own.</summary>
    private static void OnReply(IntPtr block, byte success, IntPtr error)
    {
        TaskCompletionSource<bool>? pending;
        lock (Gate)
        {
            pending = _pending;
            _pending = null;
            if (_context != IntPtr.Zero) Send(_context, Selector("release"));
            _context = IntPtr.Zero;
        }
        pending?.TrySetResult(success != 0);
    }
}
