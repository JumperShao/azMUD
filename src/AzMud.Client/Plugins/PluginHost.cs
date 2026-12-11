using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.Loader;
using AzMud.Core.Scripting;
using AzMud.PluginApi;

namespace AzMud.Client.Plugins;

/// <summary>
/// The session-scoped host for external C# DLLs. Uses one collectible load context per DLL so a plugin can be
/// unloaded; the shared API assembly always resolves to the copy loaded by the app, which keeps type identities
/// (and therefore <see cref="IAzMudPlugin"/>) compatible across contexts.
/// </summary>
public sealed class PluginHost : IPluginHost
{
    private readonly IClientHost _host;
    private readonly object _gate = new();
    private readonly Dictionary<string, LoadedPlugin> _plugins = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (LoadedPlugin Owner, PluginFunction Function)> _functions =
        new(StringComparer.OrdinalIgnoreCase);

    public PluginHost(IClientHost host) => _host = host;

    public IReadOnlyCollection<string> LoadedPlugins
    {
        get { lock (_gate) return _plugins.Keys.ToArray(); }
    }

    public bool IsLoaded(string alias)
    {
        lock (_gate) return !string.IsNullOrEmpty(alias) && _plugins.ContainsKey(alias);
    }

    /// <summary>
    /// Loads <paramref name="path"/> and initializes every exported <see cref="IAzMudPlugin"/>. Throws on failure;
    /// the caller reports the exception through the script's error channel.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "Plugin types are instantiated from a user DLL loaded at run time, never trimmed with the app.")]
    [UnconditionalSuppressMessage("Trimming", "IL2072:RequiresUnreferencedCode",
        Justification = "Plugin types are instantiated from a user DLL loaded at run time, never trimmed with the app.")]
    public string Load(string path, string? alias = null)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("The DLL path is empty.", nameof(path));

