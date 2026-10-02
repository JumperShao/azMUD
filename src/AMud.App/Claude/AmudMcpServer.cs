using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AMud.App.ViewModels;
using AMud.Core.Model;

namespace AMud.App.Claude;

/// <summary>
/// aMUD's MCP server for one Claude run (JSON-RPC 2.0, one message per line: <c>initialize</c>, <c>tools/list</c>,
/// <c>tools/call</c>, <c>ping</c>). The permission model:
/// <list type="bullet">
/// <item>Reading tools (<c>get_*</c>, <c>list_settings</c>, <c>check_*</c>) read the <see cref="ClaudeContextSnapshot"/>
/// taken when the turn started, or run aMUD's own compilers. They change nothing.</item>
/// <item><c>simulate</c> runs settings in a throwaway sandbox session (<see cref="ClaudeSimulator"/>): free, because nothing
/// of it reaches the live session or the MUD.</item>
/// <item><c>send_to_mud</c> and <c>run_in_session</c> act on the live session: both go through
/// <see cref="ClaudeLiveSession"/>, which asks the user every time and runs nothing without Allow.</item>
/// <item><c>propose_settings</c> is the answer: aMUD checks it (<see cref="ClaudeProposals.Validate"/>), returns any errors
/// for Claude to fix, and keeps the last valid one (<see cref="Proposal"/>) for the chat pane, where the user decides
/// whether the settings become unsaved drafts in the package editor.</item>
/// </list>
/// </summary>
/// <remarks>Thread-safe: <see cref="HandleMessage"/> runs on the bridge's thread (and blocks there while the user decides
/// about a live action); the snapshot is immutable.</remarks>
public sealed class AmudMcpServer
{
    public const string ServerName = "amud";

    /// <summary>The most tool calls one run gets answered (the CLI has no <c>--max-turns</c>).</summary>
    public const int MaxToolCalls = 60;

    /// <summary>The most text <c>get_scrollback</c> returns.</summary>
    public const int MaxScrollbackChars = 60_000;

    /// <summary>The most variables <c>get_variables</c> lists, and the longest value it shows.</summary>
    public const int MaxVariables = 300;

    public const int MaxValueLength = 400;

    /// <summary>The most text <c>get_variables</c> returns.</summary>
    public const int MaxVariablesChars = 40_000;

    /// <summary>The most text any tool returns.</summary>
    public const int MaxResultChars = 80_000;

    private static readonly string[] SupportedProtocols = ["2025-06-18", "2025-03-26", "2024-11-05"];

    public static readonly string[] ToolNames =
    [
        "get_reference", "get_session_info", "get_scrollback", "get_variables", "list_settings", "get_setting", "check_script",
        "check_pattern", "simulate", "send_to_mud", "run_in_session", "propose_settings",
    ];

    /// <summary>The tools that act on the live session (each call asks the user).</summary>
    public static readonly string[] LiveToolNames = ["send_to_mud", "run_in_session"];

    /// <summary>The tools as Claude Code names them (<c>mcp__amud__get_reference</c>...), for <c>--allowedTools</c>.</summary>
    public static IEnumerable<string> QualifiedToolNames => ToolNames.Select(n => $"mcp__{ServerName}__{n}");

    private readonly ClaudeContextSnapshot _context;
    private readonly ClaudeReference _reference;
    private readonly ClaudeSimulator? _simulator;
    private readonly ClaudeLiveSession? _live;
    private readonly CancellationToken _cancellation;
    private readonly object _lock = new();
    private int _calls;

    /// <param name="simulator">The sandbox for <c>simulate</c> (null: the tool says it is not available).</param>
    /// <param name="live">The live session's gate for <c>send_to_mud</c> and <c>run_in_session</c> (null: not available).</param>
    /// <param name="cancellation">The run's: cancelling it denies a pending live action.</param>
    public AmudMcpServer(ClaudeContextSnapshot context, ClaudeReference? reference = null, ClaudeSimulator? simulator = null,
        ClaudeLiveSession? live = null, CancellationToken cancellation = default)
    {
        _context = context;
        _reference = reference ?? ClaudeReference.Default;
        _simulator = simulator;
        _live = live;
        _cancellation = cancellation;
    }

    /// <summary>The user is deciding about a live action (the run's inactivity timeout waits for them).</summary>
    public bool IsWaitingForUser => _live?.IsWaitingForUser == true;

    /// <summary>A simulation ran (the chat pane shows it). Raised on the bridge's thread.</summary>
    public event Action<SimulationResult>? SimulationRan;

