using System.Security.Cryptography;
using System.Text;

namespace AzMud.Client.Mcp;

/// <summary>What <see cref="McpSession.Process"/> did with a line.</summary>
public enum McpLineResult
{
    /// <summary>Not an MCP line: display it normally.</summary>
    Text,
    /// <summary>An out-of-band MCP message: it is not displayed.</summary>
    Consumed,
    /// <summary>A quoted text line (<c>#$"</c>): display it without the prefix.</summary>
    Quoted,
}

/// <summary>
/// A <c>dns-org-mud-moo-simpleedit-content</c> message: text the server wants edited. The edited text goes back with
/// <see cref="McpSession.SendSimpleEdit"/> (<c>dns-org-mud-moo-simpleedit-set</c>).
/// </summary>
/// <param name="Reference">The server's reference for the text (<c>#123.description</c>), sent back unchanged.</param>
/// <param name="Name">A name for the editor's title.</param>
/// <param name="Type"><c>string</c> (one line), <c>string-list</c> (lines) or <c>moo-code</c> (a MOO program's lines).</param>
/// <param name="Content">The text, lines joined with <c>\n</c>.</param>
public sealed record McpEditRequest(string Reference, string Name, string Type, string Content)
{
    /// <summary>A single-line value (<c>type: string</c>): new lines are not allowed in it.</summary>
    public bool IsSingleLine => Type.Equals("string", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The client side of MCP 2.1 (the MUD Client Protocol used by MOOs). The server starts it with
/// <c>#$#mcp version: 2.1 to: 2.1</c>; the client answers with its authentication key and negotiates the packages it
/// supports: <c>mcp-negotiate</c> and <c>dns-org-mud-moo-simpleedit</c> (the server's "edit this text" messages raise
/// <see cref="EditRequested"/>; the edited text goes back with <see cref="SendSimpleEdit"/>). Every message received is kept by name (<see cref="Data"/>, zScript's
/// <c>%mcp</c>); multi-line values (<c>key*: ""</c> with a <c>_data-tag</c>) are joined with new lines. The packages the
/// server announces with <c>mcp-negotiate-can</c> are listed under the <c>list</c> key of <c>mcp-negotiate</c>.
/// </summary>
public sealed class McpSession
{
    private readonly Dictionary<string, Dictionary<string, string>> _data = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);
    private readonly List<string> _serverPackages = new();

    private sealed record Pending(string Message, Dictionary<string, string> Values, Dictionary<string, List<string>> Lines);

    public McpSession(Action<string> send, string? authenticationKey = null)
    {
        Send = send;
        AuthenticationKey = authenticationKey ?? Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
    }

    /// <summary>The simpleedit package (version 1.0).</summary>
    public const string SimpleEditPackage = "dns-org-mud-moo-simpleedit";

    /// <summary>Raised when the server sends text to edit (<c>dns-org-mud-moo-simpleedit-content</c>).</summary>
    public event Action<McpEditRequest>? EditRequested;

    private int _tag;

    /// <summary>Sends a line (without line ending) to the server.</summary>
    public Action<string> Send { get; }

    /// <summary>The key the client sent in its <c>mcp</c> reply; server messages must carry it.</summary>
    public string AuthenticationKey { get; }

    /// <summary>True after the server's <c>mcp</c> message was answered.</summary>
    public bool IsActive { get; private set; }

    /// <summary>The last message of each name: message name → key/value pairs.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Data =>
        _data.ToDictionary(kv => kv.Key, kv => (IReadOnlyDictionary<string, string>)kv.Value, StringComparer.OrdinalIgnoreCase);

    /// <summary>Processes a line received from the server.</summary>
    public McpLineResult Process(string line)
    {
        if (line.StartsWith("#$\"", StringComparison.Ordinal)) return IsActive ? McpLineResult.Quoted : McpLineResult.Text;
        if (!line.StartsWith("#$#", StringComparison.Ordinal)) return McpLineResult.Text;
        var body = line[3..];
        if (body.StartsWith("mcp ", StringComparison.OrdinalIgnoreCase) || body.Equals("mcp", StringComparison.OrdinalIgnoreCase))
        {
            Start(ParseValues(body[3..], out _));
            return McpLineResult.Consumed;
        }
        if (!IsActive) return McpLineResult.Text;
        if (body.StartsWith("* ", StringComparison.Ordinal))
        {
            Continue(body[2..]);
            return McpLineResult.Consumed;
        }
        if (body.StartsWith(": ", StringComparison.Ordinal))
        {
            Finish(body[2..].Trim());
            return McpLineResult.Consumed;
        }
        var space = body.IndexOf(' ');
        var name = space < 0 ? body : body[..space];
        var rest = space < 0 ? "" : body[(space + 1)..].TrimStart();
        var keyEnd = rest.IndexOf(' ');
        var key = keyEnd < 0 ? rest : rest[..keyEnd];
        if (key != AuthenticationKey) return McpLineResult.Consumed; // not for us (or forged): ignored, as the spec says
        var values = ParseValues(keyEnd < 0 ? "" : rest[(keyEnd + 1)..], out var multiline);
        if (multiline.Count > 0 && values.TryGetValue("_data-tag", out var tag))
        {
            _pending[tag] = new Pending(name, values, multiline.ToDictionary(k => k, _ => new List<string>(), StringComparer.OrdinalIgnoreCase));
            return McpLineResult.Consumed;
        }
        Store(name, values);
        return McpLineResult.Consumed;
    }

    private void Start(Dictionary<string, string> values)
    {
        // Accept any server that supports 2.1 (version <= 2.1 <= to).
        if (!Version(values.GetValueOrDefault("version"), out var min) || !Version(values.GetValueOrDefault("to") ?? values.GetValueOrDefault("version"), out var max) ||
            min > 2.1 || max < 2.1)
            return;
        IsActive = true;
        _data.Clear();
        _serverPackages.Clear();
        Send($"#$#mcp authentication-key: {AuthenticationKey} version: 2.1 to: 2.1");
        Send($"#$#mcp-negotiate-can {AuthenticationKey} package: mcp-negotiate min-version: 1.0 max-version: 2.0");
        Send($"#$#mcp-negotiate-can {AuthenticationKey} package: {SimpleEditPackage} min-version: 1.0 max-version: 1.0");
        Send($"#$#mcp-negotiate-end {AuthenticationKey}");
        Store("mcp", values);
    }

    private static bool Version(string? text, out double version) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out version);

