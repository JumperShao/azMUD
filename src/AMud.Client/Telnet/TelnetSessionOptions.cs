namespace AMud.Client.Telnet;

/// <summary>Configuration for a <see cref="TelnetSession"/>: which options to accept and how to identify ourselves.</summary>
public sealed class TelnetSessionOptions
{
    /// <summary>
    /// Reported in GMCP Core.Hello (as written) and, in upper case, as the first TTYPE response (the MTTS client name).
    /// </summary>
    public string ClientName { get; set; } = "aMUD";

    /// <summary>Reported in GMCP Core.Hello and MXP &lt;VERSION&gt;; defaults to the assembly version (<c>0.1.0</c>).</summary>
    public string ClientVersion { get; set; } = DefaultClientVersion;

    /// <summary>The version of this build: the product version without the <c>+commit</c> suffix.</summary>
    public static string DefaultClientVersion { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var assembly = typeof(TelnetSessionOptions).Assembly;
        var informational = System.Reflection.CustomAttributeExtensions
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(assembly)?.InformationalVersion;
        if (informational is { Length: > 0 })
        {
            var plus = informational.IndexOf('+');
            return plus > 0 ? informational[..plus] : informational;
        }
        return assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}" : "0.0.0";
    }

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

    /// <summary>
    /// Packages announced with GMCP Core.Supports.Set once GMCP is enabled (<c>"Package version"</c>). Each
    /// <see cref="TelnetSession"/> starts from a copy (<see cref="TelnetSession.GmcpSupports"/>). The default is the
    /// standard packages (<see cref="AMud.Client.Gmcp.GmcpModules.Standard"/>); a session replaces it with the
    /// profile's list (<see cref="AMud.Client.Gmcp.GmcpSettings"/>).
    /// </summary>
    public List<string> GmcpSupports { get; } = [.. AMud.Client.Gmcp.GmcpModules.Standard];

    /// <summary>Character sets we accept in a CHARSET REQUEST, in order of preference.</summary>
    public List<string> AcceptedCharsets { get; } = ["UTF-8"];

    /// <summary>Subnegotiations longer than this are truncated (protects against unbounded memory growth).</summary>
    public int MaxSubnegotiationLength { get; set; } = 4 * 1024 * 1024;

    /// <summary>A copy (with copies of the lists).</summary>
    public TelnetSessionOptions Clone()
    {
        var c = new TelnetSessionOptions
        {
            ClientName = ClientName, ClientVersion = ClientVersion, TerminalType = TerminalType, Mtts = Mtts,
            EnableTerminalType = EnableTerminalType, EnableNaws = EnableNaws, EnableCharset = EnableCharset,
            EnableEndOfRecord = EnableEndOfRecord, EnableMccp2 = EnableMccp2, EnableMccp1 = EnableMccp1,
            EnableMccp3 = EnableMccp3, EnableGmcp = EnableGmcp, EnableMsdp = EnableMsdp, EnableMssp = EnableMssp,
            EnableMsp = EnableMsp, EnableMxp = EnableMxp, MaxSubnegotiationLength = MaxSubnegotiationLength,
        };
        c.GmcpSupports.Clear();
        c.GmcpSupports.AddRange(GmcpSupports);
        c.AcceptedCharsets.Clear();
        c.AcceptedCharsets.AddRange(AcceptedCharsets);
        return c;
    }
}
