using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Tests;

/// <summary>Common setup: an engine attached to a <see cref="FakeClientHost"/>.</summary>
public abstract class ScriptTestBase
{
    /// <summary>Deterministic defaults: a seeded random source, and no time-based yields (see UiCommandTests for those).</summary>
    protected ScriptTestBase() : this(new ZScriptOptions { Random = new Random(42), YieldInterval = TimeSpan.FromDays(1) }) { }

    protected ScriptTestBase(ZScriptOptions options)
    {
        Host = new FakeClientHost();
        Engine = new ZScriptEngine(options);
        Host.Engine = Engine;
        Engine.Initialize(Host);
    }

    protected FakeClientHost Host { get; }

    protected ZScriptEngine Engine { get; }

    protected Profile Profile => Host.Profile;

    /// <summary>Runs a stored script (default special characters) and any zero-delay continuations.</summary>
    protected void Run(string script, ScriptContext? context = null)
    {
        Engine.Execute(script, context ?? new ScriptContext());
        Host.Drain();
    }

    /// <summary>Processes command-line input.</summary>
    protected void Input(string text)
    {
        Engine.ProcessInput(text);
        Host.Drain();
    }

    protected ZValue Eval(string expression) => Engine.EvaluateExpression(expression);

    protected string EvalText(string expression) => Engine.EvaluateExpression(expression).AsString();

    protected string Var(string name) => Engine.GetVariable(name).AsString();

    protected void SetVar(string name, string value) => Engine.SetVariable(name, value);

    /// <summary>Runs <c>#SHOW</c>-free output: the echo produced by a script.</summary>
    protected string EchoOf(string script)
    {
        Host.EchoLines.Clear();
        Run(script);
        return string.Join("\n", Host.Echoes);
    }

    protected static ScriptContext Args(params string[] args)
    {
        var all = new List<string> { string.Join(' ', args) };
        all.AddRange(args);
        return new ScriptContext { Args = all };
    }

    protected void AssertNoErrors() => Assert.True(Host.Errors.Count == 0, "Errors: " + string.Join(" | ", Host.Errors));
}
