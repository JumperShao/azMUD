using System.Text;
using AzMud.App.Session;
using AzMud.App.ViewModels;
using AzMud.Client.Net;
using AzMud.Core.Model;

namespace AzMud.App.Tests.Support;

/// <summary>
/// Real client sessions (with the script engines) through the app's <see cref="MainWindowViewModel"/>, each on its own
/// <see cref="InMemoryTransport"/> that the test drives: what the client sends is in <see cref="Sent"/>, what the
/// "server" sends goes through <see cref="ServerSend"/>.
/// </summary>
public sealed class TransportHarness : IAsyncDisposable
{
    private readonly Dictionary<SessionViewModel, InMemoryTransport> _transports = new();
    private InMemoryTransport? _last;

    private TransportHarness(bool scripting, FakeWindowService? windows)
    {
        Dir = new TempDir();
        Windows = windows ?? new FakeWindowService();
        Factory = new ClientSessionFactory(scripting)
        {
            DataDirectory = Dir.Path,
            TransportFactory = () => _last = new InMemoryTransport(),
        };
        ViewModel = Ui.CreateMainViewModel(Factory, Windows);
        ViewModel.SoundPlayer = Sound;
    }

    public TempDir Dir { get; }
    public FakeWindowService Windows { get; }
    public ClientSessionFactory Factory { get; }
    public MainWindowViewModel ViewModel { get; }
    public FakeSoundPlayer Sound { get; } = new();

    public static TransportHarness Create(bool scripting = true, FakeWindowService? windows = null) => new(scripting, windows);

    /// <summary>Opens a session for a new profile called <paramref name="name"/> (a new tab after the first) and waits for the connection.</summary>
    public async Task<SessionViewModel> ConnectAsync(string name, Action<Profile>? configure = null)
    {
        var profile = new Profile { Name = name, Host = name.ToLowerInvariant() + ".invalid", Port = 4000 };
        configure?.Invoke(profile);
        return await ConnectAsync(profile);
    }

    public async Task<SessionViewModel> ConnectAsync(Profile profile)
    {
        _last = null;
        var tab = ViewModel.ConnectTo(profile);
        await Ui.WaitUntil(() => _last is not null && tab.Client?.Client.IsConnected == true, what: $"{profile.Name} connected");
        _transports[tab] = _last!;
        Ui.Drain();
        return tab;
    }

    public InMemoryTransport Transport(SessionViewModel tab) => _transports[tab];

    /// <summary>Everything the session sent to the "server" (Latin-1 text, telnet bytes included).</summary>
    public string Sent(SessionViewModel tab) => Encoding.Latin1.GetString(_transports[tab].Written);

    public void ServerSend(SessionViewModel tab, string text) => _transports[tab].ServerSend(Encoding.UTF8.GetBytes(text));

    public void ServerSend(SessionViewModel tab, byte[] data) => _transports[tab].ServerSend(data);

    /// <summary>Waits until the session has sent text containing <paramref name="text"/>.</summary>
    public Task WaitSent(SessionViewModel tab, string text, int timeoutMs = 5000) =>
        Ui.WaitUntil(() => Sent(tab).Contains(text, StringComparison.Ordinal), timeoutMs, $"\"{text.Trim()}\" sent by {tab.SessionName}");

    /// <summary>The main output's lines of a tab, oldest first.</summary>
    public static List<string> Lines(SessionViewModel tab)
    {
        var lines = new List<string>();
        for (var i = tab.Output.FirstIndex; i < tab.Output.EndIndex; i++) lines.Add(tab.Output[i].Text);
        return lines;
    }

    public async ValueTask DisposeAsync()
    {
        ViewModel.Dispose();
        await Task.Delay(20);
        Ui.Drain();
        Dir.Dispose();
    }
}
