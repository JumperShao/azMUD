using AzMud.Core.Text;

namespace AzMud.Client.Ansi;

/// <summary>
/// Graphic rendition state accumulated from SGR sequences. Colours are remembered symbolically
/// (basic index / 256 index / RGB) so that bold-as-bright can be applied when the style is resolved.
/// </summary>
internal struct SgrState
{
    private enum ColorKind : byte { Default, Basic, Indexed, Rgb }

    private readonly record struct ColorSpec(ColorKind Kind, int Index = 0, RgbColor Rgb = default)
    {
        public static readonly ColorSpec Default = new(ColorKind.Default);
    }

    private ColorSpec _fg;
    private ColorSpec _bg;
    private TextAttributes _attributes;

    public SgrState() { }

    /// <summary>OSC 8 hyperlink target, if inside a link.</summary>
    public string? Link { get; set; }

    public readonly bool IsDefault => _fg.Kind == ColorKind.Default && _bg.Kind == ColorKind.Default && _attributes == 0 && Link is null;

    public void Reset()
    {
        _fg = _bg = ColorSpec.Default;
        _attributes = TextAttributes.None;
    }

    /// <summary>Applies the parameters of a CSI … m sequence (e.g. "1;31", "38;2;10;20;30", "38:5:208").</summary>
    public void Apply(ReadOnlySpan<char> parameters)
    {
        if (parameters.IsEmpty)
        {
            Reset();
            return;
        }

        // Split into ';'-separated parameters, each possibly with ':' sub-parameters.
        Span<Range> ranges = stackalloc Range[32];
        var count = parameters.Split(ranges, ';');
        for (var i = 0; i < count; i++)
        {
            var p = parameters[ranges[i]];
            if (p.Contains(':'))
            {
                ApplyColon(p);
                continue;
            }

            var code = ParseInt(p, 0);
            switch (code)
            {
                case 38 or 48:
                    // Semicolon form: 38;5;n or 38;2;r;g;b
                    var mode = i + 1 < count ? ParseInt(parameters[ranges[i + 1]], -1) : -1;
                    if (mode == 5 && i + 2 < count)
                    {
                        SetColor(code == 38, new ColorSpec(ColorKind.Indexed, Math.Clamp(ParseInt(parameters[ranges[i + 2]], 0), 0, 255)));
                        i += 2;
                    }
                    else if (mode == 2 && i + 4 < count)
                    {
                        SetColor(code == 38, Rgb(parameters[ranges[i + 2]], parameters[ranges[i + 3]], parameters[ranges[i + 4]]));
                        i += 4;
                    }
                    else
                    {
                        i = count; // malformed: ignore the rest, as xterm does
                    }
                    break;
                default:
                    ApplySimple(code);
                    break;
            }
        }
    }

    private void ApplyColon(ReadOnlySpan<char> p)
    {
        Span<Range> sub = stackalloc Range[8];
        var n = p.Split(sub, ':');
        var code = ParseInt(p[sub[0]], 0);
        switch (code)
        {
            case 38 or 48 when n >= 3 && ParseInt(p[sub[1]], -1) == 5:
                SetColor(code == 38, new ColorSpec(ColorKind.Indexed, Math.Clamp(ParseInt(p[sub[2]], 0), 0, 255)));
                break;
            case 38 or 48 when n >= 5 && ParseInt(p[sub[1]], -1) == 2:
                // 38:2:r:g:b or 38:2:<colourspace>:r:g:b — the last three are always r, g, b.
                SetColor(code == 38, Rgb(p[sub[n - 3]], p[sub[n - 2]], p[sub[n - 1]]));
                break;
            case 4:
                // 4:0 = no underline, 4:1..4:5 = underline styles
                if (ParseInt(p[sub[1]], 1) == 0) _attributes &= ~TextAttributes.Underline;
                else _attributes |= TextAttributes.Underline;
                break;
            default:
                ApplySimple(code);
                break;
        }
    }

    private void ApplySimple(int code)
    {
        switch (code)
        {
            case 0: Reset(); break;
            case 1: _attributes |= TextAttributes.Bold; break;
            case 2: _attributes |= TextAttributes.Faint; break;
            case 3: _attributes |= TextAttributes.Italic; break;
            case 4 or 21: _attributes |= TextAttributes.Underline; break;
            case 5 or 6: _attributes |= TextAttributes.Blink; break;
            case 7: _attributes |= TextAttributes.Reverse; break;
            case 9: _attributes |= TextAttributes.Strikethrough; break;
            case 22: _attributes &= ~(TextAttributes.Bold | TextAttributes.Faint); break;
            case 23: _attributes &= ~TextAttributes.Italic; break;
            case 24: _attributes &= ~TextAttributes.Underline; break;
            case 25: _attributes &= ~TextAttributes.Blink; break;
            case 27: _attributes &= ~TextAttributes.Reverse; break;
            case 29: _attributes &= ~TextAttributes.Strikethrough; break;
            case >= 30 and <= 37: _fg = new ColorSpec(ColorKind.Basic, code - 30); break;
            case 39: _fg = ColorSpec.Default; break;
            case >= 40 and <= 47: _bg = new ColorSpec(ColorKind.Basic, code - 40); break;
            case 49: _bg = ColorSpec.Default; break;
            case >= 90 and <= 97: _fg = new ColorSpec(ColorKind.Indexed, code - 90 + 8); break;
            case >= 100 and <= 107: _bg = new ColorSpec(ColorKind.Indexed, code - 100 + 8); break;
            // 8 (conceal), 10-20 (fonts), 26, 28 and others: ignored.
        }
    }

