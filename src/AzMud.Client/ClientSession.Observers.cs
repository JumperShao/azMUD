using AzMud.Core.Text;

namespace AzMud.Client;

/// <summary>A line from the MUD as a passive observer sees it (<see cref="ClientSession.ObserveLines"/>).</summary>
/// <param name="Line">A copy of the line as the MUD sent it, before any trigger changed it (the observer may keep it).</param>
/// <param name="IsPrompt">A prompt: the partial line ended by IAC GA / IAC EOR or the prompt timeout.</param>
/// <param name="PasswordMode">The MUD had input hidden (it was asking for a password) when the line came.</param>
public readonly record struct ObservedLine(StyledLine Line, bool IsPrompt, bool PasswordMode);

/// <summary>
/// Passive line observers: something outside the settings (the Claude assistant's probes) reads the MUD's output without
/// being a trigger. Observers are not settings: they are not in the profile, never saved, invisible to scripts and the
/// package editor, fire no events, and cannot gag or change a line.
/// </summary>
/// <remarks>
/// <para><b>What they see.</b> Each line from the MUD once, as the MUD sent it (a copy taken before the triggers ran, so
/// a user's #SUB or #GAG does not hide it from an observer), after the user's triggers have run on it (anything those sent
/// went first). Prompts are reported when they are detected (<see cref="ObservedLine.IsPrompt"/>); the same prompt
/// completed later as a line is not reported again. Lines made locally (#SHOW, #ECHO, the command echo) are not the MUD's
/// and are not reported, nor are MCP out-of-band messages (<c>#$#</c>).</para>
/// <para><b>Threading.</b> <see cref="ObserveLines"/>, the observer calls and disposing the returned handle all happen on
/// the script thread. An observer must be quick and must not touch the session: it hands the line on (to a lock-protected
/// list, say) and returns. Observers added or removed while lines are being reported take effect from the next line.</para>
/// </remarks>
public sealed partial class ClientSession
{
    private Action<ObservedLine>[] _lineObservers = [];

    /// <summary>How many line observers are attached (tests: none left behind). Script thread.</summary>
    public int LineObserverCount => _lineObservers.Length;

    /// <summary>
    /// Adds a passive observer of the MUD's lines (see the remarks of this part of the class). Script thread only;
    /// disposing the handle (script thread only, more than once is harmless) removes it.
    /// </summary>
    public IDisposable ObserveLines(Action<ObservedLine> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        _lineObservers = [.. _lineObservers, observer];
        return new ObserverHandle(this, observer);
    }

    private void RemoveLineObserver(Action<ObservedLine> observer)
    {
        var index = Array.IndexOf(_lineObservers, observer);
        if (index < 0) return;
        _lineObservers = [.. _lineObservers[..index], .. _lineObservers[(index + 1)..]];
    }

    /// <summary>A copy of <paramref name="raw"/> for the observers, or null when there are none (no cost then).</summary>
    private StyledLine? CopyForObservers(StyledLine raw) =>
        _lineObservers.Length == 0 || raw.Text.StartsWith("#$#", StringComparison.Ordinal) ? null : raw.Clone();

    /// <summary>Reports a line (taken by <see cref="CopyForObservers"/>) to the observers; one that throws is skipped.</summary>
    private void NotifyObservers(StyledLine? copy, bool isPrompt)
    {
        if (copy is null) return;
        var observed = new ObservedLine(copy, isPrompt, IsPasswordMode);
        foreach (var observer in _lineObservers)
        {
            try
            {
                observer(observed);
            }
            catch (Exception ex)
            {
                Error($"A line observer failed: {ex.Message}");
            }
        }
    }

    private sealed class ObserverHandle(ClientSession session, Action<ObservedLine> observer) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            session.RemoveLineObserver(observer);
        }
    }
}
