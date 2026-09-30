using AMud.Core.Model;

namespace AMud.Client.Telnet;

/// <summary>
/// Decides when to ask the server for GMCP data it does not resend by itself after a (re)login. Aardwolf, for example,
/// sends <c>room.info</c> when the character moves but not when a link-dead character reconnects, so the map shows no
/// location until the first move; <c>request room</c> makes it send the room at once.
/// </summary>
/// <remarks>
/// <para>The request goes out on the first prompt after the character is logged in: after the server has sent
/// <c>Char.*</c> data, or after it ended password mode (the password has been answered). It is not sent while the
/// server has already sent room data on this connection, and at most <see cref="MaxRoomRequests"/> times per connection
/// (each login signal allows one). Optionally the GMCP <c>Core.Supports.Set</c> list is announced again at the same
/// moment.</para>
/// <para>Per profile (<see cref="Profile.Options"/>): <see cref="RoomRequestOption"/> is the GMCP message to send, with
/// "off" (or an empty value) switching it off; when the option is not set, Aardwolf hosts get
/// <see cref="AardwolfRoomRequest"/> and other servers nothing. <see cref="ReannounceOption"/> ("1"/"true") turns on the
/// <c>Core.Supports.Set</c> repeat (off by default).</para>
/// </remarks>
public sealed class GmcpLoginRequests
{
    /// <summary>Profile option: the GMCP message that asks for the current room ("request room"), or "off".</summary>
    public const string RoomRequestOption = "amud.gmcp.roomRequest";

    /// <summary>Profile option: "1" repeats GMCP Core.Supports.Set after login.</summary>
    public const string ReannounceOption = "amud.gmcp.reannounce";

    /// <summary>Aardwolf's request for the current room (a GMCP message without JSON).</summary>
    public const string AardwolfRoomRequest = "request room";

    private bool _gmcp;
    private bool _haveRoom;
    private bool _loggedIn;
    private bool _passwordMode;
    private bool _reannounced;

    /// <summary>The GMCP message sent to ask for the room, or null (none for this connection).</summary>
    public string? RoomRequest { get; private set; }

    /// <summary>Repeat Core.Supports.Set after login.</summary>
    public bool Reannounce { get; private set; }

    /// <summary>How many room requests have been sent on this connection.</summary>
    public int RoomRequestsSent { get; private set; }

    public int MaxRoomRequests { get; init; } = 3;

    /// <summary>Starts a new connection with the profile's settings for <paramref name="host"/>.</summary>
    public void Reset(Profile profile, string? host)
    {
        RoomRequest = RoomRequestFor(profile, host);
        Reannounce = IsTrue(profile.Options.GetValueOrDefault(ReannounceOption));
        RoomRequestsSent = 0;
        _gmcp = _haveRoom = _loggedIn = _passwordMode = _reannounced = false;
    }

    /// <summary>The room request configured for <paramref name="profile"/> (see the remarks), or null.</summary>
    public static string? RoomRequestFor(Profile profile, string? host)
    {
        if (profile.Options.TryGetValue(RoomRequestOption, out var value))
        {
            value = value.Trim();
            return value.Length == 0 || value.Equals("off", StringComparison.OrdinalIgnoreCase)
                                     || value.Equals("none", StringComparison.OrdinalIgnoreCase) || value == "0"
                ? null
                : value;
        }
        return IsAardwolf(host ?? profile.Host) ? AardwolfRoomRequest : null;
    }

    /// <summary>True for Aardwolf's hosts (aardmud.org, aardwolf.com/.org...).</summary>
    public static bool IsAardwolf(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        host = host.Trim().TrimEnd('.');
        return host.Equals("aardmud.org", StringComparison.OrdinalIgnoreCase)
               || host.EndsWith(".aardmud.org", StringComparison.OrdinalIgnoreCase)
               || host.Contains("aardwolf", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The server agreed to GMCP.</summary>
    public void GmcpEnabled() => _gmcp = true;

    /// <summary>A GMCP message arrived.</summary>
    public void Received(string package)
    {
        if (package.StartsWith("room.", StringComparison.OrdinalIgnoreCase) || package.Equals("room", StringComparison.OrdinalIgnoreCase))
            _haveRoom = true;
        else if (package.StartsWith("char.", StringComparison.OrdinalIgnoreCase))
            _loggedIn = true;
    }

    /// <summary>The server switched password mode (echo) on or off; the end of password mode counts as a login.</summary>
    public void PasswordModeChanged(bool on)
    {
        if (_passwordMode && !on) _loggedIn = true;
        _passwordMode = on;
    }

    /// <summary>
    /// A prompt arrived: the GMCP messages to send now (package and optional JSON, as <see cref="GmcpMessage"/> text).
    /// <c>Core.Supports.Set</c> is returned as <see cref="ReannounceMarker"/> for the caller to fill in.
    /// </summary>
    public IReadOnlyList<string> OnPrompt()
    {
        if (!_gmcp || _passwordMode || !_loggedIn) return [];
        _loggedIn = false;
        List<string>? send = null;
        if (Reannounce && !_reannounced)
        {
            _reannounced = true;
            (send ??= []).Add(ReannounceMarker);
        }
        if (RoomRequest is { } request && !_haveRoom && RoomRequestsSent < MaxRoomRequests)
        {
            RoomRequestsSent++;
            (send ??= []).Add(request);
        }
        return send ?? (IReadOnlyList<string>)[];
    }

    /// <summary>Returned by <see cref="OnPrompt"/> for "send Core.Supports.Set again".</summary>
    public const string ReannounceMarker = "Core.Supports.Set";

    private static bool IsTrue(string? value) =>
        value is not null && (value.Trim() is "1" || value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase)
                                                  || value.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase)
                                                  || value.Trim().Equals("on", StringComparison.OrdinalIgnoreCase));
}
