using AzMud.Client.Ansi;
using AzMud.Client.Mxp;
using AzMud.Client.Net;
using AzMud.Client.Telnet;
using AzMud.Core.Text;

namespace AzMud.Client;

/// <summary>Behavioural options for a <see cref="ClientSession"/>.</summary>
public sealed class ClientSessionOptions
{
    public TelnetSessionOptions Telnet { get; set; } = new();

    public AnsiParserOptions Ansi { get; set; } = new();

    /// <summary>
    /// A partial line that receives no more data for this long is treated as a prompt (prompt triggers fire
    /// and it is shown). <see cref="TimeSpan.Zero"/> disables the timeout, leaving only GA/EOR detection.
    /// </summary>
    public TimeSpan PromptTimeout { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// The most received bytes processed in one job on the script thread (telnet, ANSI, triggers, display). A read from
    /// the network (up to 16 KB: a hundred and more lines of a fight) is split into pieces this size, each posted in
    /// order, so that keys, clicks and frames are handled between them rather than after the whole read. 0 processes
    /// each read at once.
    /// </summary>
    public int ReceiveSliceBytes { get; set; } = 2048;

    /// <summary>Treat IAC GA / IAC EOR as the end of a line (Mudlet style) rather than zMUD's "prompt stays open until the newline".</summary>
    public bool PromptMarkerEndsLine { get; set; }

    /// <summary>Echo sent commands into the output.</summary>
    public bool LocalEcho { get; set; } = true;

    public TextStyle LocalEchoStyle { get; set; } = new(RgbColor.FromHex("#C0C000"), RgbColor.Default);

    /// <summary>
    /// User-defined command-echo template, e.g. <c>&lt;cyan&gt;&gt;&lt;/&gt; %command &lt;gray&gt;[%time]&lt;/&gt;</c>.
    /// Empty (default): the command is echoed as-is in <see cref="LocalEchoStyle"/> (cMUD/zMUD behaviour).
    /// Placeholders: <c>%command</c>, <c>%time</c>, <c>%%</c>, plus <c>%name</c> (a cMUD predefined variable) and
    /// <c>@name</c> (a user variable), resolved by <see cref="CommandEchoVariableResolver"/> on each echo.
    /// Tags: <c>&lt;red&gt;</c>, <c>&lt;#RRGGBB&gt;</c>, <c>&lt;on blue&gt;</c>, <c>&lt;b&gt;</c>, <c>&lt;i&gt;</c>,
    /// <c>&lt;u&gt;</c>, <c>&lt;/&gt;</c> (reset).
    /// </summary>
    public string CommandEchoFormat { get; set; } = "";

    /// <summary>
    /// Formats the timestamp for the <c>%time</c> placeholder in <see cref="CommandEchoFormat"/>. Supplied by the app
    /// so the Client layer need not depend on ZScript; null uses <c>HH:mm:ss</c>.
    /// </summary>
    public Func<DateTime, string>? CommandEchoTimeFormatter { get; set; }

    /// <summary>
    /// Resolves a <c>%name</c> or <c>@name</c> placeholder in <see cref="CommandEchoFormat"/> (the token includes the
    /// <c>%</c>/<c>@</c> sigil). Supplied by the app so the Client layer need not depend on ZScript; null or an empty
    /// result renders as an empty string. Called on the script thread, once per echo, so variables are current.
    /// </summary>
    public Func<string, string?>? CommandEchoVariableResolver { get; set; }

    /// <summary>
    /// When a command is sent while a prompt is displayed, append the echoed command to the prompt line and
    /// finish it (zMUD behaviour: "&lt;100hp&gt; look"). The server's next line break is then absorbed.
    /// </summary>
    public bool EchoOnPromptLine { get; set; } = true;

    public TextStyle ErrorStyle { get; set; } = new(RgbColor.FromHex("#FF4040"), RgbColor.Default, TextAttributes.Bold);

    public string ErrorPrefix { get; set; } = "Error: ";

    /// <summary>Default for connections that do not specify TLS (a profile can also set Options["UseTls"] = "true").</summary>
    public bool UseTls { get; set; }

    /// <summary>Accept self-signed / invalid TLS certificates (common among MUDs).</summary>
    public bool AllowInvalidCertificates { get; set; } = true;

    /// <summary>
    /// cMUD's "Connect timeout": how long a connection attempt may take (the TCP connection, the proxy handshake and the
    /// TLS handshake together) before it fails. Used by the session's default transport, read at each attempt.
    /// </summary>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// cMUD's Preferences › Network › Proxy: connect through a SOCKS4, SOCKS5 or telnet proxy (null or
    /// <see cref="ProxySettings.None"/> connects directly). Used by the session's default transport, read at each
    /// attempt, so a change applies from the next connection.
    /// </summary>
    public ProxySettings? Proxy { get; set; }

    /// <summary>Decode bytes that are invalid UTF-8 as Latin-1 rather than U+FFFD.</summary>
    public bool Latin1Fallback { get; set; } = true;

    /// <summary>Write gagged lines to the session log.</summary>
    public bool LogGaggedLines { get; set; }

    /// <summary>Write the echoed commands to the session log (cMUD's <c>LogCommands</c>, on by default).</summary>
    public bool LogCommands { get; set; } = true;

    /// <summary>
    /// cMUD's "Log after triggers are executed" (<c>LogAfterTrig</c>, on by default): the log gets the line as triggers
    /// left it (#SUB, #PSUB, #CW). Off, it gets the line as the MUD sent it, before any trigger ran; a trigger's #GAG then
    /// does not keep it out of the log (only #GAGLOG does).
    /// </summary>
    public bool LogAfterTriggers { get; set; } = true;

    /// <summary>
    /// cMUD's anti-spam (<c>SpamLimit</c>): the most times the same command is sent in a row before
    /// <see cref="SpamCommand"/> is sent in between. 0 (the default) is off.
    /// </summary>
    public int SpamLimit { get; set; }

    /// <summary>cMUD's <c>SpamLen</c>: commands shorter than this are not counted by the anti-spam.</summary>
    public int SpamMinLength { get; set; }

    /// <summary>cMUD's <c>SpamCommand</c>: the command that breaks the chain of repeats (typically <c>look</c>). Empty: off.</summary>
    public string SpamCommand { get; set; } = "";

    /// <summary>
    /// Maximum nesting of scripts started by the session itself: a trigger, event, class or alarm script whose script
    /// starts another one (#RAISE, #FIRE, #SHOWPROMPT, a variable change firing an expression trigger...). Deeper
    /// scripts are not run and an error is shown, so a script that keeps re-running itself cannot overflow the stack.
    /// </summary>
    public int MaxScriptNesting { get; set; } = 200;

    /// <summary>Maximum nesting of <see cref="ClientSession.Show"/> calls made from triggers (loop protection).</summary>
    public int MaxShowDepth { get; set; } = 16;

    /// <summary>Interpret MXP when the server negotiates it.</summary>
    public bool EnableMxp { get; set; } = true;

    /// <summary>
    /// Loose MXP: also interpret MXP markup from servers that never negotiate the protocol and never enter secure
    /// mode (common with Chinese MUDs that emit raw &lt;send&gt;/&lt;H2&gt; tags). Such servers are auto-detected from
    /// the tags they send; all elements are then allowed in open mode. Off by default. Needs <see cref="EnableMxp"/>.
    /// </summary>
    public bool LooseMxp { get; set; }

    /// <summary>
    /// Do not display MXP &lt;IMAGE&gt; tags whose url contains both "fullme" and "zmud" (PKUXKX fullme captcha
    /// images): the inline placeholder is left out, so nothing is downloaded or drawn. Off by default. Applies to
    /// the next connection.
    /// </summary>
    public bool BypassPkuxkxMxpImage { get; set; }

    /// <summary>
    /// The MXP preferences that change how MXP text is interpreted (links underlined, tags shown for debugging, the
    /// custom line tags 20–99, elements switched off). The same object is used by every MXP interpreter the session
    /// makes, so a change applies to the text that follows.
    /// </summary>
    public MxpDisplayOptions Mxp { get; set; } = new();

    /// <summary>Interpret MSP "!!SOUND(...)" / "!!MUSIC(...)" lines.</summary>
    public bool EnableMsp { get; set; } = true;

    /// <summary>
    /// Also recognise MSP triggers in the middle of a line (cMUD's <c>InlineMSP</c>, on by default); off, only a line
    /// that starts with one is taken (the original MSP rule), so players cannot put sounds into chat lines.
    /// </summary>
    public bool InlineMsp { get; set; } = true;

    /// <summary>Leave MSP triggers in the displayed line (cMUD's <c>EchoMSP</c>, for debugging); off by default.</summary>
    public bool EchoMsp { get; set; }

    /// <summary>Answer MCP 2.1 (MUD Client Protocol) when the server starts it; its out-of-band lines are not displayed.</summary>
    public bool EnableMcp { get; set; } = true;

    /// <summary>
    /// cMUD's <c>DoPueblo</c>: Pueblo emulation, the subset of Pueblo's HTML that cMUD reads in its MXP engine
    /// (<see cref="Mxp.MxpProcessor.Pueblo"/>). Needs <see cref="EnableMxp"/>.
    /// </summary>
    public bool EnablePueblo { get; set; } = true;

    /// <summary>
    /// cMUD's <c>PuebloDetect</c>: "This world is Pueblo … enhanced" from the MUD is answered with
    /// <c>PUEBLOCLIENT 2.01</c> and turns Pueblo emulation on (cMUD does it with a trigger that runs #PUEBLO).
    /// </summary>
    public bool DetectPueblo { get; set; } = true;

    /// <summary>cMUD's <c>PuebloPopup</c>: Pueblo's <c>&lt;xch_pane&gt;</c> may open windows.</summary>
    public bool PuebloPopups { get; set; } = true;

    /// <summary>
    /// How many displayed lines the session keeps for scripts (<see cref="ClientSession.RecentLines"/>: #CAPTURE n,
    /// #SCROLL, %line(n)). 0 keeps none.
    /// </summary>
    public int RecentLineCount { get; set; } = 1000;

    /// <summary>
    /// If nothing handles <see cref="ClientSession.WindowLineAdded"/>, text addressed to another window (MXP &lt;DEST&gt;)
    /// is shown in the main output instead of being lost.
    /// </summary>
    public bool FallbackUnhandledWindowText { get; set; } = true;
}
