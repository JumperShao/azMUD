using AzMud.Client.Tests.Support;
using AzMud.Client.Threading;
using AzMud.Core.Model;

namespace AzMud.Client.Tests.Session;

/// <summary>
/// A stack overflow cannot be caught in .NET and ends the whole application, so scripts that keep starting themselves
/// through the session (an event raising itself, a trigger firing itself, an expression whose evaluation changes a
/// variable) must be stopped before the stack runs out.
/// </summary>
public class ScriptNestingTests
{
    [Fact]
    public void An_event_that_raises_itself_is_stopped_with_an_error()
    {
        var h = new SessionHarness();
        h.Profile.Root.Add(new EventSetting { EventName = "loop", Script = "raise" });
        h.Engine.On("raise", _ => h.Session.RaiseEvent("loop"));

        h.Session.RaiseEvent("loop");
        h.Run();

        Assert.Equal(h.Session.Options.MaxScriptNesting, h.Engine.Executions.Count);
        var error = Assert.Single(h.Texts, t => t.StartsWith("Error: ", StringComparison.Ordinal));
        Assert.Contains("Script nesting too deep in event \"loop\"", error);

        // The session keeps working afterwards.
        h.Engine.Executions.Clear();
        h.Profile.Root.Add(new EventSetting { EventName = "once", Script = "hello" });
        h.Session.NotifySettingsChanged();
        h.Session.RaiseEvent("once");
        Assert.Equal(["hello"], h.Engine.Executed);
    }

    [Fact]
    public void Legitimate_nesting_below_the_limit_runs()
    {
        var h = new SessionHarness();
        var depth = 0;
        h.Profile.Root.Add(new EventSetting { EventName = "deeper", Script = "deeper" });
        h.Engine.On("deeper", _ =>
        {
            if (++depth < 150) h.Session.RaiseEvent("deeper");
        });
        h.Session.RaiseEvent("deeper");
        Assert.Equal(150, depth);
        Assert.DoesNotContain(h.Texts, t => t.StartsWith("Error: ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_trigger_that_fires_itself_is_stopped()
    {
        var h = new SessionHarness();
        var t = h.AddTrigger("^boom$", "fire");
        h.Engine.On("fire", ctx => h.Session.Triggers.Fire(t, ctx.Line));
        h.Receive("boom\n");
        Assert.Equal(h.Session.Options.MaxScriptNesting, h.Engine.Executions.Count(e => e.Code == "fire"));
        Assert.Contains(h.Texts, l => l.Contains("Script nesting too deep in trigger", StringComparison.Ordinal));
        Assert.Contains("boom", h.Texts);
    }

    [Fact]
    public void An_expression_whose_evaluation_changes_a_variable_does_not_retest_itself()
    {
        // #TRIGGER (@f() > 0) {...} where @f() runs #VAR: each evaluation reports a variable change, which re-tests the
        // expression triggers, which evaluated @f() again... until the stack overflowed.
        var h = new SessionHarness();
        var zz = h.Profile.GetOrCreateVariable("zz");
        var evaluations = 0;
        h.Engine.OnEvaluate("@f() > 0", _ =>
        {
            evaluations++;
            zz.Value = evaluations.ToString(System.Globalization.CultureInfo.InvariantCulture);
            h.Session.NotifySettingsChanged(zz);
            return "1";
        });
        var t = h.AddTrigger("@f() > 0", "fired");
        t.TriggerType = TriggerConditionType.Expression;
        h.Session.NotifySettingsChanged(t);

        h.Session.NotifySettingsChanged(h.Profile.GetOrCreateVariable("go"));

        Assert.Equal(["fired"], h.Engine.Executed);
        Assert.Equal(1, evaluations);
        Assert.DoesNotContain(h.Texts, l => l.StartsWith("Error: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Script_thread_dispatcher_has_a_large_stack()
    {
        using var dispatcher = new ScriptThreadDispatcher();
        var depth = await dispatcher.InvokeAsync(() => Recurse(0));
        Assert.True(depth >= 10_000, $"only {depth} frames of 256 bytes fit");

        // Deep but bounded: TryEnsureSufficientExecutionStack stops well before the end of the stack.
        static int Recurse(int n)
        {
            Span<byte> frame = stackalloc byte[256];
            frame[0] = (byte)n;
            return n < 20_000 && System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack() ? Recurse(n + 1) + frame[0] - frame[0] : n;
        }
    }
}
