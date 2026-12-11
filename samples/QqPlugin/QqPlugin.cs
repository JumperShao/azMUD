using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using AzMud.PluginApi;

namespace AzMud.Samples.QqPlugin;

/// <summary>
/// An azMUD plugin that turns the client into a thin client of the existing QQ center gateway
/// (C:\Users\Jumper\WorkBuddy\2026-11-25-17-32-00\qq-gateway). The gateway owns the QQ SDK, login,
/// rate limiting, image upload and DDNS; this plugin only speaks its line-oriented plain TCP JSON protocol.
///
/// Build with `dotnet build -c Release`, copy qq.dll into the app's plugins/ folder, then:
///
///   #CSLOAD plugins/qq.dll qq
///   #SHOW %cs("qq.id", "jumper")   &lt;-- set the client id and register it with the gateway
///   #EVENT qq.message($cid,$grp,$text,$author) {#SHOW [QQ] $author: $text}
///   #SHOW %cs("qq.send", "hello from azMUD")
///   #SHOW %cs("qq.status")
///   #CSUNLOAD qq
///
/// Configuration: a qq.json next to this DLL is the primary source (edit it and #CSUNLOAD/#CSLOAD to re-read).
/// Every key can still be overridden by an environment variable (set before starting azMUD), precedence:
///   qq.json  &lt;  AZMUD_QQ_* environment variable
/// Keys / env vars:
///   host      / AZMUD_QQ_HOST      gateway host        (default nixi.jumpershao.top)
///   port      / AZMUD_QQ_PORT      gateway port        (default 9443)
///   token     / AZMUD_QQ_TOKEN     register token      (default "")
///   reconnectMs / AZMUD_QQ_RECONNECT  reconnect ms     (default 5000)
///   heartbeatMs / AZMUD_QQ_HEARTBEAT  heartbeat ms     (default 30000)
///
/// The client id is deliberately NOT a config key: call %cs("qq.id", "...") at runtime to set and register it.
///
/// Threading: functions run on the script thread and write frames synchronously (short operation).
/// The receive loop runs on a background task and never touches IClientHost; it reports via api.RaiseEvent
/// (already marshalled by the host) and logs via api.Post(() => api.Echo(...)).
/// </summary>
public sealed class QqPlugin : IAzMudPlugin
{
    private readonly object _gate = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly HashSet<string> _registered = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private Task? _heartbeatTask;
    private TcpClient? _tcp;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private IAzMudApi? _api;
    private volatile bool _started;
    private bool _disposed;

    private string _host = "nixi.jumpershao.top";
    private int _port = 9443;
    private string _token = "";
    private string _currentClient = "";
    private int _reconnectMs = 5000;
    private int _heartbeatMs = 30000;

    public string Name => "qq";

    public void Initialize(IAzMudApi api)
    {
        _api = api;
        // Config file next to this DLL is the primary source; environment variables override individual keys.
        var cfg = ReadConfig("qq.json", api);
        _host = Cfg(cfg, "host", "AZMUD_QQ_HOST", _host);
        _port = CfgInt(cfg, "port", "AZMUD_QQ_PORT", _port);
        _token = CfgRaw(cfg, "token", "AZMUD_QQ_TOKEN", "");
        _reconnectMs = CfgInt(cfg, "reconnectMs", "AZMUD_QQ_RECONNECT", _reconnectMs);
        _heartbeatMs = CfgInt(cfg, "heartbeatMs", "AZMUD_QQ_HEARTBEAT", _heartbeatMs);

        api.RegisterFunction("qq.id", args => SetId(Arg(args, 0)));
        api.RegisterFunction("qq.send", args => SendText(Arg(args, 0), Arg(args, 1)));
        api.RegisterFunction("qq.image", args => SendImage(Arg(args, 0), Arg(args, 1), Arg(args, 2)));
        api.RegisterFunction("qq.register", args => RegisterClient(Arg(args, 0)));
        api.RegisterFunction("qq.unregister", args => UnregisterClient(Arg(args, 0)));
        api.RegisterFunction("qq.ping", _ => Ping());
        api.RegisterFunction("qq.status", _ => Status());

        Start();
        Log("qq plugin loaded, gateway " + _host + ":" + _port + " (plain TCP)");
    }

