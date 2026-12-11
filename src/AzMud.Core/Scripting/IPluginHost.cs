namespace AzMud.Core.Scripting;

/// <summary>
/// The session-scoped host for external C# plugins. Exposed through <see cref="IClientHost.PluginHost"/> so the
/// zScript commands and the <c>%cs</c> function can reach it without a reference to the concrete implementation.
/// </summary>
public interface IPluginHost
{
    /// <summary>The aliases of the currently loaded DLLs.</summary>
    IReadOnlyCollection<string> LoadedPlugins { get; }

    /// <summary>Loads a DLL and instantiates every exported <c>IAzMudPlugin</c> in it. Returns a diagnostic message.</summary>
    string Load(string path, string? alias = null);

    /// <summary>Unloads a DLL by alias, calling every plugin's Shutdown first. Returns false if it was not loaded.</summary>
    bool Unload(string alias);

    /// <summary>True if a DLL with this alias is loaded.</summary>
    bool IsLoaded(string alias);

    /// <summary>
    /// Calls a registered plugin function by its full name. Returns null when no function with that name exists.
    /// Runs on the caller's thread; the zScript <c>%cs</c> function calls this on the script thread.
    /// </summary>
    string? Call(string name, string[] args);
}
