using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AzMud.App.Claude;

/// <summary>One turn of the conversation: the user's message, azMUD's instructions, the conversation and the tools.</summary>
/// <param name="Resume">A later turn of the conversation <paramref name="SessionId"/> (the CLI's <c>--resume</c>).</param>
/// <param name="Model">The model (<c>--model</c>), or null for Claude Code's setting.</param>
/// <param name="Effort">The effort level (<c>--effort</c>), or null for Claude Code's setting.</param>
/// <param name="Timeout">How long Claude may go without a sign of life (null: <see cref="ClaudeProcessRunner.DefaultTimeout"/>).</param>
public sealed record ClaudeRequest(string Prompt, string SystemPrompt, Guid SessionId, bool Resume, AzMudMcpServer Server, string? Model = null,
    string? Effort = null, TimeSpan? Timeout = null);

public enum ClaudeEventKind
{
    /// <summary>Claude Code started (its init event).</summary>
    Started,
    /// <summary>Text Claude wrote (a reply, or what it is about to do).</summary>
    Text,
    /// <summary>Claude called a tool (the tool's name, without <c>mcp__azmud__</c>).</summary>
    ToolUse,
}

/// <param name="Model">For <see cref="ClaudeEventKind.Started"/>: the model Claude Code uses.</param>
public sealed record ClaudeEvent(ClaudeEventKind Kind, string Text, string? Model = null);

/// <summary>How a turn ended.</summary>
/// <param name="Error">What went wrong, for the user (null when it worked).</param>
public sealed record ClaudeRunResult(bool Success, string? ResultText, string? Error, double? CostUsd = null)
{
    public static ClaudeRunResult Failed(string error) => new(false, null, error);
}

/// <summary>Runs Claude for one turn (the Claude Code CLI; a fake in the tests).</summary>
public interface IClaudeRunner
{
    Task<ClaudeRunResult> RunAsync(ClaudeRequest request, IProgress<ClaudeEvent>? progress, CancellationToken cancellationToken);
}

/// <summary>
/// Runs <c>claude -p</c> (<see cref="ClaudeArguments"/>) with azMUD's MCP server behind a <see cref="McpBridgeHost"/>: the
/// prompt on stdin, the stream-json events read from stdout as they come (<see cref="ClaudeEvent"/>s for the chat pane),
/// the <c>result</c> event at the end. Cancelling kills the process (and its children: the relay). A turn that shows no
/// sign of life for the request's timeout is stopped, except while the user is deciding about a live action.
/// </summary>
public sealed class ClaudeProcessRunner(string executable) : IClaudeRunner
{
    /// <summary>The longest Claude may go without an event (the user deciding about a live action does not count).</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(3);

    /// <summary>Claude's working folder: empty and azMUD's own, so no project's files or instructions are picked up, and the same
    /// for every turn (the CLI keeps a conversation per folder, which <c>--resume</c> needs).</summary>
    public static string WorkingDirectory => Path.Combine(AzMud.App.Services.AppPaths.Home, "claude");

    public string Executable { get; } = executable;

