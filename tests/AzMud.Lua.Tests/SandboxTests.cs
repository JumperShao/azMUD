using AzMud.Core.Scripting;

namespace AzMud.Lua.Tests;

public sealed class SandboxTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "azmud-lua-tests-" + Guid.NewGuid().ToString("N"));

    public SandboxTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "scripts", "mylib"));
        File.WriteAllText(Path.Combine(_dir, "scripts", "util.lua"), "local M = {} function M.double(x) return x * 2 end return M");
        File.WriteAllText(Path.Combine(_dir, "scripts", "mylib", "init.lua"), "return { name = ... }");
        File.WriteAllText(Path.Combine(_dir, "scripts", "mylib", "broken.lua"), "return {");
        File.WriteAllText(Path.Combine(_dir, "scripts", "data.lua"), "loaded_data = 42");
        Directory.CreateDirectory(Path.Combine(_dir, "common"));
        File.WriteAllText(Path.Combine(_dir, "common", "shared.lua"), "return { name = 'shared' }");
        File.WriteAllText(Path.Combine(_dir, "common", "util.lua"), "return { double = function(x) return x * 3 end }");
        File.WriteAllText(Path.Combine(_dir, "common", "commononly.lua"), "shared_data = 7");
        File.WriteAllText(Path.Combine(_dir, "common", "broken.lua"), "return { go = function() error('boom') end }");
        File.WriteAllText(Path.Combine(_dir, "secret.lua"), "return 'secret'");
    }

    private (LuaScriptEngine Engine, Fakes.FakeClientHost Host) Create(LuaEngineOptions? options = null)
    {
        var engine = new LuaScriptEngine(options ?? new LuaEngineOptions { ScriptsDirectory = Path.Combine(_dir, "scripts") });
        var host = new Fakes.FakeClientHost();
        host.RegisterEngine(engine);
        return (engine, host);
    }

    private static object? Run(LuaScriptEngine engine, Fakes.FakeClientHost host, string code)
    {
        var result = engine.Run(code, new ScriptContext());
        Assert.True(host.Errors.Count == 0, string.Join("\n", host.Errors));
        return result;
    }

    [Fact]
    public void Dangerous_libraries_are_removed_by_default()
    {
        var (engine, host) = Create();
        using var _ = engine;
        Assert.Equal("nil|nil|nil|nil|nil|nil|nil", Run(engine, host,
            "return table.concat({tostring(io), tostring(os.exit), tostring(os.execute), tostring(os.remove), tostring(os.getenv), tostring(package.loadlib), tostring(debug.getinfo)}, '|')"));
        Assert.Equal(true, Run(engine, host, "return type(os.time()) == 'number' and type(os.clock()) == 'number' and type(os.date('%Y')) == 'string'"));
        Assert.Equal(true, Run(engine, host, "return type(debug.traceback()) == 'string'"));
        Assert.Equal(true, Run(engine, host, "return luanet == nil and import == nil"));
    }

    [Fact]
    public void Unsafe_features_can_be_enabled()
    {
        var (engine, host) = Create(new LuaEngineOptions { AllowedUnsafeFeatures = LuaUnsafeFeatures.Io | LuaUnsafeFeatures.Debug | LuaUnsafeFeatures.OsProcess });
        using var _ = engine;
        Assert.Equal(true, Run(engine, host, "return io ~= nil and debug.getinfo ~= nil and os.getenv ~= nil and os.remove == nil"));
    }

    [Fact]
    public void Binary_chunks_are_rejected()
    {
        var (engine, host) = Create();
        using var _ = engine;
        Assert.Equal(true, Run(engine, host, """
            local f = load(string.dump(function() return 1 end))
            return f == nil
            """));
        Assert.Equal(true, Run(engine, host, "local f, err = load(string.dump(function() end), 'x', 'b') return f == nil and err:find('binary') ~= nil"));
        Assert.Equal(3L, Run(engine, host, "return load('return 1 + 2')()"));
        Assert.Equal(5L, Run(engine, host, "local env = { y = 5 } return load('return y', 'c', 't', env)()"));
    }

    [Fact]
    public void Require_loads_modules_from_the_scripts_directory()
    {
        var (engine, host) = Create();
        using var _ = engine;
        Assert.Equal(42L, Run(engine, host, "return require('util').double(21)"));
        Assert.Equal("mylib", Run(engine, host, "return require('mylib').name"));
        Assert.Equal(true, Run(engine, host, "return require('util') == require('util')"));
        engine.Run("require('nothere')", new ScriptContext());
        Assert.Contains("module 'nothere' not found", host.Errors.Last());
        engine.Run("require('mylib.broken')", new ScriptContext());
        Assert.Contains("error loading module 'mylib.broken'", host.Errors.Last());
        engine.Run("require('../secret')", new ScriptContext());
        Assert.Contains("invalid module name", host.Errors.Last());
    }

    [Fact]
    public void Dofile_and_loadfile_are_confined_to_the_scripts_directory()
    {
        var (engine, host) = Create();
        using var _ = engine;
        Assert.Equal(42L, Run(engine, host, "dofile('data.lua') return loaded_data"));
        Assert.Equal(true, Run(engine, host, "local f, err = loadfile('../secret.lua') return f == nil and err:find('scripts directory') ~= nil"));
        var secret = Path.Combine(_dir, "secret.lua").Replace("\\", "\\\\");
        Assert.Equal(true, Run(engine, host, $"local f, err = loadfile('{secret}') return f == nil"));
        engine.Run("dofile('missing.lua')", new ScriptContext());
        Assert.Contains("cannot open missing.lua", host.Errors.Last());
    }

    [Fact]
    public void Shared_directory_supplies_modules_ButTheProfilesOwnFilesWin()
    {
        var (engine, host) = Create(new LuaEngineOptions
        {
            ScriptsDirectory = Path.Combine(_dir, "scripts"),
            AdditionalScriptDirectories = [Path.Combine(_dir, "common")],
        });
        using var _ = engine;
        Assert.Equal("shared", Run(engine, host, "return require('shared').name"));
        Assert.Equal(true, Run(engine, host, "return require('shared') == require('shared')"));
        Assert.Equal(42L, Run(engine, host, "return require('util').double(21)")); // profile's util.lua, not common's
        Assert.Equal(7L, Run(engine, host, "dofile('commononly.lua') return shared_data"));
        Assert.Equal(true, Run(engine, host, "local f, err = loadfile('../secret.lua') return f == nil and err:find('scripts directory') ~= nil"));

        engine.Run("require('broken').go()", new ScriptContext());
        Assert.Contains("(common/broken.lua:1): boom", host.Errors.Single());
    }

    [Fact]
    public void Shared_directory_is_not_read_unless_configured()
    {
        var (engine, host) = Create();
        using var _ = engine;
        engine.Run("require('shared')", new ScriptContext());
        Assert.Contains("module 'shared' not found", host.Errors.Single());
    }

    [Fact]
    public void Without_a_scripts_directory_require_explains_why()
    {
        var (engine, host) = Create(new LuaEngineOptions());
        using var _ = engine;
        engine.Run("require('util')", new ScriptContext());
        Assert.Contains("no scripts directory", host.Errors.Single());
        host.Errors.Clear();
        Assert.Equal(7L, Run(engine, host, "package.preload.inline = function() return 7 end return require('inline')"));
    }

    [Fact]
    public void Any_file_path_can_be_allowed()
    {
        var (engine, host) = Create(new LuaEngineOptions { ScriptsDirectory = Path.Combine(_dir, "scripts"), AllowedUnsafeFeatures = LuaUnsafeFeatures.AnyFilePath });
        using var _ = engine;
        var secret = Path.Combine(_dir, "secret.lua").Replace("\\", "\\\\");
        Assert.Equal("secret", Run(engine, host, $"return dofile('{secret}')"));
    }

    [Fact]
    public void Module_errors_name_the_file()
    {
        File.WriteAllText(Path.Combine(_dir, "scripts", "bad.lua"), "local M = {}\nfunction M.go() error('bad module') end\nreturn M");
        var (engine, host) = Create();
        using var _ = engine;
        engine.Run("require('bad').go()", new ScriptContext());
        Assert.Contains("(bad.lua:2): bad module", host.Errors.Single());
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