    private void SetColor(bool foreground, ColorSpec spec)
    {
        if (foreground) _fg = spec;
        else _bg = spec;
    }

    private static ColorSpec Rgb(ReadOnlySpan<char> r, ReadOnlySpan<char> g, ReadOnlySpan<char> b) =>
        new(ColorKind.Rgb, Rgb: new RgbColor(Channel(r), Channel(g), Channel(b)));

    private static byte Channel(ReadOnlySpan<char> s) => (byte)Math.Clamp(ParseInt(s, 0), 0, 255);

    private static int ParseInt(ReadOnlySpan<char> s, int fallback) =>
        s.IsEmpty ? fallback : int.TryParse(s, out var v) ? v : fallback;

    /// <summary>Resolves the state to a concrete style.</summary>
    public readonly TextStyle Resolve(AnsiPalette palette, bool boldAsBright)
    {
        var bold = (_attributes & TextAttributes.Bold) != 0;
        return new TextStyle(ResolveColor(_fg, palette, boldAsBright && bold), ResolveColor(_bg, palette, false), _attributes)
        {
            Link = Link,
        };
    }

    /// <summary>Resolves the state with the parser's options (palettes, bold-as-bright, locked background, attribute mapping).</summary>
    public readonly TextStyle Resolve(AnsiParserOptions options)
    {
        var background = options.IgnoreBackground ? RgbColor.Default
            : _bg.Kind == ColorKind.Basic && options.BackgroundPalette is { } back ? back[_bg.Index]
            : ResolveColor(_bg, options.Palette, false);
        if (options.AttributeMap is { IsIdentity: false } map) return ResolveMapped(options, map, background);
        var bold = (_attributes & TextAttributes.Bold) != 0;
        return new TextStyle(ResolveColor(_fg, options.Palette, options.BoldAsBright && bold), background, _attributes)
        {
            Link = Link,
        };
    }

    /// <summary>cMUD's attribute mapping: each attribute the MUD sent does what the map says instead.</summary>
    private readonly TextStyle ResolveMapped(AnsiParserOptions options, AnsiAttributeMap map, RgbColor background)
    {
        const TextAttributes mapped = TextAttributes.Bold | TextAttributes.Underline | TextAttributes.Blink | TextAttributes.Reverse | TextAttributes.Strikethrough;
        var raw = _attributes;
        var attributes = raw & ~mapped;
        var brighten = false;
        var toggle = false;
        void Apply(TextAttributes flag, AnsiAttributeAction action)
        {
            if ((raw & flag) == 0) return;
            switch (action)
            {
                case AnsiAttributeAction.Highlight: brighten = true; break;
                case AnsiAttributeAction.HighlightAndBold: brighten = true; attributes |= TextAttributes.Bold; break;
                case AnsiAttributeAction.ToggleBrightDim: toggle = !toggle; break;
                case AnsiAttributeAction.Bold: attributes |= TextAttributes.Bold; break;
                case AnsiAttributeAction.Underline: attributes |= TextAttributes.Underline; break;
                case AnsiAttributeAction.Blink: attributes |= TextAttributes.Blink; break;
                case AnsiAttributeAction.Reverse: attributes |= TextAttributes.Reverse; break;
                case AnsiAttributeAction.Italic: attributes |= TextAttributes.Italic; break;
                case AnsiAttributeAction.Strikeout: attributes |= TextAttributes.Strikethrough; break;
            }
        }
        Apply(TextAttributes.Bold, map.Bold);
        Apply(TextAttributes.Underline, map.Underline);
        Apply(TextAttributes.Blink, map.Blink);
        Apply(TextAttributes.Reverse, map.Reverse);
        Apply(TextAttributes.Strikethrough, map.Strike);
        var fg = _fg;
        if (toggle)
        {
            // Bright becomes dim and dim bright (cMUD's Toggle Bright/Dim); a highlight on top brightens again.
            if (fg.Kind == ColorKind.Basic) fg = new ColorSpec(ColorKind.Indexed, fg.Index + 8);
            else if (fg.Kind == ColorKind.Indexed && fg.Index is >= 8 and < 16) fg = new ColorSpec(ColorKind.Basic, fg.Index - 8);
        }
        var foreground = brighten && fg.Kind == ColorKind.Indexed && fg.Index < 8 ? options.Palette[fg.Index + 8] : ResolveColor(fg, options.Palette, brighten);
        return new TextStyle(foreground, background, attributes) { Link = Link };
    }

    private static RgbColor ResolveColor(ColorSpec spec, AnsiPalette palette, bool brighten) => spec.Kind switch
    {
        ColorKind.Basic => palette[brighten ? spec.Index + 8 : spec.Index],
        ColorKind.Indexed => palette.Get256(spec.Index),
        ColorKind.Rgb => spec.Rgb,
        _ => RgbColor.Default,
    };
}
