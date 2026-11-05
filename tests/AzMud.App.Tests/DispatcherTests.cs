using System.Text;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.Client;
using AzMud.Client.Threading;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

namespace AzMud.App.Tests;

public class DispatcherTests
{
    [AvaloniaFact]
    public void CheckAccess_IsTrueOnUiThread_AndFalseElsewhere()
    {
        var d = new AvaloniaScriptDispatcher();
        Assert.True(d.CheckAccess());
        var elsewhere = true;
        var thread = new Thread(() => elsewhere = d.CheckAccess());
        thread.Start();
        thread.Join();
        Assert.False(elsewhere);
    }

    [AvaloniaFact]
    public async Task Post_RunsOnUiThread_InFifoOrder_FromManyThreads()
    {
        var d = new AvaloniaScriptDispatcher();
        var seen = new List<(int Producer, int Seq)>();
        var onUi = true;
        await Task.WhenAll(Enumerable.Range(0, 4).Select(p => Task.Run(() =>
        {
            for (var i = 0; i < 500; i++)
            {
                var seq = i;
                d.Post(() =>
                {
                    onUi &= Dispatcher.UIThread.CheckAccess();
                    seen.Add((p, seq));
                });
            }
        })));
        await Ui.WaitUntil(() => seen.Count == 2000);
        Assert.True(onUi);
        foreach (var group in seen.GroupBy(s => s.Producer))
            Assert.Equal(Enumerable.Range(0, 500), group.Select(g => g.Seq)); // per-producer order kept
    }

    [AvaloniaFact]
    public async Task Post_UsesBackgroundPriority_SoInputRunsFirst()
    {
        var d = new AvaloniaScriptDispatcher();
        Assert.Equal(DispatcherPriority.Background, d.Priority);
        var order = new List<string>();
        d.Post(() => order.Add("script"));
        Dispatcher.UIThread.Post(() => order.Add("input"), DispatcherPriority.Input);
        await Ui.WaitUntil(() => order.Count == 2);
        Assert.Equal(["input", "script"], order);
    }

    [AvaloniaFact]
    public async Task Exceptions_AreReported_NotRethrown()
    {
        var d = new AvaloniaScriptDispatcher();
        Exception? reported = null;
        var after = false;
        d.UnhandledException += (_, ex) => reported = ex;
        d.Post(() => throw new InvalidOperationException("boom"));
        d.Post(() => after = true);
        await Ui.WaitUntil(() => after);
        Assert.IsType<InvalidOperationException>(reported);
    }

    [AvaloniaFact]
    public async Task InvokeAsync_FromWorker_CompletesWithoutDeadlock()
    {
        var d = new AvaloniaScriptDispatcher();
        var value = await Task.Run(() => d.InvokeAsync(() => Dispatcher.UIThread.CheckAccess()));
        Assert.True(value);
    }

    [AvaloniaFact]
    public async Task ClientSession_OnUiDispatcher_RaisesEventsOnUiThread()
    {
        var session = new ClientSession(new Profile { Name = "t" }, dispatcher: new AvaloniaScriptDispatcher());
        var lines = new List<string>();
        var allOnUi = true;
        session.LineAdded += (_, l) =>
        {
            allOnUi &= Dispatcher.UIThread.CheckAccess();
            lines.Add(l.Text);
        };
        await Task.Run(() => session.Post(() => session.ReceiveData(Encoding.UTF8.GetBytes("one\r\ntwo\r\n"))));
        await Ui.WaitUntil(() => lines.Count == 2);
        Assert.True(allOnUi);
        Assert.Equal(["one", "two"], lines);

        // Disposing on the UI thread must not deadlock (cleanup is marshalled to the same thread).
        await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    }

    [AvaloniaFact]
    public void Factory_UsesUiDispatcher_AndCreatesMapper()
    {
        var factory = new ClientSessionFactory();
        var s = Assert.IsType<ClientMudSession>(factory.Create(new Profile { Name = "x", Host = "example.invalid" }));
        Assert.IsType<AvaloniaScriptDispatcher>(s.Client.Dispatcher);
        Assert.NotNull(s.Mapper);
        s.Dispose();
    }
}
