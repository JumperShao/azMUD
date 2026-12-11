using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Functions;

/// <summary>The single compile-time entry point for functions provided by external C# DLLs.</summary>
internal static partial class FunctionRegistrations
{
    private static void RegisterPlugins()
    {
        Ext("cs", "String,Expression?", c =>
        {
            var name = c.Text(0);
            if (name.Length == 0) return ZValue.Empty;
            if (c.Engine.Host?.PluginHost is not { } plugins)
            {
                c.Host.Error("this session does not support C# plugins");
                return ZValue.Empty;
            }
            var args = new string[Math.Max(0, c.Count - 1)];
            for (var i = 0; i < args.Length; i++) args[i] = c.Value(i + 1).AsString();
            var result = plugins.Call(name, args);
            if (result is null)
            {
                c.Host.Error($"no C# plugin function named '{name}' is loaded");
                return ZValue.Empty;
            }
            return ZValue.FromString(result);
        }, "azMUD extension: call a function in a DLL loaded with #CSLOAD");
    }
}
