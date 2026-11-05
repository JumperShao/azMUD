using AzMud.Client.Threading;
using Avalonia.Threading;

namespace AzMud.App.Session;

/// <summary>
/// Makes the Avalonia UI thread the session's script thread, as in cMUD: scripts, triggers, the mapper and the UI
/// share one thread, so the (single-threaded) map model can be rendered and edited without locking. Network I/O stays
/// on background tasks; <see cref="AzMud.Client.ClientSession"/> posts each network event here in order.
/// </summary>
/// <remarks>
/// <para>Work is posted at <see cref="DispatcherPriority.Background"/> by default: below input and rendering, so a
/// flood of MUD output cannot starve the UI (input is handled and frames are drawn between network chunks). All work
/// of a session goes through the same priority, so it stays FIFO.</para>
/// <para>Exceptions thrown by posted work are caught and reported through <see cref="UnhandledException"/> instead of
/// reaching Avalonia's dispatcher (which would tear the app down). <see cref="AzMud.Client.ClientSession"/> already
/// guards its own work; this is the last line of defence.</para>
/// </remarks>
public sealed class AvaloniaScriptDispatcher : IScriptDispatcher
{
    /// <summary>The dispatcher shared by all sessions of the app (they all run on the UI thread).</summary>
    public static AvaloniaScriptDispatcher Shared { get; } = new();

    public AvaloniaScriptDispatcher(DispatcherPriority? priority = null, Dispatcher? dispatcher = null)
    {
        Priority = priority ?? DispatcherPriority.Background;
        _dispatcher = dispatcher;
    }

    private readonly Dispatcher? _dispatcher;

    private Dispatcher Target => _dispatcher ?? UiDispatcher ?? Dispatcher.UIThread;

    /// <summary>
    /// The app's UI dispatcher, set when the app starts (on the UI thread). Posts come from network and timer threads, and
    /// <see cref="Dispatcher.UIThread"/> creates the UI dispatcher on whichever thread asks first; with this set, a post
    /// never does (in headless tests a late post from a finished test would otherwise take the next test's UI thread).
    /// </summary>
    public static Dispatcher? UiDispatcher { get; set; }

    /// <summary>Priority of posted work.</summary>
    public DispatcherPriority Priority { get; }

    /// <summary>A posted action threw.</summary>
    public event EventHandler<Exception>? UnhandledException;

    /// <summary>Longest single posted action so far, in milliseconds (diagnostics for the flood measurements).</summary>
    internal static double LongestActionMs { get; set; }

    public void Post(Action action)
    {
        try
        {
            Target.Post(() => RunGuarded(action), Priority);
        }
        catch (InvalidOperationException)
        {
            // The dispatcher has shut down (the app is quitting): network events that arrive now are dropped.
        }
    }

    private void RunGuarded(Action action)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            action();
            var ms = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (ms > LongestActionMs) LongestActionMs = ms;
        }
        catch (Exception ex)
        {
            if (UnhandledException is { } handler) handler(this, ex);
            else System.Diagnostics.Trace.WriteLine($"azMUD: unhandled script-thread exception: {ex}");
        }
    }

    public bool CheckAccess() => Target.CheckAccess();
}
