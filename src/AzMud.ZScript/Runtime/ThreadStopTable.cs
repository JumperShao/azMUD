namespace AzMud.ZScript.Runtime;

/// <summary>
/// The stop actions of waiting threads (thread id → action that ends its wait). A thread is in the table while it
/// waits (#WAIT, #WAITFOR, #WAITSIGNAL, #SECTION); <see cref="Waiting"/> is raised when one starts waiting.
/// </summary>
internal sealed class ThreadStopTable
{
    private readonly Dictionary<int, Action> _handlers = new();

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

    /// <summary>Raised with the thread id when a thread's wait ends (it resumes, times out or is stopped).</summary>
    public event Action<int>? Released;

    public bool Remove(int id)
    {
        if (!_handlers.Remove(id)) return false;
        Released?.Invoke(id);
        return true;
    }
}
