using System.Collections;
using System.Collections.Concurrent;

namespace AzMud.Core.Text;

/// <summary>A stretch of a line's text with one style, as given to <see cref="StyledLine(string, ReadOnlySpan{StyleSpan})"/>.</summary>
public readonly record struct StyleSpan(int Length, TextStyle Style);

/// <summary>A run of a line as it is stored (<see cref="StyledLine.SpanAt"/>): where it starts, its length and style.</summary>
public readonly record struct LineSpan(int Start, int Length, TextStyle Style);

/// <summary>
/// A style shared by the runs that have it (flyweight): a line's runs point at one of these instead of carrying the
/// 32-byte <see cref="TextStyle"/> each. Styles without a link or image (a MUD's colours: a few dozen) are shared by
/// every line of every session; a style with a link or an image has a box of its own, so the table stays small.
/// </summary>
internal sealed class StyleBox
{
    /// <summary>Most styles shared; past this, new styles get a box of their own (a MUD sending endless 24-bit colours).</summary>
    private const int MaxShared = 4096;

    private static readonly ConcurrentDictionary<TextStyle, StyleBox> Shared = new();

    public static readonly StyleBox Default = new(TextStyle.Default);

    private StyleBox(TextStyle style) => Style = style;

    public TextStyle Style { get; }

    public static StyleBox For(in TextStyle style)
    {
        if (style.Link is not null || style.Image is not null) return new StyleBox(style);
        if (style == TextStyle.Default) return Default;
        if (Shared.TryGetValue(style, out var box)) return box;
        if (Shared.Count >= MaxShared) return new StyleBox(style);
        return Shared.GetOrAdd(style, static s => new StyleBox(s));
    }
}

/// <summary>
/// A run of a <see cref="StyledLine"/>: text with one style. Made with its constructor it stands alone (and is copied
/// into a line by <see cref="RunList.Add"/>, which then ties it to its place there); read from
/// <see cref="StyledLine.Runs"/> it is a view of the line's run, and setting <see cref="Text"/> or <see cref="Style"/>
/// changes the line. A view of a run whose line has since been split or joined differently (runs inserted or removed)
/// keeps the values it last had and no longer changes the line, as a run removed from a list of runs would.
/// </summary>
public sealed class TextRun
{
    private StyledLine? _line;
    private int _index, _structure, _version;
    private string _text;
    private TextStyle _style;

    public TextRun(string text, TextStyle style)
    {
        _text = text;
        _style = style;
    }

    internal TextRun(StyledLine line, int index)
    {
        _text = "";
        Bind(line, index);
    }

    public string Text
    {
        get
        {
            Refresh();
            return _text;
        }
        set
        {
            if (IsBound)
            {
                _line!.SetRunText(_index, value);
                _version = _line.Version;
            }
            _text = value;
        }
    }

    public TextStyle Style
    {
        get
        {
            Refresh();
            return _style;
        }
        set
        {
            if (IsBound)
            {
                _line!.SetRunStyle(_index, value);
                _version = _line.Version;
            }
            _style = value;
        }
    }

    /// <summary>Tied to a place in a line that has not been restructured since.</summary>
    private bool IsBound => _line is not null && _line.Structure == _structure;

    private void Refresh()
    {
        if (!IsBound || _line!.Version == _version) return;
        _text = _line.RunText(_index);
        _style = _line.RunStyle(_index);
        _version = _line.Version;
    }

    internal void Bind(StyledLine line, int index)
    {
        _line = line;
        _index = index;
        _structure = line.Structure;
        _version = line.Version;
        _text = line.RunText(index);
        _style = line.RunStyle(index);
    }

    /// <summary>Its index in <paramref name="line"/>, or -1 when it is not (or no longer) a run of it.</summary>
    internal int IndexIn(StyledLine line) => ReferenceEquals(_line, line) && IsBound ? _index : -1;

    public override string ToString() => Text;
}

/// <summary>
/// The runs of a <see cref="StyledLine"/> as a list (<see cref="StyledLine.Runs"/>): each item read is a
/// <see cref="TextRun"/> view of the line's run, and the list's changes (add, insert, remove, set) change the line.
/// Code on a hot path reads the line's runs with <see cref="StyledLine.SpanCount"/> and <see cref="StyledLine.SpanAt"/>,
/// which make no objects.
/// </summary>
public sealed class RunList : IList<TextRun>, IReadOnlyList<TextRun>
{
    private readonly StyledLine _line;

    internal RunList(StyledLine line) => _line = line;

    public int Count => _line.SpanCount;

    public bool IsReadOnly => false;

