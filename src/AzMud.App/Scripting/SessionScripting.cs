using System.Runtime.CompilerServices;
using AzMud.Client;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.App.Services;
using AzMud.Lua;
using AzMud.ZScript;

namespace AzMud.App.Scripting;

/// <summary>
/// The script engines of one session: a <see cref="ZScriptEngine"/> (which becomes the session's command processor and
/// trigger pattern compiler) and a <see cref="LuaScriptEngine"/> whose <c>zs</c> object reaches zScript through a
/// <see cref="ZScriptBridge"/>. <c>#LUA</c> and Lua-language settings (triggers, aliases, events, <c>#FUNCTION</c>
/// bodies called from zScript) run in the Lua engine through <see cref="IClientHost.RunScript"/> /
/// <see cref="IClientHost.GetEngine"/>; zScript functions called from Lua run in the zScript engine.
/// </summary>
/// <remarks>
/// Created by <see cref="Session.ClientSessionFactory"/> for every client session (see <see cref="Attach"/>) and disposed
/// with it (<see cref="Session.ClientMudSession.Dispose"/>). Per-session files live in the session folder,
/// <c>~/.azMUD/sessions/&lt;session&gt;/</c> (<see cref="SessionPaths"/>): Lua modules in <c>scripts/</c> (<c>require</c>,
/// <c>dofile</c>), zScript's data directory in <c>data/</c> (<c>#FILE</c>/<c>#READ</c>, <c>#SQLDB</c>, record databases,
/// <c>%getglobal</c>, <c>#LOAD</c>), logs in <c>logs/</c> and sounds in <c>sounds/</c>. Lua also searches the
/// application-wide <c>common/</c> folder after the session's own scripts. The folder is marked in use
/// (<see cref="SessionFolders.Use"/>) while the engines live, so renaming the session does not move it under them.
/// </remarks>
public sealed class SessionScripting : IDisposable
{
    private static readonly ConditionalWeakTable<ClientSession, SessionScripting> Attached = new();
    private readonly IDisposable _folderUse;
    private bool _disposed;

    private SessionScripting(ClientSession session, string dataRoot)
    {
        Session = session;
        ProfileDirectory = ProfileDirectoryFor(dataRoot, session.Profile);
        SessionFolders.Register(session.Profile, ProfileDirectory);
        _folderUse = SessionFolders.Use(ProfileDirectory);
        Paths = new SessionPaths(ProfileDirectory).Ensure();
        // Lua modules shared by every session: the session's own scripts/ wins, common/ is the fallback.
        var common = Path.Combine(dataRoot, AppPaths.CommonFolderName);
        Directory.CreateDirectory(common);
        CommonScriptsDirectory = common;
        // %setglobal values are the application's (cMUD's [User] section of CMUD.INI), kept beside the sessions.
        ZScript = new ZScriptEngine(new ZScriptOptions { DataDirectory = Paths.Data, GlobalsFile = Path.Combine(dataRoot, "globals.ini") });
        Bridge = new ZScriptBridge(ZScript);
        Lua = new LuaScriptEngine(new LuaEngineOptions
        {
            ScriptsDirectory = Paths.Scripts,
            AdditionalScriptDirectories = [common],
        })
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

    /// <summary>The session folder (<c>~/.azMUD/sessions/&lt;session&gt;/</c>).</summary>
    public string ProfileDirectory { get; }

    /// <summary>The files and folders of the session folder.</summary>
    public SessionPaths Paths { get; }

    /// <summary>Lua modules available to every session (the data directory's <c>common/</c> folder).</summary>
    public string CommonScriptsDirectory { get; }

    /// <summary>zScript's data directory (<c>data/</c> in the session folder).</summary>
    public string DataDirectory => Paths.Data;

    /// <summary>Where the profile's logs go by default.</summary>
    public string LogDirectory => Paths.Logs;

    /// <summary>
    /// The session folder of <paramref name="profile"/>: the one the profile store uses for it (a name collision gives
    /// <c>Name (2)</c>), else <c>&lt;dataRoot&gt;/sessions/&lt;safe name&gt;</c>.
    /// </summary>
    public static string ProfileDirectoryFor(string dataRoot, Profile profile) =>
        SessionFolders.For(profile, Path.Combine(dataRoot, AppPaths.SessionsFolderName));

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
        _folderUse.Dispose();
    }
}
