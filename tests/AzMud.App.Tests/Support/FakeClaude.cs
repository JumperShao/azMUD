using System.Text.Json.Nodes;
using AzMud.App.Claude;

namespace AzMud.App.Tests.Support;

/// <summary>
/// A stand-in for the Claude Code CLI: each turn runs <see cref="Turn"/>, which plays Claude by calling azMUD's MCP server
/// (<see cref="Call"/>, on a background thread as the bridge does) and reporting events. The real <c>claude</c> is never
/// run by the tests.
/// </summary>
public sealed class FakeClaudeRunner : IClaudeRunner
{
    /// <summary>The turns asked for, in order.</summary>
    public List<ClaudeRequest> Requests { get; } = [];

    /// <summary>What a turn does; by default it says "OK".</summary>
    public Func<ClaudeRequest, IProgress<ClaudeEvent>?, CancellationToken, Task<ClaudeRunResult>> Turn { get; set; } =
        (_, progress, _) =>
        {
            progress?.Report(new ClaudeEvent(ClaudeEventKind.Text, "OK"));
            return Task.FromResult(new ClaudeRunResult(true, "OK", null));
        };

    public async Task<ClaudeRunResult> RunAsync(ClaudeRequest request, IProgress<ClaudeEvent>? progress, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        progress?.Report(new ClaudeEvent(ClaudeEventKind.Started, "connected", "claude-test"));
        // Off the UI thread, as the real bridge answers.
        return await Task.Run(() => Turn(request, progress, cancellationToken), CancellationToken.None);
    }

    /// <summary>Calls a tool as Claude does (a JSON-RPC <c>tools/call</c>): the result's text and whether it is an error.</summary>
    public static (string Text, bool IsError) Call(AzMudMcpServer server, string tool, JsonObject? arguments = null)
    {
        var request = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments ?? new JsonObject() },
        };
        var response = JsonNode.Parse(server.HandleMessage(request.ToJsonString())!)!;
        var result = response["result"]!;
        return (result["content"]![0]!["text"]!.GetValue<string>(), result["isError"]!.GetValue<bool>());
    }

    /// <summary>A Claude integration that is available and runs this fake.</summary>
    public ClaudeIntegration Integration() => ClaudeIntegration.WithRunner(this);
}
