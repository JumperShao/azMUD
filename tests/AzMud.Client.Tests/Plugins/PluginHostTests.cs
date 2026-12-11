using AzMud.Client.Tests.Support;
using AzMud.Core.Scripting;

namespace AzMud.Client.Tests.Plugins;

/// <summary>Exercises the real load → call → unload path with a real DLL and a real session dispatcher.</summary>
public class PluginHostTests
{
    private static string PluginDll => Path.Combine(AppContext.BaseDirectory, "AzMud.TestPlugin.dll");

    private static SessionHarness NewSession() => new();

    [Fact]
    public async Task Load_RegistersFunctions_AndCall_ReturnsTheirResult()
    {
        await using var h = NewSession();
        var host = h.Session.PluginHost;

        var message = host.Load(PluginDll, "test");

        Assert.Contains("loaded 'test'", message);
        Assert.True(host.IsLoaded("test"));
        Assert.Contains("test", host.LoadedPlugins);
        Assert.Equal("a|b|c", host.Call("test.echo", ["a", "b", "c"]));
        Assert.Equal("7", host.Call("test.add", ["3", "4"]));
    }

    [Fact]
    public async Task Call_UnknownFunction_ReturnsNull()
    {
        await using var h = NewSession();
        var host = h.Session.PluginHost;
        host.Load(PluginDll, "test");

        Assert.Null(host.Call("test.missing", []));
    }

    [Fact]
    public async Task Load_SameAliasAndPath_IsIdempotent()
    {
        await using var h = NewSession();
        var host = h.Session.PluginHost;

        host.Load(PluginDll, "test");
        var second = host.Load(PluginDll, "test");

        Assert.Contains("already loaded", second);
        Assert.Single(host.LoadedPlugins);
    }

    [Fact]
    public async Task Unload_RemovesFunctions_AndReportsUnknownAlias()
    {
        await using var h = NewSession();
        var host = h.Session.PluginHost;
        host.Load(PluginDll, "test");

        Assert.True(host.Unload("test"));
        Assert.False(host.IsLoaded("test"));
        Assert.Empty(host.LoadedPlugins);
        Assert.Null(host.Call("test.echo", ["a"]));
        Assert.False(host.Unload("test"));
    }

    [Fact]
    public async Task PluginRaisedEvent_ReachesTheScriptThread()
    {
        await using var h = NewSession();
        var host = h.Session.PluginHost;
        host.Load(PluginDll, "test");
        var seen = new List<(string Name, IReadOnlyList<string> Args)>();
        h.Session.EventRaised += (_, e) => seen.Add((e.Name, e.Args));

        Assert.Equal("raised", host.Call("test.event", ["hello"]));
        // RaiseEvent is posted; the event runs when the script thread processes its queue.
        Assert.Empty(seen);
        h.Run();

        var ev = Assert.Single(seen);
        Assert.Equal("test.event", ev.Name);
        Assert.Equal(["hello"], ev.Args.ToArray());
    }

    [Fact]
    public async Task ThrowingFunction_ReportsError_AndReturnsEmpty()
    {
        await using var h = NewSession();
        var host = h.Session.PluginHost;
        host.Load(PluginDll, "test");

        Assert.Equal("", host.Call("test.throw", []));
        Assert.Contains(h.Texts, line => line.Contains("test.throw", StringComparison.Ordinal) && line.Contains("boom", StringComparison.Ordinal));
    }
}
