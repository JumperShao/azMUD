using System.Globalization;
using AzMud.Core.Text;

namespace AzMud.App.Session;

/// <summary>
/// Minimal ANSI SGR → <see cref="StyledLine"/> converter used only by <see cref="DemoSession"/>.
/// The real telnet/ANSI parser lives in AzMud.Client; this exists so the demo can be written as ANSI text.
/// </summary>
internal static class DemoAnsi
{
    private static readonly RgbColor[] Palette =
    [
        new(0, 0, 0), new(205, 49, 49), new(13, 188, 121), new(229, 229, 16),
        new(36, 114, 200), new(188, 63, 188), new(17, 168, 205), new(229, 229, 229),
        new(102, 102, 102), new(241, 76, 76), new(35, 209, 139), new(245, 245, 67),
        new(59, 142, 234), new(214, 112, 214), new(41, 184, 219), new(255, 255, 255),
    ];

    public static RgbColor Xterm256(int n)
    {
        if (n < 16) return Palette[n];
        if (n < 232)
        {
            n -= 16;
            static byte C(int v) => (byte)(v == 0 ? 0 : 55 + v * 40);
            return new RgbColor(C(n / 36), C(n / 6 % 6), C(n % 6));
        }
        var g = (byte)(8 + (n - 232) * 10);
        return new RgbColor(g, g, g);
    }

    public static StyledLine Parse(string text, bool isLocal = false) => Parse(text, TextStyle.Default, isLocal, out _);

    public static StyledLine Parse(string text, TextStyle initial, bool isLocal, out TextStyle final)
    {
        var line = new StyledLine { IsLocal = isLocal };
        var style = initial;
        var fgIndex = -1; // remembered so bold can brighten 30-37 (zMUD convention)
        var i = 0;
        var start = 0;
        while (i < text.Length)
        {
            if (text[i] == '\e' && i + 1 < text.Length && text[i + 1] == '[')
            {
                line.Append(text[start..i], style);
                var end = text.IndexOf('m', i);
                if (end < 0) break;
                style = Apply(style, text[(i + 2)..end], ref fgIndex);
                i = start = end + 1;
                continue;
            }
            i++;
        }
        if (start < text.Length) line.Append(text[start..], style);
        final = style;
        return line;
    }

    private static TextStyle Apply(TextStyle s, string args, ref int fgIndex)
    {
        var codes = args.Length == 0 ? [0] : args.Split(';').Select(p => int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0).ToArray();
        var fg = s.Foreground;
        var bg = s.Background;
        var attr = s.Attributes;
        for (var k = 0; k < codes.Length; k++)
        {
            var c = codes[k];
            switch (c)
            {
                case 0: fg = RgbColor.Default; bg = RgbColor.Default; attr = TextAttributes.None; fgIndex = -1; break;
                case 1: attr |= TextAttributes.Bold; if (fgIndex is >= 0 and < 8) fg = Palette[fgIndex + 8]; break;
                case 2: attr |= TextAttributes.Faint; break;
                case 3: attr |= TextAttributes.Italic; break;
                case 4: attr |= TextAttributes.Underline; break;
                case 5: attr |= TextAttributes.Blink; break;
                case 7: attr |= TextAttributes.Reverse; break;
                case 9: attr |= TextAttributes.Strikethrough; break;
                case 22: attr &= ~(TextAttributes.Bold | TextAttributes.Faint); break;
                case 23: attr &= ~TextAttributes.Italic; break;
                case 24: attr &= ~TextAttributes.Underline; break;
                case 25: attr &= ~TextAttributes.Blink; break;
                case 27: attr &= ~TextAttributes.Reverse; break;
                case 29: attr &= ~TextAttributes.Strikethrough; break;
                case >= 30 and <= 37:
                    fgIndex = c - 30;
                    fg = Palette[fgIndex + ((attr & TextAttributes.Bold) != 0 ? 8 : 0)];
                    break;
                case 39: fg = RgbColor.Default; fgIndex = -1; break;
                case >= 40 and <= 47: bg = Palette[c - 40]; break;
                case 49: bg = RgbColor.Default; break;
                case >= 90 and <= 97: fg = Palette[c - 90 + 8]; fgIndex = -1; break;
                case >= 100 and <= 107: bg = Palette[c - 100 + 8]; break;
                case 38 or 48 when k + 2 < codes.Length && codes[k + 1] == 5:
                    if (c == 38) { fg = Xterm256(codes[k + 2]); fgIndex = -1; } else bg = Xterm256(codes[k + 2]);
                    k += 2;
                    break;
                case 38 or 48 when k + 4 < codes.Length && codes[k + 1] == 2:
                    var rgb = new RgbColor((byte)codes[k + 2], (byte)codes[k + 3], (byte)codes[k + 4]);
                    if (c == 38) { fg = rgb; fgIndex = -1; } else bg = rgb;
                    k += 4;
                    break;
            }
        }
        return new TextStyle(fg, bg, attr) { Link = s.Link };
    }
}
