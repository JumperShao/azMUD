using AzMud.Client.Net;
using AzMud.Core.Model;

namespace AzMud.App.Preferences;

/// <summary>The connection preferences as the client session's options: the proxy (cMUD's Network › Proxy page).</summary>
public static class ConnectionPreferences
{
    /// <summary>
    /// The proxy a session connects through: SOCKS4 or SOCKS5 (<c>ProxyHost</c>, <c>ProxyPort</c>, <c>ProxyUser</c>,
    /// <c>ProxyPassword</c>) or a telnet proxy (<c>TelnetHost</c>, <c>TelnetPort</c>, <c>TelnetUser</c>, <c>TelnetPassword</c>,
    /// <c>ProxyCommand</c>), per <c>ProxyType</c>; null to connect directly (also when the proxy's host is blank).
    /// </summary>
    public static ProxySettings? ProxyFor(PreferenceService p, Profile? profile)
    {
        string? Text(string id) => p.Get(id, profile) is { Length: > 0 } v ? v.Trim() : null;
        var proxy = p.Get("ProxyType", profile) switch
        {
            "socks4" => new ProxySettings(ProxyKind.Socks4, Text("ProxyHost") ?? "", p.GetInt("ProxyPort", profile), Text("ProxyUser")),
            "socks5" => new ProxySettings(ProxyKind.Socks5, Text("ProxyHost") ?? "", p.GetInt("ProxyPort", profile), Text("ProxyUser"),
                p.Get("ProxyPassword", profile) is { Length: > 0 } pw ? pw : null),
            "telnet" => new ProxySettings(ProxyKind.Telnet, Text("TelnetHost") ?? "", p.GetInt("TelnetPort", profile), Text("TelnetUser"),
                p.Get("TelnetPassword", profile) is { Length: > 0 } tpw ? tpw : null, Text("ProxyCommand")),
            _ => null,
        };
        return proxy is { IsEnabled: true } ? proxy : null;
    }
}
