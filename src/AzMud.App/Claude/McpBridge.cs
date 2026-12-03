using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace AzMud.App.Claude;

/// <summary>
/// How Claude reaches azMUD's tools. Claude Code starts MCP servers as child processes and talks JSON-RPC to them over
/// stdio; azMUD's tools need the running app (its scrollback, variables and settings). So the server Claude starts is azMUD
/// itself in relay mode (<c>azMUD --mcp-bridge &lt;socket&gt;</c>, handled in <c>Program.Main</c> before anything else
/// starts): it connects to a Unix domain socket the running azMUD listens on, sends a one-time token, then copies stdin to
/// the socket and the socket to stdout, line by line. The app answers each line with <see cref="AzMudMcpServer"/>.
/// </summary>
/// <remarks>
/// Unix domain sockets work the same on macOS, Linux and Windows 10 (1803) and later, need no port (nothing listens on the
/// network) and are files, so who may connect is the file system's business: the socket is in a folder of its own under the
/// user's temp folder, made readable by the user only (0700) on macOS and Linux (on Windows the user's temp folder already is
/// private). The token (32 random bytes, passed to the relay in its environment by Claude's MCP configuration, never on a
/// command line) must be the first line, and only one connection is accepted per run. The folder, with the socket and the
/// configuration file, is deleted when the run ends (<see cref="McpBridgeHost.Dispose"/>).
/// </remarks>
public static class McpBridge
{
    /// <summary>The command-line switch of relay mode.</summary>
    public const string Flag = "--mcp-bridge";

    /// <summary>The environment variable that carries the token to the relay.</summary>
    public const string TokenVariable = "AZMUD_MCP_TOKEN";

    /// <summary>
    /// Relay mode (<c>Program.Main</c>): connects to <paramref name="socketPath"/>, sends the token, then relays stdio
    /// until either side closes. Returns the process's exit code.
    /// </summary>
    public static int RunRelay(string socketPath, Stream stdin, Stream stdout, string? token)
    {
        if (string.IsNullOrEmpty(token)) return 2;
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(socketPath));
            using var network = new NetworkStream(socket, ownsSocket: false);
            var hello = Encoding.UTF8.GetBytes(token + "\n");
            network.Write(hello);
            network.Flush();
            // Both directions at once; whichever ends first (Claude closes stdin, or azMUD closes the socket) ends the relay.
            var up = Task.Run(() =>
            {
                try { stdin.CopyTo(network); }
                catch (IOException) { }
                try { socket.Shutdown(SocketShutdown.Send); }
                catch (SocketException) { }
            });
            var down = Task.Run(() =>
            {
                try
                {
                    var buffer = new byte[16 * 1024];
                    int read;
                    while ((read = network.Read(buffer)) > 0)
                    {
                        stdout.Write(buffer, 0, read);
                        stdout.Flush();
                    }
                }
                catch (IOException) { }
            });
            Task.WaitAny(up, down);
            return 0;
        }
        catch (SocketException)
        {
            return 3;
        }
    }

    /// <summary>
    /// The .NET installation this process runs on, when azMUD is framework-dependent (a development build: its apphost needs
    /// <c>DOTNET_ROOT</c> unless .NET is in the default place); null for the packaged, self-contained app.
    /// </summary>
    public static string? DotnetRoot()
    {
        if (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } set) return set;
        // In the packaged app (self-contained, and single-file for Windows) Location is empty: that is the "null" case
        // below, not an error. Only a framework-dependent development build has a .NET runtime directory to find.
#pragma warning disable IL3000 // Assembly.Location is empty by design in a single-file app
        var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location); // …/shared/Microsoft.NETCore.App/<version>
