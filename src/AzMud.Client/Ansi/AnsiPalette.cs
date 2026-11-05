using AzMud.Core.Text;

namespace AzMud.Client.Ansi;

/// <summary>
/// The 16 base ANSI colours (0–7 normal, 8–15 bright) plus the fixed xterm 256-colour extension
/// (6×6×6 cube at 16–231, grey ramp at 232–255).
/// </summary>
public sealed class AnsiPalette
{
    private readonly RgbColor[] _colors;

    public AnsiPalette(IReadOnlyList<RgbColor> colors)
    {
        if (colors.Count != 16) throw new ArgumentException("A palette needs exactly 16 colours.", nameof(colors));
        _colors = colors.ToArray();
    }

    /// <summary>The classic zMUD / Windows console palette (dark colours at half intensity, light grey default foreground).</summary>
    public static AnsiPalette ZMud { get; } = new(
    [
        RgbColor.FromHex("#000000"), RgbColor.FromHex("#800000"), RgbColor.FromHex("#008000"), RgbColor.FromHex("#808000"),
        RgbColor.FromHex("#000080"), RgbColor.FromHex("#800080"), RgbColor.FromHex("#008080"), RgbColor.FromHex("#C0C0C0"),
        RgbColor.FromHex("#808080"), RgbColor.FromHex("#FF0000"), RgbColor.FromHex("#00FF00"), RgbColor.FromHex("#FFFF00"),
        RgbColor.FromHex("#0000FF"), RgbColor.FromHex("#FF00FF"), RgbColor.FromHex("#00FFFF"), RgbColor.FromHex("#FFFFFF"),
    ]);

    /// <summary>The xterm default palette.</summary>
    public static AnsiPalette Xterm { get; } = new(
    [
        RgbColor.FromHex("#000000"), RgbColor.FromHex("#CD0000"), RgbColor.FromHex("#00CD00"), RgbColor.FromHex("#CDCD00"),
        RgbColor.FromHex("#0000EE"), RgbColor.FromHex("#CD00CD"), RgbColor.FromHex("#00CDCD"), RgbColor.FromHex("#E5E5E5"),
        RgbColor.FromHex("#7F7F7F"), RgbColor.FromHex("#FF0000"), RgbColor.FromHex("#00FF00"), RgbColor.FromHex("#FFFF00"),
        RgbColor.FromHex("#5C5CFF"), RgbColor.FromHex("#FF00FF"), RgbColor.FromHex("#00FFFF"), RgbColor.FromHex("#FFFFFF"),
    ]);

    /// <summary>One of the 16 base colours.</summary>
    public RgbColor this[int index] => _colors[index];

    /// <summary>A copy of this palette with one colour replaced.</summary>
    public AnsiPalette With(int index, RgbColor color)
    {
        var copy = _colors.ToArray();
        copy[index] = color;
        return new AnsiPalette(copy);
    }

    /// <summary>Resolves an xterm 256-colour index (0–15 use this palette).</summary>
    public RgbColor Get256(int index)
    {
        index = Math.Clamp(index, 0, 255);
        if (index < 16) return _colors[index];
        if (index < 232)
        {
            var i = index - 16;
            return new RgbColor(CubeLevel(i / 36), CubeLevel(i / 6 % 6), CubeLevel(i % 6));
        }
        var grey = (byte)(8 + (index - 232) * 10);
        return new RgbColor(grey, grey, grey);
    }

    /// <summary>Returns the base-palette index (0–15) of <paramref name="color"/>, or -1.</summary>
    public int IndexOf(RgbColor color)
    {
        if (color.IsDefault) return -1;
        for (var i = 0; i < 16; i++)
            if (_colors[i] == color) return i;
        return -1;
    }

    /// <summary>Returns the extended index (16–255) exactly matching <paramref name="color"/>, or -1.</summary>
    public static int IndexOf256(RgbColor color)
    {
        if (color.IsDefault) return -1;
        var r = CubeIndex(color.R);
        var g = CubeIndex(color.G);
        var b = CubeIndex(color.B);
        if (r >= 0 && g >= 0 && b >= 0) return 16 + r * 36 + g * 6 + b;
        if (color.R == color.G && color.G == color.B && color.R >= 8 && (color.R - 8) % 10 == 0 && color.R <= 238)
            return 232 + (color.R - 8) / 10;
        return -1;
    }

    private static byte CubeLevel(int n) => (byte)(n == 0 ? 0 : 55 + n * 40);

    private static int CubeIndex(byte level) => level == 0 ? 0 : level >= 95 && (level - 55) % 40 == 0 ? (level - 55) / 40 : -1;
}
