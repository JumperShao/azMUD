namespace AzMud.Core.Text;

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
    /// <summary>cMUD's #STYLE <c>eolfilled</c>: at the end of a line, the background fills the rest of the row.</summary>
    EolFilled = 128,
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

    /// <summary>
    /// Caps the drawn height in pixels (azMUD's MXP <c>HMax</c> extension): an image taller than this is scaled down
    /// proportionally. Null means no cap. Only inserted/scripted images set it; MUD-sent images keep their own size.
    /// </summary>
    public int? MaxHeight { get; init; }

    /// <summary>Space left and right of it (MXP's <c>HSpace</c>).</summary>
    public int HSpace { get; init; }

    /// <summary>Space above and below it (MXP's <c>VSpace</c>).</summary>
    public int VSpace { get; init; }

    /// <summary>MXP's <c>Align</c>: top, middle or bottom (the default: it stands on the text's baseline).</summary>
    public string? Align { get; init; }

    /// <summary>MXP's <c>ISMAP</c>: the image is an image map.</summary>
    public bool IsMap { get; init; }
}
