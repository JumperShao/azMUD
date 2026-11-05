namespace AzMud.Lua.Tests;

public sealed class TimerTests : LuaTestBase
{
    [Fact]
    public void After_runs_once_with_arguments()
    {
        Run("azmud.after(2.5, function(a, b) azmud.send(a .. b) end, 'x', 'y')");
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
        Run("n = 0 t = azmud.every(1, function() n = n + 1 end)");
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
        Run("n = 0 azmud.every(1, function() n = n + 1 if n == 2 then return false end end)");
        Host.Scheduler.Advance(10);
        Assert.Equal(2L, Run("return n"));
        Assert.Equal(0, Host.Scheduler.PendingCount);
    }

    [Fact]
    public void Cancelled_one_shot_never_fires()
    {
        Run("t = azmud.after(1, function() azmud.send('no') end) azmud.cancel(t)");
        Host.Scheduler.Advance(5);
        Assert.Empty(Host.Sent);
    }

    [Fact]
    public void Timer_errors_are_reported()
    {
        Engine.Run("azmud.after(1, function() error('timer broke') end)", new AzMud.Core.Scripting.ScriptContext());
        Host.Scheduler.Advance(1);
        Assert.Contains("timer broke", Host.Errors.Single());
        Assert.StartsWith("Lua error in timer", Host.Errors.Single());
    }

    [Fact]
    public void Timer_arguments_are_validated()
    {
        Assert.Contains("expected a function", RunError("azmud.after(1, 'nope')"));
        Assert.Contains("greater than zero", RunError("azmud.every(0, function() end)"));
        Assert.Contains("must not be negative", RunError("azmud.after(-1, function() end)"));
    }

    [Fact]
    public void Wait_pauses_and_resumes_with_the_manual_clock()
    {
        Run("azmud.send('a') azmud.wait(1) azmud.send('b') azmud.wait(0.5) azmud.send('c')");
        Assert.Equal(["a"], Host.Sent);
        Host.Scheduler.Advance(1);
        Assert.Equal(["a", "b"], Host.Sent);
        Host.Scheduler.Advance(0.5);
        Assert.Equal(["a", "b", "c"], Host.Sent);
    }

    [Fact]
    public void Wait_works_inside_timer_callbacks_and_setting_callbacks()
    {
        Run("azmud.after(1, function() azmud.send('t1') azmud.wait(1) azmud.send('t2') end)");
        Host.Scheduler.Advance(1);
        Assert.Equal(["t1"], Host.Sent);
        Host.Scheduler.Advance(1);
        Assert.Equal(["t1", "t2"], Host.Sent);

        Run("azmud.alias('slow', function() azmud.send('s1') azmud.wait(2) azmud.send('s2') end)");
        var alias = Profile.All<AzMud.Core.Model.Alias>().Single();
        Engine.Execute(alias.Script, new AzMud.Core.Scripting.ScriptContext { Source = alias });
        Host.Scheduler.Advance(2);
        Assert.Equal(["t1", "t2", "s1", "s2"], Host.Sent);
    }

    [Fact]
    public void Dispose_cancels_timers()
    {
        Run("azmud.every(1, function() azmud.send('x') end) azmud.after(1, function() azmud.send('y') end) azmud.wait(1)");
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
