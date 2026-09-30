using System.Text;
using AMud.Client.Mxp;
using AMud.Core.Text;

namespace AMud.Client.Ansi;

/// <summary>How a carriage return that is not part of a CR LF / LF CR pair is treated.</summary>
public enum CarriageReturnMode
{
    /// <summary>Ignore CR entirely; only LF ends a line (most robust for MUDs).</summary>
    Ignore,
    /// <summary>A lone CR also ends a line.</summary>
    NewLine,
}

public sealed class AnsiParserOptions
{
    public AnsiPalette Palette { get; set; } = AnsiPalette.ZMud;

    /// <summary>Bold (SGR 1) turns the basic colours 30–37 into their bright variants, as zMUD does.</summary>
    public bool BoldAsBright { get; set; } = true;

    /// <summary>
    /// The 8 background colours (SGR 40–47; cMUD's <c>BackCol0</c>…<c>BackCol7</c>), when they differ from the
    /// foreground palette's first 8; null = <see cref="Palette"/>.
    /// </summary>
    public AnsiPalette? BackgroundPalette { get; set; }

    /// <summary>Ignore the background colours the MUD sends (cMUD's Lock Background, <c>LockBack</c>).</summary>
    public bool IgnoreBackground { get; set; }

    /// <summary>
    /// cMUD's ANSI attribute mapping (<c>ANSIBold</c>, <c>ANSIUnderline</c>, <c>ANSIBlink</c>, <c>ANSIReverse</c>,
    /// <c>ANSIStrike</c>): what each attribute the MUD sends does. Null, or <see cref="AnsiAttributeMap.Identity"/>, keeps
    /// every attribute as it is (bold then follows <see cref="BoldAsBright"/>).
    /// </summary>
    public AnsiAttributeMap? AttributeMap { get; set; }

    /// <summary>Tab stops every N columns; 0 keeps tab characters in the text.</summary>
    public int TabWidth { get; set; } = 8;

    public CarriageReturnMode CarriageReturn { get; set; } = CarriageReturnMode.Ignore;

    /// <summary>Escape sequences longer than this are abandoned (protects against garbage input).</summary>
    public int MaxSequenceLength { get; set; } = 4096;

    /// <summary>Lines longer than this are force-broken.</summary>
    public int MaxLineLength { get; set; } = 32 * 1024;
}

/// <summary>
/// Incremental ANSI/VT parser: turns decoded text into <see cref="StyledLine"/>s. Understands SGR
/// (16/256/true colour, attributes), OSC 8 hyperlinks and the control characters used by MUDs; all other
/// escape sequences are consumed and ignored. Sequences split across <see cref="Feed(ReadOnlySpan{char})"/>
/// calls are handled, and the style carries across lines as on a terminal.
/// </summary>
/// <remarks>
/// When <see cref="Mxp"/> is set, printable text and <c>ESC [ n z</c> line-mode escapes are routed through
/// the MXP processor before line assembly. Not thread-safe.
/// </remarks>
public sealed class AnsiParser
{
    private enum State : byte { Ground, Escape, EscapeIntermediate, Csi, Osc, OscEscape, IgnoredString, IgnoredStringEscape }

    private readonly LineAssembler _assembler;
    private readonly StringBuilder _sequence = new();
    private SgrState _sgr = new();
    private TextStyle _style = TextStyle.Default;
    private State _state;
    private bool _lastWasCr, _lastWasLf;
    private MxpProcessor? _mxp;
    private ITextSink _sink;

    /// <param name="options">Parser options (palette, bold-as-bright, tabs...).</param>
    /// <param name="localLines">Mark produced lines as <see cref="StyledLine.IsLocal"/>.</param>
    /// <param name="time">Clock for line timestamps.</param>
    public AnsiParser(AnsiParserOptions? options = null, bool localLines = false, TimeProvider? time = null)
    {
        Options = options ?? new AnsiParserOptions();
        _assembler = new LineAssembler(localLines, time ?? TimeProvider.System, Options.MaxLineLength);
        _assembler.LineCompleted += l => LineCompleted?.Invoke(l);
        _sink = _assembler;
    }