    /// <summary>A valid proposal arrived. Raised on the bridge's thread.</summary>
    public event Action<ProposalResult>? Proposed;

    /// <summary>The last valid proposal (null until <c>propose_settings</c> succeeds).</summary>
    public ProposalResult? Proposal { get; private set; }

    /// <summary>The errors of the last <c>propose_settings</c> that failed (empty after one that succeeded).</summary>
    public IReadOnlyList<string> LastProposalErrors { get; private set; } = [];

    /// <summary>Tool calls answered so far.</summary>
    public int Calls => _calls;

    /// <summary>A tool was called (its name): the dialog's progress. Raised on the bridge's thread.</summary>
    public event Action<string>? ToolCalled;

    /// <summary>Answers one JSON-RPC message (a request or a batch); null for a notification (no answer).</summary>
    public string? HandleMessage(string line)
    {
        JsonNode? message;
        try
        {
            message = JsonNode.Parse(line);
        }
        catch (JsonException ex)
        {
            return Error(null, -32700, "Parse error: " + ex.Message).ToJsonString();
        }
        if (message is JsonArray batch)
        {
            var answers = new JsonArray();
            foreach (var m in batch)
                if (Handle(m) is { } answer) answers.Add((JsonNode)answer);
            return answers.Count == 0 ? null : answers.ToJsonString();
        }
        return Handle(message)?.ToJsonString();
    }

    private JsonObject? Handle(JsonNode? message)
    {
        if (message is not JsonObject request || ClaudeProposals.Text(request["method"]) is not { } method)
            return Error(null, -32600, "Invalid request");
        var id = request["id"]?.DeepClone();
        var isNotification = !request.ContainsKey("id");
        try
        {
            JsonNode? result = method switch
            {
                "initialize" => Initialize(request["params"] as JsonObject),
                "ping" => new JsonObject(),
                "tools/list" => new JsonObject { ["tools"] = ToolList() },
                "tools/call" => CallTool(request["params"] as JsonObject),
                "resources/list" => new JsonObject { ["resources"] = new JsonArray() },
                "prompts/list" => new JsonObject { ["prompts"] = new JsonArray() },
                _ when method.StartsWith("notifications/", StringComparison.Ordinal) => null,
                _ => throw new McpException(-32601, $"Method not found: {method}"),
            };
            if (isNotification || result is null) return null;
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
        }
        catch (McpException ex)
        {
            return isNotification ? null : Error(id, ex.Code, ex.Message);
        }
    }

