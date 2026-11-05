using System.Text;
using System.Text.Unicode;

namespace AzMud.Mapper.Storage;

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

    /// <summary>
    /// <see cref="Decode(ReadOnlySpan{byte})"/>, sharing one string instance per distinct text through
    /// <paramref name="pool"/>: a map repeats the same text in thousands of rows (room names, the legacy room script,
    /// <c>Modified</c>/<c>DateAdded</c> stamps written in the same second), and each copy would otherwise be a string
    /// of its own for as long as the map is open. Short texts are decoded on the stack and looked up without allocating.
    /// </summary>
    public static string Decode(ReadOnlySpan<byte> bytes, StringPool? pool)
    {
        if (pool is null || bytes.Length == 0) return Decode(bytes);
        if (bytes.Length > StringPool.StackLimit) return pool.Share(Decode(bytes));
        Span<char> chars = stackalloc char[bytes.Length]; // UTF-8 and cp1252 never decode to more chars than bytes
        var n = !HasHighBytes(bytes) || Utf8.IsValid(bytes)
            ? Encoding.UTF8.GetChars(bytes, chars)
            : Cp1252.GetChars(bytes, chars);
        return pool.Share(chars[..n]);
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

/// <summary>
/// One string instance per distinct text, used while a map loads (<see cref="MapText.Decode(ReadOnlySpan{byte}, StringPool?)"/>)
/// and dropped afterwards. Unlike <see cref="string.Intern"/>, nothing outlives the map.
/// </summary>
internal sealed class StringPool
{
    /// <summary>Texts up to this many bytes are decoded on the stack.</summary>
    public const int StackLimit = 512;

    private readonly HashSet<string> _strings = new(StringComparer.Ordinal);
    private readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> _lookup;

    public StringPool() => _lookup = _strings.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>The pooled instance equal to <paramref name="text"/> (added if new).</summary>
    public string Share(ReadOnlySpan<char> text)
    {
        if (text.Length == 0) return "";
        if (_lookup.TryGetValue(text, out var existing)) return existing;
        var s = text.ToString();
        _strings.Add(s);
        return s;
    }

    /// <summary>The pooled instance equal to <paramref name="text"/> (<paramref name="text"/> itself if new).</summary>
    public string Share(string text)
    {
        if (text.Length == 0) return "";
        if (_strings.TryGetValue(text, out var existing)) return existing;
        _strings.Add(text);
        return text;
    }
}
