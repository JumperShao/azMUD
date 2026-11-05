using System.Text.Json.Nodes;
using AzMud.App.Claude;
using AzMud.App.Tests.Support;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// Finding the Claude Code CLI (<see cref="ClaudeLocator"/>: the PATH, the login shell, the install folders; cached and
/// re-checked by <see cref="ClaudeIntegration"/>) and the command line azMUD runs it with (<see cref="ClaudeArguments"/>):
/// only flags <c>claude --help</c> lists, azMUD's tools allowed and nothing else.
/// </summary>
public class ClaudeDetectionTests
{
    /// <summary>A file system and shell for the locator: the executables that exist, and what each shell command prints.</summary>
    private sealed class FakeEnvironment : IClaudeEnvironment
    {
        public bool IsWindows { get; init; }
        public Dictionary<string, string> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Executables { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string?> ShellOutput { get; } = new();
        public List<string> Runs { get; } = [];
        public string HomeDirectory { get; init; } = "/Users/me";

        public string? GetVariable(string name) => Variables.GetValueOrDefault(name);

        public bool IsExecutable(string path) => Executables.Contains(path);

        public string? Run(string file, IReadOnlyList<string> arguments, TimeSpan timeout)
        {
            var key = file + " " + string.Join(' ', arguments);
            Runs.Add(key);
            return ShellOutput.GetValueOrDefault(key);
        }
    }

    [Fact]
    public void Found_on_the_PATH_first_without_running_a_shell()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix PATH and install folders; Windows_uses_PATHEXT_then_where covers Windows");
        var env = new FakeEnvironment { Variables = { ["PATH"] = "/usr/bin:/opt/tools/bin", ["SHELL"] = "/bin/zsh" }, Executables = { "/opt/tools/bin/claude" } };
        Assert.Equal("/opt/tools/bin/claude", ClaudeLocator.Locate(env));
        Assert.Empty(env.Runs);
    }

    [Fact]
    public void A_GUI_app_without_the_shell_PATH_asks_the_login_shell_then_the_interactive_one()
    {
        // The Dock's PATH has no claude; .zprofile does not add it, .zshrc does (an interactive shell prints a banner first).
        var env = new FakeEnvironment
        {
            Variables = { ["PATH"] = "/usr/bin:/bin", ["SHELL"] = "/bin/zsh" },
            Executables = { "/Users/me/.npm/bin/claude" },
            ShellOutput = { ["/bin/zsh -lc command -v claude"] = "", ["/bin/zsh -ilc command -v claude"] = "Welcome back!\n/Users/me/.npm/bin/claude\n" },
        };
        Assert.Equal("/Users/me/.npm/bin/claude", ClaudeLocator.Locate(env));
        Assert.Equal(["/bin/zsh -lc command -v claude", "/bin/zsh -ilc command -v claude"], env.Runs);
    }

