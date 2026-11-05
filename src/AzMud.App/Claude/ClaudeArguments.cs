using System.Text.Json.Nodes;

namespace AzMud.App.Claude;

/// <summary>One run of Claude: what azMUD asks and how.</summary>
/// <param name="McpConfigPath">The MCP configuration file (<see cref="ClaudeArguments.McpConfig"/>).</param>
/// <param name="SystemPrompt">azMUD's instructions, appended to Claude Code's own system prompt.</param>
/// <param name="SessionId">The conversation's id: a new one for its first turn, the same with <paramref name="Resume"/> after.</param>
/// <param name="Resume">Continue the conversation <paramref name="SessionId"/> (a later turn) instead of starting it.</param>
/// <param name="Model">A model alias or name (<c>sonnet</c>, <c>opus</c>), or null for Claude Code's own setting.</param>
/// <param name="Effort">An effort level (<see cref="ClaudeArguments.EffortLevels"/>), or null for Claude Code's own setting.</param>
public sealed record ClaudeInvocation(string McpConfigPath, string SystemPrompt, Guid SessionId, bool Resume = false, string? Model = null,
    string? Effort = null);

/// <summary>
/// The command line azMUD runs <c>claude</c> with. Every flag is one <c>claude --help</c> lists (Claude Code 2.1):
/// <list type="bullet">
/// <item><c>-p</c> (print, headless): one answer, then exit. The prompt goes on stdin, not the command line, so it can be
/// long and cannot be taken for a value of <c>--allowedTools</c> (which takes several).</item>
/// <item><c>--output-format stream-json --verbose</c>: a JSON event per line while Claude works (the dialog's progress), and
/// the final <c>result</c> event with the session id and any error. Older versions need <c>--verbose</c> with stream-json
/// in print mode; it is harmless otherwise.</item>
/// <item><c>--mcp-config &lt;file&gt; --strict-mcp-config</c>: azMUD's MCP server is Claude's only one (the user's
/// configured servers are not loaded).</item>
/// <item><c>--tools ""</c>: none of Claude Code's built-in tools (no Bash, no file access, no web); and
/// <c>--allowedTools</c> lists only azMUD's MCP tools, so they run without asking.</item>
/// <item><c>--disallowedTools</c>: the built-in tools again, by name, in case a version ignores <c>--tools ""</c>.</item>
/// <item><c>--permission-mode dontAsk --permission-prompts none</c>: anything not allowed is refused, never asked (there is
/// nobody to ask).</item>
/// <item><c>--disable-slash-commands</c>: no skills.</item>
/// <item><c>--append-system-prompt</c>: azMUD's instructions after Claude Code's own (which knows how to use tools).</item>
/// <item><c>--session-id</c> on a conversation's first turn and <c>--resume</c> on the next ones: one conversation.</item>
/// <item><c>--model</c> and <c>--effort</c> only when the preferences (or the pane's model choice) set them.</item>
/// </list>
/// The CLI has no <c>--max-turns</c>: azMUD limits a run by time (<see cref="ClaudeProcessRunner.Timeout"/>) and by the
/// number of tool calls its server answers (<see cref="AzMudMcpServer.MaxToolCalls"/>). Its <c>--json-schema</c> structured
/// output is not used: the answer is the <c>propose_settings</c> tool call, which azMUD validates and can send back with
/// errors for Claude to fix in the same run.
/// </summary>
public static class ClaudeArguments
{
    /// <summary>Claude Code's built-in tools, refused by name as well as by <c>--tools ""</c>.</summary>
    public static readonly string[] BuiltInTools =
    [
        "Bash", "BashOutput", "KillShell", "Edit", "MultiEdit", "Write", "Read", "NotebookEdit", "NotebookRead", "Glob", "Grep", "LS",
        "WebFetch", "WebSearch", "Task", "Agent", "TodoWrite", "PowerShell", "REPL", "Skill", "SlashCommand",
    ];

    /// <summary>The levels <c>--effort</c> accepts (<c>claude --help</c>: low, medium, high, xhigh, max).</summary>
    public static readonly string[] EffortLevels = ["low", "medium", "high", "xhigh", "max"];

    public static IReadOnlyList<string> Build(ClaudeInvocation invocation)
    {
        var args = new List<string>
        {
            "-p",
            "--output-format", "stream-json",
            "--verbose",
            "--mcp-config", invocation.McpConfigPath,
            "--strict-mcp-config",
            "--tools", "",
            "--allowedTools", string.Join(',', AzMudMcpServer.QualifiedToolNames),
            "--disallowedTools", string.Join(',', BuiltInTools),
            "--permission-mode", "dontAsk",
            "--permission-prompts", "none",
            "--disable-slash-commands",
            "--append-system-prompt", invocation.SystemPrompt,
        };
        if (invocation.Resume) args.AddRange(["--resume", invocation.SessionId.ToString()]);
        else args.AddRange(["--session-id", invocation.SessionId.ToString()]);
        if (invocation.Model?.Trim() is { Length: > 0 } model) args.AddRange(["--model", model]);
        if (invocation.Effort?.Trim().ToLowerInvariant() is { Length: > 0 } effort && EffortLevels.Contains(effort)) args.AddRange(["--effort", effort]);
        return args;
    }

    /// <summary>
    /// The MCP configuration: one stdio server, <c>azmud</c>, which is azMUD itself started as a relay
    /// (<c>azMUD --mcp-bridge &lt;socket&gt;</c>, <see cref="McpBridge"/>) with the connection's token in its environment.
    /// </summary>
    public static string McpConfig(string executable, IReadOnlyList<string> prefixArguments, string socketPath, string token)
    {
        var args = new JsonArray();
        foreach (var a in prefixArguments) args.Add((JsonNode?)a);
        args.Add((JsonNode?)McpBridge.Flag);
        args.Add((JsonNode?)socketPath);
        var server = new JsonObject
        {
            ["type"] = "stdio",
            ["command"] = executable,
            ["args"] = args,
            ["env"] = Environment(token),
        };
        return new JsonObject { ["mcpServers"] = new JsonObject { [AzMudMcpServer.ServerName] = server } }.ToJsonString();
    }

    private static JsonObject Environment(string token)
    {
        var env = new JsonObject { [McpBridge.TokenVariable] = token };
        if (McpBridge.DotnetRoot() is { } root) env["DOTNET_ROOT"] = root;
        return env;
    }

    /// <summary>The command line as a shell would show it (the README and the debug log).</summary>
    public static string Display(string executable, IReadOnlyList<string> args) =>
        string.Join(' ', new[] { executable }.Concat(args).Select(a => a.Length == 0 ? "\"\"" : a.Any(char.IsWhiteSpace) || a.Contains('"') ? "'" + a.Replace("'", "'\\''") + "'" : a));
}
