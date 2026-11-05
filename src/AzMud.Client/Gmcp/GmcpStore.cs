using System.Text.Json;
using System.Text.Json.Nodes;

namespace AzMud.Client.Gmcp;

/// <summary>What one received GMCP message did to the <see cref="GmcpStore"/>.</summary>
/// <param name="Package">The package name as the server sent it (<c>char.vitals</c>, <c>Char.Vitals</c>).</param>
/// <param name="Json">The payload as received (null when the message had none).</param>
/// <param name="OldJson">The stored value before this message (null when the package was new).</param>
/// <param name="MergedJson">The stored value after this message: the payload merged into the old value.</param>
/// <param name="IsValidJson">False when the payload is not valid JSON; it is then kept in <see cref="GmcpStore.Errors"/>.</param>
public readonly record struct GmcpUpdate(string Package, string? Json, string? OldJson, string MergedJson, bool IsValidJson)
{
    /// <summary>The first segment of the package name (cMUD's <c>%gmcp.module</c>): <c>Char</c> for <c>Char.Items.List</c>.</summary>
    public string Module => GmcpNames.Module(Package);

    /// <summary>The segments between the module and the message (cMUD's <c>%gmcp.package</c>): <c>Items</c> for <c>Char.Items.List</c>.</summary>
    public string SubPackage => GmcpNames.SubPackage(Package);

    /// <summary>The last segment (cMUD's <c>%gmcp.message</c>): <c>List</c> for <c>Char.Items.List</c>.</summary>
    public string Message => GmcpNames.Message(Package);
}

/// <summary>One package in the <see cref="GmcpStore"/>, for inspectors.</summary>
/// <param name="Package">The name as first received (its casing is kept).</param>
/// <param name="Json">The stored (merged) value, or the raw text when the last message was not valid JSON.</param>
/// <param name="LastRaw">The last payload as received.</param>
/// <param name="Count">Messages received for this package on this connection.</param>
/// <param name="LastReceived">When the last one arrived.</param>
/// <param name="IsError">The last message was not valid JSON.</param>
public sealed record GmcpPackageInfo(string Package, string Json, string? LastRaw, int Count, DateTimeOffset LastReceived, bool IsError);

