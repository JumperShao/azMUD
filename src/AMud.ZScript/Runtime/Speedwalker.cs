using System.Text;
using AMud.Core.Model;

namespace AMud.ZScript.Runtime;

/// <summary>
/// Speedwalking (<c>.3n2e</c>), stored paths (<c>.name</c>, <c>..name</c>), path recording (<c>#MARK</c>,
/// <c>#PATH</c>, <c>#BACKUP</c>) and slow walking (<c>#SLOW</c>, <c>#OK</c>, <c>#STEP</c>, <c>#PAUSE</c>, <c>#STOP</c>).
/// </summary>
internal sealed class Speedwalker
{
    private readonly ZScriptEngine _engine;
    private readonly List<string> _slowQueue = new();

    public Speedwalker(ZScriptEngine engine) => _engine = engine;

    /// <summary>The path being recorded since #MARK, as commands (null when not recording).</summary>
    public List<string>? Recording { get; private set; }

    /// <summary>The step sent by the slow walk and not yet confirmed with #OK.</summary>
    public string? PendingStep { get; private set; }

    public bool SlowWalking => _slowQueue.Count > 0 || PendingStep is not null;

    public bool Paused { get; private set; }

    public bool Confirmed { get; private set; } = true;

    public string? NextStep => _slowQueue.Count > 0 ? _slowQueue[0] : null;

    public PathSetting? FindPath(string name) =>
        _engine.Profile.All<PathSetting>().FirstOrDefault(p => p.IsEffectivelyEnabled && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Resolves a stored path name to its speedwalk string, or returns the text itself.</summary>
    public string Resolve(string pathOrName)
    {
        var p = FindPath(pathOrName.Trim());
        if (p is null) return pathOrName;
        var s = p.Speedwalk.Trim();
        return s.Length > 0 && s[0] == _engine.Profile.Syntax.SpeedwalkChar ? s[1..] : s;
    }

    /// <summary>Runs a speedwalk statement.</summary>
    public void Run(string path, bool reverse, ExecutionFrame f)
    {
        var walk = Resolve(path);
        if (reverse) walk = _engine.Directions.Reverse(walk);
        foreach (var cmd in _engine.Directions.Expand(walk)) _engine.SendCommand(cmd, f);
    }

    // ------------------------------------------------------------------ recording

    public void StartRecording() => Recording = new List<string>();

    private bool _suppressRecording;

    public void OnCommandSent(string command)
    {
        if (!_suppressRecording && Recording is not null && _engine.Directions.IsMovement(command)) Recording.Add(command);
    }

    /// <summary>Sends a command without adding it to the recorded path (#BACKUP's move back).</summary>
    public void SendUnrecorded(string command, ExecutionFrame f)
    {
        _suppressRecording = true;
        try
        {
            _engine.SendCommand(command, f);
        }
        finally
        {
            _suppressRecording = false;
        }
    }

    public string RecordedPath => Recording is null ? "" : _engine.Directions.Compress(Recording);

    /// <summary>#BACKUP: drops the last recorded step and returns the command that moves back.</summary>
    public string? Backup()
    {
        if (Recording is not { Count: > 0 }) return null;
        var last = Recording[^1];
        Recording.RemoveAt(Recording.Count - 1);
        var d = _engine.Directions.FindByCommand(last);
        if (d?.Reverse is { } r && _engine.Directions.Get(r) is { Commands.Count: > 0 } rev) return rev.Commands[0];
        return null;
    }

    // ------------------------------------------------------------------ slow walk

    public void StartSlow(string path, ExecutionFrame f)
    {
        _slowQueue.Clear();
        _slowQueue.AddRange(_engine.Directions.Expand(Resolve(path)));
        PendingStep = null;
        Paused = false;
        SendNext(f);
    }

    private void SendNext(ExecutionFrame f)
    {
        if (_slowQueue.Count == 0)
        {
            PendingStep = null;
            Confirmed = true;
            _engine.Host?.RaiseEvent("onWalkEnd");
            return;
        }
        PendingStep = _slowQueue[0];
        _slowQueue.RemoveAt(0);
        Confirmed = false;
        _engine.SendCommand(PendingStep, f);
    }

    /// <summary>#OK: confirms the pending step and (unless paused) sends the next one.</summary>
    public void Ok(bool resume, ExecutionFrame f)
    {
        if (PendingStep is null && _slowQueue.Count == 0) return;
        Confirmed = true;
        PendingStep = null;
        if (resume) Paused = false;
        if (!Paused) SendNext(f);
    }

    /// <summary>#PAUSE: confirms the step but stops walking until #STEP.</summary>
    public void Pause()
    {
        Confirmed = true;
        PendingStep = null;
        Paused = true;
    }

    /// <summary>#STOP (no thread id): stops without confirming; #STEP repeats the step.</summary>
    public void Stop()
    {
        if (PendingStep is not null) _slowQueue.Insert(0, PendingStep);
        PendingStep = null;
        Paused = true;
    }

    /// <summary>#STEP [path]: resumes (or starts) the slow walk with the next step.</summary>
    public void Step(string? path, ExecutionFrame f)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            _slowQueue.Clear();
            _slowQueue.AddRange(_engine.Directions.Expand(Resolve(path)));
            PendingStep = null;
        }
        Paused = false;
        if (PendingStep is not null)
        {
            _slowQueue.Insert(0, PendingStep);
            PendingStep = null;
        }
        SendNext(f);
    }

    public string Describe()
    {
        var sb = new StringBuilder();
        if (PendingStep is not null) sb.Append('[').Append(PendingStep).Append("] ");
        sb.Append(_engine.Directions.Compress(_slowQueue));
        return sb.ToString();
    }
}
