namespace AzMud.Client.Telnet;

/// <summary>Which end of the connection an option applies to.</summary>
public enum OptionSide
{
    /// <summary>The option is performed by us (we send WILL/WONT, the server sends DO/DONT).</summary>
    Local,
    /// <summary>The option is performed by the server (it sends WILL/WONT, we send DO/DONT).</summary>
    Remote,
}

/// <summary>
/// Telnet option negotiation using the RFC 1143 "Q method", which prevents negotiation loops and
/// correctly handles requests made while a previous request is still outstanding.
/// </summary>
/// <remarks>
/// Sans-IO: replies are emitted through the <c>send</c> callback and state changes through
/// <c>changed</c>, which fires when an option enters the "yes" state (true) or leaves it (false) —
/// including when we request a disable ourselves. The instance is not thread-safe.
/// </remarks>
public sealed class TelnetOptionNegotiator
{
    private enum Q : byte { No, Yes, WantNo, WantYes }

    private struct Entry
    {
        public Q Us, Him;
        /// <summary>True when the opposite request is queued (RFC 1143 "OPPOSITE").</summary>
        public bool UsOpposite, HimOpposite;
    }

    private readonly Entry[] _options = new Entry[256];
    private readonly Func<byte, OptionSide, bool> _accept;
    private readonly Action<byte, byte> _send;
    private readonly Action<byte, OptionSide, bool> _changed;

    /// <param name="accept">Policy: whether we agree to enable <c>option</c> on <c>side</c> when the peer asks.</param>
    /// <param name="send">Sends a negotiation (verb, option), e.g. (DO, 86).</param>
    /// <param name="changed">Raised when an option becomes enabled/disabled on a side.</param>
    public TelnetOptionNegotiator(Func<byte, OptionSide, bool> accept, Action<byte, byte> send, Action<byte, OptionSide, bool> changed)
    {
        _accept = accept;
        _send = send;
        _changed = changed;
    }

    /// <summary>Protocol violations observed from the peer (for diagnostics).</summary>
    public event Action<string>? ProtocolError;

    public bool IsEnabled(byte option, OptionSide side) =>
        side == OptionSide.Local ? _options[option].Us == Q.Yes : _options[option].Him == Q.Yes;

    /// <summary>True while a request for <paramref name="option"/> is awaiting the peer's answer.</summary>
    public bool IsPending(byte option, OptionSide side)
    {
        var s = side == OptionSide.Local ? _options[option].Us : _options[option].Him;
        return s is Q.WantNo or Q.WantYes;
    }

    /// <summary>Resets every option to the disabled state (e.g. on a new connection). Does not raise events.</summary>
    public void Reset() => Array.Clear(_options);

    /// <summary>Processes a received WILL / WONT / DO / DONT.</summary>
    public void Receive(byte verb, byte option)
    {
        ref var e = ref _options[option];
        switch (verb)
        {
            case TelnetCommand.WILL:
                ReceiveEnable(ref e.Him, ref e.HimOpposite, option, OptionSide.Remote, TelnetCommand.DO, TelnetCommand.DONT);
                break;
            case TelnetCommand.WONT:
                ReceiveDisable(ref e.Him, ref e.HimOpposite, option, OptionSide.Remote, TelnetCommand.DO, TelnetCommand.DONT);
                break;
            case TelnetCommand.DO:
                ReceiveEnable(ref e.Us, ref e.UsOpposite, option, OptionSide.Local, TelnetCommand.WILL, TelnetCommand.WONT);
                break;
            case TelnetCommand.DONT:
                ReceiveDisable(ref e.Us, ref e.UsOpposite, option, OptionSide.Local, TelnetCommand.WILL, TelnetCommand.WONT);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(verb), verb, "Not a negotiation verb.");
        }
    }

    /// <summary>Asks for <paramref name="option"/> to be enabled on <paramref name="side"/>. Returns false if nothing was done.</summary>
    public bool Request(byte option, OptionSide side, bool enable)
    {
        ref var e = ref _options[option];
        return side == OptionSide.Local
            ? RequestCore(ref e.Us, ref e.UsOpposite, option, side, enable, TelnetCommand.WILL, TelnetCommand.WONT)
            : RequestCore(ref e.Him, ref e.HimOpposite, option, side, enable, TelnetCommand.DO, TelnetCommand.DONT);
    }

    private void ReceiveEnable(ref Q state, ref bool opposite, byte option, OptionSide side, byte yes, byte no)
    {
        switch (state)
        {
            case Q.No:
                if (_accept(option, side))
                {
                    state = Q.Yes;
                    _send(yes, option);
                    _changed(option, side, true);
                }
                else
                {
                    _send(no, option);
                }
                break;
            case Q.Yes:
                break; // already enabled: ignore to avoid loops
            case Q.WantNo:
                ProtocolError?.Invoke($"{TelnetOption.Name(option)}: disable request answered by enable");
                if (opposite)
                {
                    state = Q.Yes;
                    opposite = false;
                    _changed(option, side, true);
                }
                else
                {
                    state = Q.No;
                }
                break;
            case Q.WantYes:
                if (opposite)
                {
                    state = Q.WantNo;
                    opposite = false;
                    _send(no, option);
                }
                else
                {
                    state = Q.Yes;
                    _changed(option, side, true);
                }
                break;
        }
    }

    private void ReceiveDisable(ref Q state, ref bool opposite, byte option, OptionSide side, byte yes, byte no)
    {
        switch (state)
        {
            case Q.No:
                break;
            case Q.Yes:
                state = Q.No;
                _send(no, option);
                _changed(option, side, false);
                break;
            case Q.WantNo:
                if (opposite)
                {
                    state = Q.WantYes;
                    opposite = false;
                    _send(yes, option);
                }
                else
                {
                    state = Q.No;
                }
                break;
            case Q.WantYes:
                state = Q.No;
                opposite = false;
                break;
        }
    }

    private bool RequestCore(ref Q state, ref bool opposite, byte option, OptionSide side, bool enable, byte yes, byte no)
    {
        switch (state)
        {
            case Q.No when enable:
                state = Q.WantYes;
                _send(yes, option);
                return true;
            case Q.Yes when !enable:
                state = Q.WantNo;
                _send(no, option);
                _changed(option, side, false); // we stop using the option as soon as we ask to disable it
                return true;
            case Q.WantNo when enable && !opposite:
            case Q.WantYes when !enable && !opposite:
                opposite = true;
                return true;
            case Q.WantNo when !enable && opposite:
            case Q.WantYes when enable && opposite:
                opposite = false;
                return true;
            default:
                return false; // already in (or already heading to) the requested state
        }
    }
}
