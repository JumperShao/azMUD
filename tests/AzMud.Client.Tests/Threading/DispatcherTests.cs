using AzMud.Client.Threading;

namespace AzMud.Client.Tests.Threading;

public class DispatcherTests
{
    [Fact]
    public async Task Script_thread_runs_work_serially_in_order()
    {
        using var d = new ScriptThreadDispatcher();
        var order = new List<int>();
        var concurrent = 0;
        var maxConcurrent = 0;
        var tasks = Enumerable.Range(0, 200).Select(i => Task.Run(() => d.InvokeAsync(() =>
        {
            var c = Interlocked.Increment(ref concurrent);
            maxConcurrent = Math.Max(maxConcurrent, c);
            order.Add(i);
            Interlocked.Decrement(ref concurrent);
        }))).ToList();
        await Task.WhenAll(tasks);
        Assert.Equal(1, maxConcurrent);
        Assert.Equal(200, order.Count);

        // FIFO for posts from a single thread
        var seq = new List<int>();
        for (var i = 0; i < 50; i++)
        {
            var n = i;
            d.Post(() => seq.Add(n));
        }
        await d.InvokeAsync(() => { });
        Assert.Equal(Enumerable.Range(0, 50), seq);
    }

    [Fact]
    public async Task Check_access_and_invoke_result()
    {
        using var d = new ScriptThreadDispatcher();
        Assert.False(d.CheckAccess());
        Assert.True(await d.InvokeAsync(d.CheckAccess));
    }

    [Fact]
    public async Task Await_inside_script_code_resumes_on_the_script_thread()
    {
        using var d = new ScriptThreadDispatcher();
        var tcs = new TaskCompletionSource<bool>();
        d.Post(async () =>
        {
            await Task.Delay(10);
            tcs.SetResult(d.CheckAccess());
        });
        Assert.True(await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Exceptions_do_not_stop_the_dispatcher()
    {
        using var d = new ScriptThreadDispatcher();
        Exception? seen = null;
        d.UnhandledException += (_, e) => seen = e;
        d.Post(() => throw new InvalidOperationException("boom"));
        await d.InvokeAsync(() => { });
        Assert.IsType<InvalidOperationException>(seen);
        await Assert.ThrowsAsync<ArgumentException>(() => d.InvokeAsync(() => throw new ArgumentException()));
    }

    [Fact]
    public void Manual_dispatcher_runs_only_when_pumped()
    {
        var d = new ManualDispatcher();
        var ran = new List<string>();
        d.Post(() =>
        {
            ran.Add("a");
            d.Post(() => ran.Add("nested"));
        });
        d.Post(() => ran.Add("b"));
        Assert.Empty(ran);
        Assert.Equal(2, d.PendingCount);
        Assert.Equal(3, d.RunPending());
        Assert.Equal(["a", "b", "nested"], ran);
        Assert.True(d.CheckAccess());
    }

    [Fact]
    public void Run_executes_inline_when_on_the_script_thread()
    {
        var d = new ManualDispatcher();
        var ran = false;
        d.Run(() => ran = true);
        Assert.True(ran);
    }
}
