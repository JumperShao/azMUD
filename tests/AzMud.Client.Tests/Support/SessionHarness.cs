using System.Text;
using AzMud.Client.Net;
using AzMud.Client.Threading;
using AzMud.Core.Model;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Support;

/// <summary>
/// A <see cref="ClientSession"/> wired to a manual dispatcher, a manual clock and an in-memory transport, so tests
/// run deterministically. Server data is usually injected with <see cref="Receive(string)"/> (synchronous).
/// </summary>
public sealed class SessionHarness : IAsyncDisposable
{
    public SessionHarness(Profile? profile = null, ClientSessionOptions? options = null)
    {
        Profile = profile ?? new Profile { Name = "Test", Host = "mud.example", Port = 4000 };
        Session = new ClientSession(Profile, options, Dispatcher, Time, () => Transport);
        Session.LineAdded += (_, l) => Lines.Add(l);
        Session.PromptUpdated += (_, p) => Prompts.Add(p);
        Session.RegisterEngine(Engine);
    }

    public ManualDispatcher Dispatcher { get; } = new();
    public ManualTimeProvider Time { get; } = new();
    public InMemoryTransport Transport { get; private set; } = new();
    public FakeScriptEngine Engine { get; } = new();
    public Profile Profile { get; }
    public ClientSession Session { get; }

    public List<StyledLine> Lines { get; } = new();
    public List<StyledLine?> Prompts { get; } = new();
    public List<string> Texts => Lines.Select(l => l.Text).ToList();

    /// <summary>Everything written to the server, decoded as Latin-1 (bytes map 1:1 to chars).</summary>
    public string Sent => Encoding.Latin1.GetString(Transport.Written);

    public async Task ConnectAsync()
    {
        await Session.ConnectAsync();
        Run();
        Assert.True(Session.IsConnected);
    }

    /// <summary>Uses a fresh transport for the next connection attempt.</summary>
    public InMemoryTransport NewTransport(Exception? connectError = null) =>
        Transport = new InMemoryTransport { ConnectError = connectError };

    public int Run() => Dispatcher.RunPending();

    public void Receive(string text) => Receive(Encoding.UTF8.GetBytes(text));

    public void Receive(params byte[] bytes)
    {
        Session.ReceiveData(bytes);
        Run();
    }

    public void Advance(TimeSpan by)
    {
        Time.Advance(by);
        Run();
    }

    public void AdvanceMs(int ms) => Advance(TimeSpan.FromMilliseconds(ms));

    /// <summary>Waits (pumping the dispatcher) until the client has written <paramref name="expected"/>.</summary>
    public Task WaitForSentAsync(string expected) =>
        WaitUntilAsync(() => Sent.Contains(expected, StringComparison.Ordinal), $"'{expected}' to be sent (sent so far: '{Sent}')");

    public async Task WaitUntilAsync(Func<bool> condition, string what = "condition")
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (true)
        {
            Run();
            if (condition()) return;
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Timed out waiting for {what}.");
            await Task.Delay(5);
        }
    }

    public Trigger AddTrigger(string pattern, string script, TriggerFlags flags = TriggerFlags.Default,
        TriggerPatternType type = TriggerPatternType.Regex, int priority = 0, ClassFolder? folder = null)
    {
        var t = (folder ?? Profile.Root).Add(new Trigger
        {
            Pattern = pattern,
            Script = script,
            Flags = flags,
            PatternType = type,
            Priority = priority,
        });
        Session.NotifySettingsChanged(t);
        return t;
    }

    public async ValueTask DisposeAsync() => await Session.DisposeAsync();
}
