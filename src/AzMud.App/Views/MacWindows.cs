using System.Runtime.InteropServices;
using System.Text;
using AzMud.App.Services;
using Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>
/// AppKit calls on azMUD's windows that Avalonia 12 has no API for, through the Objective-C runtime (as
/// <see cref="AzMud.App.Spelling.MacSpellChecker"/>): the whole window's opacity (<c>NSWindow.alphaValue</c>, cMUD's
/// Transparency), raising a window without making it key (<c>orderFront:</c>, so the command line keeps the keyboard),
/// and the system print dialog (<c>NSPrintOperation</c>) for File › Print. Each returns false when it could not run (not
/// macOS, no native window yet, as in the headless tests).
/// </summary>
internal static class MacWindows
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";

    [DllImport(ObjC, EntryPoint = "objc_getClass")]
    private static extern IntPtr GetClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjC, EntryPoint = "sel_registerName")]
    private static extern IntPtr Selector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b, IntPtr c);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b, IntPtr c, IntPtr d);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendBytes(IntPtr receiver, IntPtr selector, byte[] bytes, nuint length);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendUtf8(IntPtr receiver, IntPtr selector, byte[] utf8);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void SendDouble(IntPtr receiver, IntPtr selector, double value);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void SendNInt(IntPtr receiver, IntPtr selector, nint value);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void SendBool(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool value);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern double SendReturnDouble(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern CGSize SendReturnSize(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendRect(IntPtr receiver, IntPtr selector, CGRect rect);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendColor(IntPtr receiver, IntPtr selector, double r, double g, double b, double a);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void SendPoint(IntPtr receiver, IntPtr selector, CGPoint point);

    // A CGRect result: in registers on arm64; through the _stret variant on x86_64 (a 32-byte struct).
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern CGRect SendReturnRect(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend_stret")]
    private static extern void SendReturnRectStret(out CGRect result, IntPtr receiver, IntPtr selector);

    private static CGRect Frame(IntPtr view)
    {
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64) return SendReturnRect(view, Selector("frame"));
        SendReturnRectStret(out var rect, view, Selector("frame"));
        return rect;
    }

    [DllImport(ObjC, EntryPoint = "objc_autoreleasePoolPush")]
    private static extern IntPtr PoolPush();

    [DllImport(ObjC, EntryPoint = "objc_autoreleasePoolPop")]
    private static extern void PoolPop(IntPtr pool);

    [StructLayout(LayoutKind.Sequential)]
    private struct CGSize
    {
        public double Width, Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CGPoint
    {
        public double X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CGRect
    {
        public double X, Y, Width, Height;
    }

    private static readonly Lazy<bool> Available = new(() => PlatformInfo.IsMacOS && NativeLibrary.TryLoad(AppKit, out _));

    /// <summary>The window's <c>NSWindow</c>, or zero (not macOS, not shown yet, the headless platform).</summary>
    private static IntPtr NSWindowOf(TopLevel topLevel)
    {
        if (!Available.Value || topLevel.TryGetPlatformHandle() is not { Handle: var handle } platform || handle == IntPtr.Zero) return IntPtr.Zero;
        return platform.HandleDescriptor switch
        {
            "NSWindow" => handle,
            "NSView" => Send(handle, Selector("window")),
            _ => IntPtr.Zero,
        };
    }

    /// <summary>Diagnostics (DevControl's @windows): the window's AppKit level and its place front to back.</summary>
    public static string Describe(Window window)
    {
        var ns = NSWindowOf(window);
        if (ns == IntPtr.Zero) return "no NSWindow";
        var level = (long)Send(ns, Selector("level"));
        var order = (long)Send(ns, Selector("orderedIndex"));
        var parent = Send(ns, Selector("parentWindow"));
        return $"level={level} order={order} childWindow={(parent != IntPtr.Zero)}";
    }

    /// <summary>Sets the whole window's opacity, its title bar too (<c>alphaValue</c>, 0–1).</summary>
    /// <summary>
    /// Moves the traffic lights (close, minimise, zoom) to <paramref name="left"/> points from the window's left edge and
    /// centres them in the top <paramref name="barHeight"/> points: the toolbar's middle, as apps with a tall unified
    /// toolbar have them, instead of AppKit's spot for a plain title bar. The buttons' container is made as tall as the
    /// bar (Electron's trafficLightPosition does the same). AppKit lays the buttons out again on resizes and full screen,
    /// so callers apply it again then; nothing is done in full screen, where the system shows its own.
    /// </summary>
    public static bool PlaceTrafficLights(Window window, double barHeight, double left)
    {
        if (!Available.Value || window.WindowState == WindowState.FullScreen) return false;
        var ns = NSWindowOf(window);
        if (ns == IntPtr.Zero) return false;
        var close = Send(ns, Selector("standardWindowButton:"), 0);
        var mini = Send(ns, Selector("standardWindowButton:"), 1);
        var zoom = Send(ns, Selector("standardWindowButton:"), 2);
        if (close == IntPtr.Zero || mini == IntPtr.Zero || zoom == IntPtr.Zero) return false;
        var container = Send(Send(close, Selector("superview")), Selector("superview")); // NSTitlebarContainerView
        var frameView = container == IntPtr.Zero ? IntPtr.Zero : Send(container, Selector("superview"));
        if (frameView == IntPtr.Zero) return false;
        var button = Frame(close);
        var spacing = Frame(mini).X - button.X;
        if (button.Height <= 0 || spacing <= 0) return false;
        // The container spans the bar: the buttons sit at its bottom edge, so it is as tall as the gap above them plus them.
        var top = Math.Max(0, Math.Round((barHeight - button.Height) / 2));
        var height = button.Height + top;
        var whole = Frame(frameView);
        var bar = Frame(container);
        SendRect(container, Selector("setFrame:"), new CGRect { X = bar.X, Y = whole.Height - height, Width = bar.Width, Height = height });
        var i = 0;
        foreach (var b in new[] { close, mini, zoom })
            SendPoint(b, Selector("setFrameOrigin:"), new CGPoint { X = left + spacing * i++, Y = 0 });
        return true;
    }

    public static bool SetAlpha(Window window, double alpha)
    {
        var ns = NSWindowOf(window);
        if (ns == IntPtr.Zero) return false;
        SendDouble(ns, Selector("setAlphaValue:"), Math.Clamp(alpha, 0.05, 1));
        return true;
    }

    /// <summary>Puts the window in front of the others at its level without making it key (the keyboard stays where it is).</summary>
    public static bool OrderFront(Window window)
    {
        var ns = NSWindowOf(window);
        if (ns == IntPtr.Zero) return false;
        Send(ns, Selector("orderFront:"), IntPtr.Zero);
        return true;
    }

    /// <summary>
    /// Opens the system print dialog for an HTML page (the HTML export of the output): AppKit lays the page out
    /// (<c>NSAttributedString initWithHTML:</c>) in a text view the width of the paper's printable area, and
    /// <c>NSPrintOperation</c> shows the dialog as a sheet on <paramref name="owner"/> (app-modal without one), paginating
    /// it. <paramref name="background"/> fills the pages (colour printing keeps the output's background); null leaves them
    /// white. False when it could not run.
    /// </summary>
    public static bool PrintHtml(Window? owner, string html, string title, (double R, double G, double B)? background)
    {
        if (!Available.Value) return false;
        var pool = PoolPush();
        try
        {
            var bytes = Encoding.UTF8.GetBytes(html);
            var data = SendBytes(GetClass("NSData"), Selector("dataWithBytes:length:"), bytes, (nuint)bytes.Length);
            if (data == IntPtr.Zero) return false;
            var text = Send(Send(GetClass("NSAttributedString"), Selector("alloc")), Selector("initWithHTML:documentAttributes:"), data, IntPtr.Zero);
            if (text == IntPtr.Zero) return false;
            Send(text, Selector("autorelease"));

            var info = Send(Send(GetClass("NSPrintInfo"), Selector("sharedPrintInfo")), Selector("copy"));
            Send(info, Selector("autorelease"));
            SendNInt(info, Selector("setHorizontalPagination:"), 1); // NSPrintingPaginationModeFit: the width fits the page
            SendNInt(info, Selector("setVerticalPagination:"), 0); // automatic: as many pages as it takes
            SendBool(info, Selector("setVerticallyCentered:"), false);
            var paper = SendReturnSize(info, Selector("paperSize"));
            var width = paper.Width - SendReturnDouble(info, Selector("leftMargin")) - SendReturnDouble(info, Selector("rightMargin"));
            if (width < 72) width = 468;

            var view = SendRect(Send(GetClass("NSTextView"), Selector("alloc")), Selector("initWithFrame:"), new CGRect { Width = width, Height = 100 });
            if (view == IntPtr.Zero) return false;
            Send(view, Selector("autorelease"));
            SendBool(view, Selector("setEditable:"), false);
            SendBool(view, Selector("setHorizontallyResizable:"), false);
            SendBool(view, Selector("setVerticallyResizable:"), true);
            Send(Send(view, Selector("textStorage")), Selector("setAttributedString:"), text);
            if (background is { } bg)
            {
                var colour = SendColor(GetClass("NSColor"), Selector("colorWithSRGBRed:green:blue:alpha:"), bg.R, bg.G, bg.B, 1);
                Send(view, Selector("setBackgroundColor:"), colour);
                SendBool(view, Selector("setDrawsBackground:"), true);
            }
            else SendBool(view, Selector("setDrawsBackground:"), false);
            Send(view, Selector("sizeToFit"));

            var operation = Send(GetClass("NSPrintOperation"), Selector("printOperationWithView:printInfo:"), view, info);
            if (operation == IntPtr.Zero) return false;
            Send(operation, Selector("setJobTitle:"), NSString(title));
            // The sheet returns at once: keep the operation (and through it the view) until the next print.
            if (_lastOperation != IntPtr.Zero) Send(_lastOperation, Selector("release"));
            _lastOperation = Send(operation, Selector("retain"));
            var window = owner is null ? IntPtr.Zero : NSWindowOf(owner);
            if (window != IntPtr.Zero)
                Send(operation, Selector("runOperationModalForWindow:delegate:didRunSelector:contextInfo:"), window, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            else
                Send(operation, Selector("runOperation"));
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException)
        {
            return false;
        }
        finally
        {
            PoolPop(pool);
        }
    }

    private static IntPtr _lastOperation;

    /// <summary>
    /// The Dock icon's badge (<c>[[NSApp dockTile] setBadgeLabel:]</c>): <paramref name="label"/>, or none for null or "".
    /// Only for the real app (the headless platform has no <c>NSApp</c>): <see cref="DockBadge"/> calls it.
    /// </summary>
    public static bool SetDockBadge(string? label)
    {
        if (!Available.Value) return false;
        var pool = PoolPush();
        try
        {
            var app = Send(GetClass("NSApplication"), Selector("sharedApplication"));
            if (app == IntPtr.Zero) return false;
            var tile = Send(app, Selector("dockTile"));
            if (tile == IntPtr.Zero) return false;
            Send(tile, Selector("setBadgeLabel:"), string.IsNullOrEmpty(label) ? IntPtr.Zero : NSString(label));
            Send(tile, Selector("display"));
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException)
        {
            return false;
        }
        finally
        {
            PoolPop(pool);
        }
    }

    /// <summary>
    /// The Dock icon while azMUD runs (<c>[NSApp setApplicationIconImage:]</c>): <paramref name="png"/>'s picture, or the
    /// bundle's icon again for null. Only for the real app: <see cref="Services.MacAppIconHost"/> calls it.
    /// </summary>
    public static bool SetApplicationIcon(byte[]? png)
    {
        if (!Available.Value) return false;
        var pool = PoolPush();
        try
        {
            var app = Send(GetClass("NSApplication"), Selector("sharedApplication"));
            if (app == IntPtr.Zero) return false;
            var image = IntPtr.Zero;
            if (png is { Length: > 0 })
            {
                var data = SendBytes(GetClass("NSData"), Selector("dataWithBytes:length:"), png, (nuint)png.Length);
                if (data != IntPtr.Zero) image = Send(Send(GetClass("NSImage"), Selector("alloc")), Selector("initWithData:"), data);
            }
            Send(app, Selector("setApplicationIconImage:"), image);
            if (image != IntPtr.Zero) Send(image, Selector("release"));
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException)
        {
            return false;
        }
        finally
        {
            PoolPop(pool);
        }
    }

    /// <summary>
    /// The installed app's custom icon, as Finder's Get Info sets one (<c>[NSWorkspace setIcon:forFile:options:]</c>, which
    /// writes an <c>Icon\r</c> file and a Finder flag into the bundle, not its signed contents): <paramref name="png"/>'s
    /// picture, or none (the bundle's own icon) for null. Only when azMUD runs from an .app bundle; with
    /// <paramref name="ifMissing"/>, a picture goes only on a bundle that has no custom icon (an update took it away).
    /// Fails quietly where the bundle cannot be written (an admin-owned /Applications, a read-only volume). True when the
    /// bundle's icon changed.
    /// </summary>
    public static bool SetBundleIcon(byte[]? png, bool ifMissing)
    {
        if (!Available.Value) return false;
        if (BundlePath() is not { } app) return false;
        var hasCustom = File.Exists(Path.Combine(app, "Icon\r"));
        if (png is null ? !hasCustom : ifMissing && hasCustom) return false; // nothing to remove, or already there
        var pool = PoolPush();
        try
        {
            var image = IntPtr.Zero;
            if (png is { Length: > 0 })
            {
                var data = SendBytes(GetClass("NSData"), Selector("dataWithBytes:length:"), png, (nuint)png.Length);
                if (data != IntPtr.Zero) image = Send(Send(GetClass("NSImage"), Selector("alloc")), Selector("initWithData:"), data);
                if (image == IntPtr.Zero) return false;
            }
            var workspace = Send(GetClass("NSWorkspace"), Selector("sharedWorkspace"));
            // A BOOL: only the low byte is defined.
            var ok = workspace != IntPtr.Zero && (Send(workspace, Selector("setIcon:forFile:options:"), image, NSString(app), IntPtr.Zero) & 0xFF) != 0;
            if (image != IntPtr.Zero) Send(image, Selector("release"));
            return ok;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException)
        {
            return false;
        }
        finally
        {
            PoolPop(pool);
        }
    }

    /// <summary>The .app azMUD runs from (…/azMUD.app/Contents/MacOS/, or …/MacOS/arm64/ in the universal app), or null.</summary>
    public static string? BundlePath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !dir.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) dir = dir.Parent;
        return dir?.FullName;
    }

    /// <summary>An autoreleased <c>NSString</c> for a .NET string.</summary>
    private static IntPtr NSString(string text) =>
        SendUtf8(GetClass("NSString"), Selector("stringWithUTF8String:"), Encoding.UTF8.GetBytes(text + "\0"));
}
