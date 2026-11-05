using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AzMud.Client.Gmcp;
using AzMud.Client.Telnet;
using AzMud.Client.Triggers;
using AzMud.Core.Model;

namespace AzMud.Client;

/// <summary>GMCP: the merged data, cMUD's trigger phases and variables, the handshake, and the standard packages.</summary>
public sealed partial class ClientSession
{
    private readonly GmcpStore _gmcpStore = new();
    private readonly GmcpMedia _gmcpMedia = new();
    private GmcpSettings? _gmcpSettings;
    private IDisposable? _pingTimer;
    private long? _pingSentAt;
    private readonly List<double> _pingTimes = new();

    /// <summary>The merged GMCP data of the connection (cleared on connect).</summary>
    public GmcpStore Gmcp => _gmcpStore;

    /// <summary>
    /// The profile's GMCP settings (<see cref="GmcpSettings.Load"/> of <see cref="Profile.Options"/>). Read when a
    /// connection opens; after changing them in the profile, call <see cref="ReloadGmcpSettings"/>.
    /// </summary>
    public GmcpSettings GmcpSettings => _gmcpSettings ??= GmcpSettings.Load(Profile.Options);

    /// <summary>Re-reads <see cref="GmcpSettings"/> from the profile (the module list applies from the next connection).</summary>
    public void ReloadGmcpSettings()
    {
        _gmcpSettings = GmcpSettings.Load(Profile.Options);
        _gmcpStore.Merge = _gmcpSettings.Merge;
        if (IsConnected) StartGmcpPing();
    }

    /// <summary>The GMCP packages the server was told about on this connection (Core.Supports.Set/Add/Remove).</summary>
    public IReadOnlyList<string> GmcpSupports => _telnet.GmcpSupports;

    /// <summary>True while the server has GMCP enabled.</summary>
    public bool IsGmcpActive => _telnet.IsEnabled(TelnetOption.Gmcp, OptionSide.Remote);

    /// <summary>The last Core.Ping round trip in milliseconds, or null before the first reply.</summary>
    public double? GmcpPingMs => _pingTimes.Count > 0 ? _pingTimes[^1] : null;

    /// <summary>A GMCP message was stored (<see cref="Gmcp"/>): the old and new values, for inspectors.</summary>
    public event EventHandler<GmcpUpdate>? GmcpUpdated;

    /// <summary>
    /// Sends a GMCP message. A <c>Core.Supports.Set/Add/Remove</c> payload that is a single name rather than a JSON
    /// array (<c>#SENDGMCP Core.Supports.Add {Char.Skills 1}</c>) is sent as a one-element array, and the session's
    /// <see cref="GmcpSupports"/> follows the message.
    /// </summary>
    public void SendGmcp(string package, string? json = null)
    {
        if (package.Trim().StartsWith("Core.Supports.", StringComparison.OrdinalIgnoreCase)) json = SupportsPayload(json);
        _telnet.SendGmcp(package.Trim(), json);
    }

    /// <summary>Announces more packages on this connection (Core.Supports.Add), e.g. <c>"Char.Skills 1"</c>.</summary>
    public void AddGmcpSupports(params string[] modules)
    {
        var list = modules.Select(GmcpModules.Normalize).Where(m => m.Length > 0).ToList();
        if (list.Count > 0) SendGmcp("Core.Supports.Add", TelnetSession.JsonArray(list));
    }

    /// <summary>Withdraws packages on this connection (Core.Supports.Remove), e.g. <c>"Group"</c>.</summary>
    public void RemoveGmcpSupports(params string[] modules)
    {
        // The standard: "No version numbers included".
        var list = modules.Select(GmcpModules.NameOf).Where(m => m.Length > 0).ToList();
        if (list.Count > 0) SendGmcp("Core.Supports.Remove", TelnetSession.JsonArray(list));
    }

    /// <summary>Sends <c>Core.Ping</c> (with the average of the earlier round trips, as the standard allows).</summary>
    public void SendGmcpPing()
    {
        if (!IsGmcpActive) return;
        string? body = _pingTimes.Count > 0
            ? Math.Round(_pingTimes.Average()).ToString(CultureInfo.InvariantCulture)
            : null;
        _pingSentAt = _time.GetTimestamp();
        _telnet.SendGmcp("Core.Ping", body);
    }

