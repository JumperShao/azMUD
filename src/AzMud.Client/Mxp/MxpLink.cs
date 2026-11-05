using System.Text;

namespace AzMud.Client.Mxp;

public enum MxpLinkKind
{
    /// <summary>A URL to open (MXP &lt;A&gt; or an OSC 8 hyperlink).</summary>
    Url,
    /// <summary>One or more commands to send to the MUD (MXP &lt;SEND&gt;); several commands form a pop-up menu.</summary>
    Send,
}

/// <summary>
/// The action attached to clickable text, stored in <see cref="AzMud.Core.Text.TextStyle.Link"/>.
/// </summary>
/// <remarks>
/// <para><b>Encoding.</b> Links created by MXP are stored as a URI with the <c>mxp:</c> scheme and
/// percent-encoded (RFC 3986) query values:</para>
/// <list type="bullet">
/// <item><c>mxp:send?cmd=&lt;c1&gt;&amp;cmd=&lt;c2&gt;…[&amp;hint=&lt;h&gt;…][&amp;prompt=1][&amp;expire=&lt;name&gt;]</c> — send
/// commands. One <c>cmd</c> = click sends it; several = a right-click menu (left click sends the first). The first
/// <c>hint</c> is the mouse-over text; the hints are also the menu captions, except that when there is one more hint
/// than commands the first hint is only the mouse-over text (MXP spec).
/// <c>prompt=1</c> means "put the command in the input line instead of sending it".</item>
/// <item><c>mxp:url?href=&lt;url&gt;[&amp;hint=&lt;h&gt;][&amp;expire=&lt;name&gt;]</c> — open a URL.</item>
/// </list>
/// <para>Any other link text (e.g. from OSC 8) is a plain URL. Use <see cref="Parse"/> to interpret either form.</para>
/// </remarks>
public sealed record MxpLink(MxpLinkKind Kind, IReadOnlyList<string> Commands, IReadOnlyList<string> Hints, bool Prompt, string? Expire, string? Url)
{
    private const string SendPrefix = "mxp:send?";
    private const string UrlPrefix = "mxp:url?";

    public static MxpLink ForSend(IReadOnlyList<string> commands, IReadOnlyList<string>? hints = null, bool prompt = false, string? expire = null) =>
        new(MxpLinkKind.Send, commands, hints ?? [], prompt, expire, null);

    public static MxpLink ForUrl(string url, string? hint = null, string? expire = null) =>
        new(MxpLinkKind.Url, [], hint is null ? [] : [hint], false, expire, url);

    /// <summary>The mouse-over text: the first hint, else the first command (or the URL).</summary>
    public string? Tooltip => Hints.Count > 0 ? Hints[0] : Kind == MxpLinkKind.Url ? Url : Commands.FirstOrDefault();

    /// <summary>True if clicking should show a menu rather than send directly.</summary>
    public bool IsMenu => Kind == MxpLinkKind.Send && Commands.Count > 1;

    /// <summary>(label, command) pairs for the pop-up menu.</summary>
    public IReadOnlyList<(string Label, string Command)> MenuItems
    {
        get
        {
            var offset = Hints.Count > Commands.Count ? 1 : 0;
            var items = new List<(string, string)>(Commands.Count);
            for (var i = 0; i < Commands.Count; i++)
            {
                var h = i + offset;
                items.Add((h < Hints.Count && Hints[h].Length > 0 ? Hints[h] : Commands[i], Commands[i]));
            }
            return items;
        }
    }

    /// <summary>The encoded form for <see cref="AzMud.Core.Text.TextStyle.Link"/>.</summary>
    public string Format()
    {
        var sb = new StringBuilder(Kind == MxpLinkKind.Send ? SendPrefix : UrlPrefix);
        var first = true;
        void Add(string key, string value)
        {
            if (!first) sb.Append('&');
            first = false;
            sb.Append(key).Append('=').Append(Uri.EscapeDataString(value));
        }

        if (Kind == MxpLinkKind.Url) Add("href", Url ?? "");
        foreach (var c in Commands) Add("cmd", c);
        foreach (var h in Hints) Add("hint", h);
        if (Prompt) Add("prompt", "1");
        if (Expire is not null) Add("expire", Expire);
        return sb.ToString();
    }

    public override string ToString() => Format();

    /// <summary>Interprets a <see cref="AzMud.Core.Text.TextStyle.Link"/> value: the <c>mxp:</c> encoding or a plain URL.</summary>
    public static MxpLink Parse(string link)
    {
        var isSend = link.StartsWith(SendPrefix, StringComparison.Ordinal);
        if (!isSend && !link.StartsWith(UrlPrefix, StringComparison.Ordinal)) return ForUrl(link);

        var query = link[(isSend ? SendPrefix : UrlPrefix).Length..];
        var commands = new List<string>();
        var hints = new List<string>();
        string? url = null, expire = null;
        var prompt = false;
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            var key = eq < 0 ? pair : pair[..eq];
            var value = eq < 0 ? "" : Uri.UnescapeDataString(pair[(eq + 1)..]);
            switch (key)
            {
                case "cmd": commands.Add(value); break;
                case "hint": hints.Add(value); break;
                case "href": url = value; break;
                case "prompt": prompt = value == "1"; break;
                case "expire": expire = value; break;
            }
        }
        return new MxpLink(isSend ? MxpLinkKind.Send : MxpLinkKind.Url, commands, hints, prompt, expire, url);
    }

    /// <summary>
    /// The link of a click on an image map (MXP <c>&lt;IMAGE ... ISMAP&gt;</c> inside <c>&lt;SEND&gt;</c>): the click's
    /// coordinates on the image are appended to the link as <c>?X,Y</c> (MXP spec, "Images"): to each command of a send
    /// link (<c>go</c> → <c>go?10,20</c>), or to a URL as an HTML image map does. Any other link is returned unchanged.
    /// </summary>
    public static string WithImageMapClick(string link, int x, int y)
    {
        var suffix = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"?{x},{y}");
        var parsed = Parse(link);
        if (parsed.Kind == MxpLinkKind.Send)
            return (parsed with { Commands = parsed.Commands.Select(c => c + suffix).ToList() }).Format();
        if (!link.StartsWith("mxp:", StringComparison.Ordinal)) return link + suffix;
        return (parsed with { Url = parsed.Url + suffix }).Format();
    }

    /// <summary>True if <paramref name="link"/> was created by MXP with the given expire name (null = any named or unnamed MXP link).</summary>
    public static bool IsExpiredBy(string link, string? expireName)
    {
        if (!link.StartsWith("mxp:", StringComparison.Ordinal)) return false;
        if (string.IsNullOrEmpty(expireName)) return true;
        return string.Equals(Parse(link).Expire, expireName, StringComparison.OrdinalIgnoreCase);
    }
}
