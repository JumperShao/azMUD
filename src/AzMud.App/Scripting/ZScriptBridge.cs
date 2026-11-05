using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Lua;
using AzMud.ZScript;
using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.App.Scripting;

/// <summary>
/// Lua's <see cref="IZScriptBridge"/> over the public interop API of <see cref="ZScriptEngine"/>: <c>zs.cmd</c>,
/// <c>zs.func</c>, <c>zs.sys</c>, <c>zs.execfunc</c> and <c>zs.eval</c>/<c>azmud.eval</c> reach zScript.
/// </summary>
/// <remarks>
/// Values cross as plain .NET values (see <see cref="IZScriptBridge"/>): zScript lists become lists and records become
/// dictionaries. Commands run with already-evaluated arguments (<see cref="ZScriptEngine.ExecuteCommandAsync"/>); for
/// commands that create or change a setting, the affected setting is found afterwards (a setting of the command's
/// kind that did not exist before, else the existing one the arguments name) and returned to Lua as an object.
/// </remarks>
public sealed class ZScriptBridge(ZScriptEngine engine) : IZScriptBridge
{
    private static readonly HashSet<string> Functions = new(ZScriptEngine.FunctionNames, StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> _commands = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Setting kinds that a command creates or changes (full command names).</summary>
    private static readonly Dictionary<string, SettingKind[]> SettingCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ALIAS"] = [SettingKind.Alias],
        ["VARIABLE"] = [SettingKind.Variable],
        ["NEWVAR"] = [SettingKind.Variable],
        ["TEMPVAR"] = [SettingKind.Variable],
        ["VARFUNC"] = [SettingKind.Variable],
        ["ADDITEM"] = [SettingKind.Variable],
        ["DELITEM"] = [SettingKind.Variable],
        ["ADDKEY"] = [SettingKind.Variable],
        ["DELKEY"] = [SettingKind.Variable],
        ["ADD"] = [SettingKind.Variable],
        ["MATH"] = [SettingKind.Variable],
        ["TRIGGER"] = [SettingKind.Trigger, SettingKind.Alarm],
        ["ACTION"] = [SettingKind.Trigger, SettingKind.Alarm],
        ["TEMP"] = [SettingKind.Trigger, SettingKind.Alarm],
        ["REGEX"] = [SettingKind.Trigger],
        ["ONINPUT"] = [SettingKind.Trigger],
        ["MXPTRIG"] = [SettingKind.Trigger],
        ["CONDITION"] = [SettingKind.Trigger],
        ["ALARM"] = [SettingKind.Alarm],
        ["EVENT"] = [SettingKind.Event],
        ["PATH"] = [SettingKind.Path],
        ["KEY"] = [SettingKind.Macro],
        ["BUTTON"] = [SettingKind.Button],
        ["GAUGE"] = [SettingKind.Gauge],
        ["STATUS"] = [SettingKind.StatusBar],
        ["STWIN"] = [SettingKind.StatusBar],
        ["CLASS"] = [SettingKind.Class],
        ["MODULE"] = [SettingKind.Class],
        ["FUNCTION"] = [SettingKind.Function],
        ["MENU"] = [SettingKind.Menu],
        ["TAB"] = [SettingKind.TabWord],
        ["DIRECTION"] = [SettingKind.Direction],
        ["LOCATION"] = [SettingKind.Location],
    };

    public ZScriptEngine Engine { get; } = engine;

    public bool HasCommand(string name) => ResolveCommand(name) is not null;

    public bool HasFunction(string name) => Functions.Contains(name.TrimStart('%'));

    public bool HasSystemVariable(string name) => Engine.GetPredefined(name).Kind != ZValueKind.Null;

    public SettingItem? ExecuteCommand(string name, IReadOnlyList<object?> args, ScriptContext context)
    {
        var command = ResolveCommand(name) ?? throw new ArgumentException($"there is no zScript command #{name.ToUpperInvariant()}");
        var text = args.Select(ZScriptValues.ToText).ToList();
        SettingCommands.TryGetValue(command, out var kinds);
        var before = kinds is null ? null : new HashSet<SettingItem>(Engine.Profile.Root.Descendants(), ReferenceEqualityComparer.Instance);

        var task = Engine.ExecuteCommandAsync(command, text, context);
        if (task.IsFaulted) task.GetAwaiter().GetResult(); // a Lua error at the calling line

        if (kinds is null || before is null) return null;
        var all = Engine.Profile.Root.Descendants().ToList();
        return all.FirstOrDefault(s => kinds.Contains(s.Kind) && !before.Contains(s))
               ?? all.FirstOrDefault(s => kinds.Contains(s.Kind) && Names(s, text));
    }

