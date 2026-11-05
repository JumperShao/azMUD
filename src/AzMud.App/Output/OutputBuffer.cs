using AzMud.Core.Text;

namespace AzMud.App.Output;

public enum OutputBufferChange
{
    Appended,
    PromptChanged,
    Cleared,
    /// <summary>Old lines were dropped without new ones being added (capacity reduced).</summary>
    Trimmed,
    /// <summary>Not a content change: a view should jump to the live end (e.g. after the user sent a command).</summary>
    ScrollToEndRequested,
    /// <summary>A line already shown was replaced in place (#PSUB/#PCOL on displayed lines); <c>Index</c> is its index.</summary>
    Replaced,
    /// <summary>Lines already shown were removed (#GAG -n); later lines moved up. <c>Index</c> is the first removed index.</summary>
    Removed,
}

public sealed class OutputBufferChangedEventArgs(OutputBufferChange change, int count = 0, long index = -1) : EventArgs
{
    public OutputBufferChange Change { get; } = change;

    /// <summary>For <see cref="OutputBufferChange.Appended"/>: number of lines added; for <see cref="OutputBufferChange.Removed"/>: removed.</summary>
    public int Count { get; } = count;

    /// <summary>For <see cref="OutputBufferChange.Replaced"/> and <see cref="OutputBufferChange.Removed"/>: the (first) line index.</summary>
    public long Index { get; } = index;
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

    /// <summary>
    /// The absolute index of <paramref name="line"/> (by reference), searching back from the newest line through at most
    /// <paramref name="maxLines"/> lines; -1 when it is not held.
    /// </summary>
    public long IndexOf(StyledLine line, int maxLines = int.MaxValue)
    {
        var stop = Math.Max(_first, EndIndex - Math.Max(0, maxLines));
        for (var i = EndIndex - 1; i >= stop; i--)
            if (ReferenceEquals(this[i], line)) return i;
        return -1;
    }

    /// <summary>Replaces the line at <paramref name="index"/> (a line already shown: #PSUB, #PCOL). Returns false if it is not held.</summary>
    public bool Replace(long index, StyledLine line)
    {
        if (!Contains(index)) return false;
        _ring[(_ringStart + (int)(index - _first)) % _ring.Length] = line;
        Changed?.Invoke(this, new OutputBufferChangedEventArgs(OutputBufferChange.Replaced, 1, index));
        return true;
    }

    /// <summary>
    /// Removes the lines at <paramref name="indices"/> (lines already shown: #GAG -n); later lines move up, so the absolute
    /// indices after the first removed line shift. Returns the number removed.
    /// </summary>
    public int Remove(IEnumerable<long> indices)
    {
        var remove = indices.Where(Contains).Distinct().OrderBy(i => i).ToList();
        if (remove.Count == 0) return 0;
        var first = remove[0];
        var kept = new List<StyledLine>((int)(EndIndex - first));
        var next = 0;
        for (var i = first; i < EndIndex; i++)
        {
            if (next < remove.Count && remove[next] == i)
            {
                next++;
                continue;
            }
            kept.Add(this[i]);
        }
        var offset = (int)(first - _first);
        for (var i = 0; i < _count - offset; i++)
            _ring[(_ringStart + offset + i) % _ring.Length] = i < kept.Count ? kept[i] : null!;
        _count -= remove.Count;
        Changed?.Invoke(this, new OutputBufferChangedEventArgs(OutputBufferChange.Removed, remove.Count, first));
        return remove.Count;
    }

    public void RequestScrollToEnd() =>
        Changed?.Invoke(this, new OutputBufferChangedEventArgs(OutputBufferChange.ScrollToEndRequested));
}