    public void Shutdown()
    {
        if (_disposed) return;
        _disposed = true;
        _started = false;
        try { _cts?.Cancel(); } catch { }
        CloseConnection();
        try { _loopTask?.Wait(1000); } catch { }
        try { _heartbeatTask?.Wait(1000); } catch { }
        _cts?.Dispose();
        _sendLock.Dispose();
        lock (_gate) _registered.Clear();
        Log("qq plugin unloaded");
    }

    // ============================================================ registered functions

    // qq.id <clientId>: set the active client id at runtime and register it with the gateway.
    // No config-file client any more — call this after #CSLOAD, e.g. %cs("qq.id", "jumper").
    private string SetId(string clientId)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            lock (_gate)
                return _currentClient.Length > 0 ? _currentClient : "error: no client id set (use %cs(\"qq.id\", \"name\"))";
        }
        var id = clientId.Trim();
        lock (_gate)
        {
            _currentClient = id;
            _registered.Add(id);
        }
        var written = Write(new Dictionary<string, object>
        {
            ["cmd"] = "register",
            ["clientId"] = id,
            ["token"] = _token,
        });
        return written ? "ok" : "ok (not connected yet, will register on connect)";
    }

    private string SendText(string text, string clientId)
    {
        if (string.IsNullOrWhiteSpace(text)) return "error: empty text";
        var target = PickClient(clientId);
        if (target.Length == 0) return "error: no client id set (use %cs(\"qq.id\", \"name\"))";
        var frame = new Dictionary<string, object>
        {
            ["cmd"] = "sendqqtext",
            ["clientId"] = target,
            ["text"] = text,
        };
        return Write(frame) ? "ok" : "error: gateway not connected";
    }

    private string SendImage(string base64, string caption, string clientId)
    {
        if (string.IsNullOrWhiteSpace(base64)) return "error: empty imageBase64";
        var target = PickClient(clientId);
        if (target.Length == 0) return "error: no client id set (use %cs(\"qq.id\", \"name\"))";
        var frame = new Dictionary<string, object>
        {
            ["cmd"] = "sendqq",
            ["clientId"] = target,
            ["imageBase64"] = base64,
            ["caption"] = caption ?? "",
        };
        return Write(frame) ? "ok" : "error: gateway not connected";
    }

    private string RegisterClient(string clientId)
    {
        if (string.IsNullOrWhiteSpace(clientId)) return "error: empty clientId";
        lock (_gate) _registered.Add(clientId.Trim());
        return Write(new Dictionary<string, object>
        {
            ["cmd"] = "register",
            ["clientId"] = clientId.Trim(),
            ["token"] = _token,
        }) ? "ok" : "error: gateway not connected (client will be registered on reconnect)";
    }

    private string UnregisterClient(string clientId)
    {
        if (string.IsNullOrWhiteSpace(clientId)) return "error: empty clientId";
        lock (_gate) _registered.Remove(clientId.Trim());
        return Write(new Dictionary<string, object>
        {
            ["cmd"] = "unregister",
            ["clientId"] = clientId.Trim(),
        }) ? "ok" : "error: gateway not connected";
    }

    private string Ping() => Write(new Dictionary<string, object> { ["cmd"] = "ping" }) ? "ok" : "error: gateway not connected";

    private string Status()
    {
        bool ready;
        string current;
        string[] ids;
        lock (_gate)
        {
            ready = _started && _writer is not null && _tcp?.Connected == true;
            current = _currentClient;
            ids = _registered.ToArray();
        }
        return (ready ? "connected" : "disconnected") + " " + _host + ":" + _port +
               " client=" + (current.Length > 0 ? current : "(unset)") +
               " registered=[" + string.Join(",", ids) + "] config=" + ConfigPath("qq.json");
    }

    private string PickClient(string clientId)
        => string.IsNullOrWhiteSpace(clientId) ? _currentClient : clientId.Trim();

    // ============================================================ connection loops

    private void Start()
    {
        if (_started || _disposed) return;
        _started = true;
        _cts = new CancellationTokenSource();
        _loopTask = Task.Run(() => RunAsync(_cts.Token));
        _heartbeatTask = Task.Run(() => HeartbeatAsync(_cts.Token));
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await ConnectAndServeAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { Log("[qq] connect error: " + ex.Message); }
            finally
            {
                CloseConnection();
            }
            if (ct.IsCancellationRequested) break;
            try { await Task.Delay(_reconnectMs, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task ConnectAndServeAsync(CancellationToken ct)
    {
        var tcp = new TcpClient();
        await tcp.ConnectAsync(_host, _port, ct);
        lock (_gate) _tcp = tcp;

        var stream = tcp.GetStream();
        // UTF8Encoding(false): no BOM, or the gateway's first JSON line fails to parse.
        var reader = new StreamReader(stream, new UTF8Encoding(false), false, 4096, leaveOpen: true);
        var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
        lock (_gate) { _reader = reader; _writer = writer; }

        Log("[qq] connected " + _host + ":" + _port);
        await ReRegisterAllAsync(ct);

        while (!ct.IsCancellationRequested)
        {
            string? line = await reader.ReadLineAsync(ct);
            if (line is null) break;
            if (line.Length == 0) continue;
            HandleFrame(line);
        }
    }

    private void HandleFrame(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var typeEl)) return;
            switch (typeEl.GetString() ?? "")
            {
                case "qqmsg":
                {
                    var clientId = Str(root, "clientId");
                    var group = Str(root, "groupOpenid");
                    var content = Str(root, "content");
                    var author = Str(root, "author");
                    // RaiseEvent is marshalled to the script thread by the host adapter. Signature order is
                    // chosen so a named handler reads naturally: #EVENT qq.message($cid,$grp,$text,$author)
                    _api?.RaiseEvent("qq.message", clientId, group, content, author);
                    break;
                }
                case "ack":
                case "error":
                {
                    var msg = Str(root, "msg");
                    var action = Str(root, "action");
                    Log("[qq] " + (action.Length > 0 ? action + ": " : "") + msg);
                    break;
                }
                case "pong":
                    break;
                default:
                    break;
            }
        }
        catch (JsonException ex) { Log("[qq] bad frame: " + ex.Message); }
        catch (Exception ex) { Log("[qq] frame error: " + ex.Message); }
    }

    private async Task ReRegisterAllAsync(CancellationToken ct)
    {
        string[] ids;
        lock (_gate) ids = _registered.ToArray();
        foreach (var id in ids)
            await WriteAsync(new Dictionary<string, object>
            {
                ["cmd"] = "register",
                ["clientId"] = id,
                ["token"] = _token,
            }, ct);
    }

    private async Task HeartbeatAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(_heartbeatMs, ct); }
            catch (OperationCanceledException) { break; }
            try { await WriteAsync(new Dictionary<string, object> { ["cmd"] = "ping" }, ct); }
            catch (Exception ex) { Log("[qq] heartbeat failed: " + ex.Message); }
        }
    }

    // ============================================================ frame writing

    private bool Write(Dictionary<string, object> frame)
    {
        StreamWriter? writer;
        lock (_gate) writer = _writer;
        if (writer is null) return false;
        try
        {
            _sendLock.Wait();
            try { writer.WriteLine(SerializeFrame(frame)); }
            finally { _sendLock.Release(); }
            return true;
        }
        catch { return false; }
    }

    private async Task WriteAsync(Dictionary<string, object> frame, CancellationToken ct)
    {
        StreamWriter? writer;
        lock (_gate) writer = _writer;
        if (writer is null) return;
        await _sendLock.WaitAsync(ct);
        try
        {
            await writer.WriteLineAsync(SerializeFrame(frame));
            await writer.FlushAsync();
        }
        finally { _sendLock.Release(); }
    }

    private void CloseConnection()
    {
        lock (_gate)
        {
            try { _writer?.Dispose(); } catch { }
            try { _reader?.Dispose(); } catch { }
            try { _tcp?.Dispose(); } catch { }
            _writer = null;
            _reader = null;
            _tcp = null;
        }
    }

    // ============================================================ helpers

    private void Log(string text)
    {
        // Echo must run on the script thread; the API's Post is safe from any thread.
        _api?.Post(() => _api.Echo(text));
    }

    private static string Str(JsonElement root, string name)
        => root.TryGetProperty(name, out var el) ? el.GetString() ?? "" : "";

    private static string Arg(string[] args, int i) => i < args.Length ? args[i] ?? "" : "";

    // The host disables reflection-based JSON serialization (JsonSerializerIsReflectionEnabledByDefault=false),
    // so JsonSerializer.Serialize(object) throws at runtime for a runtime-loaded plugin. Build frames with
    // Utf8JsonWriter instead: it writes JSON directly and needs no reflection metadata or resolver.
    private static string SerializeFrame(Dictionary<string, object> frame)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var pair in frame)
                writer.WriteString(pair.Key, pair.Value as string ?? pair.Value?.ToString() ?? "");
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    // ============================================================ configuration

    private static string ConfigPath(string fileName)
    {
        try
        {
            // The DLL is loaded from a real path by #CSLOAD (LoadFromAssemblyPath), so its Location is
            // the plugin folder even in a single-file host. Fall back to <app>/plugins if unavailable.
            var location = Assembly.GetExecutingAssembly().Location;
            if (!string.IsNullOrWhiteSpace(location))
            {
                var dir = Path.GetDirectoryName(location);
                if (!string.IsNullOrWhiteSpace(dir)) return Path.Combine(dir, fileName);
            }
        }
        catch { }
        return Path.Combine(AppContext.BaseDirectory, "plugins", fileName);
    }

    private static IReadOnlyDictionary<string, string> ReadConfig(string fileName, IAzMudApi api)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var path = ConfigPath(fileName);
        if (!File.Exists(path)) return values;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return values;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number
                    or JsonValueKind.True or JsonValueKind.False)
                    values[prop.Name] = prop.Value.ToString();
            }
        }
        catch (Exception ex)
        {
            api.Post(() => api.Echo("[qq] bad config " + path + ": " + ex.Message));
        }
        return values;
    }

    // Precedence: environment variable (non-empty) > config file (non-empty) > built-in default.
    private static string Cfg(IReadOnlyDictionary<string, string> cfg, string key, string env, string fallback)
    {
        if (Environment.GetEnvironmentVariable(env) is { Length: > 0 } fromEnv) return fromEnv;
        return cfg.TryGetValue(key, out var fromFile) && fromFile.Length > 0 ? fromFile : fallback;
    }

    // Same, but an explicitly empty value is honored (used for token/client where empty is meaningful).
    private static string CfgRaw(IReadOnlyDictionary<string, string> cfg, string key, string env, string fallback)
    {
        var fromEnv = Environment.GetEnvironmentVariable(env);
        if (fromEnv is not null) return fromEnv;
        return cfg.TryGetValue(key, out var fromFile) ? fromFile : fallback;
    }

    private static int CfgInt(IReadOnlyDictionary<string, string> cfg, string key, string env, int fallback)
        => int.TryParse(Cfg(cfg, key, env, ""), out var v) && v > 0 ? v : fallback;
}
