namespace AzMud.ZScript.Tests;

/// <summary>#WAIT and the other thread commands: the rest of the script continues through IClientHost.Schedule.</summary>
public sealed class WaitTests : ScriptTestBase
{
    [Fact]
    public void Wait_DelaysTheRestOfTheScript()
    {
        Run("#WA 2000;kill citizen");
        Assert.Empty(Host.Sent);
        Assert.Equal(1, Engine.PendingScripts);
        Host.AdvanceMs(1999);
        Assert.Empty(Host.Sent);
        Host.AdvanceMs(1);
        Assert.Equal(["kill citizen"], Host.Sent);
        Assert.Equal(0, Engine.PendingScripts);
    }

    [Fact]
    public void Wait_InsideLoopKeepsLoopState()
    {
        Run("#LOOP 3 {kill %{i}.bear;#WAIT 5000}");
        Assert.Equal(["kill 1.bear"], Host.Sent);
        Host.AdvanceMs(5000);
        Assert.Equal(["kill 1.bear", "kill 2.bear"], Host.Sent);
        Host.AdvanceMs(10000);
        Assert.Equal(["kill 1.bear", "kill 2.bear", "kill 3.bear"], Host.Sent);
    }

    [Fact]
    public void Wait_KeepsLocalsAndParameters()
    {
        Run("$x = 5;#wait 100;#say $x %1", Args("arg"));
        Host.AdvanceMs(100);
        Assert.Equal("5 arg", Host.Echoes.Single());
    }

    [Fact]
    public void Wait_InAliasDelaysTheCaller()
    {
        Run("#alias slow {first;#wait 500;second}");
        Input("slow;third");
        Assert.Equal(["first"], Host.Sent);
        Host.AdvanceMs(500);
        Assert.Equal(["first", "second", "third"], Host.Sent);
    }

    [Fact]
    public void Wait_WithoutArgumentYields()
    {
        Engine.Execute("#wait;after", new AzMud.Core.Scripting.ScriptContext());
        Assert.Empty(Host.Sent);
        Host.Drain();
        Assert.Equal(["after"], Host.Sent);
    }

    [Fact]
    public void Wait_InTriggerRunsLater()
    {
        Run("#trigger {^ping} {pong1;#wait 100;pong2}");
        Host.ReceiveLine("ping");
        Assert.Equal(["pong1"], Host.Sent);
        Host.AdvanceMs(100);
        Assert.Equal(["pong1", "pong2"], Host.Sent);
    }

    [Fact]
    public void WaitFor_MatchAndTimeout()
    {
        Run("#WAITFOR {^Password:} 1000 {#say got it} {#say timed out};#say after");
        Assert.Empty(Host.Echoes);
        // After the match the script runs as the matched line's trigger would: #SAY goes after that line.
        var line = Host.ReceiveLine("Password:");
        Assert.Equal(["got it", "after"], line.InsertAfter.Select(l => l.Text));

        Host.EchoLines.Clear();
        Run("#WAITFOR {The Temple Square} 3000 {#say arrived} {#say Recall failed!};#say done");
        Host.AdvanceMs(3000);
        Assert.Equal(["Recall failed!", "done"], Host.Echoes);
        Assert.DoesNotContain(Profile.All<AzMud.Core.Model.Trigger>(), t => t.Name.StartsWith("__waitfor"));
    }

    [Fact]
    public void WaitFor_MatchesAPromptWithoutANewline()
    {
        // The help's login script: "Username:" and "Password:" are prompts, not complete lines.
        Run("#WAITFOR {^Username:};#CHAR;#WAITFOR {^Password:} 1000;#PW");
        Host.ReceiveLine("Username:", prompt: true);
        Assert.Equal(["Zugg"], Host.Sent);
        Host.ReceiveLine("Password:", prompt: true);
        Assert.Equal(["secret\r\n"], Host.SentRaw);
        Assert.DoesNotContain(Profile.All<AzMud.Core.Model.Trigger>(), t => t.Name.StartsWith("__waitfor"));
    }

    [Fact]
    public void WaitFor_TimeoutWithoutCommandsAbortsTheScript()
    {
        Run("#WAITFOR {never} 100;#say not reached");
        Host.AdvanceMs(200);
        Assert.Empty(Host.Echoes);
    }

    [Fact]
    public void WaitFor_ContinuesAfterMatch()
    {
        Run("#WAITFOR {^Username:};#CHAR;#WAITFOR {^Password:} 1000;#PW");
        Host.ReceiveLine("Username:");
        Assert.Equal(["Zugg"], Host.Sent);
        Host.ReceiveLine("Password:");
        Assert.Equal(["secret\r\n"], Host.SentRaw);
    }

    [Fact]
    public void Signals()
    {
        Run("#WAITSIGNAL go 1000 {#say signalled} {#say too late}");
        Assert.Empty(Host.Echoes);
        Run("#SIGNAL go");
        Assert.Equal(["signalled"], Host.Echoes);
        // An already set signal does not wait.
        Run("#WAITSIGNAL go;#say immediate");
        Assert.Equal("immediate", Host.Echoes.Last());
        Run("#SIGNAL go 0;#WAITSIGNAL go 50 {} {#say timeout}");
        Host.AdvanceMs(50);
        Assert.Equal("timeout", Host.Echoes.Last());
    }