        var fullPath = ResolvePath(path);
        // Framework exception messages are stripped by trimming; always include our own text so #CSLOAD
        // can tell the user what actually failed.
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"plugin DLL not found: '{fullPath}' (given: '{path}')", fullPath);
        alias = string.IsNullOrWhiteSpace(alias) ? Path.GetFileNameWithoutExtension(fullPath) : alias.Trim();
        if (alias.Length == 0) throw new ArgumentException("The plugin alias is empty.", nameof(alias));

        LoadedPlugin? loaded = null;
        lock (_gate)
        {
            if (_plugins.TryGetValue(alias, out var existing))
            {
                // #RELOADLUA re-runs onLoad, so loading the same DLL twice must not create a second context.
                if (string.Equals(existing.Path, fullPath, StringComparison.OrdinalIgnoreCase))
                    return $"plugin '{alias}' is already loaded";
                throw new InvalidOperationException(
                    $"plugin '{alias}' is already loaded from '{existing.Path}'; unload it first");
            }
        }

        var stage = "create load context";
        try
        {
            var context = new PluginLoadContext(alias, Path.GetDirectoryName(fullPath)!);
            stage = "load assembly";
            var assembly = context.LoadFromAssemblyPath(fullPath);
            stage = "scan plugin types";
            var types = FindPluginTypes(assembly);
            if (types.Count == 0)
            {
                context.Unload();
                throw new InvalidOperationException($"no public IAzMudPlugin class found in '{fullPath}'");
            }

            loaded = new LoadedPlugin(alias, fullPath, context);
            stage = "instantiate plugin class";
            foreach (var type in types)
            {
                var plugin = (IAzMudPlugin)Activator.CreateInstance(type)!;
                var api = new PluginApiAdapter(this, loaded);
                stage = $"initialize plugin class {type.FullName}";
                plugin.Initialize(api);
                loaded.Plugins.Add((plugin, api));
            }

            lock (_gate) _plugins.Add(alias, loaded);
            return $"loaded '{alias}' ({loaded.Plugins.Count} plugin class(es), {loaded.Functions.Count} function(s))";
        }
        catch (Exception ex)
        {
            if (loaded is not null) TearDown(loaded);
            // Trimming erases framework exception messages. FileName and the first stack frames survive,
            // so wrap with our own text to make #CSLOAD failures actionable.
            var missing = ex is FileNotFoundException fnf ? $" missing='{fnf.FileName}'" : "";
            var frames = string.Join(" <- ",
                (ex.StackTrace ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(3)
                    .Select(s => s.Trim()));
            throw new InvalidOperationException(
                $"plugin load failed during '{stage}' ({ex.GetType().Name}{missing}): {ex.Message} [{frames}]", ex);
        }
    }

    public bool Unload(string alias)
    {
        LoadedPlugin? loaded;
        lock (_gate)
        {
            if (!_plugins.Remove(alias, out loaded)) return false;
        }
        TearDown(loaded);
        return true;
    }

    /// <summary>Unloads every plugin. Called when the session is disposed.</summary>
    public void UnloadAll()
    {
        foreach (var alias in LoadedPlugins) Unload(alias);
    }

    public string? Call(string name, string[] args)
    {
        if (string.IsNullOrEmpty(name)) return null;
        PluginFunction? fn;
        lock (_gate)
        {
            fn = _functions.TryGetValue(name, out var entry) ? entry.Function : null;
        }
        if (fn is null) return null;

        try
        {
            return fn(args ?? []) ?? "";
        }
        catch (Exception ex)
        {
            _host.Error($"plugin function '{name}' failed: {ex.Message}");
            return "";
        }
    }

    internal void RegisterFunction(LoadedPlugin owner, string name, PluginFunction fn)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("The plugin function name is empty.", nameof(name));
        ArgumentNullException.ThrowIfNull(fn);
        lock (_gate)
        {
            _functions[name] = (owner, fn);
            if (!owner.Functions.Contains(name)) owner.Functions.Add(name);
        }
    }

    internal void UnregisterFunction(LoadedPlugin owner, string name)
    {
        lock (_gate)
        {
            if (_functions.TryGetValue(name, out var entry) && ReferenceEquals(entry.Owner, owner))
                _functions.Remove(name);
            owner.Functions.Remove(name);
        }
    }

    private void TearDown(LoadedPlugin loaded)
    {
        foreach (var (plugin, api) in loaded.Plugins.AsEnumerable().Reverse())
        {
            try { plugin.Shutdown(); }
            catch (Exception ex) { _host.Error($"plugin '{loaded.Alias}' failed to shut down: {ex.Message}"); }
            foreach (var name in api.Functions.ToArray()) UnregisterFunction(loaded, name);
        }
        loaded.Context.Unload();
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
        Justification = "The reflection target is a user DLL loaded at run time; it is never part of the trimmed app.")]
    [UnconditionalSuppressMessage("Trimming", "IL2070:RequiresUnreferencedCode",
        Justification = "The plugin constructor is discovered in a user DLL loaded at run time, not in trimmed app code.")]
    private static List<Type> FindPluginTypes(Assembly assembly) =>
        assembly.GetExportedTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IAzMudPlugin).IsAssignableFrom(t)
                        && t.GetConstructor(Type.EmptyTypes) is not null)
            .ToList();

    private static string ResolvePath(string path)
    {
        if (Path.IsPathRooted(path)) return Path.GetFullPath(path);
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, path),
            Path.Combine(AppContext.BaseDirectory, "plugins", path),
            Path.Combine(Directory.GetCurrentDirectory(), path),
        };
        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }

    internal sealed class LoadedPlugin(string alias, string path, PluginLoadContext context)
    {
        public string Alias { get; } = alias;
        public string Path { get; } = path;
        public PluginLoadContext Context { get; } = context;
        public List<(IAzMudPlugin Plugin, PluginApiAdapter Api)> Plugins { get; } = [];
        public List<string> Functions { get; } = [];
    }

    /// <summary>The string-only API handed to a plugin instance.</summary>
    internal sealed class PluginApiAdapter(PluginHost owner, LoadedPlugin plugin) : IAzMudApi
    {
        /// <summary>Functions registered by this instance, so they can be removed on shutdown.</summary>
        public List<string> Functions { get; } = [];

        public void RegisterFunction(string name, PluginFunction fn)
        {
            owner.RegisterFunction(plugin, name, fn);
            if (!Functions.Contains(name)) Functions.Add(name);
        }

        public void UnregisterFunction(string name)
        {
            owner.UnregisterFunction(plugin, name);
            Functions.Remove(name);
        }

        // These run on the script thread: from Initialize, from a %cs call, or from a Post callback.
        public void Echo(string text) => owner._host.Echo(text);
        public void Error(string text) => owner._host.Error(text);
        public void SetStatus(string text) => owner._host.SetStatus(text);

        public void RaiseEvent(string name, params string[] args) =>
            owner._host.Post(() => owner._host.RaiseEvent(name, args));

        public void Post(Action action) => owner._host.Post(action);

        public IDisposable Schedule(TimeSpan delay, Action action) => owner._host.Schedule(delay, action);
    }

    /// <summary>Loads a plugin and its private dependencies, but shares the API and framework assemblies with the app.</summary>
    internal sealed class PluginLoadContext(string name, string directory) : AssemblyLoadContext(name, isCollectible: true)
    {
        [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode",
            Justification = "Loads a user DLL from disk; it is not part of the trimmed application.")]
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var simpleName = assemblyName.Name;
            if (string.IsNullOrEmpty(simpleName)) return null;
            if (simpleName == typeof(IAzMudPlugin).Assembly.GetName().Name) return typeof(IAzMudPlugin).Assembly;
            // Framework assemblies must come from the shared runtime, never from a plugin's copy. Delegate
            // explicitly to the default context: returning null also falls back, but when the app is trimmed the
            // strong-named reference (e.g. System.Runtime 10.0.0.0) can fail to resolve during GetExportedTypes().
            if (simpleName.StartsWith("System.", StringComparison.Ordinal) ||
                simpleName.StartsWith("Microsoft.", StringComparison.Ordinal) ||
                simpleName is "System" or "netstandard" or "mscorlib" ||
                simpleName.EndsWith(".resources", StringComparison.Ordinal))
                return Default.LoadFromAssemblyName(assemblyName);

            var candidate = Path.Combine(directory, simpleName + ".dll");
            return File.Exists(candidate) ? LoadFromAssemblyPath(candidate) : null;
        }
    }
}
