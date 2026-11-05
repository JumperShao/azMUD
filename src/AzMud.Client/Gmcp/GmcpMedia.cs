using System.Text.Json;
using AzMud.Client.Mxp;

namespace AzMud.Client.Gmcp;

/// <summary>
/// The standard <c>Client.Media</c> package (MSP over GMCP, from Mudlet, adopted by mudstandards.org) turned into the
/// session's <see cref="MediaRequest"/>s, so it plays through the same sound system as MSP and MXP.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>Client.Media.Default {"url"}</c>: the base URL for later files without their own.</item>
/// <item><c>Client.Media.Load {"name","url"}</c>: remembers where the file is (it is fetched when first played).</item>
/// <item><c>Client.Media.Play {"name","url","type","tag","volume","loops","priority","continue","key",...}</c>:
///   <c>type</c> <c>music</c> plays on the music channel, anything else (<c>sound</c>, the default) as a sound;
///   <c>volume</c> 1-100 (default 50), <c>loops</c> -1 = forever (default 1), <c>priority</c> 1-100 (default 50),
///   <c>continue</c> (default true). <c>video</c> is not played. Fades, start/finish offsets and <c>caption</c> are
///   ignored.</item>
/// <item><c>Client.Media.Stop {...}</c>: stops the channel its <c>type</c> names; without a type both channels.</item>
/// </list>
/// Not thread-safe: one per session, used on its script thread.
/// </remarks>
public sealed class GmcpMedia
{
    private readonly Dictionary<string, string> _loaded = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The URL set by <c>Client.Media.Default</c>, if any.</summary>
    public string? DefaultUrl { get; private set; }

    /// <summary>Forgets the default URL and loaded files (a new connection).</summary>
    public void Clear()
    {
        DefaultUrl = null;
        _loaded.Clear();
    }

    /// <summary>True for the <c>Client.Media</c> package and its messages.</summary>
    public static bool Handles(string package) => GmcpNames.IsWithin(package, "Client.Media");

    /// <summary>The requests for one <c>Client.Media.*</c> message (none for other messages or bad data).</summary>
    public IReadOnlyList<MediaRequest> Translate(string package, string? json)
    {
        if (!Handles(package)) return [];
        var message = GmcpNames.Message(package);
        JsonElement data = default;
        JsonDocument? doc = null;
        try
        {
            if (json is { Length: > 0 })
            {
                doc = JsonDocument.Parse(json);
                data = doc.RootElement;
            }
            var hasData = data.ValueKind == JsonValueKind.Object;
            switch (message.ToLowerInvariant())
            {
                case "default":
                    if (hasData && Str(data, "url") is { Length: > 0 } url) DefaultUrl = url;
                    return [];
                case "load":
                    if (hasData && Str(data, "name") is { Length: > 0 } loadName && Str(data, "url") is { Length: > 0 } loadUrl)
                        _loaded[loadName] = loadUrl;
                    return [];
                case "play":
                    return hasData && Play(data) is { } play ? [play] : [];
                case "stop":
                    var type = hasData ? Str(data, "type")?.ToLowerInvariant() : null;
                    return type switch
                    {
                        "music" => [new MediaRequest(MediaKind.Music, "Off")],
                        "sound" => [new MediaRequest(MediaKind.Sound, "Off")],
                        "video" => [],
                        _ => [new MediaRequest(MediaKind.Sound, "Off"), new MediaRequest(MediaKind.Music, "Off")],
                    };
                default:
                    return [];
            }
        }
        catch (JsonException)
        {
            return [];
        }
        finally
        {
            doc?.Dispose();
        }
    }

    private MediaRequest? Play(JsonElement data)
    {
        var name = Str(data, "name");
        if (name is not { Length: > 0 }) return null;
        var type = Str(data, "type")?.ToLowerInvariant();
        if (type == "video") return null;
        var kind = type == "music" ? MediaKind.Music : MediaKind.Sound;
        var url = Str(data, "url") is { Length: > 0 } u ? u : _loaded.TryGetValue(name, out var l) ? l : DefaultUrl;
        return new MediaRequest(
            kind,
            name,
            Volume: Math.Clamp(Int(data, "volume") ?? 50, 0, 100),
            Repeats: Int(data, "loops") is { } loops and (-1 or > 0) ? loops : 1,
            Priority: Math.Clamp(Int(data, "priority") ?? 50, 0, 100),
            Continue: Bool(data, "continue") ?? true,
            Type: null,
            Url: url);
    }

    private static JsonElement? Prop(JsonElement obj, string name)
    {
        foreach (var p in obj.EnumerateObject())
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }

    private static string? Str(JsonElement obj, string name) => Prop(obj, name) is { } v
        ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null,
        }
        : null;

    private static int? Int(JsonElement obj, string name) => Prop(obj, name) is { } v
        ? v.ValueKind switch
        {
            JsonValueKind.Number when v.TryGetDouble(out var d) => (int)Math.Round(d),
            JsonValueKind.String when int.TryParse(v.GetString(), out var i) => i,
            _ => null,
        }
        : null;

    private static bool? Bool(JsonElement obj, string name) => Prop(obj, name) is { } v
        ? v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => v.GetDouble() != 0,
            JsonValueKind.String => v.GetString() is "true" or "1",
            _ => null,
        }
        : null;
}
