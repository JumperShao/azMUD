using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.Lua.Tests.Fakes;

/// <summary>A scriptable <see cref="IZScriptBridge"/> that records calls.</summary>
public sealed class FakeZScriptBridge : IZScriptBridge
{
    public Dictionary<string, Func<IReadOnlyList<object?>, ScriptContext, SettingItem?>> Commands { get; } = new();
    public Dictionary<string, Func<IReadOnlyList<object?>, object?>> Functions { get; } = new();
    public Dictionary<string, Func<IReadOnlyList<object?>, object?>> UserFunctions { get; } = new();
    public Dictionary<string, object?> SystemVariables { get; } = new();
    public List<(string Kind, string Name, IReadOnlyList<object?> Args)> Calls { get; } = new();
    public Func<string, object?> Evaluator { get; set; } = e => "eval:" + e;

    public bool HasCommand(string name) => Commands.ContainsKey(name);
    public bool HasFunction(string name) => Functions.ContainsKey(name);
    public bool HasSystemVariable(string name) => SystemVariables.ContainsKey(name);

    public SettingItem? ExecuteCommand(string name, IReadOnlyList<object?> args, ScriptContext context)
    {
        Calls.Add(("cmd", name, args));
        return Commands.TryGetValue(name, out var c) ? c(args, context) : throw new InvalidOperationException($"no command {name}");
    }

    public object? CallFunction(string name, IReadOnlyList<object?> args, ScriptContext context)
    {
        Calls.Add(("func", name, args));
        return Functions.TryGetValue(name, out var f) ? f(args) : throw new InvalidOperationException($"no function %{name}");
    }

    public object? CallUserFunction(string name, IReadOnlyList<object?> args, ScriptContext context)
    {
        Calls.Add(("userfunc", name, args));
        return UserFunctions.TryGetValue(name, out var f) ? f(args) : throw new InvalidOperationException($"function @{name} not found");
    }

    public object? GetSystemVariable(string name, ScriptContext context)
    {
        Calls.Add(("sys", name, []));
        return SystemVariables.GetValueOrDefault(name);
    }

    public object? Evaluate(string expression, ScriptContext context)
    {
        Calls.Add(("eval", expression, []));
        return Evaluator(expression);
    }
}
