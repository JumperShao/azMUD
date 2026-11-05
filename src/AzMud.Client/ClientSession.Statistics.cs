namespace AzMud.Client;

/// <summary>
/// cMUD's Tools › Statistics: what the session has received and sent since it opened (every connection of it).
/// Counted on the script thread; read from there too.
/// </summary>
public sealed class SessionStatistics
{
    /// <summary>Bytes read from the connection (compressed, while MCCP is on).</summary>
    public long BytesReceived { get; internal set; }

    /// <summary>Bytes of text after telnet and decompression: what the MUD sent before compression.</summary>
    public long TextBytesReceived { get; internal set; }

    /// <summary>Bytes written to the connection (commands, telnet negotiation, protocol messages).</summary>
    public long BytesSent { get; internal set; }

    /// <summary>Lines received from the MUD (prompts included), before triggers gag any.</summary>
    public long LinesReceived { get; internal set; }

    /// <summary>Lines received that a trigger gagged (or MSP left empty).</summary>
    public long LinesGagged { get; internal set; }

    /// <summary>Command lines sent to the MUD.</summary>
    public long CommandsSent { get; internal set; }

    /// <summary>Connections made (the first, and every reconnect).</summary>
    public int Connections { get; internal set; }

    /// <summary>How much smaller MCCP made what was received: 0 without compression, 0.8 when 1 byte in 5 came over the wire.</summary>
    public double CompressionSaving => TextBytesReceived <= 0 || BytesReceived >= TextBytesReceived ? 0 : 1 - (double)BytesReceived / TextBytesReceived;
}

public sealed partial class ClientSession
{
    /// <summary>What the session received and sent (Tools › Statistics).</summary>
    public SessionStatistics Statistics { get; } = new();

    /// <summary>MCCP compression is on for what the MUD sends now.</summary>
    public bool IsCompressing => _telnet.IsCompressing;
}
