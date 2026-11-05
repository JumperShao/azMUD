using AzMud.Client.Mxp;
using AzMud.Client.Telnet;
using AzMud.Core.Text;

namespace AzMud.Client;

/// <summary>A named script event raised through <see cref="ClientSession.RaiseEvent"/>.</summary>
public sealed record ScriptEventArgs(string Name, IReadOnlyList<string> Args);

/// <summary>A line of output addressed to a named window (MXP &lt;DEST&gt;).</summary>
public sealed record WindowLineEventArgs(string Window, StyledLine Line);

/// <summary>An MSDP variable update.</summary>
public sealed record MsdpEventArgs(string Variable, MsdpValue Value);

/// <summary>Room information tagged by MXP, for the mapper.</summary>
public sealed record MxpRoomInfoEventArgs(MxpRoomInfoKind Kind, string Text);

/// <summary>A client variable set by MXP (&lt;VAR&gt;, FLAG="set name", or a published entity).</summary>
public sealed record MxpVariableEventArgs(string Name, string Value);
