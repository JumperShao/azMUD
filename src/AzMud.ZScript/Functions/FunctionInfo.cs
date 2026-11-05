using AzMud.ZScript.Commands;
using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Functions;

/// <summary>A built-in function implementation.</summary>
public delegate ZValue FunctionHandler(FunctionContext context);

/// <summary>A built-in <c>%function</c>: its signature (from cMUD's syntax table) and implementation.</summary>
public sealed class FunctionInfo
{
    internal FunctionInfo(string name, IReadOnlyList<(ParamKind Kind, bool Optional)> parameters, char repeat)
    {
        Name = name;
        Parameters = parameters;
        Repeat = repeat;
    }

    /// <summary>Lower-case name without the <c>%</c>.</summary>
    public string Name { get; }

    public IReadOnlyList<(ParamKind Kind, bool Optional)> Parameters { get; }

    public char Repeat { get; }

    public FunctionHandler? Handler { get; internal set; }

    public ImplementationStatus Status { get; internal set; } = ImplementationStatus.Missing;

    public string? Note { get; internal set; }

    /// <summary>True for azMUD additions that cMUD does not document.</summary>
    public bool IsExtension { get; internal init; }

    public bool IsImplemented => Handler is not null;

    /// <summary>The kind of the argument at <paramref name="index"/>, following the repeat rules.</summary>
    public ParamKind KindAt(int index)
    {
        if (Parameters.Count == 0) return ParamKind.String;
        if (index < Parameters.Count) return Parameters[index].Kind;
        if (Repeat == '2' && Parameters.Count >= 2) return Parameters[Parameters.Count - 2 + (index - Parameters.Count) % 2].Kind;
        return Parameters[^1].Kind;
    }

    public override string ToString() => "%" + Name;
}

/// <summary>The table of documented <c>%functions</c> plus azMUD extensions.</summary>
internal static partial class FunctionTable
{
    private static readonly Dictionary<string, FunctionInfo> _byName = new(StringComparer.OrdinalIgnoreCase);

    static FunctionTable()
    {
        foreach (var (name, parameters, repeat) in Documented)
            _byName[name] = new FunctionInfo(name, CommandTable.ParseParams(parameters), repeat);
        FunctionRegistrations.RegisterAll();
    }

    internal static IEnumerable<FunctionInfo> All => _byName.Values.Distinct().OrderBy(f => f.Name, StringComparer.Ordinal);

    public static FunctionInfo? Find(string name) => _byName.GetValueOrDefault(name);

    public static FunctionInfo Get(string name) =>
        _byName.TryGetValue(name, out var f) ? f : throw new KeyNotFoundException("%" + name);

    /// <summary>Adds an azMUD extension function (not in cMUD's table).</summary>
    internal static FunctionInfo AddExtension(string name, string parameters, char repeat = '-')
    {
        var info = new FunctionInfo(name, CommandTable.ParseParams(parameters), repeat) { IsExtension = true };
        _byName[name] = info;
        return info;
    }

    /// <summary>Makes <paramref name="alias"/> resolve to the function <paramref name="name"/>.</summary>
    internal static void AddAlias(string alias, string name) => _byName[alias] = Get(name);
}
