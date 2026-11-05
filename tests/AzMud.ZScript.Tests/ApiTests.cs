using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Tests;

/// <summary>The public API used by the host and by other script engines (Lua's zs object).</summary>
public sealed class ApiTests : ScriptTestBase
{
    [Fact]
    public void EngineImplementsTheCoreContracts()
    {
        Assert.IsAssignableFrom<IScriptEngine>(Engine);
        Assert.IsAssignableFrom<ICommandProcessor>(Engine);
        Assert.IsAssignableFrom<IPatternCompiler>(Engine);
        Assert.Equal(ScriptLanguage.ZScript, Engine.Language);
    }

    [Fact]
    public void VariablesAndExpressions()
    {
        Engine.SetVariable("hp", 42);
        Assert.Equal(42, Engine.GetVariable("hp").AsInteger());
        Assert.Equal("43", Engine.EvaluateExpression("@hp+1").AsString());
        Engine.SetVariable("stats.str", 18);
        Assert.Equal("18", Engine.GetVariable("stats.str").AsString());
        Engine.SetVariable("x", "v", "SomeClass");
        Assert.Equal("SomeClass", Profile.All<Variable>().Single(v => v.Name == "x").Parent!.Name);
        Assert.True(Engine.GetVariable("undefined").IsEmpty);
    }

    [Fact]
    public void Expand()
    {
        Engine.SetVariable("who", "Zugg");
        Assert.Equal("hi Zugg!", Engine.Expand("hi @who!"));
    }

    [Fact]
    public void CallBuiltinAndUserFunctions()
    {
        Assert.Equal("bcd", Engine.CallFunction("copy", ["abcdef", 2, 3]).AsString());
        Assert.Equal("ABC", Engine.CallFunction("%upper", ["abc"]).AsString());
        Run("#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}");
        Assert.Equal(4, Engine.CallUserFunction("MySum", [1, 3]).AsInteger());
        Assert.Throws<ArgumentException>(() => Engine.CallFunction("nosuch", []));
    }

    [Fact]
    public async Task ExecuteCommandWithLiteralArguments()
    {
        await Engine.ExecuteCommandAsync("alias", ["kk", "kill %1"]);
        Assert.Equal("kill %1", Profile.All<Alias>().Single().Script);
        await Engine.ExecuteCommandAsync("#echo", ["@not expanded"]);
        Assert.Equal("@not expanded", Host.Echoes.Single());
    }

    [Fact]
    public void Predefined()
    {
        Assert.Equal("Zugg", Engine.GetPredefined("char").AsString());
        Assert.Equal("334", Engine.GetPredefined("%version").AsString());
    }

    [Fact]
    public void Parse_ReportsDiagnostics()
    {
        var parsed = Engine.Parse("#if (1 + ) {x}");
        Assert.True(parsed.HasErrors);
        Assert.Same(parsed, Engine.Parse("#if (1 + ) {x}")); // cached
    }

    [Fact]
    public void CommandAndFunctionNames()
    {
        Assert.Contains("TRIGGER", ZScriptEngine.CommandNames);
        Assert.Contains("copy", ZScriptEngine.FunctionNames);
        Assert.True(ZScriptEngine.CommandNames.Count() >= 250);
        Assert.True(ZScriptEngine.FunctionNames.Count() >= 231);
    }

    [Fact]
    public void DiagnosticEvent()
    {
        var messages = new List<string>();
        Engine.Diagnostic += messages.Add;
        Run("#nosuchcommand");
        Assert.Single(messages);
    }

    [Fact]
    public void EngineWithoutHostThrowsOnInput()
    {
        var engine = new ZScriptEngine();
        Assert.Throws<InvalidOperationException>(() => engine.ProcessInput("x"));
        Assert.Equal("3", engine.EvaluateExpression("1+2").AsString());
    }
}
