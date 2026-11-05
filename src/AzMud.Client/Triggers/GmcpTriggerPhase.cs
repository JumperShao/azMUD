namespace AzMud.Client.Triggers;

/// <summary>When GMCP triggers fire relative to the client's own handling of a message (cMUD 3.x).</summary>
public enum GmcpTriggerPhase
{
    /// <summary>Every GMCP trigger, whatever its flags.</summary>
    Any,

    /// <summary>Triggers with "Trigger on Prompt": before the client acts on the message (mapper, handshake).</summary>
    BeforeClient,

    /// <summary>The other triggers ("Trigger on Newline"): after the client has acted, e.g. after the mapper moved.</summary>
    AfterClient,
}
