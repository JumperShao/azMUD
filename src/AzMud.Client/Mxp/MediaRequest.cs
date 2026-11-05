using System.Text.RegularExpressions;

namespace AzMud.Client.Mxp;

public enum MediaKind
{
    Sound,
    Music,
}

/// <summary>
/// A request to play (or stop) a sound or music file, from MSP (<c>!!SOUND(...)</c> / <c>!!MUSIC(...)</c>)
/// or the MXP <c>&lt;SOUND&gt;</c> / <c>&lt;MUSIC&gt;</c> tags, which share MSP's parameters.
/// </summary>
/// <param name="Kind">Sound effect or background music.</param>
/// <param name="FileName">File name, possibly with wildcards (MSP allows "*" / "?" to pick randomly). "Off" stops playback.</param>
/// <param name="Volume">0–100 (V).</param>
/// <param name="Repeats">Number of plays; -1 = loop forever (L).</param>
/// <param name="Priority">0–100; higher interrupts lower (P, sounds only).</param>
/// <param name="Continue">Music only: keep playing if the same file is requested again (C).</param>
/// <param name="Type">Optional sub-directory / category (T).</param>
/// <param name="Url">Optional download URL / base URL (U).</param>
public sealed record MediaRequest(MediaKind Kind, string FileName, int Volume = 100, int Repeats = 1, int Priority = 50, bool Continue = true, string? Type = null, string? Url = null)
{
    /// <summary>"Off" requests stop the current sound/music (optionally setting a new default URL).</summary>
    public bool IsStop => FileName.Equals("off", StringComparison.OrdinalIgnoreCase);

    /// <summary>Builds a request from MSP/MXP-style parameters (keys V, L, P, C, T, U, case-insensitive).</summary>
    public static MediaRequest FromParameters(MediaKind kind, string fileName, IReadOnlyDictionary<string, string> p)
    {
        string? Get(string k) => p.TryGetValue(k, out var v) && v.Length > 0 ? v : null;
        return new MediaRequest(
            kind,
            fileName,
            Math.Clamp(MxpColors.ParseInt(Get("v"), 100), 0, 100),
            MxpColors.ParseInt(Get("l"), 1),
            Math.Clamp(MxpColors.ParseInt(Get("p"), 50), 0, 100),
            MxpColors.ParseInt(Get("c"), 1) != 0,
            Get("t"),
            Get("u"));
    }
}

/// <summary>Finds and removes MUD Sound Protocol triggers (<c>!!SOUND(file V=.. L=.. P=.. T=.. U=..)</c>, <c>!!MUSIC(...)</c>) in text.</summary>
public static partial class MspParser
{
    [GeneratedRegex(@"!!(SOUND|MUSIC)\(([^)]*)\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MspRegex();

    /// <summary>Quick check before the (more expensive) <see cref="Extract"/>.</summary>
    public static bool MayContain(string text) => text.Contains("!!", StringComparison.Ordinal);

    /// <summary>Returns each MSP trigger in <paramref name="text"/> with its position.</summary>
    public static IReadOnlyList<(MediaRequest Request, int Start, int Length)> Extract(string text)
    {
        var results = new List<(MediaRequest, int, int)>();
        foreach (Match m in MspRegex().Matches(text))
        {
            var kind = m.Groups[1].Value.Equals("MUSIC", StringComparison.OrdinalIgnoreCase) ? MediaKind.Music : MediaKind.Sound;
            var parts = m.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0) continue;
            var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in parts.Skip(1))
            {
                var eq = part.IndexOf('=');
                if (eq > 0) parameters[part[..eq]] = part[(eq + 1)..];
            }
            results.Add((MediaRequest.FromParameters(kind, parts[0], parameters), m.Index, m.Length));
        }
        return results;
    }
}
