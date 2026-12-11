using AzMud.Core.Scripting;

namespace AzMud.ZScript.Tests;

/// <summary>The <c>%cs()</c> entry point is the only plugin name known at parse time.</summary>
public class PluginFunctionTests : ScriptTestBase
{
    [Fact]
    public void Cs_CallsTheRegisteredPluginFunction()
    {
        Host.PluginHostOverride = new StubPluginHost();

        Assert.Equal("a+b", EvalText("%cs(\"test.echo\", \"a\", \"b\")"));
        Assert.Empty(Host.Errors);
    }

    [Fact]
    public void Cs_ReportsUnknownFunction()
    {
        Host.PluginHostOverride = new StubPluginHost();

        Assert.Equal("", EvalText("%cs(\"test.missing\", \"a\")"));
        Assert.Contains(Host.Errors, e => e.Contains("test.missing", StringComparison.Ordinal));
    }

    [Fact]
    public void CsUnload_ReportsTheResultFromTheSessionPluginHost()
    {
        Host.PluginHostOverride = new StubPluginHost();

        Run("#CSUNLOAD test");

        Assert.Contains(Host.Echoes, e => e.Contains("unloaded", StringComparison.Ordinal));
        AssertNoErrors();
    }

    [Fact]
    public void CsList_ShowsTheLoadedPlugins()
    {
        Host.PluginHostOverride = new StubPluginHost();

        Run("#CSLIST");

        Assert.Contains(Host.Echoes, e => e.Contains("stub", StringComparison.Ordinal));
        AssertNoErrors();
    }

    [Fact]
    public void CsLoad_ReportsTheResultFromTheSessionPluginHost()
    {
        Host.PluginHostOverride = new StubPluginHost();

        Run("#CSLOAD plugins/test.dll test");

        Assert.Contains(Host.Echoes, e => e.Contains("loaded", StringComparison.Ordinal));
        AssertNoErrors();
    }

    private sealed class StubPluginHost : IPluginHost
    {
        public IReadOnlyCollection<string> LoadedPlugins => ["stub"];

        public string Load(string path, string? alias = null) => "loaded";

        public bool Unload(string alias) => true;

        public bool IsLoaded(string alias) => true;

        public string? Call(string name, string[] args) =>
            name == "test.echo" ? string.Join("+", args) : null;
    }
}
