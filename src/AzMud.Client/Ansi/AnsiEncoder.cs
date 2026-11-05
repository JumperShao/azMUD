using System.Text;
using AzMud.Core.Text;

namespace AzMud.Client.Ansi;

/// <summary>
/// Converts <see cref="StyledLine"/>s back into ANSI-coded text, for colour-matching triggers and ANSI logs.
/// Output is the shortest reasonable SGR form ("\e[1;31m" rather than "\e[0;1;31m" where possible) so that
/// it round-trips what typical MUDs send when parsed with the same palette and bold-as-bright setting.
/// </summary>
public sealed class AnsiEncoder
{
    private const string Esc = "\x1B[";

    public AnsiEncoder(AnsiPalette? palette = null, bool boldAsBright = true)
    {
        Palette = palette ?? AnsiPalette.ZMud;
        BoldAsBright = boldAsBright;
    }

    /// <summary>The palette colours are matched against (settable, so a session follows a changed palette).</summary>
    public AnsiPalette Palette { get; set; }

    public bool BoldAsBright { get; set; }

    /// <summary>The background colours (SGR 40–47) when they differ from <see cref="Palette"/>'s; null = <see cref="Palette"/>.</summary>
    public AnsiPalette? BackgroundPalette { get; set; }

    /// <summary>Emit OSC 8 sequences for <see cref="TextStyle.Link"/>.</summary>
    public bool IncludeLinks { get; init; }

    /// <summary>Append "\e[0m" if the line ends in a non-default style.</summary>
    public bool ResetAtEnd { get; init; } = true;

    public string Encode(StyledLine line) => Encode(line, out _);

    /// <summary>
    /// Encodes <paramref name="line"/>; <paramref name="plainIndex"/> maps each index of the result to the
    /// index of the corresponding character in <see cref="StyledLine.Text"/> (escape characters map to the
    /// following text character), with one extra entry for the end.
    /// </summary>
    public string Encode(StyledLine line, out int[] plainIndex)
    {
        var sb = new StringBuilder(line.Length + 16);
        var map = new List<int>(line.Length + 16);
        var current = TextStyle.Default;
        var plain = 0;
        var text = line.Text;
        for (var r = 0; r < line.SpanCount; r++)
        {
            var run = line.SpanAt(r);
            if (run.Length == 0) continue;
            if (run.Style != current)
            {
                AppendTransition(sb, current, run.Style);
                while (map.Count < sb.Length) map.Add(plain);
                current = run.Style;
            }
            sb.Append(text, run.Start, run.Length);
            for (var i = 0; i < run.Length; i++) map.Add(plain++);
        }
        if (ResetAtEnd && current != TextStyle.Default)
        {
            AppendTransition(sb, current, TextStyle.Default);
            while (map.Count < sb.Length) map.Add(plain);
        }
        map.Add(plain);
        plainIndex = map.ToArray();
        return sb.ToString();
    }

    /// <summary>Returns the escape sequence(s) that change the terminal state from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public string Transition(TextStyle from, TextStyle to)
    {
        var sb = new StringBuilder();
        AppendTransition(sb, from, to);
        return sb.ToString();
    }

    private void AppendTransition(StringBuilder sb, TextStyle from, TextStyle to)
    {
        if (IncludeLinks && from.Link != to.Link)
        {
            sb.Append("\x1B]8;;").Append(to.Link).Append("\x1B\\");
        }

        if (SameRendition(from, to)) return;

        if (IsDefaultRendition(to))
        {
            sb.Append(Esc).Append("0m");
            return;
        }

        var removed = from.Attributes & ~to.Attributes;
        var needsReset = removed != 0
            || (!from.Foreground.IsDefault && to.Foreground.IsDefault)
            || (!from.Background.IsDefault && to.Background.IsDefault);

        var codes = new List<string>(6);
        if (needsReset)
        {
            codes.Add("0");
            from = TextStyle.Default;
        }

        var added = to.Attributes & ~from.Attributes;
        AddAttributeCodes(codes, added);

        if (NeedsForeground(from, to, (added & TextAttributes.Bold) != 0))
            AddColor(codes, to.Foreground, foreground: true, bold: to.Has(TextAttributes.Bold));
        if (to.Background != from.Background)
            AddColor(codes, to.Background, foreground: false, bold: false);

        if (codes.Count == 0) return;
        sb.Append(Esc).AppendJoin(';', codes).Append('m');
    }

    private bool NeedsForeground(TextStyle from, TextStyle to, bool boldAdded)
    {
        if (!boldAdded || !BoldAsBright) return to.Foreground != from.Foreground;
        // Adding bold re-interprets a basic colour (emitted as 30–37) as its bright variant.
        var before = Palette.IndexOf(from.Foreground);
        var after = Palette.IndexOf(to.Foreground);
        if (before is >= 0 and < 8) return after != before + 8;
        return to.Foreground != from.Foreground;
    }

    private static bool SameRendition(TextStyle a, TextStyle b) =>
        a.Foreground == b.Foreground && a.Background == b.Background && a.Attributes == b.Attributes;

    private static bool IsDefaultRendition(TextStyle s) =>
        s.Foreground.IsDefault && s.Background.IsDefault && s.Attributes == TextAttributes.None;

    private static void AddAttributeCodes(List<string> codes, TextAttributes a)
    {
        if ((a & TextAttributes.Bold) != 0) codes.Add("1");
        if ((a & TextAttributes.Faint) != 0) codes.Add("2");
        if ((a & TextAttributes.Italic) != 0) codes.Add("3");
        if ((a & TextAttributes.Underline) != 0) codes.Add("4");
        if ((a & TextAttributes.Blink) != 0) codes.Add("5");
        if ((a & TextAttributes.Reverse) != 0) codes.Add("7");
        if ((a & TextAttributes.Strikethrough) != 0) codes.Add("9");
    }

    private void AddColor(List<string> codes, RgbColor color, bool foreground, bool bold)
    {
        if (color.IsDefault)
        {
            codes.Add(foreground ? "39" : "49");
            return;
        }

        var index = Palette.IndexOf(color);
        if (!foreground && BackgroundPalette is { } back)
        {
            var b = back.IndexOf(color);
            if (b is >= 0 and < 8) index = b;
        }
        if (index >= 0)
        {
            if (foreground && BoldAsBright && bold)
            {
                // With bold-as-bright, "1;3x" means the bright colour; a dark colour needs the 256-colour form.
                codes.Add(index >= 8 ? (30 + index - 8).ToString() : $"38;5;{index}");
            }
            else
            {
                var baseCode = foreground ? 30 : 40;
                codes.Add(index < 8 ? (baseCode + index).ToString() : (baseCode + 60 + index - 8).ToString());
            }
            return;
        }

        var ext = AnsiPalette.IndexOf256(color);
        codes.Add(ext >= 0
            ? $"{(foreground ? 38 : 48)};5;{ext}"
            : $"{(foreground ? 38 : 48)};2;{color.R};{color.G};{color.B}");
    }
}