    public TextRun this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return new TextRun(_line, index);
        }
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            _line.SetRunText(index, value.Text);
            _line.SetRunStyle(index, value.Style);
            value.Bind(_line, index);
        }
    }

    public void Add(TextRun item) => Insert(Count, item);

    public void Insert(int index, TextRun item)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        _line.InsertRun(index, item.Text, item.Style);
        item.Bind(_line, index);
    }

    public void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        _line.RemoveRunAt(index);
    }

    public bool Remove(TextRun item)
    {
        var index = IndexOf(item);
        if (index < 0) return false;
        RemoveAt(index);
        return true;
    }

    public int IndexOf(TextRun item) => item.IndexIn(_line);

    public bool Contains(TextRun item) => IndexOf(item) >= 0;

    public void Clear() => _line.ClearRuns();

    public void CopyTo(TextRun[] array, int arrayIndex)
    {
        for (var i = 0; i < Count; i++) array[arrayIndex + i] = this[i];
    }

    public Enumerator GetEnumerator() => new(_line);

    IEnumerator<TextRun> IEnumerable<TextRun>.GetEnumerator() => GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Enumerates the runs; like a list's, it fails if the line's runs are inserted or removed meanwhile.</summary>
    public struct Enumerator : IEnumerator<TextRun>
    {
        private readonly StyledLine _line;
        private readonly int _structure;
        private int _index;

        internal Enumerator(StyledLine line)
        {
            _line = line;
            _structure = line.Structure;
            _index = -1;
            Current = null!;
        }

        public TextRun Current { get; private set; }

        readonly object IEnumerator.Current => Current;

        public bool MoveNext()
        {
            if (_line.Structure != _structure) throw new InvalidOperationException("The line's runs changed during enumeration.");
            if (++_index >= _line.SpanCount) return false;
            Current = new TextRun(_line, _index);
            return true;
        }

        public void Reset()
        {
            _index = -1;
            Current = null!;
        }

        public readonly void Dispose() { }
    }
}

/// <summary>
/// One line of output, as a sequence of styled runs. Mutable so that triggers can
/// substitute (#SUB), recolour (#COLOR/#CW/#PCOL) or gag it before display.
/// </summary>
/// <remarks>
/// Stored compactly, since the scrollback keeps tens of thousands of lines: the whole text as one string (so
/// <see cref="Text"/> costs nothing) and one 16-byte entry per run (start, length and a shared style), rather than an
/// object and a string per run. <see cref="Runs"/> presents them as a list of <see cref="TextRun"/>s.
/// </remarks>
public sealed class StyledLine
{
    private string _text = "";
    private Run[] _runs = [];

    private struct Run(int start, int length, StyleBox box)
    {
        public int Start = start;
        public int Length = length;
        public StyleBox Box = box;
    }

    public StyledLine() { }

    public StyledLine(string text, TextStyle? style = null)
    {
        if (text.Length == 0) return;
        _text = text;
        _runs = [new Run(0, text.Length, StyleBox.For(style ?? TextStyle.Default))];
    }

    /// <summary>A line of <paramref name="text"/> in the given runs (their lengths add up to the text's).</summary>
    public StyledLine(string text, ReadOnlySpan<StyleSpan> spans)
    {
        var runs = new Run[spans.Length];
        var start = 0;
        for (var i = 0; i < spans.Length; i++)
        {
            runs[i] = new Run(start, spans[i].Length, StyleBox.For(spans[i].Style));
            start += spans[i].Length;
        }
        if (start != text.Length) throw new ArgumentException("The runs' lengths must add up to the text's.", nameof(spans));
        _text = text;
        _runs = runs;
    }

    /// <summary>The runs as a list of <see cref="TextRun"/>s (views of the line's runs; changes go to the line).</summary>
    public RunList Runs => new(this);

    /// <summary>Timestamp at which the line was received / generated.</summary>
    public DateTime Timestamp { get; init; } = DateTime.Now;

    /// <summary>True if the line was generated locally (#ECHO etc.) rather than received from the MUD.</summary>
    public bool IsLocal { get; init; }

    public string Text => _text;

    public int Length => _text.Length;

    /// <summary>Changes whenever the line's text or styles change (a display lays a line out again when it does).</summary>
    public int Version { get; private set; }

    /// <summary>Changes whenever runs are inserted or removed (so their indices move).</summary>
    internal int Structure { get; private set; }

    /// <summary>The number of runs.</summary>
    public int SpanCount => _runs.Length;

    /// <summary>The run at <paramref name="index"/>: where it starts in <see cref="Text"/>, its length and style.</summary>
    public LineSpan SpanAt(int index)
    {
        var r = _runs[index];
        return new LineSpan(r.Start, r.Length, r.Box.Style);
    }

    public void Append(string text, TextStyle style)
    {
        if (text.Length == 0) return;
        if (_runs.Length > 0 && _runs[^1].Box.Style == style) _runs[^1].Length += text.Length;
        else
        {
            Array.Resize(ref _runs, _runs.Length + 1);
            _runs[^1] = new Run(_text.Length, text.Length, StyleBox.For(style));
            Structure++;
        }
        _text = string.Concat(_text, text);
        Version++;
    }

    public StyledLine Clone() => new() { Timestamp = Timestamp, IsLocal = IsLocal, _text = _text, _runs = (Run[])_runs.Clone() };

