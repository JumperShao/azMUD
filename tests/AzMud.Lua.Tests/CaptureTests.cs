using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.Lua.Tests;

public sealed class CaptureTests : LuaTestBase
{
    private static ScriptContext Ctx() => new()
    {
        Args = ["an orc hits you for 12", "orc", "12"],
        Named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["who"] = "orc", ["dmg"] = "12" },
    };

    [Fact]
    public void Zs_param_returns_numbered_captures()
    {
        Assert.Equal("orc", Run("return zs.param(1)", Ctx()));
        Assert.Equal("12", Run("return zs.param('2')", Ctx()));
        Assert.Equal("an orc hits you for 12", Run("return zs.param(0)", Ctx()));
        Assert.Equal("", Run("return zs.param(9)", Ctx()));
    }

    [Fact]
    public void Zs_param_accepts_named_captures()
    {
        Assert.Equal("orc", Run("return zs.param('who')", Ctx()));
        Assert.Equal("12", Run("return zs.param('$dmg')", Ctx()));
    }

    [Fact]
    public void Zs_params_returns_the_rest()
    {
        Assert.Equal("orc 12", Run("return zs.params(1)", Ctx()));
        Assert.Equal("12", Run("return zs.params(2)", Ctx()));
        Assert.Equal("", Run("return zs.params(5)", Ctx()));
    }

    [Fact]
    public void Zs_numparam_counts_captures()
    {
        Assert.Equal(2L, Run("return zs.numparam", Ctx()));
        Assert.Equal(0L, Run("return zs.numparam", new ScriptContext()));
    }

    [Fact]
    public void Matches_table_exposes_numbered_and_named_captures()
    {
        Assert.Equal("orc", Run("return matches[1]", Ctx()));
        Assert.Equal("an orc hits you for 12", Run("return matches[0]", Ctx()));
        Assert.Equal("12", Run("return matches.dmg", Ctx()));
        Assert.Equal(2L, Run("return #matches", Ctx()));
        Assert.Equal("orc,12", Run("local t = {} for i, v in ipairs(matches) do t[#t+1] = v end return table.concat(t, ',')", Ctx()));
        Assert.Equal("0,1,2,dmg,who", Run(
            "local t = {} for k in pairs(matches) do t[#t+1] = tostring(k) end table.sort(t) return table.concat(t, ',')", Ctx()));
        Assert.Null(Run("return matches[3]", Ctx()));
    }

    [Fact]
    public void Matches_is_read_only()
    {
        Assert.Contains("read-only", RunError("matches[1] = 'x'", Ctx()));
    }

    [Fact]
    public void Nested_executions_restore_the_outer_context()
    {
        Host.OnExecuteInput = (input, _) => Engine.Execute("inner = zs.param(1)", Captures("x", "inner-value"));
        Assert.Equal("orc|inner-value|orc", Run("local a = zs.param(1) azmud.execute('go') return a .. '|' .. inner .. '|' .. zs.param(1)", Ctx()));
    }

    [Fact]
    public void Source_setting_is_available()
    {
        var alias = Profile.Root.Add(new Alias { Name = "kk", Script = "", Language = ScriptLanguage.Lua });
        Assert.Equal("kk", Run("return azmud.source.name", new ScriptContext { Source = alias }));
        Assert.Null(Run("return azmud.source"));
    }

    [Fact]
    public void Context_survives_a_wait()
    {
        Run("zs.wait(500) result = zs.param(1) .. matches[2]", Ctx());
        Assert.Null(Run("return result"));
        Host.Scheduler.Advance(0.5);
        Assert.Equal("orc12", Run("return result"));
    }
}
