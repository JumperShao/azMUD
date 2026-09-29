using System.Text;
using AMud.Core.Text;

namespace AMud.Client.Ansi;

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

/// <summary>Accumulates styled text into <see cref="StyledLine"/>s.</summary>
internal sealed class LineAssembler : ITextSink
{
    private readonly StringBuilder _run = new();
    private readonly bool _local;
    private readonly TimeProvider _time;
    private readonly int _maxLineLength;
    private StyledLine _line;
    private TextStyle _runStyle = TextStyle.Default;
    private int _committedLength;
    private bool _swallowLineBreak;

    public LineAssembler(bool local, TimeProvider time, int maxLineLength)
    {
        _local = local;
        _time = time;
        _maxLineLength = maxLineLength;
        _line = NewLine();
    }

    public event Action<StyledLine>? LineCompleted;

    /// <summary>Current column (length of the partial line).</summary>
    public int Column => _committedLength + _run.Length;

    public bool IsEmpty => Column == 0;

    /// <summary>Incremented whenever the partial line changes.</summary>
    public long Version { get; private set; }

    public void Text(ReadOnlySpan<char> text, TextStyle style)
    {
        while (!text.IsEmpty)
        {
            _swallowLineBreak = false;
            if (style != _runStyle && _run.Length > 0) FlushRun();
            _runStyle = style;
            var room = Math.Max(1, _maxLineLength - Column);
            var part = text.Length > room ? text[..room] : text;
            _run.Append(part);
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
        if (_run.Length > 0)
        {
            _run.Length -= TrailingCharLength(_run[^1], _run.Length > 1 ? _run[^2] : '\0');
        }
        else if (_committedLength > 0)
        {
            var text = _line.Runs[^1].Text;
            var n = TrailingCharLength(text[^1], text.Length > 1 ? text[^2] : '\0');
            _line.Replace(_committedLength - n, n, "");
            _committedLength -= n;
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
    public StyledLine Snapshot()
    {
        var copy = _line.Clone();
        if (_run.Length > 0) copy.Append(_run.ToString(), _runStyle);
        return copy;
    }

    /// <summary>Removes and returns the partial line without raising <see cref="LineCompleted"/>.</summary>
    public StyledLine Take()
    {
        FlushRun();
        var line = _line;
        _line = NewLine();
        _committedLength = 0;
        Version++;
        return line;
    }

    /// <summary>Completes the current line (even if empty) and raises <see cref="LineCompleted"/>.</summary>
    public void Complete() => LineCompleted?.Invoke(Take());

    private void FlushRun()
    {
        if (_run.Length == 0) return;
        _line.Append(_run.ToString(), _runStyle);
        _committedLength += _run.Length;
        _run.Clear();
    }

    private StyledLine NewLine() => new() { IsLocal = _local, Timestamp = _time.GetLocalNow().DateTime };

    private static int TrailingCharLength(char last, char previous) =>
        char.IsLowSurrogate(last) && char.IsHighSurrogate(previous) ? 2 : 1;
}
