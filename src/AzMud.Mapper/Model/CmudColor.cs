using System.Globalization;

namespace AzMud.Mapper.Model;

/// <summary>
/// A Delphi <c>TColor</c> value as stored by cMUD: <c>0x00BBGGRR</c> (BGR byte order).
/// <see cref="NoneValue"/> (<c>clNone</c>, 536870911) means "no colour / use the default".
/// Negative values <c>0xFF0000nn</c> are Windows system colours (index <c>nn</c>).
/// </summary>
public readonly record struct CmudColor(int Value)
{
    /// <summary><c>clNone</c> = 0x1FFFFFFF = 536870911.</summary>
    public const int NoneValue = 0x1FFFFFFF;

    /// <summary>Delphi <c>clDefault</c> (0x20000000); treated like <see cref="None"/>.</summary>
    public const int DefaultValue = 0x20000000;

    public static readonly CmudColor None = new(NoneValue);

    /// <summary>True for <c>clNone</c> / <c>clDefault</c>: the owner should fall back to its default colour.</summary>
    public bool IsNone => Value == NoneValue || Value == DefaultValue;

    /// <summary>True for Windows system colours (negative values).</summary>
    public bool IsSystemColor => Value < 0;

    public byte R => (byte)(Resolve() & 0xFF);
    public byte G => (byte)((Resolve() >> 8) & 0xFF);
    public byte B => (byte)((Resolve() >> 16) & 0xFF);

    /// <summary>Creates a TColor from red, green and blue components (same as zScript <c>%rgb(r,g,b)</c>).</summary>
    public static CmudColor FromRgb(byte r, byte g, byte b) => new(r | (g << 8) | (b << 16));

    /// <summary>Converts to 0xRRGGBB (system colours resolved to their Windows defaults).</summary>
    public int ToRgb24()
    {
        var v = Resolve();
        return ((v & 0xFF) << 16) | (v & 0xFF00) | ((v >> 16) & 0xFF);
    }

    /// <summary>Returns <c>#RRGGBB</c>, or <c>null</c> for <see cref="IsNone"/>.</summary>
    public string? ToHex() => IsNone ? null : "#" + ToRgb24().ToString("X6", CultureInfo.InvariantCulture);

    /// <summary>Returns this colour, or <paramref name="fallback"/> when this is <c>clNone</c>.</summary>
    public CmudColor Or(CmudColor fallback) => IsNone ? fallback : this;

    private int Resolve()
    {
        if (IsNone) return 0;
        if (Value >= 0) return Value & 0xFFFFFF;
        return SystemColor(Value & 0xFF);
    }

    /// <summary>Default Windows (classic theme) values for the system colour indices used by cMUD ini files, as BGR.</summary>
    private static int SystemColor(int index) => index switch
    {
        0 => 0xC8D0D4, // COLOR_SCROLLBAR
        1 => 0xA56E3A, // COLOR_BACKGROUND
        2 => 0x6A240A, // COLOR_ACTIVECAPTION
        4 => 0xC8D0D4, // COLOR_MENU
        5 => 0xFFFFFF, // COLOR_WINDOW
        6 => 0x000000, // COLOR_WINDOWFRAME
        7 => 0x000000, // COLOR_MENUTEXT
        8 => 0x000000, // COLOR_WINDOWTEXT
        13 => 0x6A240A, // COLOR_HIGHLIGHT
        14 => 0xFFFFFF, // COLOR_HIGHLIGHTTEXT
        15 => 0xC8D0D4, // COLOR_BTNFACE
        16 => 0x808080, // COLOR_BTNSHADOW
        17 => 0x808080, // COLOR_GRAYTEXT
        18 => 0x000000, // COLOR_BTNTEXT
        20 => 0xFFFFFF, // COLOR_BTNHIGHLIGHT
        21 => 0x404040, // COLOR_3DDKSHADOW
        22 => 0xC8D0D4, // COLOR_3DLIGHT
        24 => 0xE1FFFF, // COLOR_INFOBK
        _ => 0x808080,
    };

    /// <summary>
    /// Parses a colour the way zScript map functions accept it: a TColor integer, <c>$RRGGBB</c>,
    /// <c>#RRGGBB</c>, or a Delphi/HTML colour name ("red", "blue", "silver", ...).
    /// </summary>
    public static bool TryParse(string? text, out CmudColor color)
    {
        color = None;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim();
        if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
        {
            color = new CmudColor(n);
            return true;
        }
        if ((s[0] == '$' || s[0] == '#') && s.Length == 7 &&
            int.TryParse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            color = FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            return true;
        }
        var name = s.StartsWith("cl", StringComparison.OrdinalIgnoreCase) && s.Length > 2 ? s[2..] : s;
        if (NamedColors.TryGetValue(name, out var named))
        {
            color = named;
            return true;
        }
        return false;
    }

    private static readonly Dictionary<string, CmudColor> NamedColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["none"] = None,
        ["black"] = FromRgb(0, 0, 0),
        ["maroon"] = FromRgb(128, 0, 0),
        ["green"] = FromRgb(0, 128, 0),
        ["olive"] = FromRgb(128, 128, 0),
        ["navy"] = FromRgb(0, 0, 128),
        ["purple"] = FromRgb(128, 0, 128),
        ["teal"] = FromRgb(0, 128, 128),
        ["gray"] = FromRgb(128, 128, 128),
        ["grey"] = FromRgb(128, 128, 128),
        ["silver"] = FromRgb(192, 192, 192),
        ["red"] = FromRgb(255, 0, 0),
        ["lime"] = FromRgb(0, 255, 0),
        ["yellow"] = FromRgb(255, 255, 0),
        ["blue"] = FromRgb(0, 0, 255),
        ["fuchsia"] = FromRgb(255, 0, 255),
        ["magenta"] = FromRgb(255, 0, 255),
        ["aqua"] = FromRgb(0, 255, 255),
        ["cyan"] = FromRgb(0, 255, 255),
        ["white"] = FromRgb(255, 255, 255),
        ["orange"] = FromRgb(255, 165, 0),
        ["brown"] = FromRgb(165, 42, 42),
        ["pink"] = FromRgb(255, 192, 203),
        ["moneygreen"] = FromRgb(192, 220, 192),
        ["skyblue"] = FromRgb(166, 202, 240),
        ["cream"] = FromRgb(255, 251, 240),
        ["medgray"] = FromRgb(160, 160, 164),
        ["ltgray"] = FromRgb(192, 192, 192),
        ["dkgray"] = FromRgb(128, 128, 128),
    };

    public override string ToString() => IsNone ? "clNone" : ToHex()!;
}