    public AnsiParserOptions Options { get; }

    /// <summary>A line was terminated (by a newline, or a forced break).</summary>
    public event Action<StyledLine>? LineCompleted;

    /// <summary>A BEL character was received.</summary>
    public event Action? Bell;

    /// <summary>The MXP processor text is routed through, or null for plain ANSI.</summary>
    public MxpProcessor? Mxp
    {
        get => _mxp;
        set
        {
            _mxp?.Detach();
            _mxp = value;
            _mxp?.Attach(_assembler);
            _sink = (ITextSink?)_mxp ?? _assembler;
        }
    }

    /// <summary>The style that will be applied to the next printable character.</summary>
    public TextStyle CurrentStyle => _style;

    public bool HasPartialLine => !_assembler.IsEmpty;

    /// <summary>Incremented whenever the partial line changes; lets callers tell whether a prompt was extended.</summary>
    public long PartialLineVersion => _assembler.Version;

    /// <summary>A snapshot copy of the text received since the last line break.</summary>
    public StyledLine PeekPartialLine() => _assembler.Snapshot();

    /// <summary>Removes the partial line and returns it (without raising <see cref="LineCompleted"/>).</summary>
    public StyledLine TakePartialLine() => _assembler.Take();

    /// <summary>Terminates the partial line (if non-empty) as though a newline had been received.</summary>
    public void CompletePartialLine()
    {
        if (!_assembler.IsEmpty) _sink.LineBreak();
    }

    /// <summary>The next line break is dropped if no text precedes it (used after a prompt is committed with the user's command).</summary>
    public void SuppressNextLineBreak() => _assembler.SuppressNextLineBreak();

    /// <summary>Resets the colour/attribute state to the default.</summary>
    public void ResetStyle()
    {
        _sgr = new SgrState();
        _style = TextStyle.Default;
    }

    public void Feed(string text) => Feed(text.AsSpan());

