namespace AzMud.Lua;

/// <summary>Library features that are removed from the Lua sandbox unless explicitly allowed.</summary>
[Flags]
public enum LuaUnsafeFeatures
{
    /// <summary>The default: a sandboxed environment suitable for scripts downloaded from strangers.</summary>
    None = 0,

    /// <summary>The <c>io</c> library (unrestricted file access).</summary>
    Io = 1,

    /// <summary><c>os.execute</c>, <c>os.exit</c>, <c>os.getenv</c>, <c>os.setlocale</c>.</summary>
    OsProcess = 2,

    /// <summary><c>os.remove</c>, <c>os.rename</c>, <c>os.tmpname</c>.</summary>
    OsFiles = 4,

    /// <summary>The full <c>debug</c> library (otherwise only <c>debug.traceback</c> is available).</summary>
    Debug = 8,

    /// <summary>Loading precompiled bytecode with <c>load</c> (malformed bytecode can crash the VM).</summary>
    Bytecode = 16,

    /// <summary><c>package.loadlib</c> and C modules via <c>require</c>.</summary>
    NativeModules = 32,

    /// <summary><c>dofile</c>/<c>loadfile</c>/<c>require</c> from any path, not just the configured script directories.</summary>
    AnyFilePath = 64,

    /// <summary>Everything above.</summary>
    All = Io | OsProcess | OsFiles | Debug | Bytecode | NativeModules | AnyFilePath,
}

/// <summary>Configuration for a <see cref="LuaScriptEngine"/>.</summary>
public sealed class LuaEngineOptions
{
    /// <summary>
    /// Maximum Lua VM instructions one top-level script execution may run before it is stopped with an error
    /// (runaway-loop protection). Null disables the limit. The default is 200 million (roughly a second of work).
    /// </summary>
    public long? MaxInstructions { get; init; } = 200_000_000;

    /// <summary>Maximum wall-clock time for one top-level script execution. Null disables the limit. Default 5 seconds.</summary>
    public TimeSpan? TimeLimit { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Maximum memory, in bytes, the Lua state may use before running scripts are stopped. Null disables. Default 512 MB.</summary>
    public long? MemoryLimitBytes { get; init; } = 512L * 1024 * 1024;

    /// <summary>How many VM instructions run between limit checks. Lower is more precise but slower. Default 1000.</summary>
    public int CheckInterval { get; init; } = 1000;

    /// <summary>Maximum nesting of Lua executions (Lua → command → alias → Lua ...). Default 50.</summary>
    public int MaxNestingDepth { get; init; } = 50;

    /// <summary>Number of compiled script bodies kept in the cache (least recently used are evicted). Default 4096.</summary>
    public int CacheCapacity { get; init; } = 4096;

    /// <summary>
    /// The per-profile scripts directory. <c>require("foo.bar")</c> loads <c>foo/bar.lua</c> or <c>foo/bar/init.lua</c>
    /// from here, and <c>dofile</c>/<c>loadfile</c> resolve relative paths against it. Paths outside it are refused.
    /// Null means only <c>package.preload</c> modules can be required.
    /// </summary>
    public string? ScriptsDirectory { get; init; }

    /// <summary>
    /// Extra directories searched by <c>require</c>, <c>dofile</c> and <c>loadfile</c> after
    /// <see cref="ScriptsDirectory"/>, in the order given. Use this for shared code (for example a
    /// <c>common</c> folder in the user data directory) that every profile can read but cannot change
    /// by accident: a module in the profile's own scripts directory always wins over one here.
    /// Paths are still sandboxed: nothing outside these directories can be loaded.
    /// </summary>
    public IReadOnlyList<string>? AdditionalScriptDirectories { get; init; }

    /// <summary>Sandbox relaxations. Default <see cref="LuaUnsafeFeatures.None"/>.</summary>
    public LuaUnsafeFeatures AllowedUnsafeFeatures { get; init; } = LuaUnsafeFeatures.None;

    /// <summary>
    /// Adds the Lua 5.1 functions cMUD scripts use and that Lua 5.4 removed: <c>loadstring</c>, <c>unpack</c>,
    /// <c>table.getn/maxn/foreach/foreachi</c>, <c>math.pow/mod/ldexp/frexp/log10/atan2/cosh/sinh/tanh</c>,
    /// <c>string.gfind</c>, <c>getfenv</c>/<c>setfenv</c>, <c>gcinfo</c>. Default true.
    /// </summary>
    public bool Lua51Compatibility { get; init; } = true;

    /// <summary>Appends the Lua stack traceback to error messages sent to <c>IClientHost.Error</c>. Default false.</summary>
    public bool IncludeTraceback { get; init; }
}