    /// <summary>Returns the style of the character at <paramref name="index"/> (or default).</summary>
    public TextStyle StyleAt(int index)
    {
        foreach (var r in _runs)
            if (index < r.Start + r.Length) return r.Box.Style;
        return _runs.Length > 0 ? _runs[^1].Box.Style : TextStyle.Default;
    }

    /// <summary>Splits runs so that a boundary exists at <paramref name="index"/>; returns run index starting there.</summary>
    private int SplitAt(int index)
    {
        for (var i = 0; i < _runs.Length; i++)
        {
            var r = _runs[i];
            if (index == r.Start) return i;
            if (index < r.Start + r.Length)
            {
                var cut = index - r.Start;
                InsertRunEntry(i + 1, new Run(index, r.Length - cut, r.Box));
                _runs[i].Length = cut;
                return i + 1;
            }
        }
        return _runs.Length;
    }

    /// <summary>Applies <paramref name="transform"/> to the style of characters [start, start+length).</summary>
    public void Restyle(int start, int length, Func<TextStyle, TextStyle> transform)
    {
        if (length <= 0) return;
        start = Math.Clamp(start, 0, Length);
        var end = Math.Clamp(start + length, 0, Length);
        var first = SplitAt(start);
        var last = SplitAt(end);
        for (var i = first; i < last; i++) _runs[i].Box = StyleBox.For(transform(_runs[i].Box.Style));
        Version++;
    }

    /// <summary>Replaces characters [start, start+length) with <paramref name="replacement"/>, keeping the style at <paramref name="start"/> unless one is given.</summary>
    public void Replace(int start, int length, string replacement, TextStyle? style = null)
    {
        start = Math.Clamp(start, 0, Length);
        var end = Math.Clamp(start + Math.Max(0, length), 0, Length);
        var s = style ?? StyleAt(start);
        var first = SplitAt(start);
        var last = SplitAt(end);
        var runs = new List<Run>(_runs.Length + 1);
        for (var i = 0; i < first; i++) runs.Add(_runs[i]);
        if (replacement.Length > 0) runs.Add(new Run(start, replacement.Length, StyleBox.For(s)));
        for (var i = last; i < _runs.Length; i++) runs.Add(_runs[i]);
        runs.RemoveAll(r => r.Length == 0);
        _runs = [.. runs];
        _text = string.Concat(_text.AsSpan(0, start), replacement, _text.AsSpan(end));
        Restarted();
    }

    public override string ToString() => Text;

    // ------------------------------------------------------------------ the run views' changes (TextRun, RunList)

    internal string RunText(int index)
    {
        var r = _runs[index];
        return r.Start == 0 && r.Length == _text.Length ? _text : _text.Substring(r.Start, r.Length);
    }

    internal TextStyle RunStyle(int index) => _runs[index].Box.Style;

    internal void SetRunText(int index, string text)
    {
        var r = _runs[index];
        _text = string.Concat(_text.AsSpan(0, r.Start), text, _text.AsSpan(r.Start + r.Length));
        _runs[index].Length = text.Length;
        RestartFrom(index + 1);
        Version++;
    }

    internal void SetRunStyle(int index, TextStyle style)
    {
        _runs[index].Box = StyleBox.For(style);
        Version++;
    }

    internal void InsertRun(int index, string text, TextStyle style)
    {
        var start = index < _runs.Length ? _runs[index].Start : _text.Length;
        _text = string.Concat(_text.AsSpan(0, start), text, _text.AsSpan(start));
        InsertRunEntry(index, new Run(start, text.Length, StyleBox.For(style)));
        RestartFrom(index + 1);
        Version++;
    }

    internal void RemoveRunAt(int index)
    {
        var r = _runs[index];
        _text = string.Concat(_text.AsSpan(0, r.Start), _text.AsSpan(r.Start + r.Length));
        var runs = new Run[_runs.Length - 1];
        Array.Copy(_runs, runs, index);
        Array.Copy(_runs, index + 1, runs, index, runs.Length - index);
        _runs = runs;
        Restarted();
    }

    internal void ClearRuns()
    {
        _text = "";
        _runs = [];
        Structure++;
        Version++;
    }

    private void InsertRunEntry(int index, Run run)
    {
        var runs = new Run[_runs.Length + 1];
        Array.Copy(_runs, runs, index);
        runs[index] = run;
        Array.Copy(_runs, index, runs, index + 1, _runs.Length - index);
        _runs = runs;
        Structure++;
    }

    /// <summary>The runs were rearranged: their starts are worked out again.</summary>
    private void Restarted()
    {
        RestartFrom(0);
        Structure++;
        Version++;
    }

    private void RestartFrom(int index)
    {
        var start = index == 0 ? 0 : _runs[index - 1].Start + _runs[index - 1].Length;
        for (var i = index; i < _runs.Length; i++)
        {
            _runs[i].Start = start;
            start += _runs[i].Length;
        }
    }
}
