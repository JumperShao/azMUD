using AzMud.App.Tests.Support;
using AzMud.Core.Scripting;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

public class LuaSetVarGetVarTests
{
    private static async Task<(LoopbackHarness H, AzMud.Lua.LuaScriptEngine Lua, ScriptContext Ctx)> Start()
    {
        var h = await LoopbackHarness.StartAsync();
        var lua = h.Scripting!.Lua;
        var ctx = new ScriptContext();
        // 交付的 basic.lua 就在源码 data/common/ls_adapt/；测试环境是临时 common 目录，需手动注入。
        var src = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../data/common/ls_adapt/basic.lua"));
        lua.Run("style_to_ansi = function() return '' end", ctx); // basic.lua 顶部的 trigger 用到，测试无需真实实现
        lua.Run(File.ReadAllText(src), ctx);
        var r = lua.Run("return type(SetVar)..','..type(GetVar)", ctx);
        if (!Equals(r, "function,function"))
            throw new Exception("load failed: " + r);
        return (h, lua, ctx);
    }

    [AvaloniaFact]
    public async Task SetVar_GetVar_MultipleArguments()
    {
        var (_, lua, ctx) = await Start();
        var r = lua.Run("""
            SetVar('a', 'value of a', 'b', 'value of b', 'c', 'value of c')
            local a,b,c = GetVar('a','b','c')
            return a..'|'..b..'|'..c
            """, ctx);
        Assert.Equal("value of a|value of b|value of c", r);
    }

    [AvaloniaFact]
    public async Task SetVar_GetVar_DottedPaths()
    {
        var (_, lua, ctx) = await Start();
        var r = lua.Run("""
            SetVar('cfg.host', 'pkuxkx', 'cfg.port', 4000)
            local host,port = GetVar('cfg.host','cfg.port')
            SetVar('cfg.host', 'pkuxkx2')
            local host2,port2 = GetVar('cfg.host','cfg.port')
            return host..':'..port..'|'..host2..':'..port2
            """, ctx);
        Assert.Equal("pkuxkx:4000|pkuxkx2:4000", r);
    }

    [AvaloniaFact]
    public async Task SetVar_GetVar_ValueTypes()
    {
        var (_, lua, ctx) = await Start();
        var r = lua.Run("""
            SetVar('s', 'back\\slash "q" | pipe', 'n', 42, 'b', true, 't', {x=1, y='two'})
            local s,n,b,t = GetVar('s','n','b','t')
            return s..'|'..tostring(n)..'|'..tostring(b)..'|'..t.x..','..t.y
            """, ctx);
        Assert.Equal("back\\slash \"q\" | pipe|42|1|1,two", r);
    }
}
