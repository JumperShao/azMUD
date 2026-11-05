namespace AzMud.Client;

/// <summary>
/// Holding incoming MUD data while a script is paused in the middle of running (<see cref="HoldIncomingData"/>).
/// </summary>
/// <remarks>
/// cMUD never processes MUD text while a script is executing ("#PRIORITY", KB 2627: "CMUD no longer processes incoming
/// MUD text while your script is executing"); only a thread that suspends itself (#WAIT, #WAITFOR, #WAITTHREAD,
/// #WAITSIGNAL, #SUSPEND, "Threads", KB 2892) lets other work run. azMUD's zScript interpreter yields to the script
/// thread every <c>YieldInterval</c> so the user interface stays responsive and ESC can abort a long loop; while it is
/// parked there it holds this gate, and the network data, prompt timeouts and disconnects that arrive meanwhile are
/// queued here and processed, in order, as soon as no script holds the gate any more.
/// </remarks>
public sealed partial class ClientSession
{
    private readonly Queue<Action> _held = new();
    private int _holdCount;
    private bool _drainPosted;

    /// <summary>True while a script holds incoming data (<see cref="HoldIncomingData"/>).</summary>
    public bool IsHoldingIncomingData => _holdCount > 0;

    /// <summary>The number of network events (data, prompt timeouts, disconnects) waiting behind the hold.</summary>
    public int HeldIncomingCount => _held.Count;

    /// <summary>
    /// Holds incoming MUD data until the returned handle is disposed (script thread only; handles nest). The zScript
    /// interpreter holds it while a running script has yielded only for the user interface.
    /// </summary>
    public IDisposable HoldIncomingData()
    {
        _holdCount++;
        return new Hold(this);
    }

    private void ReleaseHold()
    {
        if (_holdCount > 0) _holdCount--;
        if (_holdCount == 0 && _held.Count > 0) PostDrain();
    }

    /// <summary>Runs a network event now, or queues it behind the hold (and behind events already queued, to keep order).</summary>
    private void RunOrHold(Action action)
    {
        if (_holdCount == 0 && _held.Count == 0)
        {
            action();
            return;
        }
        _held.Enqueue(action);
        if (_holdCount == 0) PostDrain();
    }

    private void PostDrain()
    {
        if (_drainPosted) return;
        _drainPosted = true;
        Post(DrainHeld);
    }

    private void DrainHeld()
    {
        _drainPosted = false;
        // A trigger fired by held data may start a long script that holds the gate again: the rest waits for it.
        while (_holdCount == 0 && _held.TryDequeue(out var action))
        {
            if (_disposed) return;
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Error($"Error processing received data: {ex.Message}");
            }
        }
    }

    private sealed class Hold(ClientSession session) : IDisposable
    {
        private bool _released;

        public void Dispose()
        {
            if (_released) return;
            _released = true;
            session.ReleaseHold();
        }
    }
}
