// The public contract for azMUD's external C# plugins. A plugin DLL only references this assembly; it must not
// reference azMUD's ZScript/Lua/App assemblies. Everything crossing the boundary is a string.
namespace AzMud.PluginApi;

/// <summary>A function a plugin makes available to zScript through <c>%cs("name", args...)</c>.</summary>
/// <param name="args">The evaluated function arguments, as strings. Missing arguments are empty strings.</param>
/// <returns>The function's result; an empty string is returned to zScript as an empty value.</returns>
public delegate string PluginFunction(string[] args);

/// <summary>Implemented by every plugin class that should be loaded from a DLL.</summary>
public interface IAzMudPlugin
{
    /// <summary>The short name used by <c>#CSLOAD</c>/<c>#CSUNLOAD</c> diagnostics.</summary>
    string Name { get; }

    /// <summary>Called once on the session's script thread. Register functions and start background work here.</summary>
    void Initialize(IAzMudApi api);

    /// <summary>
    /// Called when the plugin is unloaded or the session closes. Stop sockets, timers and background threads here.
    /// </summary>
    void Shutdown();
}

/// <summary>The small, string-only API a plugin gets from the host.</summary>
/// <remarks>
/// <see cref="RegisterFunction"/>, <see cref="UnregisterFunction"/>, <see cref="Echo"/>, <see cref="Error"/> and
/// <see cref="SetStatus"/> must be called on the script thread (normally from <see cref="IAzMudPlugin.Initialize"/>
/// or from a registered function). <see cref="RaiseEvent"/>, <see cref="Post"/> and <see cref="Schedule"/> are safe
/// from any thread and marshal work onto the script thread.
/// </remarks>
public interface IAzMudApi
{
    /// <summary>Registers (or replaces) a function reachable as <c>%cs(name, ...)</c>.</summary>
    void RegisterFunction(string name, PluginFunction fn);

    /// <summary>Removes a previously registered function.</summary>
    void UnregisterFunction(string name);

    /// <summary>Displays a local line in the session output.</summary>
    void Echo(string text);

    /// <summary>Writes a diagnostic message to the session output.</summary>
    void Error(string text);

    /// <summary>Sets the status-bar text.</summary>
    void SetStatus(string text);

    /// <summary>
    /// Raises a zScript event. Thread-safe: the arguments are marshalled onto the script thread before the event
    /// handlers run, so a plugin's background thread can call this at any time.
    /// </summary>
    void RaiseEvent(string name, params string[] args);

    /// <summary>Queues an action on the session's script thread. Safe from any thread.</summary>
    void Post(Action action);

    /// <summary>Runs an action on the session's script thread after a delay. Safe from any thread.</summary>
    IDisposable Schedule(TimeSpan delay, Action action);
}
