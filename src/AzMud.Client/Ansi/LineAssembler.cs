using System.Text;
using AzMud.Core.Text;

namespace AzMud.Client.Ansi;

/// <summary>
/// A stage in the text pipeline between escape-sequence parsing and line assembly (the MXP layer
/// sits here). Receives printable text with its ANSI style, line breaks, backspaces and MXP line-mode escapes.
/// </summary>
internal interface ITextSink
{
    void Text(ReadOnlySpan<char> text, TextStyle style);

    void LineBreak();

    void Backspace();

    /// <summary>ESC [ n z (MXP line mode). Ignored by stages that do not implement MXP.</summary>
    void LineMode(int mode);
}

/// <summary>
/// Accumulates styled text into <see cref="StyledLine"/>s: the partial line's text in one builder and its runs as
/// (length, style) pairs, so a completed line is made at once (one string and one array of runs, nothing per run).
/// </summary>
internal sealed class LineAssembler : ITextSink
{
    private readonly StringBuilder _text = new();
    private readonly List<StyleSpan> _committed = [];
    private StyleSpan[] _spans = new StyleSpan[16]; // reused for each line built
    private readonly bool _local;
    private readonly TimeProvider _time;
    private readonly int _maxLineLength;
    private DateTime _timestamp;
    private TextStyle _runStyle = TextStyle.Default;
    private int _committedLength;
    private bool _swallowLineBreak;

    public LineAssembler(bool local, TimeProvider time, int maxLineLength)
    {
        _local = local;
        _time = time;
        _maxLineLength = maxLineLength;
        _timestamp = Now();
    }

    public event Action<StyledLine>? LineCompleted;

    /// <summary>Current column (length of the partial line).</summary>
    public int Column => _text.Length;

    public bool IsEmpty => Column == 0;

    /// <summary>Incremented whenever the partial line changes.</summary>
    public long Version { get; private set; }

    /// <summary>The length of the run being added to (the text after the committed runs).</summary>
    private int RunLength => _text.Length - _committedLength;

    public void Text(ReadOnlySpan<char> text, TextStyle style)
    {
        while (!text.IsEmpty)
        {
            _swallowLineBreak = false;
            if (style != _runStyle && RunLength > 0) FlushRun();
            _runStyle = style;
            var room = Math.Max(1, _maxLineLength - Column);
            var part = text.Length > room ? text[..room] : text;
            _text.Append(part);
            Version++;
            text = text[part.Length..];
            if (Column >= _maxLineLength) Complete(); // pathological input: force a break
        }
    }

    public void LineBreak()
    {
        if (_swallowLineBreak)
        {
            _swallowLineBreak = false;
            if (IsEmpty) return;
        }
        Complete();
    }

    public void Backspace()
    {
        var run = RunLength;
        if (run > 0)
        {
            _text.Length -= TrailingCharLength(_text[^1], run > 1 ? _text[^2] : '\0');
        }
        else if (_committedLength > 0)
        {
            // Into the last committed run, which goes when it is empty (as StyledLine.Replace drops empty runs).
            var last = _committed[^1];
            var n = TrailingCharLength(_text[^1], last.Length > 1 ? _text[^2] : '\0');
            if (last.Length > n) _committed[^1] = last with { Length = last.Length - n };
            else _committed.RemoveAt(_committed.Count - 1);
            _committedLength -= n;
            _text.Length -= n;
        }
        else
        {
            return;
        }
        Version++;
    }

    public void LineMode(int mode) { }

    /// <summary>The next line break is ignored if nothing has been added to the (empty) line by then.</summary>
    public void SuppressNextLineBreak() => _swallowLineBreak = true;

    /// <summary>A copy of the partial line.</summary>
    public StyledLine Snapshot() => Build();

    /// <summary>Removes and returns the partial line without raising <see cref="LineCompleted"/>.</summary>
    public StyledLine Take()
    {
        var line = Build();
        _text.Clear();
        _committed.Clear();
        _committedLength = 0;
        _timestamp = Now();
        Version++;
        return line;
    }

    /// <summary>Completes the current line (even if empty) and raises <see cref="LineCompleted"/>.</summary>
    public void Complete() => LineCompleted?.Invoke(Take());

    /// <summary>The run being added to joins the committed runs (or the last of them, when it has the same style).</summary>
    private void FlushRun()
    {
        var length = RunLength;
        if (length == 0) return;
        if (_committed.Count > 0 && _committed[^1].Style == _runStyle) _committed[^1] = _committed[^1] with { Length = _committed[^1].Length + length };
        else _committed.Add(new StyleSpan(length, _runStyle));
        _committedLength += length;
    }

    /// <summary>The partial line as a <see cref="StyledLine"/>: the committed runs and the run being added to.</summary>
    private StyledLine Build()
    {
        var run = RunLength;
        var joins = run > 0 && _committed.Count > 0 && _committed[^1].Style == _runStyle;
        var count = _committed.Count + (run > 0 && !joins ? 1 : 0);
        if (_spans.Length < count) _spans = new StyleSpan[Math.Max(count, _spans.Length * 2)];
        var spans = _spans.AsSpan(0, count);
        for (var i = 0; i < _committed.Count; i++) spans[i] = _committed[i];
        if (joins) spans[_committed.Count - 1] = spans[_committed.Count - 1] with { Length = spans[_committed.Count - 1].Length + run };
        else if (run > 0) spans[^1] = new StyleSpan(run, _runStyle);
        var line = new StyledLine(_text.ToString(), spans) { IsLocal = _local, Timestamp = _timestamp };
        spans.Clear(); // no styles (links) kept alive by the reused buffer
        return line;
    }

    private DateTime Now() => _time.GetLocalNow().DateTime;

    private static int TrailingCharLength(char last, char previous) =>
        char.IsLowSurrogate(last) && char.IsHighSurrogate(previous) ? 2 : 1;
}
