namespace AMud.Client.Telnet;

/// <summary>Configuration for a <see cref="TelnetSession"/>: which options to accept and how to identify ourselves.</summary>
public sealed class TelnetSessionOptions
{
    /// <summary>Reported as the first TTYPE response (MTTS client name) and in GMCP Core.Hello.</summary>
    public string ClientName { get; set; } = "AMUD";

    /// <summary>Reported in GMCP Core.Hello.</summary>
    public string ClientVersion { get; set; } = "0.1";

    /// <summary>Second TTYPE response: the terminal type, e.g. "ANSI" or "XTERM-256COLOR".</summary>
    public string TerminalType { get; set; } = "XTERM-256COLOR";

    /// <summary>Capabilities reported as the third TTYPE response ("MTTS n"). <see cref="MttsFlags.Ssl"/> is added automatically on TLS connections.</summary>
    public MttsFlags Mtts { get; set; } = MttsFlags.Ansi | MttsFlags.Utf8 | MttsFlags.Colors256 | MttsFlags.TrueColor;

    public bool EnableTerminalType { get; set; } = true;
    public bool EnableNaws { get; set; } = true;
    public bool EnableCharset { get; set; } = true;
    public bool EnableEndOfRecord { get; set; } = true;
    public bool EnableMccp2 { get; set; } = true;

    /// <summary>Accept the obsolete MCCP v1 (option 85) when the server does not offer v2.</summary>
    public bool EnableMccp1 { get; set; } = true;

    /// <summary>Client → server compression. Off by default: few servers support it and it complicates debugging.</summary>
    public bool EnableMccp3 { get; set; }

    public bool EnableGmcp { get; set; } = true;
    public bool EnableMsdp { get; set; } = true;
    public bool EnableMssp { get; set; } = true;

    /// <summary>Agree to MSP (option 90) when the server offers it.</summary>
    public bool EnableMsp { get; set; } = true;

    /// <summary>Agree to MXP (option 91) when the server offers it. Interpretation is done by the MXP layer.</summary>
    public bool EnableMxp { get; set; } = true;

    /// <summary>Packages announced with GMCP Core.Supports.Set once GMCP is enabled.</summary>
    public List<string> GmcpSupports { get; } = ["Char 1", "Char.Skills 1", "Char.Items 1", "Comm.Channel 1", "Room 1", "Group 1"];

    /// <summary>Character sets we accept in a CHARSET REQUEST, in order of preference.</summary>
    public List<string> AcceptedCharsets { get; } = ["UTF-8"];

    /// <summary>Subnegotiations longer than this are truncated (protects against unbounded memory growth).</summary>
    public int MaxSubnegotiationLength { get; set; } = 4 * 1024 * 1024;
}
