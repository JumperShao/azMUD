using System.Text;

namespace AzMud.Core.Text;

/// <summary>
/// UTF-8/Unicode ⇄ GBK conversion for scripts, where the two encodings cannot be used directly: .NET strings are
/// UTF-16, so a GBK byte sequence has to be carried as a byte-preserving string (each byte 0-255 becomes the
/// character of the same value) for zScript, which has no byte type. Lua strings are byte containers, so its native
/// uses <see cref="byte"/>[] directly; the byte-preserving mapping is the common currency between the two.
/// </summary>
public static class EncodingBridge
{
    static EncodingBridge() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>Code page 936: GBK, with GB2312 as its subset.</summary>
    private static Encoding Gbk => Encoding.GetEncoding(936, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);

    /// <summary>Encodes a Unicode string into its GBK bytes (unrepresentable characters become '?').</summary>
    public static byte[] Utf8ToGbk(string text) => Gbk.GetBytes(text);

    /// <summary>Decodes GBK bytes into a Unicode (UTF-8/UTF-16) string; invalid bytes become U+FFFD.</summary>
    public static string GbkToUtf8(byte[] bytes) => Gbk.GetString(bytes);

    /// <summary>
    /// Encodes a Unicode string to GBK, then maps each resulting byte to a char of the same value. This lets zScript
    /// carry GBK bytes in a string and inspect them with %asc/%char; Lua's native uses the raw <see cref="byte"/>[].
    /// </summary>
    public static string Utf8ToGbkString(string text) => BytesToString(Utf8ToGbk(text));

    /// <summary>Reads each char's low byte back into GBK bytes, then decodes them to a Unicode string.</summary>
    public static string GbkStringToUtf8(string bytes) => GbkToUtf8(StringToBytes(bytes));

    /// <summary>Maps a byte sequence to a string whose chars hold the same values 0-255 (Latin-1 style).</summary>
    public static string BytesToString(byte[] bytes)
    {
        var s = new char[bytes.Length];
        for (var i = 0; i < bytes.Length; i++) s[i] = (char)bytes[i];
        return new string(s);
    }

    /// <summary>The inverse of <see cref="BytesToString"/>: keeps each char's low 8 bits (values above 255 are truncated).</summary>
    public static byte[] StringToBytes(string s)
    {
        var bytes = new byte[s.Length];
        for (var i = 0; i < s.Length; i++) bytes[i] = (byte)s[i];
        return bytes;
    }
}
