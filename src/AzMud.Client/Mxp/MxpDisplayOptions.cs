using System.Collections.Concurrent;
using AzMud.Core.Text;

namespace AzMud.Client.Mxp;

/// <summary>
/// cMUD's MXP preferences that change how MXP text is interpreted (Preferences › MXP): links underlined
/// (<c>MXPUnderline</c>), the tags shown in the output for debugging (<c>MXPDebug</c>), elements switched off (the
/// Elements page) and the properties of the custom line tags 20–99 (the Tags page). One instance is shared by the
/// interpreters of a session and read as text arrives, so a change applies from the next text on.
/// </summary>
public sealed class MxpDisplayOptions
{
    private readonly ConcurrentDictionary<string, byte> _disabled = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<int, MxpLineTagOptions> _lineTags = new();

    /// <summary><c>MXPUnderline</c>: &lt;SEND&gt; and &lt;A&gt; links are underlined (on by default).</summary>
    public bool UnderlineLinks { get; set; } = true;

    /// <summary><c>MXPDebug</c>: every tag is also shown in the output as it was received (off by default).</summary>
    public bool ShowTags { get; set; }

    /// <summary>The style of the tags <see cref="ShowTags"/> shows.</summary>
    public TextStyle DebugStyle { get; set; } = new(RgbColor.FromHex("#808080"), RgbColor.Default, TextAttributes.Italic);

    /// <summary>The elements switched off: their tags are ignored (not shown), their content is shown as plain text.</summary>
    public IReadOnlyCollection<string> DisabledElements => _disabled.Keys.ToList();

    /// <summary>True when the element <paramref name="name"/> (a built-in or the MUD's) is switched off.</summary>
    public bool IsDisabled(string name) => !_disabled.IsEmpty && _disabled.ContainsKey(name);

    /// <summary>Switches an element on or off.</summary>
    public void SetEnabled(string name, bool enabled)
    {
        if (enabled) _disabled.TryRemove(name, out _);
        else _disabled[name] = 0;
    }

    /// <summary>Replaces the switched-off elements.</summary>
    public void SetDisabled(IEnumerable<string> names)
    {
        _disabled.Clear();
        foreach (var n in names)
            if (n.Trim().Length > 0) _disabled[n.Trim()] = 0;
    }

    /// <summary>The properties of line tag <paramref name="tag"/> (20–99), or null when it has none (the MUD's definition applies).</summary>
    public MxpLineTagOptions? LineTag(int tag) => _lineTags.IsEmpty ? null : _lineTags.GetValueOrDefault(tag);

    /// <summary>The line tags with properties, by number.</summary>
    public IReadOnlyDictionary<int, MxpLineTagOptions> LineTags => new SortedDictionary<int, MxpLineTagOptions>(_lineTags);

    /// <summary>Replaces the line tags' properties.</summary>
    public void SetLineTags(IEnumerable<MxpLineTagOptions> tags)
    {
        _lineTags.Clear();
        foreach (var t in tags)
            if (t.Tag is >= 20 and <= 99) _lineTags[t.Tag] = t;
    }
}

/// <summary>
/// cMUD's MXP Tags page, one row: what happens to a line the MUD tags with <c>ESC[&lt;tag&gt;z</c> (20–99).
/// </summary>
/// <param name="Tag">The line tag number, 20–99.</param>
/// <param name="Enabled">Off: the properties are ignored and the line is shown normally (the MUD's element is not applied either).</param>
/// <param name="Gag">The line is not shown.</param>
/// <param name="Foreground">The line's text colour, or null.</param>
/// <param name="Background">The line's background, or null.</param>
/// <param name="Window">A window the line goes to instead of the main output (as with #CAPTURE), or null.</param>
public sealed record MxpLineTagOptions(int Tag, bool Enabled = true, bool Gag = false, RgbColor? Foreground = null, RgbColor? Background = null,
    string? Window = null)
{
    /// <summary>
    /// Parses one row of the <c>MXPTags</c> preference: <c>20 gag</c>, <c>21 fore=red back=#000080 window=Chat</c>,
    /// <c>22 off</c>. Null when the number is missing or outside 20–99; unknown words are the error.
    /// </summary>
    public static MxpLineTagOptions? Parse(string text, out string? error)
    {
        error = null;
        var parts = text.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        if (!int.TryParse(parts[0].TrimEnd(':'), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var tag)
            || tag is < 20 or > 99)
        {
            error = $"\"{parts[0]}\" is not a line tag (20–99).";
            return null;
        }
        var result = new MxpLineTagOptions(tag);
        foreach (var part in parts.Skip(1))
        {
            var eq = part.IndexOf('=');
            var key = (eq < 0 ? part : part[..eq]).ToLowerInvariant();
            var value = eq < 0 ? "" : part[(eq + 1)..];
            switch (key)
            {
                case "off" or "disabled": result = result with { Enabled = false }; break;
                case "on" or "enabled": result = result with { Enabled = true }; break;
                case "gag": result = result with { Gag = true }; break;
                case "fore" or "color" or "colour":
                    if (!MxpColors.TryParse(value, out var fore)) { error = $"\"{value}\" is not a colour."; return null; }
                    result = result with { Foreground = fore };
                    break;
                case "back":
                    if (!MxpColors.TryParse(value, out var back)) { error = $"\"{value}\" is not a colour."; return null; }
                    result = result with { Background = back };
                    break;
                case "window" or "capture":
                    result = result with { Window = value.Length > 0 ? value : null };
                    break;
                default:
                    error = $"\"{part}\": use off, gag, fore=colour, back=colour or window=name.";
                    return null;
            }
        }
        return result;
    }
}
