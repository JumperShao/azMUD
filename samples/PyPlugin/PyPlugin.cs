using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using AzMud.PluginApi;

namespace AzMud.Samples.PyPlugin;

/// <summary>
/// A minimal example plugin: runs a short Python snippet in a separate process and returns stdout.
/// Build with `dotnet build -c Release`, copy py.dll into the app's plugins/ folder, then:
///
///   #CSLOAD plugins/py.dll py
///   #SHOW %cs("py.exec", "print(1+1)")
///   #CSUNLOAD py
///
/// Configuration: py.json next to this DLL (keys python / timeoutMs); each key can be overridden
/// by AZMUD_PYTHON / AZMUD_PY_TIMEOUT. Edit the json then #CSUNLOAD/#CSLOAD to re-read it.
/// </summary>
public sealed class PyPlugin : IAzMudPlugin
{
    private string _python = "python";
    private int _timeoutMs = 5000;

    public string Name => "py";

    public void Initialize(IAzMudApi api)
    {
        // py.json next to the DLL is primary; environment variables override individual keys.
        var cfg = ReadConfig("py.json", api);
        _python = Cfg(cfg, "python", "AZMUD_PYTHON", "python");
        _timeoutMs = CfgInt(cfg, "timeoutMs", "AZMUD_PY_TIMEOUT", _timeoutMs);

        api.RegisterFunction("py.exec", args =>
        {
            var code = string.Join("\n", args);
            if (code.Length == 0) return "";

            var start = new ProcessStartInfo(_python)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(code);

            try
            {
                using var process = Process.Start(start);
                if (process is null) return "error: cannot start " + _python;
                var output = process.StandardOutput.ReadToEnd();
                var errors = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(_timeoutMs))
                {
                    process.Kill(entireProcessTree: true);
                    return $"error: python timed out after {_timeoutMs} ms";
                }
                return process.ExitCode == 0 ? output : "error: " + errors.TrimEnd();
            }
            catch (Exception ex)
            {
                return "error: " + ex.Message;
            }
        });
    }

    public void Shutdown()
    {
        // Nothing to do: every python process is short-lived and finished before the function returns.
    }

    // ============================================================ configuration

    private static string ConfigPath(string fileName)
    {
        try
        {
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
            api.Post(() => api.Echo("[py] bad config " + path + ": " + ex.Message));
        }
        return values;
    }

    private static string Cfg(IReadOnlyDictionary<string, string> cfg, string key, string env, string fallback)
    {
        if (Environment.GetEnvironmentVariable(env) is { Length: > 0 } fromEnv) return fromEnv;
        return cfg.TryGetValue(key, out var fromFile) && fromFile.Length > 0 ? fromFile : fallback;
    }

    private static int CfgInt(IReadOnlyDictionary<string, string> cfg, string key, string env, int fallback)
        => int.TryParse(Cfg(cfg, key, env, ""), out var v) && v > 0 ? v : fallback;
}