    [Fact]
    public void Thread_RunsInBackgroundAndCanBeStopped()
    {
        Engine.Execute("#THREAD worker {#say start;#wait 1000;#say end};#say main", new AzMud.Core.Scripting.ScriptContext());
        Assert.Equal(["main"], Host.Echoes);
        Host.Drain();
        Assert.Equal(["main", "start"], Host.Echoes);
        Run("#STOP worker");
        Host.AdvanceMs(2000);
        Assert.Equal(["main", "start"], Host.Echoes);
    }

    [Fact]
    public void Thread_NameAndId()
    {
        Run("#thread main;#say %threadname() %threadid()");
        var parts = Host.Echoes.Single().Split(' ');
        Assert.Equal("main", parts[0]);
        Assert.True(int.Parse(parts[1]) > 0);
    }

    [Fact]
    public void SuspendAndResumeThread()
    {
        Run("#THREAD t {#wait 100;#say done}");
        Host.Drain();
        Run("#SUSPEND t");
        Host.AdvanceMs(500);
        Assert.Empty(Host.Echoes);
        Run("#RESUME t");
        Assert.Equal(["done"], Host.Echoes);
    }

    [Fact]
    public void WaitThread()
    {
        Run("#THREAD job {#wait 300;#say job done}");
        Host.Drain();
        Run("#WAITTHREAD job;#say after job");
        Host.AdvanceMs(300);
        Assert.Equal(["job done", "after job"], Host.Echoes);
    }

    [Fact]
    public void ExecuteAsyncCompletesAfterWaits()
    {
        var task = Engine.ExecuteAsync("#wait 100;done", new AzMud.Core.Scripting.ScriptContext());
        Assert.False(task.IsCompleted);
        Host.AdvanceMs(100);
        Assert.True(task.IsCompletedSuccessfully);
        Assert.Equal(["done"], Host.Sent);
    }

    // ---------------------------------------------------------------- #UNWAIT

    [Fact]
    public void Unwait_CancelsTheWaitAndTheRestOfTheScript()
    {
        Run("#WAIT 1000;after wait");
        Assert.Empty(Host.Sent);
        Assert.Equal(1, Engine.PendingScripts);
        Run("#UNWAIT");
        Host.Drain();
        // The wait is skipped but the commands after it must not run.
        Assert.Empty(Host.Sent);
        Host.AdvanceMs(2000);
        Assert.Empty(Host.Sent);
        Assert.Equal(0, Engine.PendingScripts);
    }

    [Fact]
    public void Unwait_CancelsAllPendingWaits()
    {
        Run("#WAIT 1000;one");
        Run("#WAIT 5000;two");
        Run("#WAIT 9000;three");
        Assert.Equal(3, Engine.PendingScripts);
        Run("#UNWAIT");
        Host.AdvanceMs(10000);
        Assert.Empty(Host.Sent);
        Assert.Equal(0, Engine.PendingScripts);
    }

    [Fact]
    public void Unwait_LeavesWaitForAndWaitSignalAlone()
    {
        // #UNWAIT only ends #WAIT delays; other wait kinds still finish normally.
        Run("#WAITFOR {^go} 5000 {#say waitfor done}");
        Run("#WAITSIGNAL sig 5000 {#say signal done}");
        Run("#WAIT 5000 {#say wait done}");
        Run("#UNWAIT");
        Assert.Empty(Host.Echoes);
        // A waitfor match still runs its commands (into the matched line's InsertAfter).
        var line = Host.ReceiveLine("go");
        Assert.Contains(line.InsertAfter, l => l.Text == "waitfor done");
        Run("#SIGNAL sig");
        Host.Drain();
        Assert.Contains(Host.Echoes, e => e == "signal done");
        // The #WAIT's continuation was abandoned; advancing time runs nothing else.
        Host.AdvanceMs(6000);
        Assert.DoesNotContain(Host.Echoes, e => e == "wait done");
    }

    [Fact]
    public void Unwait_WithNoWaitsDoesNotHurtLaterWaits()
    {
        Run("#UNWAIT");
        Run("#WAIT 10;fresh");
        Host.AdvanceMs(20);
        Assert.Equal(["fresh"], Host.Sent);
    }

    [Fact]
    public void Unwait_InsideThreadCancelsThatThreadsWait()
    {
        Engine.Execute("#THREAD worker {#say start;#wait 5000;#say end};#say main", new AzMud.Core.Scripting.ScriptContext());
        Host.Drain();
        Assert.Equal(["main", "start"], Host.Echoes);
        Run("#UNWAIT");
        Host.AdvanceMs(6000);
        // worker's "#say end" never runs.
        Assert.Equal(["main", "start"], Host.Echoes);
    }
}
