using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using AzMud.Lua.Tests.Fakes;

namespace AzMud.Lua.Tests;

public abstract class LuaTestBase : IDisposable
{
    protected LuaTestBase(LuaEngineOptions? options = null, bool withBridge = false)
    {
        Host = new FakeClientHost();
        Engine = new LuaScriptEngine(options ?? new LuaEngineOptions());
        if (withBridge)
        {
            Bridge = new FakeZScriptBridge();
            Engine.Bridge = Bridge;
        }
        Host.RegisterEngine(Engine);
    }

    protected FakeClientHost Host { get; }
    protected LuaScriptEngine Engine { get; }
    protected FakeZScriptBridge? Bridge { get; }
    protected Profile Profile => Host.Profile;

    /// <summary>Runs code and asserts there were no errors.</summary>
    protected object? Run(string code, ScriptContext? context = null)
    {
        var before = Host.Errors.Count;
        var result = Engine.Run(code, context ?? new ScriptContext());
        Assert.True(Host.Errors.Count == before, "Unexpected Lua error(s): " + string.Join("\n", Host.Errors.Skip(before)));
        return result;
    }

    /// <summary>Runs code expected to fail and returns the reported error text.</summary>
    protected string RunError(string code, ScriptContext? context = null)
    {
        Host.Errors.Clear();
        Engine.Run(code, context ?? new ScriptContext());
        Assert.True(Host.Errors.Count > 0, "Expected a Lua error but none was reported");
        return Host.Errors[^1];
    }

    protected static ScriptContext Captures(params string[] args) => new() { Args = args };

    protected static ScriptContext TriggerContext(string text, int matchStart = 0, int matchLength = 0, params string[] args)
    {
        var line = new LineContext(new StyledLine(text)) { MatchStart = matchStart, MatchLength = matchLength };
        return new ScriptContext { Args = args.Length > 0 ? args : [text], Line = line };
    }

    public void Dispose()
    {
        Engine.Dispose();
        GC.SuppressFinalize(this);
    }
}
