namespace AzMud.Lua.Tests;

/// <summary>Lua 5.1 functions used by cMUD scripts, provided on top of Lua 5.4.</summary>
public sealed class CompatTests : LuaTestBase
{
    [Fact]
    public void Loadstring_and_unpack()
    {
        Assert.Equal(6L, Run("return loadstring('return 1 + 2 + 3')()"));
        Assert.Equal(3L, Run("local a, b, c = unpack({1, 2, 3}) return c"));
    }

    [Fact]
    public void Table_functions()
    {
        Assert.Equal(3L, Run("return table.getn({1, 2, 3})"));
        Assert.Equal(10L, Run("local t = {} t[3] = 1 t[10] = 2 return table.maxn(t)"));
        Assert.Equal("a1b2", Run("local out = '' table.foreach({a = 1}, function(k, v) out = out .. k .. v end) table.foreachi({'b'}, function(i, v) out = out .. v .. (i + 1) end) return out"));
    }

    [Fact]
    public void Math_functions()
    {
        Assert.Equal(8.0, Run("return math.pow(2, 3)"));
        Assert.Equal(1L, Run("return math.mod(7, 3)"));
        Assert.Equal(2.0, Run("return math.log10(100)"));
        Assert.Equal(12.0, Run("return math.ldexp(3, 2)"));
        Assert.Equal("0.75|2", Run("local m, e = math.frexp(3) return m .. '|' .. e"));
        Assert.Equal(true, Run("return math.abs(math.atan2(1, 1) - math.pi / 4) < 1e-12"));
        Assert.Equal(true, Run("return math.abs(math.cosh(0) - 1) < 1e-12 and math.sinh(0) == 0 and math.tanh(0) == 0"));
    }

    [Fact]
    public void String_gfind_and_gcinfo()
    {
        Assert.Equal("a,b", Run("local t = {} for w in string.gfind('a b', '%a') do t[#t+1] = w end return table.concat(t, ',')"));
        Assert.Equal(true, Run("return gcinfo() > 0"));
    }

    [Fact]
    public void Getfenv_and_setfenv()
    {
        Assert.Equal(true, Run("return getfenv() == _G and getfenv(0) == _G"));
        Assert.Equal("sandboxed", Run("""
            local function f() return value end
            setfenv(f, { value = 'sandboxed' })
            return f()
            """));
        Assert.Equal(true, Run("local function g() return x end local env = {} setfenv(g, env) return getfenv(g) == env"));
    }

    [Fact]
    public void Compatibility_can_be_turned_off()
    {
        using var engine = new LuaScriptEngine(new LuaEngineOptions { Lua51Compatibility = false });
        var host = new Fakes.FakeClientHost();
        host.RegisterEngine(engine);
        Assert.Equal(true, engine.Run("return loadstring == nil and unpack == nil and setfenv == nil", new AzMud.Core.Scripting.ScriptContext()));
    }

    [Fact]
    public void Numbers_print_like_lua_51()
    {
        Run("print(10 / 2, 3.5, 2^53, 1e100)");
        Assert.Equal("5 3.5 9.007199254741e+15 1e+100", Host.Echoes.Single());
    }
}
