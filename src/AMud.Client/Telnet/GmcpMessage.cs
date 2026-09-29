using System.Text;

namespace AMud.Client.Telnet;

/// <summary>A GMCP message: <c>Package.SubPackage.Message</c> followed by an optional JSON payload.</summary>
public readonly record struct GmcpMessage(string Package, string? Json)
{
    /// <summary>Parses the text of an IAC SB GMCP … IAC SE payload.</summary>
    public static GmcpMessage Parse(string text)
    {
        text = text.Trim();
        var split = text.AsSpan().IndexOfAny(' ', '\t', '\n');
        if (split < 0) return new GmcpMessage(text, null);
        var json = text[(split + 1)..].Trim();
        return new GmcpMessage(text[..split], json.Length == 0 ? null : json);
    }

    /// <summary>Parses a raw GMCP payload (always UTF-8 per the GMCP specification).</summary>
    public static GmcpMessage Parse(ReadOnlySpan<byte> payload) => Parse(Encoding.UTF8.GetString(payload));

    public override string ToString() => Json is null ? Package : $"{Package} {Json}";

    /// <summary>The wire encoding of this message (without the telnet framing).</summary>
    public byte[] ToBytes() => Encoding.UTF8.GetBytes(ToString());
}
