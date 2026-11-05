using System.Text;

namespace AzMud.Client.Telnet;

/// <summary>A GMCP message: <c>Package.SubPackage.Message</c> followed by an optional JSON payload.</summary>
public readonly record struct GmcpMessage(string Package, string? Json)
{
    /// <summary>Parses the text of an IAC SB GMCP … IAC SE payload.</summary>
    public static GmcpMessage Parse(string text)
    {
        text = text.Trim();
        var split = text.AsSpan().IndexOfAny(' ', '\t', '\n');
        if (split < 0) return new GmcpMessage(text, null);
        var json = EscapeControlChars(text[(split + 1)..].Trim());
        return new GmcpMessage(text[..split], json.Length == 0 ? null : json);
    }

    /// <summary>
    /// JSON with the control characters inside its strings escaped. Aardwolf sends coloured room names with raw ESC bytes
    /// (<c>"name": "ESC[1;31mThe Warzone"</c>), which strict JSON parsers reject: unescaped, the message would be lost.
    /// </summary>
    public static string EscapeControlChars(string json)
    {
        var inString = false;
        var escaped = false;
        StringBuilder? sb = null;
        for (var i = 0; i < json.Length; i++)
        {
            var c = json[i];
            if (inString && !escaped && c < ' ')
            {
                sb ??= new StringBuilder(json.Length + 16).Append(json, 0, i);
                sb.Append("\\u").Append(((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
                continue;
            }
            if (inString)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
            }
            else if (c == '"') inString = true;
            sb?.Append(c);
        }
        return sb?.ToString() ?? json;
    }

    /// <summary>
    /// Parses a raw GMCP payload: UTF-8, as the GMCP specification says; a payload that is not valid UTF-8 is read as
    /// Windows-1252 (Aardwolf sends room names such as "-=]·Sn00bie HQ·[=-" with Latin-1 bytes).
    /// </summary>
    public static GmcpMessage Parse(ReadOnlySpan<byte> payload)
    {
        try
        {
            return Parse(StrictUtf8.GetString(payload));
        }
        catch (DecoderFallbackException)
        {
            return Parse(AzMud.Client.Ansi.TextEncodings.Resolve("windows-1252").GetString(payload));
        }
    }

    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

    public override string ToString() => Json is null ? Package : $"{Package} {Json}";

    /// <summary>The wire encoding of this message (without the telnet framing).</summary>
    public byte[] ToBytes() => Encoding.UTF8.GetBytes(ToString());
}
