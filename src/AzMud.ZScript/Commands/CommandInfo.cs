using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Commands;

/// <summary>Implementation status of a documented command or function (see <c>docs/status/zscript-coverage.md</c>).</summary>
public enum ImplementationStatus
{
    /// <summary>Parsed, but running it only reports "not implemented yet".</summary>
    Missing,
    /// <summary>Implemented with documented limitations.</summary>
    Partial,
    Implemented,
    /// <summary>
    /// Cannot exist on a cross-platform client (COM, DDE, Windows Script Host...). Parsed; running it reports
    /// "not supported on this platform" with the reason in <c>Note</c>, once, and does nothing.
    /// </summary>
    NotApplicable,
}

/// <summary>A synchronous command implementation.</summary>
public delegate Flow CommandHandler(CommandContext context);

/// <summary>A command implementation that may suspend (#WAIT, loops over blocks containing #WAIT...).</summary>
public delegate ValueTask<Flow> AsyncCommandHandler(CommandContext context);

/// <summary>Chooses the parameter kind of each argument token (for commands with optional leading ids etc.).</summary>
public delegate ParamKind[] ArgShape(IReadOnlyList<ArgToken> tokens, string text);

/// <summary>A zScript command: its signature (from cMUD's syntax table) and implementation.</summary>
public sealed class CommandInfo
{
    internal CommandInfo(string name, string minAbbrev, IReadOnlyList<(ParamKind Kind, bool Optional)> parameters, char repeat)
    {
        Name = name;
        MinAbbrev = minAbbrev;
        Parameters = parameters;
        Repeat = repeat;
    }

    /// <summary>Full command name without the command character, upper case (e.g. <c>TRIGGER</c>).</summary>
    public string Name { get; }

    /// <summary>Shortest accepted abbreviation (e.g. <c>TR</c>).</summary>
    public string MinAbbrev { get; }

    /// <summary>Documented parameters.</summary>
    public IReadOnlyList<(ParamKind Kind, bool Optional)> Parameters { get; }

    /// <summary>cMUD syntax table repeat column: '3' last parameter repeats, '2' last pair repeats, '-' none.</summary>
    public char Repeat { get; }

    /// <summary>If set, all arguments from this index on are joined into one raw text argument (e.g. <c>#SHOW hello world</c>).</summary>
    public int RestFrom { get; internal set; } = -1;

    /// <summary>Custom argument shape (optional ids, alternating expression/command pairs...).</summary>
    public ArgShape? Shape { get; internal set; }

    public CommandHandler? Handler { get; internal set; }

    public AsyncCommandHandler? AsyncHandler { get; internal set; }

    public ImplementationStatus Status { get; internal set; } = ImplementationStatus.Missing;

    /// <summary>Notes on partial implementations.</summary>
    public string? Note { get; internal set; }

    /// <summary>True for azMUD extensions that cMUD does not document (e.g. <c>#ELSE</c>, <c>#ZAP</c>).</summary>
    public bool IsExtension { get; internal init; }

    /// <summary>Other names that resolve to this command exactly (e.g. <c>ZAP</c> for <c>DISCONNECT</c>).</summary>
    public List<string> Aliases { get; } = new();

    public bool IsImplemented => Handler is not null || AsyncHandler is not null;

    /// <summary>Returns the parameter kind for each token.</summary>
    public ParamKind[] KindsFor(IReadOnlyList<ArgToken> tokens, string text)
    {
        if (Shape is not null) return Shape(tokens, text);
        var kinds = new ParamKind[tokens.Count];
        for (var i = 0; i < kinds.Length; i++) kinds[i] = KindAt(i);
        return kinds;
    }

    /// <summary>The kind of the argument at <paramref name="index"/>, following the repeat rules.</summary>
    public ParamKind KindAt(int index)
    {
        if (Parameters.Count == 0) return ParamKind.String;
        if (index < Parameters.Count) return Parameters[index].Kind;
        return Repeat switch
        {
            '3' => Parameters[^1].Kind,
            '2' when Parameters.Count >= 2 => Parameters[Parameters.Count - 2 + (index - Parameters.Count) % 2].Kind,
            _ => Parameters[^1].Kind is ParamKind.ClassName ? ParamKind.String : Parameters[^1].Kind,
        };
    }

    public override string ToString() => "#" + Name;
}
