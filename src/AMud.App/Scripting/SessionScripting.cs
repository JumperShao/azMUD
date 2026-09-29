using System.Runtime.CompilerServices;
using AMud.Client;
using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.Import.Native;
using AMud.Lua;
using AMud.ZScript;

namespace AMud.App.Scripting;

/// <summary>
/// The script engines of one session: a <see cref="ZScriptEngine"/> (which becomes the session's command processor and
/// trigger pattern compiler) and a <see cref="LuaScriptEngine"/> whose <c>zs</c> object reaches zScript through a
/// <see cref="ZScriptBridge"/>. <c>#LUA</c> and Lua-language settings (triggers, aliases, events, <c>#FUNCTION</c>
/// bodies called from zScript) run in the Lua engine through <see cref="IClientHost.RunScript"/> /
/// <see cref="IClientHost.GetEngine"/>; zScript functions called from Lua run in the zScript engine.
/// </summary>
/// <remarks>
/// Created by <see cref="Session.ClientSessionFactory"/> for every client session (see <see cref="Attach"/>) and disposed
/// with it (<see cref="Session.ClientMudSession.Dispose"/>). Per-profile files live under
/// <c>&lt;data&gt;/sessions/&lt;profile&gt;/</c>: Lua modules in <c>scripts/</c> (<c>require</c>, <c>dofile</c>),
/// zScript <c>#FILE</c>/<c>#READ</c> files in the folder itself, and logs in <c>logs/</c>.
/// </remarks>
public sealed class SessionScripting : IDisposable
{
    private static readonly ConditionalWeakTable<ClientSession, SessionScripting> Attached = new();
    private bool _disposed;

    private SessionScripting(ClientSession session, string dataRoot)
    {
        Session = session;
        ProfileDirectory = ProfileDirectoryFor(dataRoot, session.Profile);
        ZScript = new ZScriptEngine(new ZScriptOptions { DataDirectory = ProfileDirectory });
        Bridge = new ZScriptBridge(ZScript);
        Lua = new LuaScriptEngine(new LuaEngineOptions { ScriptsDirectory = Path.Combine(ProfileDirectory, "scripts") })
        {
            Bridge = Bridge,
        };
        // zScript first: it becomes the command processor and the pattern compiler (ClientSession.RegisterEngine).
        session.RegisterEngine(ZScript);
        session.RegisterEngine(Lua);
    }

    /// <summary>The session the engines are registered with.</summary>
    public ClientSession Session { get; }

    public ZScriptEngine ZScript { get; }

    public LuaScriptEngine Lua { get; }

    public ZScriptBridge Bridge { get; }

    /// <summary>The profile's folder under the data directory (zScript data files; Lua modules in <c>scripts/</c>).</summary>
    public string ProfileDirectory { get; }

    /// <summary>Where the profile's logs go by default.</summary>
    public string LogDirectory => Path.Combine(ProfileDirectory, "logs");

    /// <summary>The per-profile folder of <paramref name="profile"/> under <paramref name="dataRoot"/>.</summary>
    public static string ProfileDirectoryFor(string dataRoot, Profile profile) =>
        Path.Combine(dataRoot, "sessions", ProfileStore.ToFileStem(profile.Name.Length > 0 ? profile.Name : "session"));

    /// <summary>Creates the engines for <paramref name="session"/> and registers them (a Configure hook).</summary>
    public static SessionScripting Attach(ClientSession session, string dataRoot)
    {
        var scripting = new SessionScripting(session, dataRoot);
        Attached.AddOrUpdate(session, scripting);
        return scripting;
    }

    /// <summary>The engines attached to <paramref name="session"/>, if any.</summary>
    public static SessionScripting? For(ClientSession session) => Attached.TryGetValue(session, out var s) ? s : null;

    /// <summary>Stops every running and waiting script in both engines (ESC). Safe from any thread.</summary>
    public void Abort() => Session.AbortScripts();

    /// <summary>
    /// Expands a status-bar expression (<c>HP: @hp</c>) as <c>#STATUS</c> does. Script thread only.
    /// </summary>
    public string Expand(string text) => ZScript.Expand(text);

    /// <summary>Evaluates a zScript expression (gauge values). Script thread only.</summary>
    public string Evaluate(string expression) => ZScript.Evaluate(expression, new ScriptContext());

    /// <summary>
    /// <see cref="Expand"/>, or null when the text produced a zScript error (which the engine has reported).
    /// </summary>
    public string? TryExpand(string text) => Guarded(() => ZScript.Expand(text));

    /// <summary><see cref="Evaluate"/>, or null when the expression produced a zScript error (reported by the engine).</summary>
    public string? TryEvaluate(string expression) => Guarded(() => Evaluate(expression));

    private string? Guarded(Func<string> f)
    {
        var failed = false;
        void OnDiagnostic(string _) => failed = true;
        ZScript.Diagnostic += OnDiagnostic;
        try
        {
            var result = f();
            return failed ? null : result;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
        finally
        {
            ZScript.Diagnostic -= OnDiagnostic;
        }
    }

    /// <summary>Removes the Lua engine's callback settings and closes the Lua state. Script thread only.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Session.AbortScripts();
        Lua.Dispose();
        Attached.Remove(Session);
    }
}