#pragma warning restore IL3000
        if (string.IsNullOrEmpty(runtime)) return null;
        var framework = Directory.GetParent(runtime);
        if (framework is null || !string.Equals(framework.Name, "Microsoft.NETCore.App", StringComparison.OrdinalIgnoreCase)) return null;
        return framework.Parent?.Parent?.FullName;
    }

    /// <summary>A new random token (hex).</summary>
    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    /// <summary>The command that starts the relay: azMUD's executable (and its assembly when it runs under <c>dotnet</c>).</summary>
    public static (string Executable, IReadOnlyList<string> PrefixArguments) RelayCommand()
    {
        var process = Environment.ProcessPath ?? "azMUD";
        var name = Path.GetFileNameWithoutExtension(process);
        if (string.Equals(name, "dotnet", StringComparison.OrdinalIgnoreCase))
#pragma warning disable IL3000 // this branch is a development build run under `dotnet`, never a published single-file exe
            return (process, [typeof(McpBridge).Assembly.Location]);
#pragma warning restore IL3000
        return (process, []);
    }
}

/// <summary>
/// The app's end of <see cref="McpBridge"/> for one Claude run: a private folder with a Unix domain socket, the token, and
/// the MCP configuration file pointing the relay at them. It accepts one connection, checks the token and answers each
/// line with <see cref="AzMudMcpServer.HandleMessage"/>. Disposing it stops listening and deletes the folder.
/// </summary>
public sealed class McpBridgeHost : IDisposable
{
    private readonly Socket _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly AzMudMcpServer _server;
    private readonly Task _accept;
    private Socket? _client;

    public McpBridgeHost(AzMudMcpServer server, string? directory = null)
    {
        _server = server;
        Token = McpBridge.NewToken();
        // Short: a socket path has a length limit (104 bytes on macOS), and the temp folder is long already there.
        Directory = directory ?? Path.Combine(Path.GetTempPath(), "azmud-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant());
        System.IO.Directory.CreateDirectory(Directory);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(Directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        SocketPath = Path.Combine(Directory, "s");
        _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        _listener.Bind(new UnixDomainSocketEndPoint(SocketPath));
        _listener.Listen(1);
        var (exe, prefix) = McpBridge.RelayCommand();
        ConfigPath = Path.Combine(Directory, "mcp.json");
        File.WriteAllText(ConfigPath, ClaudeArguments.McpConfig(exe, prefix, SocketPath, Token));
        _accept = Task.Run(AcceptAsync);
    }

    /// <summary>The private folder of this run (the socket and the MCP configuration), deleted with the host.</summary>
    public string Directory { get; }

    public string SocketPath { get; }

    public string ConfigPath { get; }

    public string Token { get; }

    /// <summary>The relay connected and gave the right token.</summary>
    public bool Connected { get; private set; }

    private async Task AcceptAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptAsync(_stop.Token).ConfigureAwait(false);
                if (Connected)
                {
                    client.Dispose(); // one connection per run
                    continue;
                }
                using var stream = new NetworkStream(client, ownsSocket: true);
                using var reader = new StreamReader(stream, new UTF8Encoding(false));
                var hello = await ReadLineAsync(reader).ConfigureAwait(false);
                if (hello is null || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(hello.Trim()), Encoding.UTF8.GetBytes(Token)))
                    continue; // wrong token: closed
                Connected = true;
                _client = client;
                await using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                while (await ReadLineAsync(reader).ConfigureAwait(false) is { } line)
                {
                    if (line.Trim().Length == 0) continue;
                    if (_server.HandleMessage(line) is { } response) await writer.WriteLineAsync(response).ConfigureAwait(false);
                }
                return;
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (SocketException) { }
        catch (IOException) { }
    }

    private async Task<string?> ReadLineAsync(StreamReader reader)
    {
        try
        {
            return await reader.ReadLineAsync(_stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _client?.Dispose(); }
        catch (ObjectDisposedException) { }
        _listener.Dispose();
        try { _accept.Wait(TimeSpan.FromSeconds(1)); }
        catch (AggregateException) { }
        try { System.IO.Directory.Delete(Directory, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _stop.Dispose();
    }
}