/// <summary>Package-name helpers. GMCP names are case-insensitive: Aardwolf sends <c>char.vitals</c>, IRE <c>Char.Vitals</c>.</summary>
public static class GmcpNames
{
    /// <summary>Compares package names (case-insensitive).</summary>
    public static StringComparer Comparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>True when the names are the same package (case-insensitive).</summary>
    public static bool Equal(string? a, string? b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>The dot-separated segments of a package name.</summary>
    public static string[] Split(string package) =>
        package.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>First segment (<c>Char</c> in <c>Char.Items.List</c>).</summary>
    public static string Module(string package) => Split(package) is { Length: > 0 } s ? s[0] : "";

    /// <summary>Middle segments (<c>Items</c> in <c>Char.Items.List</c>; empty for <c>Char.Vitals</c>).</summary>
    public static string SubPackage(string package) =>
        Split(package) is { Length: > 2 } s ? string.Join('.', s[1..^1]) : "";

    /// <summary>Last segment (<c>List</c> in <c>Char.Items.List</c>; empty for a one-segment name).</summary>
    public static string Message(string package) => Split(package) is { Length: > 1 } s ? s[^1] : "";

    /// <summary>
    /// True when <paramref name="package"/> is <paramref name="prefix"/> or inside it: <c>Char</c> covers
    /// <c>Char.Vitals</c> and <c>Char.Items.List</c>, but not <c>Charm</c>.
    /// </summary>
    public static bool IsWithin(string package, string prefix)
    {
        package = package.Trim();
        prefix = prefix.Trim().TrimEnd('.');
        if (prefix.Length == 0) return true;
        return package.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
               package.Length > prefix.Length && package[prefix.Length] == '.' &&
               package.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// The merged GMCP data of a connection, as cMUD keeps it: one tree in which <c>Char.Vitals {"hp":90}</c> is
/// <c>Char → Vitals → hp</c>. Package names and keys are matched case-insensitively and keep the casing first received.
/// </summary>
/// <remarks>
/// cMUD 3.x merges each message into the previous data of that package ("the server only needs to send data that
/// changes"): the keys of a JSON object replace the same keys of the stored object and other keys are kept. A payload
/// that is not an object (array, string, number), or an object replacing a non-object, replaces the stored value.
/// Payloads that are not valid JSON leave the tree alone and are kept as text in <see cref="Errors"/> (cMUD's
/// <c>%gmcp_errors</c>). Not thread-safe: the session uses it on its script thread.
/// </remarks>
public sealed class GmcpStore
{
    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 256,
    };

    private readonly Dictionary<string, string> _data = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _errors = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GmcpPackageInfo> _info = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The whole tree. Callers must not modify it.</summary>
    public JsonObject Root { get; private set; } = new(NodeOptions);

    /// <summary>When true (the default, as in cMUD), object payloads are merged into the stored object.</summary>
    public bool Merge { get; set; } = true;

    /// <summary>
    /// The stored value of every package received, as JSON, by package name (case-insensitive; the key keeps the
    /// casing first received). For a package whose last message was not valid JSON, the raw text.
    /// </summary>
    public IReadOnlyDictionary<string, string> Data => _data;

    /// <summary>The raw text of the packages whose last message was not valid JSON (cMUD's <c>%gmcp_errors</c>).</summary>
    public IReadOnlyDictionary<string, string> Errors => _errors;

    /// <summary>Every package received on this connection, in arrival order of their first message.</summary>
    public IReadOnlyCollection<GmcpPackageInfo> Packages => _info.Values;

    /// <summary>Raised after every message is stored.</summary>
    public event Action<GmcpUpdate>? Updated;

    /// <summary>Forgets everything (a new connection).</summary>
    public void Clear()
    {
        Root = new JsonObject(NodeOptions);
        _data.Clear();
        _errors.Clear();
        _info.Clear();
    }

    /// <summary>Stores one received message and returns what changed.</summary>
    public GmcpUpdate Apply(string package, string? json, DateTimeOffset? time = null)
    {
        package = package.Trim();
        var segments = GmcpNames.Split(package);
        var key = _info.TryGetValue(package, out var known) ? known.Package : package; // keep the first casing
        _data.TryGetValue(package, out var old);
        var payload = json?.Trim();
        GmcpUpdate update;
        if (segments.Length == 0) return new GmcpUpdate(package, json, null, "", IsValidJson: false); // no name: not stored
        if (payload is null or { Length: 0 })
        {
            // No data (Core.Goodbye, a bare request echoed back): the package exists, its value is kept.
            var (parent, last) = Walk(segments, create: true)!.Value;
            if (!parent.ContainsKey(last)) parent[last] = JsonValue.Create("");
            var node = parent[last];
            var merged = node is JsonValue v && v.GetValueKind() == JsonValueKind.String && v.GetValue<string>().Length == 0
                ? "" // a message that never had data
                : node?.ToJsonString() ?? "null";
            _data[key] = merged;
            _errors.Remove(key);
            update = new GmcpUpdate(package, json, old, merged, IsValidJson: true);
        }
        else if (TryParse(payload, out var node))
        {
            var (parent, last) = Walk(segments, create: true)!.Value;
            if (Merge && node is JsonObject incoming && parent[last] is JsonObject existing)
            {
                // The values leave the parsed object (a node has one parent) all at once, then join the stored one.
                var properties = incoming.ToArray();
                incoming.Clear();
                foreach (var (name, value) in properties) existing[name] = value;
            }
            else parent[last] = node;
            var merged = parent[last]?.ToJsonString() ?? "null";
            _data[key] = merged;
            _errors.Remove(key);
            update = new GmcpUpdate(package, json, old, merged, IsValidJson: true);
        }
        else
        {
            _data[key] = payload;
            _errors[key] = payload;
            update = new GmcpUpdate(package, json, old, payload, IsValidJson: false);
        }
        _info[key] = new GmcpPackageInfo(key, update.MergedJson, json, (known?.Count ?? 0) + 1,
            time ?? DateTimeOffset.UtcNow, !update.IsValidJson);
        Updated?.Invoke(update);
        return update;
    }

    /// <summary>
    /// The stored node at a dotted path (package segments, then keys inside the data; case-insensitive), e.g.
    /// <c>char.vitals.hp</c>. Array elements are addressed by index (<c>char.items.list.items.0.name</c>).
    /// </summary>
    public JsonNode? Get(string path)
    {
        JsonNode? node = Root;
        foreach (var segment in GmcpNames.Split(path))
        {
            node = node switch
            {
                JsonObject o => o[segment],
                JsonArray a when int.TryParse(segment, out var i) && i >= 0 && i < a.Count => a[i],
                _ => null,
            };
            if (node is null) return null;
        }
        return node;
    }

    /// <summary>The value at <paramref name="path"/> as text: strings unquoted, numbers and booleans as written, else JSON.</summary>
    public string? GetText(string path) => Get(path) is { } node ? AsText(node) : null;

    /// <summary>The value at <paramref name="path"/> as a number, when it is one (or a numeric string).</summary>
    public double? GetNumber(string path) => Get(path) is { } node ? AsNumber(node) : null;

    /// <summary>A node as text: strings unquoted, other values as JSON.</summary>
    public static string AsText(JsonNode node) =>
        node is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : node.ToJsonString();

    /// <summary>A node as a number: JSON numbers, and strings holding one.</summary>
    public static double? AsNumber(JsonNode node)
    {
        if (node is not JsonValue v) return null;
        return v.GetValueKind() switch
        {
            JsonValueKind.Number => v.GetValue<JsonElement>().GetDouble(),
            JsonValueKind.String when double.TryParse(v.GetValue<string>(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var d) => d,
            JsonValueKind.True => 1,
            JsonValueKind.False => 0,
            _ => null,
        };
    }

    /// <summary>Parses a payload into a node (objects match keys case-insensitively); false when it is not valid JSON.</summary>
    /// <remarks>A JSON <c>null</c> parses to a null node.</remarks>
    public static bool TryParse(string json, out JsonNode? node)
    {
        try
        {
            node = JsonNode.Parse(json, NodeOptions, DocumentOptions);
            return true;
        }
        catch (JsonException)
        {
            node = null;
            return false;
        }
    }

    private (JsonObject Parent, string Last)? Walk(string[] segments, bool create)
    {
        var node = Root;
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (node[segments[i]] is JsonObject child) node = child;
            else if (!create) return null;
            else
            {
                // A value stored where a sub-package now needs a table (rare): the table wins.
                var fresh = new JsonObject(NodeOptions);
                node[segments[i]] = fresh;
                node = fresh;
            }
        }
        return (node, segments[^1]);
    }
}
