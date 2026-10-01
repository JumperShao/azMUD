using System.Text;

namespace AMud.Core.Text;

/// <summary>24-bit colour. <see cref="Default"/> means "use the terminal default fg/bg".</summary>
public readonly record struct RgbColor(byte R, byte G, byte B, bool IsDefault = false)
{
    public static readonly RgbColor Default = new(0, 0, 0, true);

    public static RgbColor FromHex(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length == 3) hex = string.Concat(hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]);
        var v = Convert.ToInt32(hex, 16);
        return new RgbColor((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public string ToHex() => IsDefault ? "default" : $"#{R:X2}{G:X2}{B:X2}";
}

[Flags]
public enum TextAttributes : byte
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Underline = 4,
    Blink = 8,
    Reverse = 16,
    Strikethrough = 32,
    Faint = 64,
}

public readonly record struct TextStyle(RgbColor Foreground, RgbColor Background, TextAttributes Attributes = TextAttributes.None)
{
    public static readonly TextStyle Default = new(RgbColor.Default, RgbColor.Default);

    /// <summary>Optional MXP/OSC-8 style hyperlink or "send" command attached to the text.</summary>
    public string? Link { get; init; }

    /// <summary>
    /// An inline image (MXP &lt;IMAGE&gt;): each character of the run is an <see cref="InlineImage.Placeholder"/> drawn as
    /// the image.
    /// </summary>
    public InlineImage? Image { get; init; }

    public bool Has(TextAttributes a) => (Attributes & a) == a;
}

/// <summary>
/// An image shown in the line (MXP &lt;IMAGE&gt;), where the line holds <see cref="Placeholder"/>. The display finds the
/// file on disk or downloads it: <see cref="Url"/> (and <see cref="Type"/>, a subfolder) says where from.
/// </summary>
/// <param name="FileName">The file name (MXP's <c>FName</c>).</param>
/// <param name="Url">The folder's URL (MXP's <c>URL</c>), or null for a file on disk only.</param>
/// <param name="Type">MXP's <c>T</c>: the image's type, a subfolder of the URL (or of the images folder).</param>
public sealed record InlineImage(string FileName, string? Url = null, string? Type = null)
{
    /// <summary>The character that stands for an image in the line's text (U+FFFC, OBJECT REPLACEMENT CHARACTER).</summary>
    public const char Placeholder = '￼';

    /// <summary>The width to show it at in pixels (MXP's <c>W</c>), or null for the image's own.</summary>
    public int? Width { get; init; }

    /// <summary>The height to show it at in pixels (MXP's <c>H</c>), or null for the image's own.</summary>
    public int? Height { get; init; }

    /// <summary>Space left and right of it (MXP's <c>HSpace</c>).</summary>
    public int HSpace { get; init; }

    /// <summary>Space above and below it (MXP's <c>VSpace</c>).</summary>
    public int VSpace { get; init; }

    /// <summary>MXP's <c>Align</c>: top, middle or bottom (the default: it stands on the text's baseline).</summary>
    public string? Align { get; init; }

    /// <summary>MXP's <c>ISMAP</c>: the image is an image map.</summary>
    public bool IsMap { get; init; }
}

public sealed class TextRun
{
    public TextRun(string text, TextStyle style)
    {
        Text = text;
        Style = style;
    }

    public string Text { get; set; }
    public TextStyle Style { get; set; }

    public override string ToString() => Text;
}

/// <summary>
/// One line of output, as a sequence of styled runs. Mutable so that triggers can
/// substitute (#SUB), recolour (#COLOR/#CW/#PCOL) or gag it before display.
/// </summary>
public sealed class StyledLine
{
    public StyledLine() { }

    public StyledLine(string text, TextStyle? style = null)
    {
        if (text.Length > 0) Runs.Add(new TextRun(text, style ?? TextStyle.Default));
    }

    public List<TextRun> Runs { get; } = new();

    /// <summary>Timestamp at which the line was received / generated.</summary>
    public DateTime Timestamp { get; init; } = DateTime.Now;

    /// <summary>True if the line was generated locally (#ECHO etc.) rather than received from the MUD.</summary>
    public bool IsLocal { get; init; }

    public string Text
    {
        get
        {
            if (Runs.Count == 1) return Runs[0].Text;
            var sb = new StringBuilder();
            foreach (var r in Runs) sb.Append(r.Text);
            return sb.ToString();
        }
    }

    public int Length
    {
        get
        {
            var n = 0;
            foreach (var r in Runs) n += r.Text.Length;
            return n;
        }
    }

    public void Append(string text, TextStyle style)
    {
        if (text.Length == 0) return;
        if (Runs.Count > 0 && Runs[^1].Style == style) Runs[^1].Text += text;
        else Runs.Add(new TextRun(text, style));
    }

    public StyledLine Clone()
    {
        var l = new StyledLine { Timestamp = Timestamp, IsLocal = IsLocal };
        foreach (var r in Runs) l.Runs.Add(new TextRun(r.Text, r.Style));
        return l;
    }

    /// <summary>Returns the style of the character at <paramref name="index"/> (or default).</summary>
    public TextStyle StyleAt(int index)
    {
        var pos = 0;
        foreach (var r in Runs)
        {
            if (index < pos + r.Text.Length) return r.Style;
            pos += r.Text.Length;
        }
        return Runs.Count > 0 ? Runs[^1].Style : TextStyle.Default;
    }

    /// <summary>Splits runs so that a boundary exists at <paramref name="index"/>; returns run index starting there.</summary>
    private int SplitAt(int index)
    {
        var pos = 0;
        for (var i = 0; i < Runs.Count; i++)
        {
            var r = Runs[i];
            if (index == pos) return i;
            if (index < pos + r.Text.Length)
            {
                var cut = index - pos;
                Runs.Insert(i + 1, new TextRun(r.Text[cut..], r.Style));
                r.Text = r.Text[..cut];
                return i + 1;
            }
            pos += r.Text.Length;
        }
        return Runs.Count;
    }

    /// <summary>Applies <paramref name="transform"/> to the style of characters [start, start+length).</summary>
    public void Restyle(int start, int length, Func<TextStyle, TextStyle> transform)
    {
        if (length <= 0) return;
        start = Math.Clamp(start, 0, Length);
        var end = Math.Clamp(start + length, 0, Length);
        var first = SplitAt(start);
        var last = SplitAt(end);
        for (var i = first; i < last; i++) Runs[i].Style = transform(Runs[i].Style);
    }

    /// <summary>Replaces characters [start, start+length) with <paramref name="replacement"/>, keeping the style at <paramref name="start"/> unless one is given.</summary>
    public void Replace(int start, int length, string replacement, TextStyle? style = null)
    {
        start = Math.Clamp(start, 0, Length);
        var end = Math.Clamp(start + Math.Max(0, length), 0, Length);
        var s = style ?? StyleAt(start);
        var first = SplitAt(start);
        var last = SplitAt(end);
        Runs.RemoveRange(first, last - first);
        if (replacement.Length > 0) Runs.Insert(first, new TextRun(replacement, s));
        Runs.RemoveAll(r => r.Text.Length == 0);
    }

    public override string ToString() => Text;
}