    public object? CallFunction(string name, IReadOnlyList<object?> args, ScriptContext context) =>
        ToBridge(Engine.CallFunction(name, args.Select(FromBridge).ToList(), context));

    public object? CallUserFunction(string name, IReadOnlyList<object?> args, ScriptContext context) =>
        ToBridge(Engine.CallUserFunction(name, args.Select(FromBridge).ToList(), context));

    public object? GetSystemVariable(string name, ScriptContext context) => ToBridge(Engine.GetPredefined(name, context));

    public object? Evaluate(string expression, ScriptContext context) => ToBridge(Engine.EvaluateExpression(expression, context));

    /// <summary>The full command name for a name or abbreviation (<c>var</c> → <c>VARIABLE</c>), or null.</summary>
    private string? ResolveCommand(string name)
    {
        name = name.Trim().TrimStart('#');
        if (name.Length == 0 || name.Any(char.IsWhiteSpace)) return null;
        if (_commands.TryGetValue(name, out var cached)) return cached;
        string? resolved = null;
        try
        {
            if (Engine.Parse("#" + name).Root.Statements is [CommandStatement statement]) resolved = statement.Command.Name;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            resolved = null;
        }
        _commands[name] = resolved;
        return resolved;
    }

    /// <summary>True if one of the first two arguments identifies <paramref name="setting"/>.</summary>
    private static bool Names(SettingItem setting, IReadOnlyList<string> args)
    {
        foreach (var raw in args.Take(2))
        {
            var arg = raw.Trim();
            var paren = arg.IndexOf('(');
            var baseName = paren > 0 ? arg[..paren] : arg;
            if (baseName.Length == 0) continue;
            if (Eq(setting.Name, baseName)) return true;
            var match = setting switch
            {
                Trigger t => t.Pattern == arg,
                Alarm a => a.TimeSpec == arg,
                EventSetting e => Eq(e.EventName, baseName),
                Button b => Eq(b.Caption, arg),
                MenuItem m => Eq(m.Caption, arg),
                Gauge g => Eq(g.Caption, arg),
                StatusBarItem s => s.Expression == arg,
                ClassFolder c => Eq(c.FullPath, arg),
                _ => false,
            };
            if (match) return true;
        }
        return false;

        static bool Eq(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A zScript value as a bridge value: null, string, long, double, list or dictionary.</summary>
    public static object? ToBridge(ZValue value) => value.Kind switch
    {
        ZValueKind.Null => null,
        ZValueKind.Integer => value.AsInteger(),
        ZValueKind.Float => value.AsDouble(),
        ZValueKind.List => value.AsList().Select(ToBridge).ToList(),
        ZValueKind.Record => value.AsRecord().ToDictionary(p => p.Key, p => ToBridge(p.Value), StringComparer.OrdinalIgnoreCase),
        _ => value.AsString(),
    };

    /// <summary>A bridge value (from Lua) as a zScript value; dictionaries become records, lists string lists.</summary>
    public static ZValue FromBridge(object? value) => value switch
    {
        null => ZValue.Null,
        ZValue z => z,
        string s => s,
        IReadOnlyDictionary<string, object?> d => ZValue.FromRecord(new ZRecord(d.Select(p => KeyValuePair.Create(p.Key, FromBridge(p.Value))))),
        IDictionary<string, object?> d => ZValue.FromRecord(new ZRecord(d.Select(p => KeyValuePair.Create(p.Key, FromBridge(p.Value))))),
        System.Collections.IDictionary d => ZValue.FromRecord(new ZRecord(d.Keys.Cast<object>()
            .Select(k => KeyValuePair.Create(Convert.ToString(k, System.Globalization.CultureInfo.InvariantCulture) ?? "", FromBridge(d[k]))))),
        System.Collections.IEnumerable items and not string => ZValue.FromList(new ZList(items.Cast<object?>().Select(FromBridge))),
        _ => ZScriptEngine.FromClrValue(value),
    };
}
