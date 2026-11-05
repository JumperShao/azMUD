using AzMud.Core.Scripting;
using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Functions;

/// <summary>
/// The arguments of one built-in function call. Each accessor pre-processes the argument according to the
/// function's parameter kinds (expressions evaluated, strings expanded, names passed raw).
/// </summary>
public sealed class FunctionContext
{
    private readonly Evaluator _ev;
    private readonly ZValue?[] _cache;

    internal FunctionContext(ZScriptEngine engine, Evaluator ev, ExecutionFrame frame, FunctionInfo info, IReadOnlyList<FuncArg> args)
    {
        Engine = engine;
        _ev = ev;
        Frame = frame;
        Info = info;
        Args = args;
        _cache = new ZValue?[args.Count];
    }

    public ZScriptEngine Engine { get; }

    public IClientHost Host => Engine.Host ?? throw new InvalidOperationException("The engine is not initialized.");

    internal ExecutionFrame Frame { get; }

    internal Evaluator Evaluator => _ev;

    public FunctionInfo Info { get; }

    public IReadOnlyList<FuncArg> Args { get; }

    public int Count => Args.Count;

    /// <summary>True if argument <paramref name="i"/> was given and is not empty.</summary>
    public bool Has(int i) => i < Args.Count && Args[i].Raw.Length > 0;

    /// <summary>The argument pre-processed by its declared kind (cached: each argument is evaluated at most once).</summary>
    public ZValue Value(int i)
    {
        if (i >= Args.Count) return ZValue.Null;
        return _cache[i] ??= _ev.FuncArgValue(Args[i], Info.KindAt(i), Frame);
    }

    /// <summary>The argument pre-processed as <paramref name="kind"/> (not cached).</summary>
    public ZValue ValueAs(int i, ParamKind kind) => i < Args.Count ? _ev.FuncArgValue(Args[i], kind, Frame) : ZValue.Null;

    public string Text(int i) => Value(i).AsString();

    public long Int(int i, long fallback = 0) => Has(i) ? Value(i).AsInteger() : fallback;

    public double Double(int i, double fallback = 0) => Has(i) ? Value(i).AsDouble() : fallback;

    public bool Bool(int i) => Value(i).AsBool();

    /// <summary>The argument text exactly as written (quotes removed from a fully quoted argument).</summary>
    public string Raw(int i) => i < Args.Count ? ValueAs(i, ParamKind.Literal).AsString() : "";

    /// <summary>Evaluates argument <paramref name="i"/> as an expression now (for lazily evaluated %if/%case/%switch branches).</summary>
    public ZValue Lazy(int i) => ValueAs(i, ParamKind.ExpressionStore);

    /// <summary>All arguments from <paramref name="start"/> on, pre-processed.</summary>
    public IEnumerable<ZValue> ValuesFrom(int start)
    {
        for (var i = start; i < Args.Count; i++) yield return Value(i);
    }
}
