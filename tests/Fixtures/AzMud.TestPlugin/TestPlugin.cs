using AzMud.PluginApi;

namespace AzMud.TestPlugin;

/// <summary>A minimal plugin used by PluginHostTests. Loaded from a real DLL through the same path as user plugins.</summary>
public sealed class TestPlugin : IAzMudPlugin
{
    public string Name => "test";

    public static int InitializeCount { get; private set; }
    public static int ShutdownCount { get; private set; }

    public void Initialize(IAzMudApi api)
    {
        InitializeCount++;
        api.RegisterFunction("test.echo", args => string.Join("|", args));
        api.RegisterFunction("test.throw", _ => throw new InvalidOperationException("boom"));
        api.RegisterFunction("test.event", args =>
        {
            api.RaiseEvent("test.event", args);
            return "raised";
        });
        api.RegisterFunction("test.add", args =>
            (args.Length >= 2 && long.TryParse(args[0], out var a) && long.TryParse(args[1], out var b)
                ? (a + b).ToString()
                : "0"));
    }

    public void Shutdown() => ShutdownCount++;
}