    public async Task<ClaudeRunResult> RunAsync(ClaudeRequest request, IProgress<ClaudeEvent>? progress, CancellationToken cancellationToken)
    {
        McpBridgeHost bridge;
        try
        {
            bridge = new McpBridgeHost(request.Server);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Net.Sockets.SocketException)
        {
            return ClaudeRunResult.Failed("azMUD could not open the connection for Claude's tools: " + ex.Message);
        }
        using var _ = bridge;
        Directory.CreateDirectory(WorkingDirectory);
        var start = new ProcessStartInfo(Executable)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = WorkingDirectory,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        foreach (var a in ClaudeArguments.Build(new ClaudeInvocation(bridge.ConfigPath, request.SystemPrompt, request.SessionId, request.Resume, request.Model, request.Effort)))
            start.ArgumentList.Add(a);
        // A tool call waits while the user decides about a live action: let it (10 minutes) rather than the default.
        start.Environment["MCP_TOOL_TIMEOUT"] = "600000";
        start.Environment["MCP_TIMEOUT"] = "30000";

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("no process");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return ClaudeRunResult.Failed($"Claude Code could not be started ({Executable}): {ex.Message}");
        }
        using (process)
        {
            var lastActivity = DateTime.UtcNow;
            var stderr = new StringBuilder();
            var errorTask = Task.Run(async () =>
            {
                var buffer = new char[4096];
                int read;
                while ((read = await process.StandardError.ReadAsync(buffer).ConfigureAwait(false)) > 0)
                    lock (stderr)
                        if (stderr.Length < 8000) stderr.Append(buffer, 0, Math.Min(read, 8000 - stderr.Length));
            }, CancellationToken.None);
            try
            {
                await process.StandardInput.WriteAsync(request.Prompt.AsMemory(), cancellationToken).ConfigureAwait(false);
                process.StandardInput.Close();
            }
            catch (IOException) { }
            catch (OperationCanceledException)
            {
                Kill(process);
                return ClaudeRunResult.Failed("Cancelled.");
            }

            var timeout = request.Timeout ?? DefaultTimeout;
            using var watchdog = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var timedOut = false;
            var monitor = Task.Run(async () =>
            {
                while (!watchdog.IsCancellationRequested)
                {
                    try { await Task.Delay(500, watchdog.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) { return; }
                    if (request.Server.IsWaitingForUser) lastActivity = DateTime.UtcNow;
                    if (DateTime.UtcNow - lastActivity > timeout)
                    {
                        timedOut = true;
                        Kill(process);
                        return;
                    }
                }
            }, CancellationToken.None);

            ClaudeRunResult? result = null;
            try
            {
                while (await process.StandardOutput.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
                {
                    lastActivity = DateTime.UtcNow;
                    if (Parse(line, progress) is { } final) result = final;
                }
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Kill(process);
                return ClaudeRunResult.Failed("Cancelled.");
            }
            finally
            {
                watchdog.Cancel();
                try { await monitor.ConfigureAwait(false); }
                catch (OperationCanceledException) { }
            }
            try { await errorTask.WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None).ConfigureAwait(false); }
            catch (TimeoutException) { }
            if (timedOut) return ClaudeRunResult.Failed($"Claude showed no sign of life for {timeout.TotalMinutes:0.#} minutes and was stopped.");
            string err;
            lock (stderr) err = stderr.ToString().Trim();
            if (result is not null) return result.Success ? result : result with { Error = Friendly(result.Error ?? result.ResultText ?? err) };
            return ClaudeRunResult.Failed(Friendly(err.Length > 0 ? err : $"Claude Code ended without an answer (exit code {process.ExitCode})."));
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    /// <summary>
    /// One stream-json line: <c>system/init</c>, <c>assistant</c> messages (text and tool calls) become events; the
    /// <c>result</c> event ends the turn.
    /// </summary>
    internal static ClaudeRunResult? Parse(string line, IProgress<ClaudeEvent>? progress)
    {
        JsonObject? e;
        try
        {
            e = JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
        if (e is null) return null;
        switch (ClaudeProposals.Text(e["type"]))
        {
            case "system" when ClaudeProposals.Text(e["subtype"]) == "init":
                var azmud = (e["mcp_servers"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(s => ClaudeProposals.Text(s["name"]) == AzMudMcpServer.ServerName);
                var status = azmud is null ? "missing" : ClaudeProposals.Text(azmud["status"]) ?? "?";
                progress?.Report(new ClaudeEvent(ClaudeEventKind.Started, status, ClaudeProposals.Text(e["model"])));
                return null;
            case "assistant":
                if (e["message"]?["content"] is JsonArray content)
                    foreach (var part in content.OfType<JsonObject>())
                        switch (ClaudeProposals.Text(part["type"]))
                        {
                            case "text" when ClaudeProposals.Text(part["text"]) is { Length: > 0 } text:
                                progress?.Report(new ClaudeEvent(ClaudeEventKind.Text, text));
                                break;
                            case "tool_use" when ClaudeProposals.Text(part["name"]) is { } name:
                                var prefix = $"mcp__{AzMudMcpServer.ServerName}__";
                                progress?.Report(new ClaudeEvent(ClaudeEventKind.ToolUse, name.StartsWith(prefix, StringComparison.Ordinal) ? name[prefix.Length..] : name));
                                break;
                        }
                return null;
            case "result":
                var isError = e["is_error"] is JsonValue v && v.GetValueKind() == JsonValueKind.True
                              || ClaudeProposals.Text(e["subtype"]) is { } sub && sub != "success";
                var text2 = ClaudeProposals.Text(e["result"]);
                double? cost = e["total_cost_usd"] is JsonValue c && c.GetValueKind() == JsonValueKind.Number ? c.GetValue<double>() : null;
                return isError
                    ? new ClaudeRunResult(false, text2, text2 ?? ClaudeProposals.Text(e["subtype"]) ?? "Claude reported an error.", cost)
                    : new ClaudeRunResult(true, text2, null, cost);
            default:
                return null;
        }
    }

    /// <summary>An error as the user should read it: "not logged in" said plainly.</summary>
    internal static string Friendly(string error)
    {
        var e = error.Trim();
        if (e.Contains("/login", StringComparison.OrdinalIgnoreCase) || e.Contains("not logged in", StringComparison.OrdinalIgnoreCase)
            || e.Contains("Invalid API key", StringComparison.OrdinalIgnoreCase) || e.Contains("authentication", StringComparison.OrdinalIgnoreCase)
            || e.Contains("OAuth", StringComparison.OrdinalIgnoreCase))
            return "Claude Code is not logged in. Open a terminal, run claude and log in (/login), then try again.";
        return e.Length > 600 ? e[..600] + "…" : e;
    }
}
