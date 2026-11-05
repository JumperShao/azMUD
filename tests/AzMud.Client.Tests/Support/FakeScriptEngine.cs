using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.Client.Tests.Support;

/// <summary>
/// A script engine for tests: records every execution and runs a C# handler registered for the exact
/// script text, if any (e.g. <c>engine.On("gag", ctx => ctx.Line!.Gagged = true)</c>).
/// </summary>
public sealed class FakeScriptEngine(ScriptLanguage language = ScriptLanguage.ZScript) : IScriptEngine
{
    private readonly Dictionary<string, Action<ScriptContext>> _handlers = new();
    private readonly Dictionary<string, Func<ScriptContext, string>> _expressions = new();

    public ScriptLanguage Language { get; } = language;

    public IClientHost? Host { get; private set; }

    public List<(string Code, ScriptContext Context)> Executions { get; } = new();

    public IEnumerable<string> Executed => Executions.Select(e => e.Code);

    public FakeScriptEngine On(string code, Action<ScriptContext> handler)
    {
        _handlers[code] = handler;
        return this;
    }

    public FakeScriptEngine OnEvaluate(string expression, Func<ScriptContext, string> handler)
    {
        _expressions[expression] = handler;
        return this;
    }

    public void Initialize(IClientHost host) => Host = host;

    public void Execute(string code, ScriptContext context)
    {
        Executions.Add((code, context));
        if (_handlers.TryGetValue(code, out var h)) h(context);
    }

    public string Evaluate(string expression, ScriptContext context) =>
        _expressions.TryGetValue(expression, out var h) ? h(context) : "";

    /// <summary>Items passed to <see cref="SettingsChanged"/> (null = bulk change).</summary>
    public List<SettingItem?> SettingsChanges { get; } = new();

    public int Aborts { get; private set; }

    public void SettingsChanged(SettingItem? item) => SettingsChanges.Add(item);

    public void Abort() => Aborts++;
}

/// <summary>A command processor that records input and optionally forwards it.</summary>
public sealed class RecordingCommandProcessor(Action<string>? forward = null) : ICommandProcessor
{
    public List<string> Inputs { get; } = new();

    public void ProcessInput(string input, ScriptContext? context = null)
    {
        Inputs.Add(input);
        forward?.Invoke(input);
    }
}