    [Fact]
    public void An_alias_or_a_failed_shell_falls_back_to_the_install_folders()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix PATH and install folders; Windows_uses_PATHEXT_then_where covers Windows");
        var env = new FakeEnvironment
        {
            Variables = { ["PATH"] = "/usr/bin", ["SHELL"] = "/bin/bash" },
            Executables = { "/opt/homebrew/bin/claude", "/Users/me/.local/bin/claude" },
            // An alias is not a file azMUD can run; the interactive shell timed out (null).
            ShellOutput = { ["/bin/bash -lc command -v claude"] = "alias claude='npx claude'\n", ["/bin/bash -ilc command -v claude"] = null },
        };
        // ~/.local/bin (the native installer's) before Homebrew.
        Assert.Equal("/Users/me/.local/bin/claude", ClaudeLocator.Locate(env));
        Assert.Equal(["/Users/me/.local/bin/claude", "/Users/me/.claude/local/claude", "/opt/homebrew/bin/claude", "/usr/local/bin/claude"],
            ClaudeLocator.KnownLocations(env).Take(4));
    }

    [Fact]
    public void Not_installed_is_null()
    {
        var env = new FakeEnvironment { Variables = { ["PATH"] = "/usr/bin", ["SHELL"] = "/bin/zsh" } };
        Assert.Null(ClaudeLocator.Locate(env));
        Assert.Equal(2, env.Runs.Count);
    }

    [Fact]
    public void Windows_uses_PATHEXT_then_where()
    {
        var env = new FakeEnvironment
        {
            IsWindows = true,
            HomeDirectory = @"C:\Users\me",
            Variables = { ["PATH"] = @"C:\Windows;C:\Tools", ["PATHEXT"] = ".COM;.EXE;.CMD" },
            Executables = { Path.Combine(@"C:\Tools", "claude.cmd") },
        };
        Assert.Equal(Path.Combine(@"C:\Tools", "claude.cmd"), ClaudeLocator.Locate(env));

        var viaWhere = new FakeEnvironment
        {
            IsWindows = true,
            Variables = { ["PATH"] = @"C:\Windows" },
            Executables = { "/where/found/claude.exe" },
            ShellOutput = { ["where claude"] = "/where/found/claude.exe\r\n" },
        };
        Assert.Equal("/where/found/claude.exe", ClaudeLocator.Locate(viaWhere));
        Assert.DoesNotContain(viaWhere.Runs, r => r.Contains("-lc", StringComparison.Ordinal)); // no login shell on Windows
    }

    [AvaloniaFact]
    public async Task The_integration_caches_the_path_and_searches_again_only_after_a_while()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix PATH and install folders; Windows_uses_PATHEXT_then_where covers Windows");
        var env = new FakeEnvironment { Variables = { ["PATH"] = "/usr/bin", ["SHELL"] = "/bin/zsh" } };
        var time = new ManualTimeProvider(DateTimeOffset.Parse("2026-10-03T12:00:00Z"));
        var claude = new ClaudeIntegration(env, _ => new FakeClaudeRunner(), time);
        await claude.Refresh();
        Ui.Drain();
        Assert.False(claude.IsAvailable);
        Assert.Null(claude.Runner);
        var searches = env.Runs.Count;

        // Installed meanwhile: not looked for again at once (the package editor opening twice must stay cheap)...
        env.Executables.Add("/Users/me/.local/bin/claude");
        await claude.Refresh();
        Assert.Equal(searches, env.Runs.Count);
        Assert.False(claude.IsAvailable);
        // ...but after the interval.
        time.Advance(ClaudeIntegration.RecheckInterval + TimeSpan.FromSeconds(1));
        await claude.Refresh();
        Ui.Drain();
        Assert.True(claude.IsAvailable);
        Assert.Equal("/Users/me/.local/bin/claude", claude.ExecutablePath);
        Assert.NotNull(claude.Runner);

        // Found: a re-check only looks at the file (no shell); removed, it is gone.
        searches = env.Runs.Count;
        await claude.Refresh();
        Assert.Equal(searches, env.Runs.Count);
        env.Executables.Clear();
        await claude.Refresh();
        Ui.Drain();
        Assert.False(claude.IsAvailable);
    }

    // ------------------------------------------------------------------ the command line

    private static List<string> Args(ClaudeInvocation invocation) => ClaudeArguments.Build(invocation).ToList();

    private static string ValueOf(List<string> args, string flag) => args[args.IndexOf(flag) + 1];

    [Fact]
    public void The_first_turn_runs_headless_with_stream_json_and_only_azMUDs_tools()
    {
        var id = Guid.NewGuid();
        var args = Args(new ClaudeInvocation("/tmp/x/mcp.json", "SYSTEM", id));
        Assert.Equal("-p", args[0]);
        Assert.Equal("stream-json", ValueOf(args, "--output-format"));
        Assert.Contains("--verbose", args);
        Assert.Equal("/tmp/x/mcp.json", ValueOf(args, "--mcp-config"));
        Assert.Contains("--strict-mcp-config", args); // the user's own MCP servers are not loaded
        Assert.Equal("", ValueOf(args, "--tools")); // no built-in tools at all
        Assert.Equal(AzMudMcpServer.ToolNames.Select(t => "mcp__azmud__" + t), ValueOf(args, "--allowedTools").Split(','));
        foreach (var tool in new[] { "Bash", "Edit", "Write", "Read", "WebFetch", "WebSearch", "Glob", "Grep" })
            Assert.Contains(tool, ValueOf(args, "--disallowedTools").Split(','));
        Assert.Equal("dontAsk", ValueOf(args, "--permission-mode"));
        Assert.Equal("none", ValueOf(args, "--permission-prompts"));
        Assert.Contains("--disable-slash-commands", args);
        Assert.Equal("SYSTEM", ValueOf(args, "--append-system-prompt"));
        Assert.Equal(id.ToString(), ValueOf(args, "--session-id"));
        Assert.DoesNotContain("--resume", args);
        Assert.DoesNotContain("--model", args);
        Assert.DoesNotContain("--effort", args);
        // Flags the CLI does not have are never passed (there is no --max-turns in claude --help).
        Assert.DoesNotContain("--max-turns", args);
    }

    [Fact]
    public void Later_turns_resume_and_the_model_and_effort_follow_the_preferences()
    {
        var id = Guid.NewGuid();
        var args = Args(new ClaudeInvocation("c.json", "S", id, Resume: true, Model: "sonnet", Effort: "High"));
        Assert.Equal(id.ToString(), ValueOf(args, "--resume"));
        Assert.DoesNotContain("--session-id", args);
        Assert.Equal("sonnet", ValueOf(args, "--model"));
        Assert.Equal("high", ValueOf(args, "--effort"));
        // A model id typed in "Other model" is passed as it is; an effort the CLI does not list is left out.
        args = Args(new ClaudeInvocation("c.json", "S", id, Model: " claude-sonnet-4-5 ", Effort: "turbo"));
        Assert.Equal("claude-sonnet-4-5", ValueOf(args, "--model"));
        Assert.DoesNotContain("--effort", args);
        foreach (var level in ClaudeArguments.EffortLevels)
            Assert.Equal(level, ValueOf(Args(new ClaudeInvocation("c.json", "S", id, Effort: level)), "--effort"));
    }

    [Fact]
    public void The_MCP_configuration_starts_azMUD_as_the_relay_with_the_token_in_its_environment()
    {
        var json = JsonNode.Parse(ClaudeArguments.McpConfig("/Applications/azMUD.app/Contents/MacOS/azMUD", [], "/tmp/azmud-1/s", "SECRET"))!;
        var server = json["mcpServers"]!["azmud"]!;
        Assert.Equal("stdio", server["type"]!.GetValue<string>());
        Assert.Equal("/Applications/azMUD.app/Contents/MacOS/azMUD", server["command"]!.GetValue<string>());
        Assert.Equal(["--mcp-bridge", "/tmp/azmud-1/s"], server["args"]!.AsArray().Select(a => a!.GetValue<string>()));
        Assert.Equal("SECRET", server["env"]![McpBridge.TokenVariable]!.GetValue<string>());
        // Under dotnet: the assembly first.
        var dotnet = JsonNode.Parse(ClaudeArguments.McpConfig("/usr/bin/dotnet", ["/app/AzMud.App.dll"], "/s", "t"))!;
        Assert.Equal(["/app/AzMud.App.dll", "--mcp-bridge", "/s"], dotnet["mcpServers"]!["azmud"]!["args"]!.AsArray().Select(a => a!.GetValue<string>()));
    }

    [Fact]
    public void Stream_json_events_become_progress_and_the_result()
    {
        var events = new List<ClaudeEvent>();
        var progress = new SyncProgress(events);
        Assert.Null(ClaudeProcessRunner.Parse("""{"type":"system","subtype":"init","model":"claude-x","mcp_servers":[{"name":"azmud","status":"connected"}]}""", progress));
        Assert.Null(ClaudeProcessRunner.Parse("""{"type":"assistant","message":{"content":[{"type":"text","text":"Looking."},{"type":"tool_use","name":"mcp__azmud__get_scrollback","input":{}}]}}""", progress));
        Assert.Null(ClaudeProcessRunner.Parse("not json", progress));
        var result = ClaudeProcessRunner.Parse("""{"type":"result","subtype":"success","is_error":false,"result":"Done.","total_cost_usd":0.01}""", progress);
        Assert.Equal([new ClaudeEvent(ClaudeEventKind.Started, "connected", "claude-x"), new ClaudeEvent(ClaudeEventKind.Text, "Looking."),
            new ClaudeEvent(ClaudeEventKind.ToolUse, "get_scrollback")], events);
        Assert.True(result!.Success);
        Assert.Equal("Done.", result.ResultText);

        var failed = ClaudeProcessRunner.Parse("""{"type":"result","subtype":"success","is_error":true,"result":"Invalid API key · Please run /login"}""", null);
        Assert.False(failed!.Success);
        Assert.Contains("not logged in", ClaudeProcessRunner.Friendly(failed.Error!));
    }

    private sealed class SyncProgress(List<ClaudeEvent> events) : IProgress<ClaudeEvent>
    {
        public void Report(ClaudeEvent value) => events.Add(value);
    }
}
