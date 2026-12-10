using System.Globalization;
using System.Text;
using AzMud.Client.Ansi;
using AzMud.Core.Text;

namespace AzMud.Client.Mxp;

/// <summary>
/// MXP (MUD eXtension Protocol) interpreter, following the zuggsoft MXP 1.0 specification as implemented by
/// zMUD/cMUD. Sits in the text pipeline between ANSI escape parsing and line assembly: attach it with
/// <see cref="AnsiParser.Mxp"/>.
/// </summary>
/// <remarks>
/// <para><b>Modes.</b> <c>ESC[0z</c> open line, <c>1z</c> secure line, <c>2z</c> locked line (all revert to the
/// default mode at the next newline); <c>3z</c> reset (closes all tags, default = open); <c>4z</c> temporary secure
/// mode for the next tag; <c>5z/6z/7z</c> lock open/secure/locked mode (becomes the default); <c>10z/11z/12z</c>
/// room name / description / exits line; <c>19z</c> welcome text; <c>20z</c>–<c>99z</c> apply the custom element
/// defined with that TAG number to the line. Open tags (formatting) are allowed in every mode but locked; secure
/// tags only in secure mode. Tags opened in open mode are closed automatically at the end of the line.</para>
/// <para><b>Robustness.</b> Text is never lost: a malformed tag, an unknown tag, or a secure tag outside secure mode
/// is displayed literally, as is an unknown entity.</para>
/// <para>Links from &lt;SEND&gt;/&lt;A&gt; are stored in <see cref="TextStyle.Link"/> using the <see cref="MxpLink"/> encoding.
/// Not thread-safe.</para>
/// </remarks>
public sealed class MxpProcessor : ITextSink
{
    private enum Scan : byte { Text, TagStart, Tag, Entity }

    private enum EntryKind : byte { Style, Send, Url, Exit, Paragraph, Dest, Var, Room, Custom }

    private readonly MxpOptions _options;
    private readonly List<Entry> _stack = new();
    private readonly Dictionary<string, MxpElementDefinition> _elements = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _entities = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _privateEntities = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, LineAssembler> _windows = new(StringComparer.OrdinalIgnoreCase);
    private readonly StringBuilder _buffer = new();
    private readonly StringBuilder _run = new();

    private LineAssembler? _main;
    private Scan _scan;
    private char _quote;
    private TextStyle _markupStyle = TextStyle.Default; // ANSI style where a tag/entity began (for literal fallback)
    private TextStyle _lastAnsi = TextStyle.Default;
    private MxpMode _defaultMode = MxpMode.Open;
    private MxpMode _lineMode = MxpMode.Open;
    private bool _tempSecure;
    private bool _ignoreNextNewline;
    private bool _paragraph;
    private Entry? _lineTag;
    private Entry? _owner; // custom element whose definition is being expanded
    private bool _markupOnLine; // an MXP tag was processed since the last newline from the MUD
    private bool _textOnLine;   // visible text reached the main output since the last line break
    private MxpLineTagOptions? _lineOverride; // the user's properties of this line's tag (20–99)
    private string? _frameRedirect; // <FRAME name REDIRECT>: the frame the MUD's text goes to (null: the main output)
    private readonly List<string?> _redirects = new(); // the earlier redirects, for <FRAME _previous REDIRECT>

    public MxpProcessor(MxpOptions? options = null) => _options = options ?? new MxpOptions();

    /// <summary>Text the client must send to the MUD in reply (&lt;VERSION&gt;, &lt;SUPPORT&gt;). Send it followed by a newline.</summary>
    public event Action<string>? Reply;

    /// <summary>A tag for the UI: IMAGE, GAUGE, STAT, FRAME, DEST, RELOCATE, USER, PASSWORD.</summary>
    public event Action<MxpTagEventArgs>? TagReceived;

    /// <summary>Room information from &lt;RName&gt;/&lt;RDesc&gt;/&lt;RExits&gt;/&lt;RNum&gt;, FLAG=Room* elements or ESC[10–12z lines.</summary>
    public event Action<MxpRoomInfoKind, string>? RoomInfo;

    /// <summary>A client variable should be set: &lt;VAR&gt; content or an element with FLAG="set name".</summary>
    public event Action<string, string>? VariableSet;

    public event Action<MxpEntityChange>? EntityChanged;

    /// <summary>&lt;EXPIRE name&gt;: links created with that expire name should stop working (null = all MXP links).</summary>
    public event Action<string?>? LinksExpired;

    /// <summary>&lt;SOUND&gt; / &lt;MUSIC&gt;.</summary>
    public event Action<MediaRequest>? MediaRequested;

    /// <summary>A line of text addressed to another window by &lt;DEST name&gt;.</summary>
    public event Action<string, StyledLine>? WindowLine;

    /// <summary>Text flagged FLAG=Prompt by a custom element.</summary>
    public event Action<string>? PromptText;

    /// <summary>
    /// An element was closed (or an empty element was used), with its attributes and plain-text content. This is the
    /// hook for cMUD-style MXP triggers (#MXPTRIG), which fire on the closing tag.
    /// </summary>
    public event Action<MxpElementEventArgs>? ElementClosed;

    /// <summary>
    /// An element is being opened, before it is acted on: cMUD's "Prompt|NoCr" MXP triggers, whose script may change the
    /// tag's arguments (<c>%mxp.fore=Blue</c>). <see cref="MxpElementEventArgs.Attributes"/> is the tag's own
    /// (mutable) dictionary, so changes made to it are what the element uses; the text is empty.
    /// </summary>
    public event Action<MxpElementEventArgs>? ElementOpening;

    /// <summary>The MUD sent &lt;MXP OFF&gt;.</summary>
    public event Action? Disabled;

    /// <summary>Diagnostics about malformed input (the text itself is still displayed).</summary>
    public event Action<string>? Diagnostic;

    /// <summary>The mode in effect for the current line.</summary>
    public MxpMode Mode => _lineMode;

    public MxpMode DefaultMode => _defaultMode;

    /// <summary>
    /// Pueblo emulation (cMUD's Pueblo subset in its MXP engine; help, "Pueblo Emulation"), turned on when the MUD says it
    /// is Pueblo-enhanced: <c>&lt;/xch_mudtext&gt;</c> (or <c>&lt;IMG xch_mode=html&gt;</c>) starts HTML, which is read in
    /// secure mode, and <c>&lt;xch_mudtext&gt;</c> (<c>xch_mode=text</c>) goes back to plain text; <c>&lt;A xch_cmd=..
    /// xch_hint=..&gt;</c> is an MXP <c>&lt;SEND&gt;</c> link; <c>&lt;IMG SRC=.. ISMAP&gt;</c> an <c>&lt;IMAGE&gt;</c>;
    /// <c>&lt;FONT fgcolor bgcolor&gt;</c> colours; <c>&lt;xch_pane&gt;</c> a <c>&lt;FRAME&gt;</c> (when
    /// <see cref="PuebloPopups"/> allows it); <c>&lt;xch_page&gt;</c> is ignored.
    /// </summary>
    public bool Pueblo { get; set; }