    private static string? SupportsPayload(string? json)
    {
        var text = json?.Trim();
        if (text is null or { Length: 0 }) return "[]";
        if (GmcpStore.TryParse(text, out var node))
            return node switch
            {
                JsonArray => text,
                JsonValue v when v.GetValueKind() == JsonValueKind.String => TelnetSession.JsonArray(Split(v.GetValue<string>())),
                _ => text,
            };
        return TelnetSession.JsonArray(Split(text)); // a bare name (Lua strings are sent as written)

        static IEnumerable<string> Split(string s) =>
            s.Split(['|', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>The per-connection telnet options: <see cref="ClientSessionOptions.Telnet"/> with the profile's GMCP switch.</summary>
    private TelnetSessionOptions TelnetOptionsFor(Profile profile)
    {
        var settings = GmcpSettings.Load(profile.Options);
        if (settings.Enabled || !Options.Telnet.EnableGmcp) return Options.Telnet;
        var copy = Options.Telnet.Clone();
        copy.EnableGmcp = false;
        return copy;
    }

    /// <summary>
    /// The packages to announce: the profile's list (<see cref="GmcpSettings.Modules"/>) when it changes the defaults,
    /// else <see cref="TelnetSessionOptions.GmcpSupports"/> (which an application may have set).
    /// </summary>
    private List<string> GmcpModulesFor(Profile profile)
    {
        var s = GmcpSettings.Load(profile.Options);
        return GmcpModules.Merge(Options.Telnet.GmcpSupports, s.AddModules, s.RemoveModules);
    }

    private void ResetGmcp()
    {
        _gmcpSettings = GmcpSettings.Load(Profile.Options);
        _gmcpStore.Clear();
        _gmcpStore.Merge = _gmcpSettings.Merge;
        _gmcpMedia.Clear();
        _pingTimes.Clear();
        _pingSentAt = null;
        StopGmcpPing();
    }

    private void StartGmcpPing()
    {
        StopGmcpPing();
        if (GmcpSettings.PingSeconds <= 0) return;
        var interval = TimeSpan.FromSeconds(GmcpSettings.PingSeconds);
        void Tick()
        {
            SendGmcpPing();
            _pingTimer = Schedule(interval, Tick);
        }
        _pingTimer = Schedule(interval, Tick);
    }

    private void StopGmcpPing()
    {
        _pingTimer?.Dispose();
        _pingTimer = null;
    }

    // ------------------------------------------------------------------ handshake

    /// <summary>cMUD: a "Trigger on Prompt" GMCP trigger on <c>core.hello</c> replaces the default handshake.</summary>
    private bool OverrideGmcpHandshake()
    {
        var hello = _telnet.GmcpHelloJson;
        return Triggers.ProcessGmcp("Core.Hello", hello, GmcpTriggerPhase.BeforeClient, TriggerInfo("Core.Hello", hello, null));
    }

    /// <summary>After the default handshake: the other <c>core.hello</c> triggers (a place for MUD-specific requests).</summary>
    private void OnGmcpHandshakeSent()
    {
        var hello = _telnet.GmcpHelloJson;
        Triggers.ProcessGmcp("Core.Hello", hello, GmcpTriggerPhase.AfterClient, TriggerInfo("Core.Hello", hello, null));
        StartGmcpPing();
    }

    // ------------------------------------------------------------------ receiving

    /// <summary>
    /// A GMCP message: stored (merged), then the "Trigger on Prompt" GMCP triggers, the client's own handling (the
    /// standard packages, <see cref="GmcpReceived"/> for the mapper, the <c>onGMCP</c> and <c>gmcp.&lt;Package&gt;</c>
    /// events), then the other GMCP triggers, as in cMUD.
    /// </summary>
    private void OnGmcp(GmcpMessage message)
    {
        var update = _gmcpStore.Apply(message.Package, message.Json, _time.GetUtcNow());
        GmcpUpdated?.Invoke(this, update);
        var json = message.Json ?? "";
        // cMUD's trigger variables, only when there is a GMCP trigger to see them (most messages have none).
        var info = Triggers.HasTriggersOfType(TriggerConditionType.Gmcp) ? TriggerInfo(message.Package, update.MergedJson, update.OldJson) : null;
        if (info is not null) Triggers.ProcessGmcp(message.Package, json, GmcpTriggerPhase.BeforeClient, info);

        HandleStandardGmcp(message, update);
        GmcpReceived?.Invoke(this, message);
        RaiseEvent("onGMCP", message.Package, json);
        RaiseEvent("gmcp." + message.Package, message.Package, json);

        // The handlers above may have added a GMCP trigger.
        if (info is not null || Triggers.HasTriggersOfType(TriggerConditionType.Gmcp))
            Triggers.ProcessGmcp(message.Package, json, GmcpTriggerPhase.AfterClient, info ?? TriggerInfo(message.Package, update.MergedJson, update.OldJson));
    }

    /// <summary>
    /// cMUD's GMCP trigger variables: module, package (the sub-package), message, data (the stored value after this
    /// message was merged in, as cMUD shows it) and olddata (the value before). <c>%0</c> is the raw payload.
    /// </summary>
    private static Dictionary<string, string> TriggerInfo(string package, string data, string? old)
    {
        var s = GmcpNames.Split(package); // as GmcpNames.Module, SubPackage and Message, with one split
        return new Dictionary<string, string>(5, StringComparer.OrdinalIgnoreCase)
        {
            ["module"] = s.Length > 0 ? s[0] : "",
            ["package"] = s.Length > 2 ? string.Join('.', s[1..^1]) : "",
            ["message"] = s.Length > 1 ? s[^1] : "",
            ["data"] = data,
            ["olddata"] = old ?? "",
        };
    }

    /// <summary>The client-side behaviour the GMCP standard defines, and the profile's opt-in conveniences.</summary>
    private void HandleStandardGmcp(GmcpMessage message, GmcpUpdate update)
    {
        var package = message.Package;
        var settings = GmcpSettings;
        if (GmcpNames.Equal(package, "Core.Ping"))
        {
            if (_pingSentAt is { } sent)
            {
                _pingTimes.Add(_time.GetElapsedTime(sent).TotalMilliseconds);
                if (_pingTimes.Count > 10) _pingTimes.RemoveAt(0);
                _pingSentAt = null;
            }
            return;
        }
        if (GmcpNames.Equal(package, "Core.Goodbye"))
        {
            // The standard: "sent by server immediately before terminating a connection"; the body is shown to the user.
            if (update.IsValidJson && message.Json is { Length: > 0 } body && GmcpStore.TryParse(body, out var reason) && reason is not null &&
                GmcpStore.AsText(reason).Trim() is { Length: > 0 } text)
                Echo(text);
            return;
        }
        if (GmcpMedia.Handles(package))
        {
            if (!settings.Media) return;
            foreach (var request in _gmcpMedia.Translate(package, message.Json)) MediaRequested?.Invoke(this, request);
            return;
        }
        if (settings.ChannelWindow.Length > 0 && GmcpNames.Equal(package, "Comm.Channel.Text") && update.IsValidJson)
            RouteChannelText(settings.ChannelWindow, message.Json);
        if (Ui is { } ui)
        {
            if (settings.VitalsGauges && GmcpNames.IsWithin(package, settings.VitalsPackage)) UpdateVitalsGauges(ui, settings.VitalsPackage);
            foreach (var g in settings.Gauges)
                if (GmcpNames.IsWithin(g.ValuePath, package) || g.MaxPath is { } mp && GmcpNames.IsWithin(mp, package))
                    UpdateGauge(ui, g);
        }
    }

    /// <summary>Standard <c>Comm.Channel.Text {"channel","talker","text"}</c> to a named window (the text may hold ANSI).</summary>
    private void RouteChannelText(string window, string? json)
    {
        if (json is null || !GmcpStore.TryParse(json, out var node) || node is not JsonObject o) return;
        var text = o["text"] is { } t ? GmcpStore.AsText(t) : null;
        if (text is null) return;
        var channel = o["channel"] is { } c ? GmcpStore.AsText(c) : "";
        var name = window.Replace("{channel}", channel, StringComparison.OrdinalIgnoreCase).Trim();
        if (name.Length == 0) return;
        if (_colorCodes is not null) text = _colorCodes.Translate(text);
        foreach (var line in ParseLocal(text.TrimEnd('\r', '\n'), local: false, secureMxp: false)) OnWindowLine(name, line);
    }

    /// <summary>One gauge per <c>x</c>/<c>maxx</c> pair of the vitals package.</summary>
    private void UpdateVitalsGauges(Core.Scripting.IClientUi ui, string package)
    {
        if (_gmcpStore.Get(package) is not JsonObject vitals) return;
        foreach (var (key, value) in vitals)
        {
            if (key.StartsWith("max", StringComparison.OrdinalIgnoreCase) || value is null) continue;
            var max = vitals["max" + key];
            if (max is null || GmcpStore.AsNumber(value) is not { } v || GmcpStore.AsNumber(max) is not { } m) continue;
            ui.UpdateGauge("gmcp:" + package + "." + key, key.ToUpperInvariant(), v, m, null);
        }
    }

    private void UpdateGauge(Core.Scripting.IClientUi ui, GmcpGaugeBinding g)
    {
        if (_gmcpStore.GetNumber(g.ValuePath) is not { } value) return;
        var max = g.MaxPath is null ? 100 : _gmcpStore.GetNumber(g.MaxPath) ?? 0;
        ui.UpdateGauge(g.Id, g.Caption, value, max, null);
    }
}
