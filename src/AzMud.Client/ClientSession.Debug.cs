using System.Text;
using AzMud.Client.Telnet;
using AzMud.Core.Scripting;
using AzMud.Core.Text;

namespace AzMud.Client;

/// <summary>Bytes received from or sent to the MUD (<see cref="ClientSession.RawData"/>).</summary>
/// <param name="Incoming">True for bytes from the MUD.</param>
/// <param name="Data">The bytes, as they crossed the connection (empty when <paramref name="IsSecret"/>).</param>
/// <param name="Text">
/// The bytes readably: telnet commands and options by name (<c>&lt;IAC&gt;&lt;WILL&gt;&lt;GMCP&gt;</c>), control characters
/// as <c>&lt;ESC&gt;</c>, <c>&lt;CR&gt;</c>, <c>&lt;13&gt;</c>.
/// </param>
/// <param name="IsSecret">The bytes carry a password (typed while the MUD's echo is off, #PW, MXP &lt;PASSWORD&gt;).</param>
public sealed record RawDataEventArgs(bool Incoming, byte[] Data, string Text, bool IsSecret = false);

/// <summary>A telnet option was switched on or off (<see cref="ClientSession.TelnetNegotiation"/>).</summary>
/// <param name="Option">The option number.</param>
/// <param name="Name">The option's name (<c>GMCP</c>, <c>NAWS</c>) or number.</param>
/// <param name="Side">Who performs it: the client (<see cref="OptionSide.Local"/>) or the MUD.</param>
/// <param name="Enabled">The option is now on.</param>
public sealed record TelnetNegotiationEventArgs(byte Option, string Name, OptionSide Side, bool Enabled)
{
    public override string ToString() =>
        $"{Name} ({Option}) {(Enabled ? "on" : "off")}, {(Side == OptionSide.Local ? "done by azMUD" : "done by the MUD")}";
}

/// <summary>A trigger changed the line it fired on (#SUB, #CW, #PSUB...; <see cref="ClientSession.LineChanged"/>).</summary>
/// <param name="Original">The line's text before the triggers ran.</param>
/// <param name="Line">The line as it is now.</param>
/// <param name="Gagged">A trigger gagged the line.</param>
public sealed record LineChangedEventArgs(string Original, StyledLine Line, bool Gagged);

/// <summary>
/// What the script debugger shows about the connection (cMUD's "Show raw session input/output", "Show text sent to
/// session", "Show output line changes"): the bytes on the wire, the telnet options negotiated, the commands sent and
/// the lines triggers changed. Nothing is formatted while no one listens.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>The bytes received from and sent to the MUD (the data of #DEBUGFILE). Passwords are never in it.</summary>
    public event EventHandler<RawDataEventArgs>? RawData;

    /// <summary>A telnet option was switched on or off.</summary>
    public event EventHandler<TelnetNegotiationEventArgs>? TelnetNegotiation;

    /// <summary>
    /// A command was sent to the MUD: typed lines, aliases' and scripts' #SEND and #SENDRAW text, after the command-input
    /// triggers. A password is reported as <see cref="HiddenPassword"/>.
    /// </summary>
    public event EventHandler<string>? CommandSent;

    /// <summary>The triggers changed or gagged a line from the MUD.</summary>
    public event EventHandler<LineChangedEventArgs>? LineChanged;

    /// <summary>What <see cref="CommandSent"/> and <see cref="RawData"/> show instead of a password.</summary>
    public const string HiddenPassword = "(password hidden)";

    /// <summary>A password is being sent: the bytes going out now are not shown.</summary>
    private bool _sendingSecret;

    private void AttachDebugEvents(TelnetSession telnet) =>
        telnet.OptionChanged += (option, side, enabled) =>
            TelnetNegotiation?.Invoke(this, new TelnetNegotiationEventArgs(option, TelnetOption.Name(option), side, enabled));

    private void ReportRaw(ReadOnlySpan<byte> data, bool incoming)
    {
        if (RawData is not { } handler) return;
        var args = !incoming && _sendingSecret
            ? new RawDataEventArgs(false, [], HiddenPassword, IsSecret: true)
            : new RawDataEventArgs(incoming, data.ToArray(), TelnetText(data));
        handler(this, args);
    }

    private void ReportSent(string text, bool secret)
    {
        if (CommandSent is { } handler) handler(this, secret ? HiddenPassword : text);
    }

    /// <summary>True when <paramref name="text"/> (a line sent raw) is the session's password.</summary>
    private bool IsPassword(string text) =>
        IsPasswordMode || (Profile.Password is { Length: > 0 } password && text.TrimEnd('\r', '\n') == password);

    /// <summary>Runs the triggers on a line and reports what they changed (only while someone listens).</summary>
    private void ReportLineChange(string original, string originalAnsi, LineContext ctx)
    {
        if (LineChanged is not { } handler) return;
        var changed = ctx.Line.Text != original || StyleSignature(ctx.Line) != originalAnsi;
        if (changed || ctx.Gagged) handler(this, new LineChangedEventArgs(original, ctx.Line, ctx.Gagged));
    }

    /// <summary>The line's runs (text and style), to notice colour changes (#CW, #PCOL) as well as text changes.</summary>
    private static string StyleSignature(StyledLine line)
    {
        var sb = new StringBuilder();
        foreach (var run in line.Runs) sb.Append(run.Style.GetHashCode()).Append(':').Append(run.Text.Length).Append(';');
        return sb.ToString();
    }

    /// <summary>
    /// Bytes as readable text: telnet commands with their options by name (<c>&lt;IAC&gt;&lt;DO&gt;&lt;NAWS&gt;</c>), other
    /// control characters as <c>&lt;ESC&gt;</c>, <c>&lt;CR&gt;</c> or their number, line feeds as <c>&lt;LF&gt;</c> and a new line.
    /// </summary>
    public static string TelnetText(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder(data.Length + 16);
        for (var i = 0; i < data.Length; i++)
        {
            var b = data[i];
            if (b == TelnetCommand.IAC && i + 1 < data.Length)
            {
                var command = data[i + 1];
                i++;
                if (command == TelnetCommand.IAC)
                {
                    sb.Append("<IAC><IAC>");
                    continue;
                }
                sb.Append("<IAC><").Append(TelnetCommand.Name(command)).Append('>');
                if (command is TelnetCommand.WILL or TelnetCommand.WONT or TelnetCommand.DO or TelnetCommand.DONT or TelnetCommand.SB
                    && i + 1 < data.Length)
                {
                    sb.Append('<').Append(TelnetOption.Name(data[i + 1])).Append('>');
                    i++;
                }
                continue;
            }
            sb.Append(b switch
            {
                255 => "<IAC>", 27 => "<ESC>", 10 => "<LF>\n", 13 => "<CR>",
                < 32 or 127 => $"<{b}>",
                _ => ((char)b).ToString(),
            });
        }
        return sb.ToString().TrimEnd('\n');
    }
}
