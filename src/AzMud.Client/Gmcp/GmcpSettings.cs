using System.Globalization;

namespace AzMud.Client.Gmcp;

/// <summary>
/// A gauge fed from GMCP data (opt-in, per profile): <c>HP = char.vitals.hp / char.vitals.maxhp</c>. The paths are
/// <see cref="GmcpStore.Get"/> paths (package, then keys; case-insensitive).
/// </summary>
/// <param name="Caption">The gauge's caption; its id is <c>gmcp:</c> + caption.</param>
/// <param name="ValuePath">Path of the current value.</param>
/// <param name="MaxPath">Path of the maximum, or null for a fixed maximum of 100.</param>
public sealed record GmcpGaugeBinding(string Caption, string ValuePath, string? MaxPath)
{
    /// <summary>The gauge id passed to <c>IClientUi.UpdateGauge</c>.</summary>
    public string Id => "gmcp:" + Caption;

    /// <summary>Parses <c>Caption = value.path [/ max.path]</c>; null when the line is not of that form.</summary>
    public static GmcpGaugeBinding? Parse(string line)
    {
        var eq = line.IndexOf('=');
        if (eq <= 0) return null;
        var caption = line[..eq].Trim();
        var paths = line[(eq + 1)..].Split('/', 2, StringSplitOptions.TrimEntries);
        if (caption.Length == 0 || paths[0].Length == 0) return null;
        return new GmcpGaugeBinding(caption, paths[0], paths.Length > 1 && paths[1].Length > 0 ? paths[1] : null);
    }

    public override string ToString() => MaxPath is null ? $"{Caption} = {ValuePath}" : $"{Caption} = {ValuePath} / {MaxPath}";
}

/// <summary>
/// A profile's GMCP settings, stored in its options (<c>azmud.gmcp.*</c> keys) with <see cref="Load"/> and
/// <see cref="Save"/>. Everything MUD-specific is the user's to add: the defaults are the standard packages and no
/// automatic behaviour beyond what the GMCP standard and cMUD define.
/// </summary>
public sealed class GmcpSettings
{
    /// <summary>Prefix of the profile option keys.</summary>
    public const string KeyPrefix = "azmud.gmcp.";

    /// <summary>Accept GMCP when the server offers it (cMUD: enabled by default).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Packages to announce besides the standard ones (<c>"IRE.Composer 1"</c>; a new version replaces the default's).</summary>
    public List<string> AddModules { get; set; } = [];

    /// <summary>Standard packages not to announce (by name: <c>"Group"</c>).</summary>
    public List<string> RemoveModules { get; set; } = [];

    /// <summary>Merge object payloads into the stored data (cMUD 3.x behaviour); off replaces each package's data.</summary>
    public bool Merge { get; set; } = true;

    /// <summary>
    /// Show standard <c>Comm.Channel.Text</c> messages (<c>{"channel","talker","text"}</c>) in this named window; empty
    /// (the default) = off. <c>{channel}</c> in the name is replaced by the channel, for one window per channel.
    /// </summary>
    public string ChannelWindow { get; set; } = "";

    /// <summary>
    /// Show a gauge for each pair of keys <c>x</c>/<c>maxx</c> in <see cref="VitalsPackage"/> (the standard
    /// <c>Char.Vitals</c>: <c>hp</c>/<c>maxhp</c>, <c>mp</c>/<c>maxmp</c>...). Off by default.
    /// </summary>
    public bool VitalsGauges { get; set; }

    /// <summary>The package <see cref="VitalsGauges"/> reads (default <c>Char.Vitals</c>).</summary>
    public string VitalsPackage { get; set; } = "Char.Vitals";

    /// <summary>Extra gauges bound to GMCP values (any package; none by default).</summary>
    public List<GmcpGaugeBinding> Gauges { get; set; } = [];

    /// <summary>Play standard <c>Client.Media</c> sounds and music through the session's sound system (default on).</summary>
    public bool Media { get; set; } = true;

    /// <summary>Send <c>Core.Ping</c> this often (seconds) to measure the round trip; 0 (the default) = never.</summary>
    public int PingSeconds { get; set; }

    /// <summary>The packages announced with Core.Supports.Set: the standard list with the profile's changes.</summary>
    public List<string> Modules => GmcpModules.Merge(GmcpModules.Standard, AddModules, RemoveModules);

    /// <summary>A copy.</summary>
    public GmcpSettings Clone()
    {
        var c = (GmcpSettings)MemberwiseClone();
        c.AddModules = [.. AddModules];
        c.RemoveModules = [.. RemoveModules];
        c.Gauges = [.. Gauges];
        return c;
    }

    /// <summary>Reads the settings from profile options (missing keys keep the defaults).</summary>
    public static GmcpSettings Load(IReadOnlyDictionary<string, string> options)
    {
        var s = new GmcpSettings();
        string? Get(string key) => options.TryGetValue(KeyPrefix + key, out var v) ? v : null;
        bool B(string key, bool d) => Get(key) is { } v ? v.Trim() is "1" or "true" or "True" or "yes" or "on" : d;
        List<string> L(string key) => Get(key) is { } v
            ? v.Split(['\n', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
            : [];

        s.Enabled = B("enabled", s.Enabled);
        s.AddModules = L("modules.add");
        s.RemoveModules = L("modules.remove");
        s.Merge = B("merge", s.Merge);
        s.ChannelWindow = Get("channels.window")?.Trim() ?? "";
        s.VitalsGauges = B("vitals.gauges", s.VitalsGauges);
        if (Get("vitals.package") is { Length: > 0 } vp) s.VitalsPackage = vp.Trim();
        s.Gauges = (Get("gauges") ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(GmcpGaugeBinding.Parse).OfType<GmcpGaugeBinding>().ToList();
        s.Media = B("media", s.Media);
        if (int.TryParse(Get("ping"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ping)) s.PingSeconds = Math.Clamp(ping, 0, 3600);
        return s;
    }

    /// <summary>Writes the settings into profile options. Keys at their default are removed, so profiles stay small.</summary>
    public void Save(IDictionary<string, string> options)
    {
        var d = new GmcpSettings();
        void Put(string key, string value, string defaultValue)
        {
            if (value == defaultValue) options.Remove(KeyPrefix + key);
            else options[KeyPrefix + key] = value;
        }
        static string B(bool b) => b ? "1" : "0";
        Put("enabled", B(Enabled), B(d.Enabled));
        Put("modules.add", string.Join("\n", AddModules.Select(m => m.Trim()).Where(m => m.Length > 0)), "");
        Put("modules.remove", string.Join("\n", RemoveModules.Select(m => m.Trim()).Where(m => m.Length > 0)), "");
        Put("merge", B(Merge), B(d.Merge));
        Put("channels.window", ChannelWindow.Trim(), "");
        Put("vitals.gauges", B(VitalsGauges), B(d.VitalsGauges));
        Put("vitals.package", VitalsPackage.Trim(), d.VitalsPackage);
        Put("gauges", string.Join("\n", Gauges.Select(g => g.ToString())), "");
        Put("media", B(Media), B(d.Media));
        Put("ping", PingSeconds.ToString(CultureInfo.InvariantCulture), "0");
    }
}
