using AMud.Core.Text;

namespace AMud.App.Output;

public enum OutputBufferChange
{
    Appended,
    PromptChanged,
    Cleared,
    /// <summary>Old lines were dropped without new ones being added (capacity reduced).</summary>
    Trimmed,
    /// <summary>Not a content change: a view should jump to the live end (e.g. after the user sent a command).</summary>
    ScrollToEndRequested,
}

public sealed class OutputBufferChangedEventArgs(OutputBufferChange change, int count = 0) : EventArgs
{
    public OutputBufferChange Change { get; } = change;

    /// <summary>For <see cref="OutputBufferChange.Appended"/>: number of lines added.</summary>
    public int Count { get; } = count;
}

/// <summary>
/// Scrollback storage shared between a session view model and one or more output views.
/// A ring buffer addressed by absolute, ever-increasing line indices so that views can hold stable
/// positions while old lines are trimmed. UI-thread only.
/// </summary>
public sealed class OutputBuffer
{
    private StyledLine[] _ring;
    private long _first;
    private int _count;
    private int _ringStart;

    public OutputBuffer(int capacity = 20_000)
    {
        _ring = new StyledLine[Math.Max(100, capacity)];
    }

    /// <summary>Absolute index of the oldest line still held.</summary>
    public long FirstIndex => _first;

    /// <summary>Absolute index one past the newest line (where the prompt sits).</summary>
    public long EndIndex => _first + _count;

    public int Count => _count;

    public int Capacity
    {
        get => _ring.Length;
        set
        {
            value = Math.Max(100, value);
            if (value == _ring.Length) return;
            var keep = Math.Min(_count, value);
            var next = new StyledLine[value];
            for (var i = 0; i < keep; i++) next[i] = this[EndIndex - keep + i];
            _first = EndIndex - keep;
            _count = keep;
            _ring = next;
            _ringStart = 0;
            Changed?.Invoke(this, new OutputBufferChangedEventArgs(OutputBufferChange.Trimmed));
        }
    }

    /// <summary>The partial / prompt line displayed after the last line, if any.</summary>
    public StyledLine? Prompt { get; private set; }

    public event EventHandler<OutputBufferChangedEventArgs>? Changed;

    public StyledLine this[long index]
    {
        get
        {
            if (index < _first || index >= EndIndex) throw new ArgumentOutOfRangeException(nameof(index));
            return _ring[(_ringStart + (int)(index - _first)) % _ring.Length];
        }
    }

    public bool Contains(long index) => index >= _first && index < EndIndex;

    public void Append(StyledLine line) => AppendRange([line]);

    /// <summary>Appends lines; the prompt is cleared because a completed line supersedes the partial one.</summary>
    public void AppendRange(IReadOnlyList<StyledLine> lines, bool clearPrompt = true)
    {
        if (lines.Count == 0) return;
        foreach (var line in lines)
        {
            if (_count < _ring.Length)
            {
                _ring[(_ringStart + _count) % _ring.Length] = line;
                _count++;
            }
            else
            {
                _ring[_ringStart] = line;
                _ringStart = (_ringStart + 1) % _ring.Length;
                _first++;
            }
        }
        if (clearPrompt) Prompt = null;
        Changed?.Invoke(this, new OutputBufferChangedEventArgs(OutputBufferChange.Appended, lines.Count));
    }

    public void SetPrompt(StyledLine? prompt)
    {
        if (ReferenceEquals(prompt, Prompt)) return;
        Prompt = prompt is { Length: 0 } ? null : prompt;
        Changed?.Invoke(this, new OutputBufferChangedEventArgs(OutputBufferChange.PromptChanged));
    }

    public void Clear()
    {
        Array.Clear(_ring);
        _first += _count;
        _count = 0;
        _ringStart = 0;
        Prompt = null;
        Changed?.Invoke(this, new OutputBufferChangedEventArgs(OutputBufferChange.Cleared));
    }

    public void RequestScrollToEnd() =>
        Changed?.Invoke(this, new OutputBufferChangedEventArgs(OutputBufferChange.ScrollToEndRequested));
}
