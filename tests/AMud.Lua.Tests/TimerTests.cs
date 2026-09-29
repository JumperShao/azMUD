namespace AMud.Lua.Tests;

public sealed class TimerTests : LuaTestBase
{
    [Fact]
    public void After_runs_once_with_arguments()
    {
        Run("amud.after(2.5, function(a, b) amud.send(a .. b) end, 'x', 'y')");
        Host.Scheduler.Advance(2.4);
        Assert.Empty(Host.Sent);
        Host.Scheduler.Advance(0.1);
        Assert.Equal(["xy"], Host.Sent);
        Host.Scheduler.Advance(10);
        Assert.Single(Host.Sent);
        Assert.Equal(0, Host.Scheduler.PendingCount);
    }

    [Fact]
    public void Every_repeats_until_cancelled()
    {
        Run("n = 0 t = amud.every(1, function() n = n + 1 end)");
        Host.Scheduler.Advance(3);
        Assert.Equal(3L, Run("return n"));
        Assert.Equal(true, Run("return t:active()"));
        Run("t:cancel()");
        Host.Scheduler.Advance(3);
        Assert.Equal(3L, Run("return n"));
        Assert.Equal(false, Run("return t:active()"));
    }

    [Fact]
    public void Every_stops_when_the_callback_returns_false()
    {
        Run("n = 0 amud.every(1, function() n = n + 1 if n == 2 then return false end end)");
        Host.Scheduler.Advance(10);
        Assert.Equal(2L, Run("return n"));
        Assert.Equal(0, Host.Scheduler.PendingCount);
    }

    [Fact]
    public void Cancelled_one_shot_never_fires()
    {
        Run("t = amud.after(1, function() amud.send('no') end) amud.cancel(t)");
        Host.Scheduler.Advance(5);
        Assert.Empty(Host.Sent);
    }

    [Fact]
    public void Timer_errors_are_reported()
    {
        Engine.Run("amud.after(1, function() error('timer broke') end)", new AMud.Core.Scripting.ScriptContext());
        Host.Scheduler.Advance(1);
        Assert.Contains("timer broke", Host.Errors.Single());
        Assert.StartsWith("Lua error in timer", Host.Errors.Single());
    }

    [Fact]
    public void Timer_arguments_are_validated()
    {
        Assert.Contains("expected a function", RunError("amud.after(1, 'nope')"));
        Assert.Contains("greater than zero", RunError("amud.every(0, function() end)"));
        Assert.Contains("must not be negative", RunError("amud.after(-1, function() end)"));
    }

    [Fact]
    public void Wait_pauses_and_resumes_with_the_manual_clock()
    {
        Run("amud.send('a') amud.wait(1) amud.send('b') amud.wait(0.5) amud.send('c')");
        Assert.Equal(["a"], Host.Sent);
        Host.Scheduler.Advance(1);
        Assert.Equal(["a", "b"], Host.Sent);
        Host.Scheduler.Advance(0.5);
        Assert.Equal(["a", "b", "c"], Host.Sent);
    }

    [Fact]
    public void Wait_works_inside_timer_callbacks_and_setting_callbacks()
    {
        Run("amud.after(1, function() amud.send('t1') amud.wait(1) amud.send('t2') end)");
        Host.Scheduler.Advance(1);
        Assert.Equal(["t1"], Host.Sent);
        Host.Scheduler.Advance(1);
        Assert.Equal(["t1", "t2"], Host.Sent);

        Run("amud.alias('slow', function() amud.send('s1') amud.wait(2) amud.send('s2') end)");
        var alias = Profile.All<AMud.Core.Model.Alias>().Single();
        Engine.Execute(alias.Script, new AMud.Core.Scripting.ScriptContext { Source = alias });
        Host.Scheduler.Advance(2);
        Assert.Equal(["t1", "t2", "s1", "s2"], Host.Sent);
    }

    [Fact]
    public void Dispose_cancels_timers()
    {
        Run("amud.every(1, function() amud.send('x') end) amud.after(1, function() amud.send('y') end) amud.wait(1)");
        Engine.Dispose();
        Host.Scheduler.Advance(5);
        Assert.Empty(Host.Sent);
    }

    [Fact]
    public void Yield_outside_a_coroutine_is_reported()
    {
        Assert.Contains("yield from outside a coroutine", RunError("coroutine.yield()"));
    }
}
