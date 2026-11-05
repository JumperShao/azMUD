using AzMud.Core.Model;

namespace AzMud.ZScript.Runtime;

/// <summary>
/// The command-line history kept by the engine (#HISTORY, #H+/#H-, #HISTLOAD/#HISTSAVE, the <c>!</c> history
/// character). Every command line processed by <see cref="ZScriptEngine.ProcessInputAsync"/> is recorded, newest last.
/// </summary>
public sealed class InputHistory
{
    private readonly List<string> _items = new();
    private int _cursor = -1;

    /// <summary>Maximum number of commands kept (cMUD's HistoryNum preference).</summary>
    public int Capacity { get; set; } = 200;

    /// <summary>The commands, oldest first.</summary>
    public IReadOnlyList<string> Items => _items;

    /// <summary>Adds a command (consecutive duplicates are kept once) and resets the #H-/#H+ position.</summary>
    public void Add(string command)
    {
        _cursor = -1;
        if (command.Length == 0) return;
        if (_items.Count > 0 && _items[^1] == command) return;
        _items.Add(command);
        while (_items.Count > Math.Max(1, Capacity)) _items.RemoveAt(0);
    }

    public void Clear()
    {
        _items.Clear();
        _cursor = -1;
    }

    /// <summary>#H-: the previous command (older than the last one returned), or null at the start of the history.</summary>
    public string? Previous()
    {
        if (_items.Count == 0) return null;
        _cursor = _cursor < 0 ? _items.Count - 1 : Math.Max(0, _cursor - 1);
        return _items[_cursor];
    }

    /// <summary>#H+: the next command after the last one returned by <see cref="Previous"/>; "" past the newest.</summary>
    public string? Next()
    {
        if (_cursor < 0) return null;
        if (_cursor >= _items.Count - 1)
        {
            _cursor = -1;
            return "";
        }
        return _items[++_cursor];
    }

    /// <summary>
    /// Resolves a history reference (the text after the history character): <c>!</c> = the last command, a number =
    /// that entry (1 = the oldest shown by #HISTORY), otherwise the last command starting with the text.
    /// </summary>
    public string? Resolve(string reference)
    {
        if (_items.Count == 0) return null;
        if (reference == "!") return _items[^1];
        if (int.TryParse(reference, out var n)) return n >= 1 && n <= _items.Count ? _items[n - 1] : null;
        for (var i = _items.Count - 1; i >= 0; i--)
            if (_items[i].StartsWith(reference, StringComparison.OrdinalIgnoreCase)) return _items[i];
        return null;
    }
}

/// <summary>
/// User-interface state the engine tracks for scripts, so that toggling commands and query functions work even when
/// the host's <see cref="Core.Scripting.IClientUi"/> cannot report its state.
/// </summary>
internal sealed class ClientState
{
    /// <summary>Named windows opened by this session's scripts (#WINDOW, #CAPTURE, #MAKEWINDOW), for %window/%names.</summary>
    public readonly HashSet<string> Windows = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The window name set by #NAME (null = the profile name).</summary>
    public string? WindowName;

    /// <summary>#WATCH expressions and the last value shown for each.</summary>
    public readonly Dictionary<string, string?> Watches = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>#DEBUG 1/0: messages go to the debugger only while enabled.</summary>
    public bool DebugEnabled = true;

    /// <summary>The debugger window is shown (#DEBUG with no argument toggles it).</summary>
    public bool DebuggerShown;

    public bool Frozen;
    public bool WordWrap = true;
    public int WrapColumn;
    public int IconState = 1;
    public readonly Dictionary<string, int> AutoHide = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The time of the last #TS without a value (a tick that really arrived), for re-measuring the interval.</summary>
    public DateTimeOffset? LastTickMark;

    /// <summary>A refresh of the status items is scheduled (variables changed).</summary>
    public bool StatusRefreshPending;

    /// <summary>Incremented by every status refresh (a scheduled refresh is skipped when one happened meanwhile).</summary>
    public int StatusVersion;

    /// <summary>The status texts last shown, by item id ("\0line" = the whole status line), to skip unchanged updates.</summary>
    public readonly Dictionary<string, string> StatusShown = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Named sections (#SECTION): the thread inside, its nesting depth, and the waiting threads.</summary>
    public readonly Dictionary<string, SectionState> Sections = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The current window's name as scripts see it (%window, %curwin, the <c>name:</c> focus prefix).</summary>
    public string CurrentWindow(Profile profile) => WindowName ?? profile.Name;
}

/// <summary>One named section: the owning thread (by id), its nesting depth, and the waiting threads.</summary>
internal sealed class SectionState
{
    public int Owner;
    public int Depth;

    /// <summary>Handed to the first waiting thread, which has not resumed yet.</summary>
    public bool Reserved;

    public readonly Queue<(int Thread, TaskCompletionSource<bool> Signal)> Waiting = new();

    /// <summary>Threads executing or waiting on the section (%section).</summary>
    public int Count => (Depth > 0 || Reserved ? 1 : 0) + Waiting.Count;
}
