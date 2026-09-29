using System.Text;
using System.Text.Unicode;

namespace AMud.Mapper.Storage;

/// <summary>How text columns are encoded on disk.</summary>
public enum MapTextEncoding
{
    /// <summary>
    /// Windows-1252 ("ANSI"), which is what cMUD 3 (a non-Unicode Delphi application) actually writes: every non-ASCII
    /// byte in both sample maps is cp1252 (<c>Aur\xE9lie</c>), none is UTF-8. Characters that cp1252 cannot represent are
    /// written as UTF-8 instead. This is the default because it keeps maps readable by cMUD.
    /// </summary>
    Ansi,

    /// <summary>Always write UTF-8 (SQLite's native text encoding). cMUD would show non-ASCII text as mojibake.</summary>
    Utf8,
}

/// <summary>Decoding/encoding of text column bytes.</summary>
internal static class MapText
{
    private static readonly Encoding Cp1252;
    private static readonly Encoding StrictCp1252;

    static MapText()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Cp1252 = Encoding.GetEncoding(1252);
        StrictCp1252 = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
    }

    /// <summary>
    /// Decodes raw text bytes: pure ASCII and valid UTF-8 are read as UTF-8; anything else as Windows-1252.
    /// </summary>
    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0) return "";
        if (!HasHighBytes(bytes) || Utf8.IsValid(bytes)) return Encoding.UTF8.GetString(bytes);
        return Cp1252.GetString(bytes);
    }

    /// <summary>
    /// Returns the value to bind for a text column: the string itself when it is pure ASCII (identical in every
    /// encoding), otherwise the encoded bytes (bound as a blob and cast back to TEXT in SQL).
    /// </summary>
    public static object Encode(string text, MapTextEncoding encoding)
    {
        if (IsAscii(text)) return text;
        if (encoding == MapTextEncoding.Ansi)
        {
            try
            {
                return StrictCp1252.GetBytes(text);
            }
            catch (EncoderFallbackException)
            {
                // Not representable in cp1252: fall through to UTF-8.
            }
        }
        return Encoding.UTF8.GetBytes(text);
    }

    private static bool HasHighBytes(ReadOnlySpan<byte> bytes)
    {
        foreach (var b in bytes)
            if (b >= 0x80) return true;
        return false;
    }

    private static bool IsAscii(string s)
    {
        foreach (var c in s)
            if (c >= 0x80) return false;
        return true;
    }
}
