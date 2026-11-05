namespace AzMud.Client.Telnet;

/// <summary>Telnet command bytes (RFC 854 and friends).</summary>
public static class TelnetCommand
{
    public const byte SE = 240;
    public const byte NOP = 241;
    public const byte DM = 242;
    public const byte BRK = 243;
    public const byte IP = 244;
    public const byte AO = 245;
    public const byte AYT = 246;
    public const byte EC = 247;
    public const byte EL = 248;
    /// <summary>Go Ahead: marks the end of a prompt on servers that do not suppress it.</summary>
    public const byte GA = 249;
    public const byte SB = 250;
    public const byte WILL = 251;
    public const byte WONT = 252;
    public const byte DO = 253;
    public const byte DONT = 254;
    public const byte IAC = 255;
    /// <summary>End Of Record (RFC 885): prompt marker when the EOR option is enabled.</summary>
    public const byte EOR = 239;

    /// <summary>Human-readable name of a command byte, for diagnostics.</summary>
    public static string Name(byte command) => command switch
    {
        SE => "SE", NOP => "NOP", DM => "DM", BRK => "BRK", IP => "IP", AO => "AO", AYT => "AYT",
        EC => "EC", EL => "EL", GA => "GA", SB => "SB", WILL => "WILL", WONT => "WONT", DO => "DO",
        DONT => "DONT", IAC => "IAC", EOR => "EOR", _ => command.ToString(),
    };
}

/// <summary>Telnet option codes understood by the client.</summary>
public static class TelnetOption
{
    public const byte Echo = 1;
    public const byte SuppressGoAhead = 3;
    public const byte Status = 5;
    public const byte TimingMark = 6;
    public const byte TerminalType = 24;
    public const byte EndOfRecord = 25;
    public const byte Naws = 31;
    public const byte TerminalSpeed = 32;
    public const byte Linemode = 34;
    public const byte NewEnviron = 39;
    public const byte Charset = 42;
    /// <summary>Mud Server Data Protocol.</summary>
    public const byte Msdp = 69;
    /// <summary>Mud Server Status Protocol.</summary>
    public const byte Mssp = 70;
    /// <summary>Mud Client Compression Protocol v1 (obsolete; start marker is the malformed <c>IAC SB 85 WILL SE</c>).</summary>
    public const byte Mccp1 = 85;
    /// <summary>Mud Client Compression Protocol v2 (server → client).</summary>
    public const byte Mccp2 = 86;
    /// <summary>Mud Client Compression Protocol v3 (client → server).</summary>
    public const byte Mccp3 = 87;
    /// <summary>Mud Sound Protocol (negotiated only; "!!SOUND(...)" triggers are handled by the session).</summary>
    public const byte Msp = 90;
    /// <summary>Mud eXtension Protocol (negotiated here; interpreted by <c>AzMud.Client.Mxp</c>).</summary>
    public const byte Mxp = 91;
    /// <summary>Generic Mud Communication Protocol.</summary>
    public const byte Gmcp = 201;

    /// <summary>Human-readable name of an option, for diagnostics.</summary>
    public static string Name(byte option) => option switch
    {
        Echo => "ECHO", SuppressGoAhead => "SGA", Status => "STATUS", TimingMark => "TIMING-MARK",
        TerminalType => "TTYPE", EndOfRecord => "EOR", Naws => "NAWS", TerminalSpeed => "TSPEED",
        Linemode => "LINEMODE", NewEnviron => "NEW-ENVIRON", Charset => "CHARSET", Msdp => "MSDP",
        Mssp => "MSSP", Mccp1 => "MCCP1", Mccp2 => "MCCP2", Mccp3 => "MCCP3", Msp => "MSP", Mxp => "MXP", Gmcp => "GMCP",
        _ => option.ToString(),
    };
}

/// <summary>MUD Terminal Type Standard capability bits, reported as "MTTS &lt;n&gt;" in the third TTYPE reply.</summary>
[Flags]
public enum MttsFlags
{
    None = 0,
    Ansi = 1,
    Vt100 = 2,
    Utf8 = 4,
    Colors256 = 8,
    MouseTracking = 16,
    OscColorPalette = 32,
    ScreenReader = 64,
    Proxy = 128,
    TrueColor = 256,
    Mnes = 512,
    Mslp = 1024,
    Ssl = 2048,
}