    public void Feed(ReadOnlySpan<char> text)
    {
        var runStart = -1;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (_state == State.Ground)
            {
                if (c >= ' ' && c != '\x7F' && c is < '\x80' or > '\x9F')
                {
                    if (runStart < 0) runStart = i;
                    continue;
                }
                FlushText(text, ref runStart, i);
                Control(c);
                continue;
            }
            Sequence(c);
        }
        FlushText(text, ref runStart, text.Length);
    }

    private void FlushText(ReadOnlySpan<char> text, ref int runStart, int end)
    {
        if (runStart < 0) return;
        _lastWasCr = _lastWasLf = false;
        _sink.Text(text[runStart..end], _style);
        runStart = -1;
    }

    private void Control(char c)
    {
        switch (c)
        {
            case '\n':
                if (_lastWasCr) _lastWasCr = false; // CR LF
                else
                {
                    _sink.LineBreak();
                    _lastWasLf = true;
                }
                break;
            case '\r':
                if (Options.CarriageReturn == CarriageReturnMode.Ignore) break;
                if (_lastWasLf) _lastWasLf = false; // LF CR
                else
                {
                    _sink.LineBreak();
                    _lastWasCr = true;
                }
                break;
            case '\b':
                _sink.Backspace();
                break;
            case '\t':
                if (Options.TabWidth <= 0) _sink.Text("\t", _style);
                else _sink.Text(new string(' ', Options.TabWidth - _assembler.Column % Options.TabWidth), _style);
                break;
            case '\a':
                Bell?.Invoke();
                break;
            case '\x1B':
                _state = State.Escape;
                _sequence.Clear();
                break;
            // NUL, FF, VT, SO/SI, C1 controls and DEL are dropped.
        }
    }

    private void Sequence(char c)
    {
        switch (_state)
        {
            case State.Escape:
                switch (c)
                {
                    case '[': _state = State.Csi; break;
                    case ']': _state = State.Osc; break;
                    case 'P' or 'X' or '^' or '_': _state = State.IgnoredString; break; // DCS, SOS, PM, APC
                    case >= ' ' and <= '/': _state = State.EscapeIntermediate; break; // e.g. ESC ( B
                    case '\x1B': break;
                    case < ' ':
                        _state = State.Ground;
                        Control(c);
                        break;
                    default:
                        _state = State.Ground;
                        if (c == 'c') ResetStyle(); // RIS
                        break;
                }
                break;

            case State.EscapeIntermediate:
                if (c < ' ')
                {
                    _state = State.Ground;
                    Control(c);
                }
                else if (c > '/')
                {
                    _state = State.Ground;
                }
                break;

            case State.Csi:
                if (c is >= '@' and <= '~')
                {
                    _state = State.Ground;
                    DispatchCsi(c);
                }
                else if (c is >= ' ' and <= '?')
                {
                    if (_sequence.Length < Options.MaxSequenceLength) _sequence.Append(c);
                    else _state = State.Ground; // abandon
                }
                else
                {
                    // Control character or garbage inside CSI: abandon the sequence.
                    _state = State.Ground;
                    if (c < ' ') Control(c);
                }
                break;

            case State.Osc:
                if (c == '\a' || c == '\x9C')
                {
                    _state = State.Ground;
                    DispatchOsc();
                }
                else if (c == '\x1B')
                {
                    _state = State.OscEscape;
                }
                else if (_sequence.Length < Options.MaxSequenceLength)
                {
                    _sequence.Append(c);
                }
                else
                {
                    _state = State.IgnoredString;
                }
                break;

            case State.OscEscape:
                DispatchOsc();
                if (c == '\\') _state = State.Ground;
                else
                {
                    _state = State.Escape;
                    Sequence(c);
                }
                break;

            case State.IgnoredString:
                if (c == '\a' || c == '\x9C') _state = State.Ground;
                else if (c == '\x1B') _state = State.IgnoredStringEscape;
                break;

            case State.IgnoredStringEscape:
                if (c == '\\') _state = State.Ground;
                else
                {
                    _state = State.Escape;
                    Sequence(c);
                }
                break;
        }
    }

    private void DispatchCsi(char final)
    {
        var p = _sequence.ToString().AsSpan();
        var isPrivate = p.Length > 0 && p[0] is '?' or '<' or '=' or '>';
        var hasIntermediate = p.IndexOfAnyInRange(' ', '/') >= 0;
        if (isPrivate || hasIntermediate) return;

        switch (final)
        {
            case 'm':
                _sgr.Apply(p);
                _style = _sgr.Resolve(Options);
                break;
            case 'z':
                _sink.LineMode(int.TryParse(p, out var mode) ? mode : 0);
                break;
            // Cursor movement, erase, scroll regions etc. are meaningless in a scrollback view.
        }
    }

    private void DispatchOsc()
    {
        var s = _sequence.ToString();
        _sequence.Clear();
        // OSC 8 ; params ; URI — hyperlink start (empty URI ends it).
        if (!s.StartsWith("8;", StringComparison.Ordinal)) return;
        var uriStart = s.IndexOf(';', 2);
        if (uriStart < 0) return;
        var uri = s[(uriStart + 1)..];
        _sgr.Link = uri.Length == 0 ? null : uri;
        _style = _sgr.Resolve(Options);
    }

    /// <summary>Parses a complete piece of text into lines (a trailing partial line is included).</summary>
    public static List<StyledLine> ParseLines(string text, AnsiParserOptions? options = null, bool localLines = false, TimeProvider? time = null)
    {
        var parser = new AnsiParser(options, localLines, time);
        var lines = new List<StyledLine>();
        parser.LineCompleted += lines.Add;
        parser.Feed(text);
        if (parser.HasPartialLine) lines.Add(parser.TakePartialLine());
        return lines;
    }
}
