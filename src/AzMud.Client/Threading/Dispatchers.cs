using System.Collections.Concurrent;

namespace AzMud.Client.Threading;

/// <summary>
/// Serializes work onto the session's "script thread". Everything that touches session state — the
/// telnet/ANSI pipeline, triggers, aliases, alarms, script engines — runs through one dispatcher, so
/// scripts never execute concurrently.
/// </summary>
public interface IScriptDispatcher
{
    /// <summary>Queues <paramref name="action"/> to run on the script thread, in FIFO order. Safe to call from any thread.</summary>
    void Post(Action action);

    /// <summary>True if the caller is currently running on the script thread.</summary>
    bool CheckAccess();
}

public static class ScriptDispatcherExtensions
{
    /// <summary>Runs <paramref name="action"/> on the script thread and completes when it has run.</summary>
    public static Task InvokeAsync(this IScriptDispatcher dispatcher, Action action)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Post(() =>
        {
            try
            {
                action();
                tcs.SetResult();
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        return tcs.Task;
    }

    /// <summary>Runs <paramref name="func"/> on the script thread and returns its result.</summary>
    public static Task<T> InvokeAsync<T>(this IScriptDispatcher dispatcher, Func<T> func)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Post(() =>
        {
            try
            {
                tcs.SetResult(func());
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        return tcs.Task;
    }

    /// <summary>Runs <paramref name="action"/> inline if already on the script thread, otherwise posts it.</summary>
    public static void Run(this IScriptDispatcher dispatcher, Action action)
    {
        if (dispatcher.CheckAccess()) action();
        else dispatcher.Post(action);
    }
}

/// <summary>
/// The production dispatcher: a dedicated background thread draining a FIFO queue. The thread's
/// <see cref="SynchronizationContext"/> posts back to the queue, so <c>await</c> inside script code
/// resumes on the script thread.
/// </summary>
public sealed class ScriptThreadDispatcher : IScriptDispatcher, IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;

    public ScriptThreadDispatcher(string name = "azMUD script thread")
    {
        // As much stack as a UI thread has (8 MB on macOS), rather than the smaller default of secondary threads: scripts
        // nest (aliases, functions, events), and the engines stop runaway nesting before the stack runs out.
        _thread = new Thread(Run, maxStackSize: 8 * 1024 * 1024) { IsBackground = true, Name = name };
        _thread.Start();
    }

    /// <summary>An action threw. The dispatcher keeps running.</summary>
    public event EventHandler<Exception>? UnhandledException;

    public void Post(Action action)
    {
        try
        {
            _queue.Add(action);
        }
        catch (InvalidOperationException)
        {
            // disposed: drop silently
        }
    }

    public bool CheckAccess() => Thread.CurrentThread == _thread;

    private void Run()
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(this));
        foreach (var action in _queue.GetConsumingEnumerable())
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                UnhandledException?.Invoke(this, ex);
            }
        }
    }

    /// <summary>Stops accepting work, lets queued work finish and waits for the thread (unless called from it).</summary>
    public void Dispose()
    {
        _queue.CompleteAdding();
        if (!CheckAccess()) _thread.Join(TimeSpan.FromSeconds(5));
    }
}

/// <summary>
/// A dispatcher that only runs work when <see cref="RunPending"/> is called. Used by tests (together with a
/// fake <see cref="TimeProvider"/>) for deterministic execution, or by hosts that pump their own loop.
/// </summary>
public sealed class ManualDispatcher : IScriptDispatcher
{
    private readonly ConcurrentQueue<Action> _queue = new();
    private int _ownerThread = Environment.CurrentManagedThreadId;

    /// <summary>Number of queued actions.</summary>
    public int PendingCount => _queue.Count;

    public void Post(Action action) => _queue.Enqueue(action);

    /// <summary>True on the thread that created the dispatcher (or last ran <see cref="RunPending"/>).</summary>
    public bool CheckAccess() => Environment.CurrentManagedThreadId == _ownerThread;

    /// <summary>Runs queued actions (including ones queued while running) until the queue is empty. Returns how many ran.</summary>
    public int RunPending(int maxActions = 100_000)
    {
        _ownerThread = Environment.CurrentManagedThreadId;
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(this));
        try
        {
            var count = 0;
            while (count < maxActions && _queue.TryDequeue(out var action))
            {
                action();
                count++;
            }
            return count;
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }
}

/// <summary>Adapts an <see cref="IScriptDispatcher"/> to <see cref="SynchronizationContext"/>.</summary>
public sealed class DispatcherSynchronizationContext(IScriptDispatcher dispatcher) : SynchronizationContext
{
    public override void Post(SendOrPostCallback d, object? state) => dispatcher.Post(() => d(state));

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (dispatcher.CheckAccess())
        {
            d(state);
            return;
        }
        dispatcher.InvokeAsync(() => d(state)).GetAwaiter().GetResult();
    }

    public override SynchronizationContext CreateCopy() => new DispatcherSynchronizationContext(dispatcher);
}
