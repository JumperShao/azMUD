using System.Runtime.CompilerServices;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Runtime;

/// <summary>
/// An object a script holds by reference: cMUD's COM objects. azMUD's own objects are the SQL connection
/// (<c>%sqldb</c>), the SQL query (<c>%sql</c>) and the URL object (<c>%url</c>). Scripts use them with cMUD's syntax:
/// <c>@obj.Prop</c>, <c>@obj.Method(args)</c>, <c>@obj.Method</c> (a method may be called without parentheses, as COM
/// allows), <c>#CALL @obj.Method</c>, <c>obj.Prop = value</c>, <c>#VAR obj.Prop value</c>, <c>%comget</c>,
/// <c>%comset</c> and <c>#COM</c>. Member names are case-insensitive.
/// </summary>
public abstract class ScriptObject
{
    /// <summary>The kind of object, used in messages and as its text form (e.g. <c>SQL query</c>).</summary>
    public abstract string TypeName { get; }

    /// <summary>Reads a property or calls a method (arguments are those between the parentheses, if any).</summary>
    public ZValue Get(string member, IReadOnlyList<ZValue> args) =>
        TryGet(member, args, out var value) ? value : throw new ZScriptRuntimeException($"{TypeName} has no property or method \"{member}\"");

    /// <summary>Sets a property (<paramref name="args"/> are the property's index arguments, as in <c>Item("name")</c>).</summary>
    public void Set(string member, IReadOnlyList<ZValue> args, ZValue value)
    {
        if (!TrySet(member, args, value)) throw new ZScriptRuntimeException($"{TypeName} has no writable property \"{member}\"");
    }

    protected abstract bool TryGet(string member, IReadOnlyList<ZValue> args, out ZValue value);

    protected virtual bool TrySet(string member, IReadOnlyList<ZValue> args, ZValue value) => false;

    /// <summary>The text form of the object (shown by <c>#SHOW @obj</c> and stored as the variable's text).</summary>
    public override string ToString() => $"[{TypeName}]";

    protected static ZValue Arg(IReadOnlyList<ZValue> args, int i) => i < args.Count ? args[i] : ZValue.Null;

    protected static bool Is(string member, string name) => string.Equals(member, name, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Member access on script objects through key paths (<c>obj.Prop.Sub</c>, <c>obj.Item("x")</c>).</summary>
internal static class ObjectPaths
{
    /// <summary>The evaluated arguments of a method-call key segment (none for a plain <c>.name</c>).</summary>
    public static IReadOnlyList<ZValue> Arguments(Evaluator ev, KeySegment k, ExecutionFrame f) =>
        k.Args is null ? [] : k.Args.Select(a => ev.FuncArgValue(a, ParamKind.Expression, f)).ToList();

    public static string KeyName(Evaluator ev, KeySegment k, ExecutionFrame f) => k.Literal ?? ev.Eval(k.Dynamic!, f).AsString();

    /// <summary>
    /// Assigns to a member path of an object target (<c>row.Item("field") = x</c>, <c>u.PostParams.name = zugg</c>,
    /// <c>$q.List = @rec</c>). Returns false when the target's base value is not an object.
    /// </summary>
    public static bool TryAssign(ZScriptEngine engine, string target, ZValue value, ExecutionFrame f)
    {
        var isLocal = target.StartsWith('$');
        var body = isLocal ? target[1..] : target;
        var cut = body.IndexOfAny(['.', '(']);
        if (cut <= 0 || body[cut] != '.') return false;
        var baseName = body[..cut];
        ZValue root;
        if (isLocal)
        {
            if (!f.TryGetLocal(baseName, out root)) return false;
        }
        else
        {
            var v = engine.Variables.Find(baseName, f);
            if (v is null) return false;
            root = engine.Variables.Read(v);
        }
        if (root.AsObject() is not { } obj) return false;
        var keys = engine.GetExpression((isLocal ? "$" : "@") + body) switch
        {
            VariableExpr ve => ve.Keys,
            LocalExpr le => le.Keys,
            _ => null,
        };
        if (keys is not { Count: > 0 }) return false;
        AssignInto(engine.Evaluator, obj, keys, 0, value, f);
        return true;
    }

    private static void AssignInto(Evaluator ev, ScriptObject obj, IReadOnlyList<KeySegment> keys, int i, ZValue value, ExecutionFrame f)
    {
        var name = KeyName(ev, keys[i], f);
        var args = Arguments(ev, keys[i], f);
        if (i == keys.Count - 1)
        {
            obj.Set(name, args, value);
            return;
        }
        var child = obj.Get(name, args);
        if (child.AsObject() is { } inner)
        {
            AssignInto(ev, inner, keys, i + 1, value, f);
            return;
        }
        // A record or list property (u.PostParams.name = zugg): change the member, then write the property back.
        var rest = keys.Skip(i + 1).Select(k => KeyName(ev, k, f)).ToList();
        obj.Set(name, args, Interpreter.SetMember(child, rest, 0, value));
    }

    /// <summary>Resolves the object argument of <c>%comget</c>/<c>%comset</c>/<c>#COM</c>: a variable name or an expression.</summary>
    public static ScriptObject? Resolve(ZScriptEngine engine, string raw, Func<ZValue> evaluate, ExecutionFrame f)
    {
        raw = raw.Trim();
        if (raw.Length > 0 && (Scan.IsNameStart(raw[0]) || raw[0] == '$') && raw.Skip(1).All(ch => Scan.IsNameChar(ch) || ch == '/'))
        {
            if (raw[0] == '$') return f.TryGetLocal(raw[1..], out var local) ? local.AsObject() : null;
            var v = engine.Variables.Find(raw, f);
            return v is null ? null : engine.Variables.Read(v).AsObject();
        }
        return evaluate().AsObject();
    }
}

/// <summary>Per-engine state of the database module, the SQL connections and the HTTP client.</summary>
internal sealed class ScriptServices
{
    private static readonly ConditionalWeakTable<ZScriptEngine, ScriptServices> All = new();

    private ScriptServices(ZScriptEngine engine)
    {
        Database = new RecordDatabaseModule(engine);
        Sql = new SqlConnections(engine);
    }

    public static ScriptServices For(ZScriptEngine engine) => All.GetValue(engine, e => new ScriptServices(e));

    public RecordDatabaseModule Database { get; }

    public SqlConnections Sql { get; }
}