    private void Continue(string body)
    {
        var space = body.IndexOf(' ');
        if (space < 0) return;
        var tag = body[..space];
        if (!_pending.TryGetValue(tag, out var pending)) return;
        var rest = body[(space + 1)..];
        var colon = rest.IndexOf(": ", StringComparison.Ordinal);
        var key = (colon < 0 ? rest.TrimEnd(':') : rest[..colon]).Trim();
        var text = colon < 0 ? "" : rest[(colon + 2)..];
        if (pending.Lines.TryGetValue(key, out var lines)) lines.Add(text);
    }

    private void Finish(string tag)
    {
        if (!_pending.Remove(tag, out var pending)) return;
        foreach (var (key, lines) in pending.Lines) pending.Values[key] = string.Join("\n", lines);
        pending.Values.Remove("_data-tag");
        Store(pending.Message, pending.Values);
    }

    private void Store(string name, Dictionary<string, string> values)
    {
        if (name.Equals("mcp-negotiate-can", StringComparison.OrdinalIgnoreCase) && values.TryGetValue("package", out var package))
        {
            if (!_serverPackages.Contains(package, StringComparer.OrdinalIgnoreCase)) _serverPackages.Add(package);
            var negotiate = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["list"] = string.Join('|', _serverPackages) };
            _data["mcp-negotiate"] = negotiate;
        }
        _data[name] = values;
        if (name.Equals(SimpleEditPackage + "-content", StringComparison.OrdinalIgnoreCase))
            EditRequested?.Invoke(new McpEditRequest(values.GetValueOrDefault("reference") ?? "", values.GetValueOrDefault("name") ?? "",
                values.GetValueOrDefault("type") ?? "string-list", values.GetValueOrDefault("content") ?? ""));
    }

    /// <summary>
    /// Sends edited text back (<c>dns-org-mud-moo-simpleedit-set</c>): the request's reference and type, and the content
    /// as a multi-line value, one <c>#$#*</c> line per line (a <c>string</c> is sent as one line).
    /// </summary>
    public void SendSimpleEdit(McpEditRequest request, string content)
    {
        if (!IsActive) return;
        var lines = content.Replace("\r\n", "\n").Split('\n');
        if (request.IsSingleLine) lines = [string.Join(' ', lines)];
        var tag = $"{Environment.TickCount64 & 0xFFFFFF:x}{++_tag}";
        Send($"#$#{SimpleEditPackage}-set {AuthenticationKey} reference: {Quote(request.Reference)} type: {Quote(request.Type)} content*: \"\" _data-tag: {tag}");
        foreach (var line in lines) Send($"#$#* {tag} content: {line}");
        Send($"#$#: {tag}");
    }

    /// <summary>A value as MCP writes it: bare when it is a simple word, otherwise quoted with <c>\</c> escapes.</summary>
    internal static string Quote(string value)
    {
        if (value.Length > 0 && value.All(c => c > ' ' && c != '"' && c != '\\' && c != ':' && c < 127)) return value;
        return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    /// <summary>
    /// Parses <c>key: value key2: "quoted value"</c>. Keys ending with <c>*</c> are multi-line values (their names are
    /// returned in <paramref name="multiline"/>, without the star).
    /// </summary>
    internal static Dictionary<string, string> ParseValues(string text, out List<string> multiline)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        multiline = new List<string>();
        var i = 0;
        while (i < text.Length)
        {
            while (i < text.Length && text[i] == ' ') i++;
            var keyStart = i;
            while (i < text.Length && text[i] != ':' && text[i] != ' ') i++;
            if (i >= text.Length || text[i] != ':') break;
            var key = text[keyStart..i];
            i++;
            while (i < text.Length && text[i] == ' ') i++;
            string value;
            if (i < text.Length && text[i] == '"')
            {
                var sb = new StringBuilder();
                i++;
                while (i < text.Length && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < text.Length) i++;
                    sb.Append(text[i++]);
                }
                i++;
                value = sb.ToString();
            }
            else
            {
                var valueStart = i;
                while (i < text.Length && text[i] != ' ') i++;
                value = text[valueStart..i];
            }
            if (key.EndsWith('*'))
            {
                key = key[..^1];
                multiline.Add(key);
            }
            values[key] = value;
        }
        return values;
    }
}