    /// <summary>cMUD's <c>PuebloPopup</c>: Pueblo's <c>&lt;xch_pane&gt;</c> may open windows (frames).</summary>
    public bool PuebloPopups { get; set; } = true;

    /// <summary>Entities defined by the MUD (excluding the standard HTML ones).</summary>
    public IReadOnlyDictionary<string, string> Entities => _entities;

    /// <summary>Names of custom elements defined by the MUD.</summary>
    public IReadOnlyCollection<string> ElementNames => _elements.Keys;

    /// <summary>
    /// cMUD's MXP Elements page: the elements the MUD defined (with their definitions) and the built-in ones, in that
    /// order, each by name.
    /// </summary>
    public IReadOnlyList<MxpElementSummary> DescribeElements()
    {
        var list = new List<MxpElementSummary>();
        foreach (var d in _elements.Values.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            list.Add(new MxpElementSummary(d.Name, MxpElementOrigin.Mud, d.Open, d.Empty,
                string.Join(' ', d.Attributes.Select(a => a.Default.Length > 0 ? $"{a.Name}={a.Default}" : a.Name)), d.Definition, d.LineTag, d.Flag));
        foreach (var name in MxpElementInfo.SupportedNames)
        {
            if (_elements.ContainsKey(name) || MxpElementInfo.Find(name) is not { } info) continue;
            list.Add(new MxpElementSummary(info.Name, MxpElementOrigin.System, info.Open, info.Empty,
                string.Join(' ', info.Attributes.Concat(info.Flags.Where(f => !info.Attributes.Contains(f)))), null, null, null));
        }
        return list;
    }

    /// <summary>
    /// cMUD's MXP Entities page: the entities the MUD defined (a PRIVATE one's value is not shown) and the standard ones.
    /// </summary>
    public IReadOnlyList<MxpEntitySummary> DescribeEntities()
    {
        var list = new List<MxpEntitySummary>();
        foreach (var (name, value) in _entities.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
            list.Add(new MxpEntitySummary(name, _privateEntities.Contains(name) ? null : value, MxpElementOrigin.Mud, _privateEntities.Contains(name)));
        foreach (var (name, value) in new[] { ("lt", "<"), ("gt", ">"), ("amp", "&"), ("quot", "\""), ("apos", "'"), ("nbsp", " ") })
            list.Add(new MxpEntitySummary(name, value, MxpElementOrigin.System, false));
        return list;
    }

    /// <summary>Style version announced by the MUD with &lt;VERSION n&gt;, if any.</summary>
    public string? StyleVersion { get; private set; }

    /// <summary>Names of open elements, outermost first (for diagnostics / tests).</summary>
    public IReadOnlyList<string> OpenElements => _stack.Select(e => e.Name).ToList();

    internal void Attach(LineAssembler main) => _main = main;

    internal void Detach() => _main = null;

    /// <summary>Closes all elements and returns to open mode, forgetting definitions (e.g. on reconnect).</summary>
    public void Reset(bool clearDefinitions = true)
    {
        FlushLiteral();
        CloseAll();
        _defaultMode = _lineMode = MxpMode.Open;
        _tempSecure = _ignoreNextNewline = _paragraph = false;
        _lineTag = null;
        _lineOverride = null;
        _frameRedirect = null;
        _redirects.Clear();
        if (!clearDefinitions) return;
        _elements.Clear();
        _entities.Clear();
        _privateEntities.Clear();
        _windows.Clear();
    }

    // ------------------------------------------------------------------ ITextSink

    void ITextSink.Text(ReadOnlySpan<char> text, TextStyle style)
    {
        _lastAnsi = style;
        foreach (var c in text) Char(c, style);
        FlushRun(style);
    }

    void ITextSink.LineBreak()
    {
        FlushRun(_lastAnsi);
        FlushLiteral();
        if (_ignoreNextNewline)
        {
            _ignoreNextNewline = false;
            return;
        }
        if (_paragraph)
        {
            Emit(" ", _lastAnsi);
            return;
        }

        CloseForNewline();
        var markupOnly = _options.SuppressMarkupOnlyLines && _markupOnLine && !_textOnLine
                         && (CurrentWindow is { } lineWindow ? _frameRedirect is not null && Window(lineWindow).IsEmpty : _main is { IsEmpty: true });
        if (!markupOnly) OutputLineBreak();
        _lineOverride = null;
        _markupOnLine = false;
        _lineMode = _defaultMode;
        _tempSecure = false;
    }

    void ITextSink.Backspace()
    {
        FlushRun(_lastAnsi);
        if (_scan != Scan.Text)
        {
            if (_buffer.Length > 0) _buffer.Length--;
            else _scan = Scan.Text;
            return;
        }
        if (CurrentWindow is { } w) Window(w).Backspace();
        else _main?.Backspace();
    }

    void ITextSink.LineMode(int mode)
    {
        FlushRun(_lastAnsi);
        FlushLiteral();
        switch (mode)
        {
            case 0: _lineMode = MxpMode.Open; break;
            case 1: _lineMode = MxpMode.Secure; break;
            case 2: _lineMode = MxpMode.Locked; break;
            case 3:
                CloseAll();
                _defaultMode = _lineMode = MxpMode.Open;
                _paragraph = _ignoreNextNewline = false;
                break;
            case 4: _tempSecure = true; break;
            case 5: _defaultMode = _lineMode = MxpMode.Open; break;
            case 6: _defaultMode = _lineMode = MxpMode.Secure; break;
            case 7: _defaultMode = _lineMode = MxpMode.Locked; break;
            case 10 or 11 or 12:
                _lineMode = MxpMode.Secure;
                OpenLineTag(new Entry(mode switch { 10 => "RNAME", 11 => "RDESC", _ => "REXITS" }, EntryKind.Room)
                {
                    Room = mode switch { 10 => MxpRoomInfoKind.Name, 11 => MxpRoomInfoKind.Description, _ => MxpRoomInfoKind.Exits },
                    Capture = new StringBuilder(),
                    Secure = true,
                });
                break;
            case 19:
                _lineMode = MxpMode.Secure; // welcome text: nothing special to do
                break;
            case >= 20 and <= 99:
                _lineMode = MxpMode.Secure;
                // cMUD's MXP Tags page: a tag switched off shows the line normally; else its gag, colours and window apply.
                var lineOptions = _options.Display?.LineTag(mode);
                if (lineOptions is { Enabled: false }) break;
                _lineOverride = lineOptions;
                var def = _elements.Values.FirstOrDefault(d => d.LineTag == mode);
                if (def is not null) OpenCustom(def, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), secure: true, lineTag: true);
                break;
            default:
                Diagnostic?.Invoke($"Unknown MXP line mode {mode}");
                break;
        }
    }

    // ------------------------------------------------------------------ scanning

    private void Char(char c, TextStyle style)
    {
        switch (_scan)
        {
            case Scan.Text:
                if (_tempSecure && c != '<') _tempSecure = false;
                if (_lineMode == MxpMode.Locked && !_tempSecure)
                {
                    _run.Append(c);
                }
                else if (c == '<')
                {
                    FlushRun(style);
                    _markupStyle = style;
                    _buffer.Clear();
                    _quote = '\0';
                    _scan = Scan.TagStart;
                }
                else if (c == '&')
                {
                    FlushRun(style);
                    _markupStyle = style;
                    _buffer.Clear();
                    _scan = Scan.Entity;
                }
                else
                {
                    _run.Append(c);
                }
                break;

            case Scan.TagStart:
                if (char.IsAsciiLetter(c) || c is '/' or '!')
                {
                    _buffer.Append(c);
                    _scan = Scan.Tag;
                }
                else
                {
                    // "<" not starting a tag (e.g. "a < b", "<100hp>"): literal.
                    _scan = Scan.Text;
                    _tempSecure = false;
                    Emit("<", _markupStyle);
                    Char(c, style);
                }
                break;

            case Scan.Tag:
                if (_quote != '\0')
                {
                    if (c == _quote) _quote = '\0';
                    _buffer.Append(c);
                }
                else if (c == '>' && !IsOpenComment())
                {
                    _scan = Scan.Text;
                    var raw = _buffer.ToString();
                    _buffer.Clear();
                    HandleTag(raw);
                }
                else
                {
                    if (c is '"' or '\'' && !IsComment()) _quote = c;
                    _buffer.Append(c);
                }
                if (_buffer.Length > _options.MaxTagLength)
                {
                    Diagnostic?.Invoke("MXP tag too long; shown as text");
                    FlushLiteral();
                }
                break;

            case Scan.Entity:
                if (c == ';' && _buffer.Length > 0)
                {
                    _scan = Scan.Text;
                    var name = _buffer.ToString();
                    _buffer.Clear();
                    var value = ResolveEntity(name);
                    Emit(value ?? "&" + name + ";", _markupStyle);
                }
                else if ((char.IsAsciiLetterOrDigit(c) || c is '#' or '_' or '-' or '.') && _buffer.Length < 32
                         && (_buffer.Length > 0 || char.IsAsciiLetter(c) || c == '#'))
                {
                    _buffer.Append(c);
                }
                else
                {
                    FlushLiteral();
                    Char(c, style);
                }
                break;
        }
    }

    private bool IsComment() => _buffer.Length >= 3 && _buffer[0] == '!' && _buffer[1] == '-' && _buffer[2] == '-';

    /// <summary>Inside "&lt;!-- ... " but not yet at "--": a '&gt;' does not end the comment.</summary>
    private bool IsOpenComment() =>
        IsComment() && !(_buffer.Length >= 5 && _buffer[^1] == '-' && _buffer[^2] == '-');

    /// <summary>Emits an unfinished tag or entity as literal text.</summary>
    private void FlushLiteral()
    {
        switch (_scan)
        {
            case Scan.TagStart:
                Emit("<", _markupStyle);
                break;
            case Scan.Tag:
                Emit("<" + _buffer, _markupStyle);
                break;
            case Scan.Entity:
                Emit("&" + _buffer, _markupStyle);
                break;
        }
        _buffer.Clear();
        _scan = Scan.Text;
        _quote = '\0';
    }

    private void FlushRun(TextStyle style)
    {
        if (_run.Length == 0) return;
        var s = _run.ToString();
        _run.Clear();
        Emit(s, style);
    }

    // ------------------------------------------------------------------ output routing

    /// <summary>Emits text with the current element styles applied.</summary>
    private void Emit(string text, TextStyle ansiStyle)
    {
        if (text.Length == 0) return;
        foreach (var e in _stack)
        {
            e.Capture?.Append(text);
            e.Text?.Append(text);
        }
        var style = ansiStyle;
        foreach (var e in _stack) style = e.Style.Apply(style, _options.Palette);
        if (_lineOverride is { } o && (o.Foreground is not null || o.Background is not null))
            style = style with { Foreground = o.Foreground ?? style.Foreground, Background = o.Background ?? style.Background };
        Route(text, style);
    }

    /// <summary>
    /// &lt;IMAGE&gt;: an <see cref="InlineImage.Placeholder"/> in the text, where the display draws the image (in the
    /// element styles, so an image inside &lt;SEND&gt; is a link). Captures (&lt;VAR&gt;, room tags) do not get it.
    /// </summary>
    private void EmitImage(IReadOnlyDictionary<string, string> a)
    {
        var file = Decode(a.GetValueOrDefault("fname"))?.Trim() ?? "";
        var url = Decode(a.GetValueOrDefault("url"))?.Trim();
        if (file.Length == 0 && string.IsNullOrEmpty(url)) return;
        // Some MUDs advertise the PKUXKX fullme captcha with an <IMAGE> tag. Leave it out entirely (no placeholder,
        // no download) so it cannot be mistaken for a normal picture; #PKU_FULLME remains the way to show it.
        if (_options.BypassPkuxkxImage && url is not null &&
            url.Contains("fullme", StringComparison.OrdinalIgnoreCase) &&
            url.Contains("zmud", StringComparison.OrdinalIgnoreCase)) return;
        static int? Pixels(string? v) => int.TryParse(v?.Trim().TrimEnd('p', 'x', 'P', 'X'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0 ? Math.Min(n, 4096) : null;
        var image = new InlineImage(file, string.IsNullOrEmpty(url) ? null : url, a.GetValueOrDefault("t") is { Length: > 0 } t ? t.Trim() : null)
        {
            Width = Pixels(a.GetValueOrDefault("w")),
            Height = Pixels(a.GetValueOrDefault("h")),
            MaxHeight = Pixels(a.GetValueOrDefault("hmax")),
            HSpace = Pixels(a.GetValueOrDefault("hspace")) ?? 0,
            VSpace = Pixels(a.GetValueOrDefault("vspace")) ?? 0,
            Align = a.GetValueOrDefault("align")?.Trim().ToLowerInvariant() is { Length: > 0 } align ? align : null,
            IsMap = a.ContainsKey("ismap"),
        };
        var style = _markupStyle;
        foreach (var e in _stack) style = e.Style.Apply(style, _options.Palette);
        Route(InlineImage.Placeholder.ToString(), style with { Image = image });
    }

    /// <summary>Sends styled text to the innermost deferred element, the current window, or the main output.</summary>
    private void Route(string text, TextStyle style)
    {
        for (var i = _stack.Count - 1; i >= 0; i--)
        {
            var e = _stack[i];
            if (e.Deferred is not null)
            {
                e.Deferred.Add((text, style));
                return;
            }
            if (e.Kind == EntryKind.Dest)
            {
                Window(e.Window!).Text(text, style);
                return;
            }
        }
        if (_lineOverride is { Gag: true }) return; // a gagged line tag (cMUD's MXP Tags page)
        if ((_lineOverride?.Window ?? _frameRedirect) is { } window)
        {
            Window(window).Text(text, style);
            return;
        }
        _textOnLine = true;
        _main?.Text(text, style);
    }

    private string? CurrentWindow
    {
        get
        {
            for (var i = _stack.Count - 1; i >= 0; i--)
                if (_stack[i].Kind == EntryKind.Dest) return _stack[i].Window;
            return _lineOverride?.Window ?? _frameRedirect;
        }
    }

    private void OutputLineBreak()
    {
        if (_lineOverride is { Gag: true } && CurrentWindow is null) return;
        if (CurrentWindow is { } w)
        {
            Window(w).LineBreak();
            return;
        }
        _textOnLine = false;
        _main?.LineBreak();
    }

    private LineAssembler Window(string name)
    {
        if (!_windows.TryGetValue(name, out var w))
        {
            w = new LineAssembler(local: false, TimeProvider.System, 32 * 1024);
            w.LineCompleted += line => WindowLine?.Invoke(name, line);
            _windows[name] = w;
        }
        return w;
    }

    // ------------------------------------------------------------------ tags

    private void HandleTag(string raw)
    {
        var secure = _lineMode == MxpMode.Secure || _tempSecure || _owner is not null;
        _tempSecure = false;

        if (raw.StartsWith("!--", StringComparison.Ordinal))
        {
            _markupOnLine = true;
            return; // comment
        }

        var tag = MxpTag.Parse(raw);
        if (tag is null)
        {
            Diagnostic?.Invoke($"Malformed MXP tag <{raw}>");
            Literal(raw);
            return;
        }

        _markupOnLine = true; // a literal fallback emits text, which counts as visible text
        if (_options.Display is { } display)
        {
            // MXPDebug: the tag as received, in the output (the interpretation still happens).
            if (display.ShowTags && _owner is null) Route("<" + raw + ">", display.DebugStyle);
            // An element switched off (cMUD's Elements page): the tag is ignored, its content is plain text.
            if (_owner is null && display.IsDisabled(tag.Name)) return;
        }
        if (Pueblo && PuebloTag(tag, secure)) return;
        if (tag.IsClosing) Close(tag, raw, secure);
        else Open(tag, raw, secure);
    }

    /// <summary>Pueblo's own tags (see <see cref="Pueblo"/>); false for the tags MXP reads.</summary>
    private bool PuebloTag(MxpTag tag, bool secure)
    {
        switch (tag.Name.ToUpperInvariant())
        {
            case "XCH_MUDTEXT":
                // </xch_mudtext> starts Pueblo HTML; <xch_mudtext> goes back to the MUD's plain text.
                PuebloHtml(!tag.IsClosing);
                return true;
            case "XCH_PAGE":
                return true; // Pueblo's page commands (clear, ...): ignored, as cMUD does
            case "IMG" when !tag.IsClosing:
            {
                var a = tag.Resolve(["src", "alt"], ["ismap"]);
                switch (a.GetValueOrDefault("xch_mode")?.Trim().ToLowerInvariant())
                {
                    case "html" or "purehtml": PuebloHtml(false); break;
                    case "text": PuebloHtml(true); break;
                }
                if (!secure || a.GetValueOrDefault("src")?.Trim() is not { Length: > 0 } src) return true;
                var slash = src.LastIndexOf('/');
                var isUrl = src.Contains("://", StringComparison.Ordinal);
                var image = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["fname"] = isUrl ? src[(slash + 1)..] : src,
                };
                if (isUrl) image["url"] = src[..(slash + 1)];
                foreach (var (from, to) in new[] { ("width", "w"), ("height", "h"), ("hspace", "hspace"), ("vspace", "vspace"), ("align", "align") })
                    if (a.TryGetValue(from, out var v)) image[to] = v;
                if (a.ContainsKey("ismap")) image["ismap"] = "";
                EmitImage(image);
                return true;
            }
            case "XCH_PANE" when !tag.IsClosing:
            {
                if (!secure || !PuebloPopups) return true;
                var a = tag.Resolve(["name", "action"], []);
                var frame = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["name"] = a.GetValueOrDefault("name") ?? "",
                    ["action"] = a.GetValueOrDefault("action") ?? "open",
                };
                if (a.TryGetValue("title", out var title)) frame["title"] = title;
                if (a.ContainsKey("internal")) frame["internal"] = "";
                Frame(frame);
                TagReceived?.Invoke(new MxpTagEventArgs("FRAME", frame));
                return true;
            }
        }
        return false;
    }

    /// <summary>Pueblo's text modes: HTML is read as MXP's secure mode, the MUD's plain text as open mode.</summary>
    private void PuebloHtml(bool plain)
    {
        _defaultMode = _lineMode = plain ? MxpMode.Open : MxpMode.Secure;
        _markupOnLine = true;
    }

    private void Literal(string raw) => Emit("<" + raw + ">", _markupStyle);

    /// <summary>The frame the MUD's text is redirected to (&lt;FRAME name REDIRECT&gt;), or null for the main output.</summary>
    public string? RedirectFrame => _frameRedirect;

    /// <summary>
    /// &lt;FRAME Name Action=OPEN|CLOSE|REDIRECT&gt;: REDIRECT sends the text that follows to the frame (<c>_top</c> back
    /// to the main output, <c>_previous</c> to the frame before) until another redirect; closing the frame text goes to
    /// ends it. Opening and closing the frame itself is the UI's (the tag is passed on).
    /// </summary>
    private void Frame(Dictionary<string, string> a)
    {
        var name = a.GetValueOrDefault("name")?.Trim();
        var action = a.GetValueOrDefault("action")?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(name)) return;
        FlushRun(_lastAnsi);
        switch (action)
        {
            case "redirect":
                if (name.Equals("_previous", StringComparison.OrdinalIgnoreCase))
                {
                    var previous = _redirects.Count > 0 ? _redirects[^1] : null;
                    if (_redirects.Count > 0) _redirects.RemoveAt(_redirects.Count - 1);
                    _frameRedirect = previous;
                    break;
                }
                _redirects.Add(_frameRedirect);
                if (_redirects.Count > 32) _redirects.RemoveAt(0);
                _frameRedirect = name.Equals("_top", StringComparison.OrdinalIgnoreCase) ? null : name;
                break;
            case "close":
                if (string.Equals(_frameRedirect, name, StringComparison.OrdinalIgnoreCase)) _frameRedirect = null;
                _redirects.RemoveAll(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));
                break;
        }
    }

    private bool Allowed(string name, bool secure)
    {
        if (secure || _options.Loose) return true;
        if (_elements.TryGetValue(name, out var def)) return def.Open;
        return MxpElementInfo.Find(name)?.Open ?? false;
    }

    private void Open(MxpTag tag, string raw, bool secure)
    {
        var name = tag.Name;
        var def = _elements.GetValueOrDefault(name);
        var info = def is null ? MxpElementInfo.Find(name) : null;
        if (def is null && info is null)
        {
            Literal(raw); // unknown tag: not markup
            return;
        }
        if (!Allowed(name, secure))
        {
            Literal(raw);
            return;
        }

        if (def is not null)
        {
            var values = ResolveCustomAttributes(def, tag);
            ElementOpening?.Invoke(new MxpElementEventArgs(name, values, ""));
            OpenCustom(def, values, secure, lineTag: false);
            return;
        }

        var a = tag.Resolve(info!.Attributes, info.Flags);
        ElementOpening?.Invoke(new MxpElementEventArgs(name, a, ""));
        switch (name)
        {
            case "B" or "BOLD" or "STRONG" or "H1" or "H2" or "H3" or "H4" or "H5" or "H6":
                Push(new Entry(name, EntryKind.Style) { Style = new MxpStyle(Add: TextAttributes.Bold) }, secure);
                break;
            case "I" or "ITALIC" or "EM":
                Push(new Entry(name, EntryKind.Style) { Style = new MxpStyle(Add: TextAttributes.Italic) }, secure);
                break;
            case "U" or "UNDERLINE":
                Push(new Entry(name, EntryKind.Style) { Style = new MxpStyle(Add: TextAttributes.Underline) }, secure);
                break;
            case "S" or "STRIKEOUT" or "STRIKE":
                Push(new Entry(name, EntryKind.Style) { Style = new MxpStyle(Add: TextAttributes.Strikethrough) }, secure);
                break;
            case "H" or "HIGH":
                Push(new Entry(name, EntryKind.Style) { Style = new MxpStyle(High: true) }, secure);
                break;
            case "C" or "COLOR":
                Push(new Entry(name, EntryKind.Style) { Style = ColorStyle(a.GetValueOrDefault("fore"), a.GetValueOrDefault("back")) }, secure);
                break;
            case "FONT":
                // Pueblo's FONT has fgcolor and bgcolor (cMUD supports them beside MXP's color and back).
                Push(new Entry(name, EntryKind.Style)
                {
                    Style = ColorStyle(a.GetValueOrDefault("color") ?? (Pueblo ? a.GetValueOrDefault("fgcolor") : null),
                        a.GetValueOrDefault("back") ?? (Pueblo ? a.GetValueOrDefault("bgcolor") : null)),
                }, secure);
                break;
            case "SMALL" or "TT":
                Push(new Entry(name, EntryKind.Style), secure);
                break;
            case "P":
                _paragraph = true;
                Push(new Entry(name, EntryKind.Paragraph), secure);
                break;
            case "BR":
                MaterializeDeferred();
                OutputLineBreak();
                break;
            case "SBR":
                Emit(" ", _markupStyle);
                break;
            case "NOBR":
                _ignoreNextNewline = true;
                break;
            case "HR":
                if (_main is { IsEmpty: false }) OutputLineBreak();
                Emit(new string('─', 40), _markupStyle);
                OutputLineBreak();
                break;

            case "SEND":
            {
                var href = Decode(a.GetValueOrDefault("href"));
                var entry = new Entry(name, EntryKind.Send) { Attributes = a };
                if (string.IsNullOrEmpty(href) || href.Contains("&text;", StringComparison.OrdinalIgnoreCase)) entry.Deferred = new();
                else entry.Style = LinkStyle(SendLink(href, Decode(a.GetValueOrDefault("hint")), a.ContainsKey("prompt"), a.GetValueOrDefault("expire")));
                Push(entry, secure);
                break;
            }
            case "A" when Pueblo && a.GetValueOrDefault("xch_cmd") is { Length: > 0 } xchCmd:
                // Pueblo: <A xch_cmd="look" xch_hint="Look around"> is MXP's <SEND href="look" hint="Look around">.
                Push(new Entry(name, EntryKind.Send)
                {
                    Attributes = a,
                    Style = LinkStyle(SendLink(Decode(xchCmd)!, Decode(a.GetValueOrDefault("xch_hint") ?? a.GetValueOrDefault("hint")), false, null)),
                }, secure);
                break;
            case "A":
            {
                var href = Decode(a.GetValueOrDefault("href"));
                var entry = new Entry(name, EntryKind.Url) { Attributes = a };
                if (string.IsNullOrEmpty(href)) entry.Deferred = new();
                else entry.Style = LinkStyle(MxpLink.ForUrl(href, Decode(a.GetValueOrDefault("hint") ?? (Pueblo ? a.GetValueOrDefault("xch_hint") : null)),
                    a.GetValueOrDefault("expire")).Format());
                Push(entry, secure);
                break;
            }
            case "EX":
                Push(new Entry(name, EntryKind.Exit) { Attributes = a, Deferred = new() }, secure);
                break;

            case "EXPIRE":
                LinksExpired?.Invoke(a.TryGetValue("name", out var expire) && expire.Length > 0 ? expire : null);
                break;
            case "VERSION":
                if (a.TryGetValue("styleversion", out var sv) && sv.Length > 0) StyleVersion = sv;
                else Reply?.Invoke($"\x1B[1z<VERSION MXP=1.0 CLIENT={_options.ClientName} VERSION={_options.ClientVersion}>");
                break;
            case "SUPPORT":
                Reply?.Invoke("\x1B[1z<SUPPORTS " + SupportsList(tag) + ">");
                break;
            case "SOUND" or "MUSIC":
                MediaRequested?.Invoke(MediaRequest.FromParameters(
                    name == "SOUND" ? MediaKind.Sound : MediaKind.Music, a.GetValueOrDefault("fname") ?? "", a));
                break;
            case "FRAME":
                Frame(a);
                TagReceived?.Invoke(new MxpTagEventArgs(name, a));
                break;
            case "IMAGE":
                TagReceived?.Invoke(new MxpTagEventArgs(name, a));
                EmitImage(a);
                break;
            case "USER" or "PASSWORD" or "GAUGE" or "STAT" or "RELOCATE":
                TagReceived?.Invoke(new MxpTagEventArgs(name, a));
                break;
            case "DEST":
            {
                var window = a.GetValueOrDefault("name");
                if (string.IsNullOrEmpty(window))
                {
                    Literal(raw);
                    break;
                }
                TagReceived?.Invoke(new MxpTagEventArgs(name, a));
                Push(new Entry(name, EntryKind.Dest) { Window = window, Attributes = a }, secure);
                break;
            }
            case "VAR" or "V":
            {
                var varName = a.GetValueOrDefault("name");
                if (string.IsNullOrEmpty(varName))
                {
                    Literal(raw);
                    break;
                }
                Push(new Entry(name, EntryKind.Var) { Attributes = a, Capture = new StringBuilder() }, secure);
                break;
            }
            case "RNAME" or "RDESC" or "REXITS" or "RNUM":
                Push(new Entry(name, EntryKind.Room)
                {
                    Capture = new StringBuilder(),
                    Room = name switch
                    {
                        "RNAME" => MxpRoomInfoKind.Name,
                        "RDESC" => MxpRoomInfoKind.Description,
                        "REXITS" => MxpRoomInfoKind.Exits,
                        _ => MxpRoomInfoKind.Number,
                    },
                }, secure);
                break;
            case "MXP":
                if (a.ContainsKey("off")) Disabled?.Invoke();
                break;
            case "!ELEMENT" or "!EL":
                DefineElement(a, raw);
                break;
            case "!ENTITY" or "!EN":
                DefineEntity(a);
                break;
            case "!ATTLIST" or "!AT":
                if (a.TryGetValue("name", out var elName) && _elements.TryGetValue(elName, out var el))
                    el.Attributes = ParseAttributeList(a.GetValueOrDefault("att") ?? "");
                break;
            default:
                Literal(raw);
                break;
        }
    }

    private void Close(MxpTag tag, string raw, bool secure)
    {
        var index = -1;
        for (var i = _stack.Count - 1; i >= 0; i--)
        {
            if (_stack[i].Owner is null && string.Equals(_stack[i].Name, tag.Name, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            // A stray close of an element allowed in this mode is harmless markup; anything else is text.
            var known = _elements.ContainsKey(tag.Name) || MxpElementInfo.Find(tag.Name) is not null;
            if (!known || !Allowed(tag.Name, secure)) Literal(raw);
            return;
        }
        if (_stack[index].Secure && !secure && !_options.Loose)
        {
            Literal(raw); // closing a secure element requires secure mode (unless Loose MXP)
            return;
        }
        PopTo(index);
    }

    private void Push(Entry entry, bool secure)
    {
        entry.Secure = secure;
        entry.Owner ??= _owner;
        if (entry.Owner is null && entry.Capture is null && ElementClosed is not null) entry.Text = new StringBuilder();
        _stack.Add(entry);
    }

    /// <summary>Closes the entry at <paramref name="index"/> and everything opened after it.</summary>
    private void PopTo(int index)
    {
        while (_stack.Count > index)
        {
            var e = _stack[^1];
            _stack.RemoveAt(_stack.Count - 1);
            Finish(e);
        }
    }

    private void Remove(Entry entry)
    {
        // Close the entry together with the elements its definition opened (which sit above it).
        var index = _stack.IndexOf(entry);
        if (index < 0) return;
        var end = index + 1;
        while (end < _stack.Count && IsOwnedBy(_stack[end], entry)) end++;
        for (var i = end - 1; i >= index; i--)
        {
            var e = _stack[i];
            _stack.RemoveAt(i);
            Finish(e);
        }
    }

    private static bool IsOwnedBy(Entry e, Entry owner)
    {
        for (var o = e.Owner; o is not null; o = o.Owner)
            if (o == owner) return true;
        return false;
    }

    private void CloseAll()
    {
        PopTo(0);
        _paragraph = false;
        _lineTag = null;
    }

    /// <summary>
    /// Elements whose content is buffered (links whose target is their text) are not closed at the end of a line
    /// (secure tags stay open, as in cMUD); instead the link is fixed from the text so far and the buffered text is
    /// shown, so that output is never delayed past a line break.
    /// </summary>
    private void MaterializeDeferred()
    {
        for (var i = 0; i < _stack.Count; i++)
        {
            var e = _stack[i];
            if (e.Deferred is not { } buffered) continue;
            e.Deferred = null;
            var text = PlainText(buffered);
            if (e.Kind == EntryKind.Custom)
            {
                var values = new Dictionary<string, string>(e.Attributes!, StringComparer.OrdinalIgnoreCase) { ["text"] = text };
                Expand(e.Definition!, values, e);
                var start = i + 1;
                foreach (var (t, s) in buffered)
                {
                    var style = s;
                    for (var j = start; j < _stack.Count; j++)
                        if (IsOwnedBy(_stack[j], e)) style = _stack[j].Style.Apply(style, _options.Palette);
                    Route(t, style);
                }
            }
            else
            {
                e.Style = LinkStyle(DeferredLink(e, text));
                foreach (var (t, s) in buffered) Route(t, e.Style.Apply(s, _options.Palette));
            }
        }
    }

    private void CloseForNewline()
    {
        MaterializeDeferred();
        if (_lineTag is not null)
        {
            Remove(_lineTag);
            _lineTag = null;
        }
        for (var i = _stack.Count - 1; i >= 0; i--)
        {
            if (i >= _stack.Count) continue;
            var e = _stack[i];
            if (!e.Secure && e.Owner is null) Remove(e);
        }
    }

    /// <summary>Completes an element that has been removed from the stack.</summary>
    private void Finish(Entry e)
    {
        var content = e.Capture?.ToString();
        switch (e.Kind)
        {
            case EntryKind.Send or EntryKind.Url or EntryKind.Exit when e.Deferred is not null:
            {
                var style = LinkStyle(DeferredLink(e, PlainText(e.Deferred)));
                foreach (var (t, s) in e.Deferred) Route(t, style.Apply(s, _options.Palette));
                break;
            }
            case EntryKind.Custom when e.Deferred is not null:
                FinishDeferredCustom(e);
                break;
            case EntryKind.Paragraph:
                _paragraph = false;
                OutputLineBreak();
                break;
            case EntryKind.Dest:
                if (_windows.TryGetValue(e.Window!, out var w) && !w.IsEmpty) w.Complete();
                break;
            case EntryKind.Var:
            {
                var a = e.Attributes!;
                var name = a["name"];
                SetEntity(name, content ?? "", a);
                VariableSet?.Invoke(name, content ?? "");
                break;
            }
            case EntryKind.Room:
                RoomInfo?.Invoke(e.Room, (content ?? "").Trim());
                break;
        }

        if (e.Kind == EntryKind.Custom && e.Flag is { } flag && content is not null) ApplyFlag(flag, content);
        if (e.Owner is null && ElementClosed is not null)
            ElementClosed(new MxpElementEventArgs(e.Name, e.Attributes ?? EmptyAttributes, content ?? e.Text?.ToString() ?? ""));
    }

    private static readonly Dictionary<string, string> EmptyAttributes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The link of a SEND/A/EX element whose target depends on its text.</summary>
    private string DeferredLink(Entry e, string text)
    {
        var a = e.Attributes!;
        if (e.Kind == EntryKind.Url)
            return MxpLink.ForUrl(text, Decode(a.GetValueOrDefault("hint")), a.GetValueOrDefault("expire")).Format();
        var href = Decode(a.GetValueOrDefault("href"));
        href = string.IsNullOrEmpty(href) ? text : ReplaceText(href, text);
        var hint = Decode(a.GetValueOrDefault("hint"));
        return SendLink(href, hint is null ? null : ReplaceText(hint, text), a.ContainsKey("prompt"), a.GetValueOrDefault("expire"));
    }

    // ------------------------------------------------------------------ custom elements

    private void DefineElement(Dictionary<string, string> a, string raw)
    {
        if (!a.TryGetValue("name", out var name) || name.Length == 0 || name.StartsWith('!'))
        {
            Diagnostic?.Invoke($"Invalid element definition <{raw}>");
            return;
        }
        if (a.ContainsKey("delete"))
        {
            _elements.Remove(name);
            return;
        }
        var def = new MxpElementDefinition
        {
            Name = name,
            Definition = a.GetValueOrDefault("definition") ?? "",
            Attributes = ParseAttributeList(a.GetValueOrDefault("att") ?? ""),
            LineTag = a.TryGetValue("tag", out var t) && int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null,
            Flag = a.TryGetValue("flag", out var f) && f.Length > 0 ? f : null,
            Open = a.ContainsKey("open"),
            Empty = a.ContainsKey("empty"),
        };
        _elements[name] = def;
    }

    private static List<(string, string)> ParseAttributeList(string att)
    {
        var list = new List<(string, string)>();
        foreach (var token in MxpTag.Tokenize(att) ?? [])
        {
            if (token.Name is not null) list.Add((token.Name, token.Value));
            else list.Add((token.Value, ""));
        }
        return list;
    }

    private static Dictionary<string, string> ResolveCustomAttributes(MxpElementDefinition def, MxpTag tag)
    {
        var values = tag.Resolve(def.Attributes.Select(x => x.Name).ToList());
        foreach (var (n, d) in def.Attributes) values.TryAdd(n, d);
        return values;
    }

    private void OpenCustom(MxpElementDefinition def, Dictionary<string, string> values, bool secure, bool lineTag)
    {
        var entry = new Entry(def.Name, EntryKind.Custom) { Definition = def, Attributes = values, Flag = def.Flag };
        if (def.Flag is not null) entry.Capture = new StringBuilder();
        if (def.Definition.Contains("&text;", StringComparison.OrdinalIgnoreCase)) entry.Deferred = new();
        Push(entry, secure);
        if (lineTag)
        {
            if (_lineTag is not null) Remove(_lineTag);
            _lineTag = entry;
        }
        if (entry.Deferred is null) Expand(def, values, entry);
        if (def.Empty)
        {
            Remove(entry);
            if (_lineTag == entry) _lineTag = null;
        }
    }

    /// <summary>Opens the tags of an element definition, with &amp;attr; substituted, owned by <paramref name="owner"/>.</summary>
    private void Expand(MxpElementDefinition def, IReadOnlyDictionary<string, string> values, Entry owner)
    {
        var text = Substitute(def.Definition, values);
        var previousOwner = _owner;
        _owner = owner;
        try
        {
            var i = 0;
            while (i < text.Length)
            {
                var lt = text.IndexOf('<', i);
                if (lt < 0)
                {
                    Emit(DecodeText(text[i..]), _lastAnsi);
                    break;
                }
                if (lt > i) Emit(DecodeText(text[i..lt]), _lastAnsi);
                var gt = FindTagEnd(text, lt + 1);
                if (gt < 0)
                {
                    Diagnostic?.Invoke($"Unterminated tag in definition of <{def.Name}>");
                    break;
                }
                HandleTag(text[(lt + 1)..gt]);
                i = gt + 1;
            }
        }
        finally
        {
            _owner = previousOwner;
        }
    }

    private void FinishDeferredCustom(Entry e)
    {
        var content = PlainText(e.Deferred!);
        var values = new Dictionary<string, string>(e.Attributes!, StringComparer.OrdinalIgnoreCase) { ["text"] = content };
        // Re-open a placeholder owner so the definition's tags wrap the buffered content.
        var holder = new Entry(e.Name, EntryKind.Style) { Secure = true };
        _stack.Add(holder);
        Expand(e.Definition!, values, holder);
        var index = _stack.IndexOf(holder);
        foreach (var (t, s) in e.Deferred!)
        {
            var style = s;
            for (var i = index + 1; i < _stack.Count; i++) style = _stack[i].Style.Apply(style, _options.Palette);
            Route(t, style);
        }
        Remove(holder);
    }

    private void OpenLineTag(Entry entry)
    {
        if (_lineTag is not null) Remove(_lineTag);
        Push(entry, secure: true);
        _lineTag = entry;
    }

    private void ApplyFlag(string flag, string content)
    {
        var f = flag.Trim();
        switch (f.ToLowerInvariant())
        {
            case "roomname": RoomInfo?.Invoke(MxpRoomInfoKind.Name, content.Trim()); return;
            case "roomdesc": RoomInfo?.Invoke(MxpRoomInfoKind.Description, content.Trim()); return;
            case "roomexit" or "roomexits": RoomInfo?.Invoke(MxpRoomInfoKind.Exits, content.Trim()); return;
            case "roomnum": RoomInfo?.Invoke(MxpRoomInfoKind.Number, content.Trim()); return;
            case "prompt": PromptText?.Invoke(content); return;
        }
        var variable = f.StartsWith("set ", StringComparison.OrdinalIgnoreCase) ? f[4..].Trim() : f;
        if (variable.Length == 0 || variable.Contains(' ')) return;
        SetEntity(variable, content, null);
        VariableSet?.Invoke(variable, content);
    }

    // ------------------------------------------------------------------ entities

    private void DefineEntity(Dictionary<string, string> a)
    {
        if (!a.TryGetValue("name", out var name) || name.Length == 0) return;
        if (a.ContainsKey("delete"))
        {
            _privateEntities.Remove(name);
            if (_entities.Remove(name))
                EntityChanged?.Invoke(new MxpEntityChange(name, null, a.ContainsKey("private"), a.ContainsKey("publish"), a.GetValueOrDefault("desc")));
            return;
        }
        SetEntity(name, Decode(a.GetValueOrDefault("value")) ?? "", a);
    }

    private void SetEntity(string name, string value, Dictionary<string, string>? a)
    {
        var current = _entities.GetValueOrDefault(name);
        if (a is not null && a.ContainsKey("add"))
        {
            value = string.IsNullOrEmpty(current) ? value : current + "|" + value;
        }
        else if (a is not null && a.ContainsKey("remove"))
        {
            var items = (current ?? "").Split('|').ToList();
            items.RemoveAll(x => x == value);
            value = string.Join('|', items);
        }
        _entities[name] = value;
        if (a?.ContainsKey("private") == true) _privateEntities.Add(name);
        else _privateEntities.Remove(name);
        EntityChanged?.Invoke(new MxpEntityChange(name, value,
            a?.ContainsKey("private") ?? false, a?.ContainsKey("publish") ?? false, a?.GetValueOrDefault("desc")));
    }

    private string? ResolveEntity(string name)
    {
        if (name.StartsWith('#'))
        {
            var hex = name.Length > 1 && name[1] is 'x' or 'X';
            var digits = name.AsSpan(hex ? 2 : 1);
            if (int.TryParse(digits, hex ? NumberStyles.HexNumber : NumberStyles.None, CultureInfo.InvariantCulture, out var code)
                && code is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF))
                return char.ConvertFromUtf32(code);
            return null;
        }
        return name.ToLowerInvariant() switch
        {
            "lt" => "<",
            "gt" => ">",
            "amp" => "&",
            "quot" => "\"",
            "apos" => "'",
            "nbsp" => " ",
            _ => _entities.GetValueOrDefault(name),
        };
    }

    /// <summary>Decodes entities in an attribute value, leaving unknown ones (such as &amp;text;) intact.</summary>
    private string? Decode(string? value) => value is null ? null : DecodeText(value);

    private string DecodeText(string value)
    {
        if (!value.Contains('&')) return value;
        var sb = new StringBuilder(value.Length);
        var i = 0;
        while (i < value.Length)
        {
            var amp = value.IndexOf('&', i);
            var semi = amp < 0 ? -1 : value.IndexOf(';', amp + 1);
            if (amp < 0 || semi < 0 || semi - amp > 33)
            {
                sb.Append(value, i, value.Length - i);
                break;
            }
            sb.Append(value, i, amp - i);
            var name = value[(amp + 1)..semi];
            var resolved = name.Equals("text", StringComparison.OrdinalIgnoreCase) ? null : ResolveEntity(name);
            sb.Append(resolved ?? value[amp..(semi + 1)]);
            i = semi + 1;
        }
        return sb.ToString();
    }

    /// <summary>Replaces &amp;name; placeholders with attribute values (case-insensitive); others are left alone.</summary>
    private static string Substitute(string definition, IReadOnlyDictionary<string, string> values)
    {
        if (!definition.Contains('&')) return definition;
        var sb = new StringBuilder(definition.Length);
        var i = 0;
        while (i < definition.Length)
        {
            var amp = definition.IndexOf('&', i);
            var semi = amp < 0 ? -1 : definition.IndexOf(';', amp + 1);
            if (amp < 0 || semi < 0)
            {
                sb.Append(definition, i, definition.Length - i);
                break;
            }
            sb.Append(definition, i, amp - i);
            var name = definition[(amp + 1)..semi];
            sb.Append(values.TryGetValue(name, out var v) ? v : definition[amp..(semi + 1)]);
            i = semi + 1;
        }
        return sb.ToString();
    }

    private static string ReplaceText(string s, string text) => s.Replace("&text;", text, StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ helpers

    private static int FindTagEnd(string s, int start)
    {
        var quote = '\0';
        for (var i = start; i < s.Length; i++)
        {
            var c = s[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
            }
            else if (c is '"' or '\'') quote = c;
            else if (c == '>') return i;
        }
        return -1;
    }

    // An image in a link's text (<SEND><IMAGE …></SEND>) is not part of the command.
    private static string PlainText(List<(string Text, TextStyle Style)> segments) => string.Concat(segments.Where(s => s.Style.Image is null).Select(s => s.Text));

    private static MxpStyle ColorStyle(string? fore, string? back) => new(
        MxpColors.TryParse(fore, out var f) ? f : null,
        MxpColors.TryParse(back, out var b) ? b : null);

    private MxpStyle LinkStyle(string link) =>
        new(Add: _options.UnderlineLinks && _options.Display?.UnderlineLinks != false ? TextAttributes.Underline : TextAttributes.None, Link: link);

    private static string SendLink(string href, string? hint, bool prompt, string? expire)
    {
        var commands = href.Split('|');
        var hints = string.IsNullOrEmpty(hint) ? [] : hint.Split('|');
        return MxpLink.ForSend(commands, hints, prompt, expire).Format();
    }

    private string SupportsList(MxpTag tag)
    {
        var queried = tag.Attributes.Select(a => a.Value).Where(v => v.Length > 0).ToList();
        if (queried.Count == 0) return string.Join(' ', MxpElementInfo.SupportedNames.Select(n => "+" + n.ToLowerInvariant()));

        var parts = new List<string>();
        foreach (var q in queried)
        {
            var dot = q.IndexOf('.');
            var element = dot < 0 ? q : q[..dot];
            var info = MxpElementInfo.Find(element);
            if (info is null)
            {
                parts.Add("-" + q.ToLowerInvariant());
            }
            else if (dot >= 0 && q[(dot + 1)..] == "*")
            {
                parts.AddRange(info.Attributes.Select(at => $"+{element.ToLowerInvariant()}.{at}"));
            }
            else
            {
                var ok = dot < 0 || info.Attributes.Contains(q[(dot + 1)..], StringComparer.OrdinalIgnoreCase);
                parts.Add((ok ? "+" : "-") + q.ToLowerInvariant());
            }
        }
        return string.Join(' ', parts);
    }

    private sealed class Entry(string name, EntryKind kind)
    {
        public string Name { get; } = name;
        public EntryKind Kind { get; } = kind;
        public MxpStyle Style { get; set; }
        /// <summary>Opened in secure mode (survives the end of the line).</summary>
        public bool Secure { get; set; }
        /// <summary>The custom element whose definition opened this entry.</summary>
        public Entry? Owner { get; set; }
        /// <summary>Content captured as plain text (VAR, room tags, flagged elements).</summary>
        public StringBuilder? Capture { get; set; }
        /// <summary>Content buffered until the element closes (links whose target is the content).</summary>
        public List<(string Text, TextStyle Style)>? Deferred { get; set; }
        public Dictionary<string, string>? Attributes { get; set; }
        /// <summary>Plain-text content, collected for <see cref="ElementClosed"/> when there is a listener.</summary>
        public StringBuilder? Text { get; set; }
        public string? Window { get; set; }
        public MxpRoomInfoKind Room { get; set; }
        public MxpElementDefinition? Definition { get; set; }
        public string? Flag { get; set; }
    }
}