    private static JsonObject Error(JsonNode? id, int code, string message) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };

    private sealed class McpException(int code, string message) : Exception(message)
    {
        public int Code { get; } = code;
    }

    private static JsonObject Initialize(JsonObject? parameters)
    {
        var asked = ClaudeProposals.Text(parameters?["protocolVersion"]);
        var version = asked is not null && SupportedProtocols.Contains(asked) ? asked : SupportedProtocols[0];
        return new JsonObject
        {
            ["protocolVersion"] = version,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject { ["name"] = ServerName, ["version"] = AMud.App.Services.AppInfo.Version },
            ["instructions"] = "aMUD's tools: read the user's MUD session (read-only) and propose new settings with propose_settings.",
        };
    }

    // ------------------------------------------------------------------ the tools

    private static JsonObject Schema(JsonObject properties, params string[] required)
    {
        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false };
        if (required.Length > 0) schema["required"] = new JsonArray([.. required.Select(r => (JsonNode?)r)]);
        return schema;
    }

    private static JsonObject Prop(string type, string description) => new() { ["type"] = type, ["description"] = description };

    private static JsonObject Tool(string name, string description, JsonObject schema) =>
        new() { ["name"] = name, ["description"] = description, ["inputSchema"] = schema };

    /// <summary>The tools' definitions (<c>tools/list</c>).</summary>
    public static JsonArray ToolList()
    {
        var setting = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["action"] = new JsonObject
                {
                    ["type"] = "string", ["enum"] = new JsonArray("add", "update", "delete"),
                    ["description"] = "add (default): a new setting; update: change the existing setting \"id\" (give only the fields that change); delete: remove setting \"id\"",
                },
                ["id"] = Prop("string", "for update and delete: the setting's id from list_settings or get_setting"),
                ["kind"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray([.. ClaudeProposals.Kinds.Select(k => (JsonNode?)k)]) },
                ["name"] = Prop("string", "alias name, variable/function name, macro key (F1, CTRL-A), event name, trigger ID (optional)"),
                ["pattern"] = Prop("string", "trigger pattern (zScript pattern syntax, or a regex with options.regex); alarm time (*5, +10, 10:30)"),
                ["script"] = Prop("string", "the commands (zScript unless language is lua)"),
                ["language"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("zscript", "lua") },
                ["class"] = Prop("string", "class path such as Combat/Healing: an existing class that fits, the one the user named, or a new one (created); for update, giving one moves the setting"),
                ["value"] = Prop("string", "variable value"),
                ["caption"] = Prop("string", "button caption"),
                ["parameters"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "named parameters ($target) of an alias, function or event" },
                ["options"] = new JsonObject
                {
                    ["type"] = "object",
                    ["description"] = "trigger: regex, case_sensitive, prompt, newline, repeat, stop, verbatim, input, color; alias: regex; variable: type; button: toggle, off_caption, off_script; any: enabled, priority",
                },
                ["explanation"] = Prop("string", "one or two sentences for the user: what it does and how to use it (for update and delete: what changes and why)"),
            },
            ["required"] = new JsonArray("explanation"),
        };
        return
        [
            Tool("get_reference",
                "aMUD's documentation: the zScript commands (#TRIGGER), functions (%left), language (pattern syntax, expressions), " +
                "the Lua API and the mapper. Without arguments: an overview of writing settings (read it first) and the contents. " +
                "topic: one topic by title, command or function. search: words to find topics.",
                Schema(new JsonObject { ["topic"] = Prop("string", "a title, #command or %function"), ["search"] = Prop("string", "words to search for") })),
            Tool("get_session_info",
                "The MUD session: its name, host, whether it is connected, GMCP (and the GMCP packages received, with a sample of each), " +
                "whether the mapper is open, the special characters and zMUD compatibility.",
                Schema(new JsonObject())),
            Tool("get_scrollback",
                "The recent MUD output as plain text, oldest first, newest last (password lines masked). colors=true marks runs " +
                "in a non-default colour as [red]text[/] (bold = bright). Use it to match the MUD's exact wording.",
                Schema(new JsonObject
                {
                    ["lines"] = Prop("integer", "how many of the newest lines (default 200, at most 1000)"),
                    ["colors"] = Prop("boolean", "mark the colours"),
                    ["filter"] = Prop("string", "only lines containing this text (any case)"),
                })),
            Tool("get_variables", "The session's variables and their values (long values are cut).",
                Schema(new JsonObject { ["filter"] = Prop("string", "only variables whose name contains this") })),
            Tool("list_settings",
                "The settings that exist (as edited in the package editor): id, kind, name or pattern, class. Use it to find " +
                "settings to fix (update them by id), to avoid duplicates and to follow the user's naming and class conventions.",
                Schema(new JsonObject
                {
                    ["kind"] = Prop("string", "alias, trigger, macro, variable, event, function, button, alarm, class..."),
                    ["class"] = Prop("string", "only this class path and its sub-classes"),
                })),
            Tool("get_setting", "One existing setting in full (its id, script and options), by id, or by name, pattern, key or caption.",
                Schema(new JsonObject
                {
                    ["id"] = Prop("string", "the id from list_settings"),
                    ["name"] = Prop("string", "the name"),
                    ["kind"] = Prop("string", "its kind, if several share the name"),
                })),
            Tool("check_script",
                "Checks a script with aMUD's real compiler (the zScript parser or the Lua compiler): errors, warnings and zMUD-only constructs.",
                Schema(new JsonObject
                {
                    ["script"] = Prop("string", "the script"),
                    ["language"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("zscript", "lua") },
                }, "script")),
            Tool("check_pattern",
                "Compiles a trigger pattern with aMUD's pattern compiler and shows the regular expression; with test_lines, which " +
                "lines it matches and what it captures.",
                Schema(new JsonObject
                {
                    ["pattern"] = Prop("string", "the pattern"),
                    ["regex"] = Prop("boolean", "a regular expression, not a zScript pattern"),
                    ["case_sensitive"] = Prop("boolean", "match case"),
                    ["verbatim"] = Prop("boolean", "match the text literally"),
                    ["test_lines"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "lines to try it on" },
                }, "pattern")),
            Tool("simulate",
                "Tests settings in a sandbox: a throwaway copy of the session's settings plus the ones given (or, without settings, " +
                "your last accepted proposal), with aMUD's real engines and no network. steps feed it lines from the MUD and lines " +
                "the user types, in order; the result is the virtual scrollback (after triggers: #ECHO, #SUB, gags, colours) and " +
                "every command that WOULD be sent to the MUD. Nothing reaches the live session or the MUD; the user sees the result.",
                Schema(new JsonObject
                {
                    ["settings"] = new JsonObject { ["type"] = "array", ["items"] = setting.DeepClone(), ["description"] = "settings to test (same form as propose_settings)" },
                    ["steps"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["description"] = "in order: {\"mud\": \"a line the MUD sends\"}, {\"type\": \"a command the user types\"}, {\"wait_ms\": 500}",
                        ["items"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["mud"] = Prop("string", "a line (or lines) from the MUD"),
                                ["type"] = Prop("string", "a command line the user types"),
                                ["wait_ms"] = Prop("integer", "pause (at most 5000)"),
                            },
                        },
                    },
                    ["mud_lines"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "shorthand: lines from the MUD (before typed_input)" },
                    ["typed_input"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "shorthand: commands typed (after mud_lines)" },
                    ["variables"] = new JsonObject { ["type"] = "object", ["description"] = "variables to set in the sandbox first: {\"hp\": \"50\"}" },
                    ["colors"] = Prop("boolean", "mark colours in the result as [red]text[/]"),
                })),
            Tool("send_to_mud",
                "Sends commands to the real MUD, as they are (no aliases, no #commands). The user is asked first, every time, and " +
                "sees exactly these commands and your reason; the call waits for their answer. Denied means nothing was sent. " +
                "Only when a live test is really needed: prefer simulate. Refused when not connected.",
                Schema(new JsonObject
                {
                    ["commands"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "the lines to send, in order" },
                    ["reason"] = Prop("string", "why, in a sentence, for the user"),
                    ["wait_ms"] = Prop("integer", "how long to collect the MUD's answer (default 1500, at most 5000)"),
                }, "commands", "reason")),
            Tool("run_in_session",
                "Runs something in the user's LIVE session: a command line as if typed (type input), one of their aliases, macros, " +
                "buttons, menu items, an event, a function, or a script. Scripts can send to the MUD and change variables and " +
                "settings, so the user is asked first, every time, and sees exactly what runs (with the setting's script); the " +
                "call waits for their answer. Prefer simulate. Refused when not connected.",
                Schema(new JsonObject
                {
                    ["actions"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["items"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["type"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("input", "alias", "macro", "button", "menu", "event", "function", "script") },
                                ["name"] = Prop("string", "alias name, macro key, button caption, menu caption, event or function name"),
                                ["args"] = Prop("string", "arguments (alias, event, function)"),
                                ["text"] = Prop("string", "the command line (input) or the script (script)"),
                                ["language"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("zscript", "lua") },
                            },
                            ["required"] = new JsonArray("type"),
                        },
                    },
                    ["reason"] = Prop("string", "why, in a sentence, for the user"),
                    ["wait_ms"] = Prop("integer", "how long to collect the output (default 1500, at most 5000)"),
                }, "actions", "reason")),
            Tool("propose_settings",
                "Your answer: the settings to add, change (action update, by id) or delete, each with an explanation. aMUD checks " +
                "them; errors come back for you to fix (call again with the corrected list). The user sees each change as a " +
                "before/after and decides; nothing is saved or sent to the MUD by this.",
                Schema(new JsonObject
                {
                    ["settings"] = new JsonObject { ["type"] = "array", ["items"] = setting },
                    ["summary"] = Prop("string", "a sentence for the user about the whole proposal"),
                }, "settings")),
        ];
    }

    private JsonObject CallTool(JsonObject? parameters)
    {
        var name = ClaudeProposals.Text(parameters?["name"]) ?? throw new McpException(-32602, "tools/call needs a name.");
        var args = parameters?["arguments"] as JsonObject ?? new JsonObject();
        if (!ToolNames.Contains(name)) throw new McpException(-32602, $"Unknown tool: {name}");
        int calls;
        lock (_lock) calls = ++_calls;
        ToolCalled?.Invoke(name);
        if (calls > MaxToolCalls && name != "propose_settings")
            return Result($"Tool call limit reached ({MaxToolCalls}). Call propose_settings now with what you have.", isError: true);
        try
        {
            return name switch
            {
                "get_reference" => Result(_reference.Lookup(Str(args, "topic"), Str(args, "search"))),
                "get_session_info" => Result(SessionInfo()),
                "get_scrollback" => Scrollback(args),
                "get_variables" => Result(Variables(Str(args, "filter"))),
                "list_settings" => Result(ListSettings(Str(args, "kind"), Str(args, "class"))),
                "get_setting" => GetSetting(Str(args, "id"), Str(args, "name"), Str(args, "kind")),
                "check_script" => CheckScript(Str(args, "script") ?? "", Str(args, "language")),
                "check_pattern" => CheckPattern(args),
                "simulate" => Simulate(args),
                "send_to_mud" => SendToMud(args),
                "run_in_session" => RunInSession(args),
                "propose_settings" => Propose(args),
                _ => throw new McpException(-32602, $"Unknown tool: {name}"),
            };
        }
        catch (Exception ex) when (ex is not McpException)
        {
            return Result($"aMUD could not run {name}: {ex.Message}", isError: true);
        }
    }

    private static string? Str(JsonObject args, string key) => ClaudeProposals.Text(args[key]);

    private static bool Flag(JsonObject args, string key) => args[key] is JsonValue v && (v.GetValueKind() == JsonValueKind.True ||
        v.GetValueKind() == JsonValueKind.String && v.GetValue<string>() is "true" or "1");

    private static JsonObject Result(string text, bool isError = false)
    {
        if (text.Length > MaxResultChars) text = text[..MaxResultChars] + "\n… (cut)";
        return new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
            ["isError"] = isError,
        };
    }

    private string SessionInfo()
    {
        var s = _context.Session;
        var sb = new StringBuilder();
        sb.AppendLine($"Session: {s.SessionName}");
        if (s.Host.Length > 0) sb.AppendLine($"MUD: {s.Host}:{s.Port.ToString(CultureInfo.InvariantCulture)}");
        sb.AppendLine($"Connected: {(s.Connected ? "yes" : "no")}");
        sb.AppendLine($"GMCP: {(s.GmcpActive ? "on" : "off")}");
        if (s.Gmcp.Count > 0)
        {
            sb.AppendLine("GMCP packages received (event gmcp.<package> fires on each; %gmcp(package.field) reads them):");
            foreach (var (package, value) in s.Gmcp) sb.AppendLine($"  {package}: {Cut(value, 200)}");
        }
        sb.AppendLine($"Mapper open: {(s.MapperOpen ? "yes" : "no")}");
        sb.AppendLine($"Special characters: command {s.CommandChar}, separator {s.SeparatorChar}, variable {s.VariableChar}");
        sb.AppendLine($"zMUD compatibility: {(s.ZMudCompatible ? "on (zMUD's operators)" : "off (cMUD syntax)")}");
        sb.AppendLine($"Scrollback visible to you: {(_context.Scrollback is null ? "no (the user turned it off)" : "yes")}");
        sb.AppendLine($"New settings go in: {(_context.TargetClass.Length > 0 ? _context.TargetClass : "(top level)")}");
        sb.AppendLine($"Classes: {(_context.Classes.Count == 0 ? "(none)" : string.Join(", ", _context.Classes.Take(200)))}");
        return sb.ToString();
    }

    private JsonObject Scrollback(JsonObject args)
    {
        if (_context.Scrollback is not { } lines)
            return Result("The user does not let Claude see the scrollback (their session's preference). Ask them for the exact text in your explanation if it matters.");
        var count = int.TryParse(Str(args, "lines"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? Math.Clamp(n, 1, ScrollbackMasker.MaxLines) : 200;
        var colors = Flag(args, "colors");
        var filter = Str(args, "filter");
        var selected = lines.Select(l => colors ? l.Colored : l.Text);
        if (!string.IsNullOrEmpty(filter)) selected = selected.Where(l => l.Contains(filter, StringComparison.OrdinalIgnoreCase));
        var list = selected.ToList();
        var taken = list.Skip(Math.Max(0, list.Count - count)).ToList();
        // Newest kept when the text is too long: drop the oldest.
        var total = 0;
        var start = taken.Count;
        while (start > 0 && total + taken[start - 1].Length + 1 <= MaxScrollbackChars)
        {
            total += taken[start - 1].Length + 1;
            start--;
        }
        var text = string.Join('\n', taken.Skip(start));
        var header = taken.Count == 0 ? "(no lines)" : $"{taken.Count - start} line{(taken.Count - start == 1 ? "" : "s")}, oldest first:";
        return Result(header + "\n" + text);
    }

    private string Variables(string? filter)
    {
        var vars = _context.Variables.Where(v => string.IsNullOrEmpty(filter) || v.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        if (vars.Count == 0) return string.IsNullOrEmpty(filter) ? "No variables." : $"No variable names contain \"{filter}\".";
        var sb = new StringBuilder();
        var shown = 0;
        foreach (var v in vars)
        {
            if (shown >= MaxVariables || sb.Length >= MaxVariablesChars) break;
            sb.Append('@').Append(v.Name);
            if (v.Type != "Auto") sb.Append(" (").Append(v.Type).Append(')');
            if (v.ClassPath.Length > 0) sb.Append(" [").Append(v.ClassPath).Append(']');
            sb.Append(" = ").AppendLine(Cut(v.Value, MaxValueLength));
            shown++;
        }
        if (vars.Count > shown) sb.AppendLine($"… and {vars.Count - shown} more (use filter).");
        return sb.ToString();
    }

    private static string Cut(string value, int max)
    {
        value = value.ReplaceLineEndings("\\n");
        return value.Length > max ? value[..max] + $"… ({value.Length} characters)" : value;
    }

    private string ListSettings(string? kind, string? classPath)
    {
        var kindFilter = kind is { Length: > 0 } ? kind.Trim().TrimEnd('s').ToLowerInvariant() : null;
        var sb = new StringBuilder();
        var count = 0;
        if (kindFilter is null or "class")
            foreach (var c in _context.Classes.Where(c => classPath is null || c.StartsWith(classPath.Trim('/'), StringComparison.OrdinalIgnoreCase)))
            {
                sb.Append("class ").AppendLine(c);
                count++;
            }
        foreach (var s in _context.SettingsOf(kindFilter is "class" ? "-" : kindFilter, classPath))
        {
            if (count >= 1000)
            {
                sb.AppendLine("… (more: narrow it with kind or class)");
                break;
            }
            if (s.Id.Length > 0) sb.Append(_context.ShortId(s)).Append("  ");
            sb.Append(s.Kind).Append(' ').Append(Cut(s.Name, 120));
            if (s.Kind == "trigger" && s.Fields.FirstOrDefault(f => f.Key == "pattern").Value is { } pattern && pattern != s.Name) sb.Append("  pattern=").Append(Cut(pattern, 120));
            if (s.ClassPath.Length > 0) sb.Append("  [").Append(s.ClassPath).Append(']');
            if (!s.Enabled) sb.Append("  (disabled)");
            if (s.Language == "lua") sb.Append("  (Lua)");
            sb.AppendLine();
            count++;
        }
        return count == 0 ? "No settings match." : sb.ToString();
    }

    private JsonObject GetSetting(string? id, string? name, string? kind)
    {
        List<ClaudeSettingInfo> matches;
        if (id is { Length: > 0 }) matches = _context.FindById(id) is { } found ? [found] : [];
        else if (name is { Length: > 0 })
            matches = _context.Settings.Where(s => string.Equals(s.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)
                                                   && (kind is null || string.Equals(s.Kind, kind, StringComparison.OrdinalIgnoreCase))).ToList();
        else return Result("Give the setting's id or name.", isError: true);
        if (matches.Count == 0) return Result($"No setting \"{id ?? name}\". list_settings shows what there is.", isError: true);
        var sb = new StringBuilder();
        foreach (var s in matches.Take(5))
        {
            sb.AppendLine($"{s.Kind} \"{s.Name}\"" + (s.Id.Length > 0 ? $" (id {_context.ShortId(s)})" : "") + (s.ClassPath.Length > 0 ? $" in {s.ClassPath}" : "") + (s.Enabled ? "" : " (disabled)"));
            foreach (var (key, value) in s.Fields) sb.AppendLine($"  {key}: {Cut(value, 2000)}");
            if (s.Script is { } script)
            {
                sb.AppendLine($"  language: {s.Language}");
                sb.AppendLine("  script:");
                sb.AppendLine(script.Length > 8000 ? script[..8000] + "\n… (cut)" : script);
            }
            sb.AppendLine();
        }
        return Result(sb.ToString());
    }

    private JsonObject CheckScript(string script, string? language)
    {
        var lua = string.Equals(language, "lua", StringComparison.OrdinalIgnoreCase);
        var problems = ScriptCheck.CheckScript(script, lua ? ScriptLanguage.Lua : ScriptLanguage.ZScript, zmudOperators: _context.ZMudCompatible);
        if (problems.Count == 0) return Result("No problems.");
        var sb = new StringBuilder();
        foreach (var p in problems) sb.AppendLine($"{p.KindText}: line {p.Line} col {p.Column}: {p.Message}");
        return Result(sb.ToString(), isError: problems.Any(p => p.Kind == ScriptProblemKind.Error));
    }

    private static JsonObject CheckPattern(JsonObject args)
    {
        var pattern = Str(args, "pattern") ?? "";
        var regex = Flag(args, "regex");
        var (compiled, error) = ScriptAnalysis.CompilePattern(pattern, regex, Flag(args, "verbatim"));
        if (error is not null || compiled is null) return Result("The pattern does not compile: " + (error ?? "unknown error"), isError: true);
        var sb = new StringBuilder();
        sb.AppendLine("Compiles. Regular expression: " + compiled);
        if (args["test_lines"] is JsonArray tests && tests.Count > 0)
        {
            Regex re;
            try
            {
                var options = RegexOptions.CultureInvariant | (Flag(args, "case_sensitive") ? RegexOptions.None : RegexOptions.IgnoreCase);
                re = new Regex(compiled, options, TimeSpan.FromSeconds(1));
            }
            catch (ArgumentException ex)
            {
                return Result(sb + "It cannot be tried on the lines here: " + ex.Message);
            }
            foreach (var line in tests.Select(ClaudeProposals.Text).OfType<string>().Take(50))
            {
                try
                {
                    var m = re.Match(line);
                    if (!m.Success)
                    {
                        sb.AppendLine($"no match:  {line}");
                        continue;
                    }
                    var groups = Enumerable.Range(1, m.Groups.Count - 1).Where(i => m.Groups[i].Success)
                        .Select(i => $"%{i}=\"{m.Groups[i].Value}\"");
                    var named = m.Groups.Keys.Where(k => !int.TryParse(k, out _) && m.Groups[k].Success).Select(k => $"{k}=\"{m.Groups[k].Value}\"");
                    sb.AppendLine($"MATCH:     {line}" + (m.Groups.Count > 1 ? "  → " + string.Join(", ", groups.Concat(named).Distinct()) : ""));
                }
                catch (RegexMatchTimeoutException)
                {
                    sb.AppendLine($"too slow:  {line}");
                }
            }
        }
        return Result(sb.ToString());
    }

    private JsonObject Simulate(JsonObject args)
    {
        if (_simulator is null) return Result("Simulation is not available here.", isError: true);
        IReadOnlyList<ProposedSetting> proposed;
        if (args["settings"] is JsonArray { Count: > 0 })
        {
            var result = ClaudeProposals.Validate(new JsonObject { ["settings"] = args["settings"]!.DeepClone() }, _context);
            if (!result.IsValid)
                return Result("The settings to simulate are not valid:\n- " + string.Join("\n- ", result.Errors), isError: true);
            proposed = result.Settings;
        }
        else proposed = Proposal?.Settings ?? [];
        // Changed and deleted settings leave the sandbox's copy first; added and changed ones go in.
        var settings = proposed.Where(p => p.Action != ProposalAction.Delete).Select(p => (p.Item, p.ClassPath)).ToList();
        var removed = proposed.Select(p => p.TargetId).OfType<string>().ToList();

        var steps = new List<SimulationStep>();
        if (args["mud_lines"] is JsonArray mud)
            steps.AddRange(mud.Select(ClaudeProposals.Text).OfType<string>().Select(l => new SimulationStep(FromMud: l)));
        if (args["typed_input"] is JsonArray typed)
            steps.AddRange(typed.Select(ClaudeProposals.Text).OfType<string>().Select(l => new SimulationStep(Typed: l)));
        if (args["steps"] is JsonArray list)
            foreach (var step in list.OfType<JsonObject>())
            {
                var wait = int.TryParse(Str(step, "wait_ms"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms) ? ms : 0;
                if (Str(step, "mud") is { } line) steps.Add(new SimulationStep(FromMud: line, WaitMs: wait));
                else if ((Str(step, "type") ?? Str(step, "input")) is { } input) steps.Add(new SimulationStep(Typed: input, WaitMs: wait));
                else if (wait > 0) steps.Add(new SimulationStep(WaitMs: wait));
            }
        if (steps.Count == 0) return Result("Give steps (or mud_lines / typed_input): there is nothing to simulate.", isError: true);
        Dictionary<string, string>? variables = null;
        if (args["variables"] is JsonObject vars)
        {
            variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, value) in vars)
                if (ClaudeProposals.Text(value) is { } text) variables[name] = text;
        }
        var title = proposed.Count == 0 ? "Simulation (the session's settings)" : $"Simulation ({proposed.Count} change{(proposed.Count == 1 ? "" : "s")})";
        var simulation = _simulator.Run(settings, steps, variables, title, removed);
        SimulationRan?.Invoke(simulation);
        return Result(simulation.ToText(Flag(args, "colors")));
    }

    private static TimeSpan Wait(JsonObject args) =>
        int.TryParse(Str(args, "wait_ms"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms) ? TimeSpan.FromMilliseconds(ms) : TimeSpan.Zero;

    private JsonObject SendToMud(JsonObject args)
    {
        if (_live is null) return Result("Live actions are not available here: use simulate.", isError: true);
        List<string> commands = args["commands"] switch
        {
            JsonArray a => a.Select(ClaudeProposals.Text).OfType<string>().ToList(),
            JsonValue v when ClaudeProposals.Text(v) is { } one => [one],
            _ => [],
        };
        var requests = commands.SelectMany(c => c.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
            .Select(c => new LiveActionRequest(LiveActionKind.Send, c)).ToList();
        return Live(requests, Str(args, "reason"), Wait(args));
    }

    private JsonObject RunInSession(JsonObject args)
    {
        if (_live is null) return Result("Live actions are not available here: use simulate.", isError: true);
        var requests = new List<LiveActionRequest>();
        var errors = new List<string>();
        if (args["actions"] is JsonArray actions)
            for (var i = 0; i < actions.Count; i++)
            {
                if (actions[i] is not JsonObject a)
                {
                    errors.Add($"actions[{i}] must be an object.");
                    continue;
                }
                var name = Str(a, "name") ?? "";
                var text = Str(a, "text") ?? "";
                var lua = string.Equals(Str(a, "language"), "lua", StringComparison.OrdinalIgnoreCase);
                LiveActionKind? kind = Str(a, "type")?.Trim().ToLowerInvariant() switch
                {
                    "input" or "command" => LiveActionKind.Input,
                    "alias" => LiveActionKind.Alias,
                    "macro" or "key" => LiveActionKind.Macro,
                    "button" => LiveActionKind.Button,
                    "menu" => LiveActionKind.Menu,
                    "event" => LiveActionKind.Event,
                    "function" => LiveActionKind.Function,
                    "script" => LiveActionKind.Script,
                    _ => null,
                };
                if (kind is not { } k)
                {
                    errors.Add($"actions[{i}]: type must be input, alias, macro, button, menu, event, function or script.");
                    continue;
                }
                var textual = k is LiveActionKind.Input or LiveActionKind.Script;
                var subject = textual ? text : name;
                if (subject.Trim().Length == 0)
                {
                    errors.Add($"actions[{i}]: {(textual ? "text" : "name")} is required.");
                    continue;
                }
                requests.Add(new LiveActionRequest(k, subject, Str(a, "args"), lua));
            }
        if (errors.Count > 0) return Result("Nothing was asked or run:\n- " + string.Join("\n- ", errors), isError: true);
        return Live(requests, Str(args, "reason"), Wait(args));
    }

    /// <summary>The live tools' one way to the session: <see cref="ClaudeLiveSession"/> asks the user and waits (this thread blocks).</summary>
    private JsonObject Live(IReadOnlyList<LiveActionRequest> requests, string? reason, TimeSpan wait)
    {
        var (done, message) = _live!.RunAsync(requests, reason, wait, _cancellation).GetAwaiter().GetResult();
        return Result(message, isError: !done);
    }

    private JsonObject Propose(JsonObject args)
    {
        var result = ClaudeProposals.Validate(args, _context);
        if (!result.IsValid)
        {
            LastProposalErrors = result.Errors;
            return Result("The proposal was not accepted. Fix these and call propose_settings again with the whole list:\n- " +
                          string.Join("\n- ", result.Errors), isError: true);
        }
        Proposal = result;
        LastProposalErrors = [];
        Proposed?.Invoke(result);
        var warnings = result.Settings.SelectMany(s => s.Warnings.Select(w => $"{ScriptCheck.Describe(s.Item)}: {w}")).ToList();
        var counts = string.Join(", ", result.Settings.GroupBy(s => s.Action).Select(g => $"{g.Count()} to {g.Key.ToString().ToLowerInvariant()}"));
        return Result($"Accepted ({counts}); the user will review each one." +
                      (warnings.Count > 0 ? "\nWarnings (shown to the user; fix them with another propose_settings if you can):\n- " + string.Join("\n- ", warnings) : "") +
                      "\nNow end with a one-line summary.");
    }
}
