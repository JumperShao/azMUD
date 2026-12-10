namespace AzMud.ZScript.Runtime;

/// <summary>
/// The stop actions of waiting threads (thread id → action that ends its wait). A thread is in the table while it
/// waits (#WAIT, #WAITFOR, #WAITSIGNAL, #SECTION); <see cref="Waiting"/> is raised when one starts waiting.
/// </summary>
internal sealed class ThreadStopTable
{
    private readonly Dictionary<int, Action> _handlers = new();

    /// <summary>Threads currently in a plain #WAIT (as opposed to #WAITFOR/#WAITSIGNAL/#SECTION).</summary>
    private readonly HashSet<int> _delays = [];

    /// <summary>Raised with the thread id when a thread starts waiting.</summary>
    public event Action<int>? Waiting;

    public Action this[int id]
    {
        set
        {
            _handlers[id] = value;
            Waiting?.Invoke(id);
        }
    }

    public bool TryGetValue(int id, out Action action) => _handlers.TryGetValue(id, out action!);

    public bool Contains(int id) => _handlers.ContainsKey(id);

    /// <summary>Marks a thread as being in #WAIT so <see cref="StopAllDelays"/> can end just those waits.</summary>
    public void MarkDelay(int id) => _delays.Add(id);

    public void UnmarkDelay(int id) => _delays.Remove(id);

    /// <summary>
    /// Ends every #WAIT in progress (their remaining time is skipped and the rest of each script is abandoned).
    /// Other waits (#WAITFOR/#WAITSIGNAL/#SECTION) are left running.
    /// </summary>
    public void StopAllDelays()
    {
        foreach (var id in _delays.ToList())
            if (_handlers.TryGetValue(id, out var stop)) stop();
    }

    /// <summary>Raised with the thread id when a thread's wait ends (it resumes, times out or is stopped).</summary>
    public event Action<int>? Released;

    public bool Remove(int id)
    {
        if (!_handlers.Remove(id)) return false;
        _delays.Remove(id);
        Released?.Invoke(id);
        return true;
    }
}
