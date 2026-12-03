using AzMud.Client.Ansi;
using AzMud.Core.Text;

namespace AzMud.Client.Mxp;

/// <summary>MXP parsing mode (set by <c>ESC [ n z</c>).</summary>
public enum MxpMode
{
    /// <summary>Only "open" (formatting) tags are recognised; tags opened in this mode close at the end of the line.</summary>
    Open,
    /// <summary>All tags are recognised.</summary>
    Secure,
    /// <summary>No tags or entities are recognised; text is shown verbatim.</summary>
    Locked,
}

/// <summary>Room information tagged by the MUD, for the mapper.</summary>
public enum MxpRoomInfoKind
{
    Name,
    Description,
    Exits,
    Number,
}

/// <summary>A tag the UI (or session) acts on: IMAGE, GAUGE, STAT, FRAME, DEST, RELOCATE, USER, PASSWORD.</summary>
/// <param name="Tag">Upper-case tag name.</param>
/// <param name="Attributes">Attribute values keyed by (case-insensitive) attribute name; flags have an empty value.</param>
public sealed record MxpTagEventArgs(string Tag, IReadOnlyDictionary<string, string> Attributes)
{
    public string? this[string name] => Attributes.TryGetValue(name, out var v) ? v : null;

    public bool HasFlag(string name) => Attributes.ContainsKey(name);
}

/// <summary>Where an MXP element or entity comes from (the tabs of cMUD's Elements and Entities pages).</summary>
public enum MxpElementOrigin
{
    /// <summary>Defined by the MUD (&lt;!ELEMENT&gt;, &lt;!ENTITY&gt;).</summary>
    Mud,
    /// <summary>Defined locally (#MXP on the command line).</summary>
    User,
    /// <summary>Built into the client.</summary>
    System,
}

/// <summary>An MXP element for the tag table (cMUD's Elements page).</summary>
/// <param name="Name">The element's name.</param>
/// <param name="Origin">MUD-defined or built in.</param>
/// <param name="Open">An open element (allowed in open mode) rather than a secure one.</param>
/// <param name="Empty">An empty element (no closing tag).</param>
/// <param name="Attributes">The attribute list (<c>name=default</c> where there is a default).</param>
/// <param name="Definition">A custom element's definition, or null.</param>
/// <param name="LineTag">A custom element's line tag number (20–99), or null.</param>
/// <param name="Flag">A custom element's FLAG, or null.</param>
public sealed record MxpElementSummary(string Name, MxpElementOrigin Origin, bool Open, bool Empty, string Attributes, string? Definition,
    int? LineTag, string? Flag);

/// <summary>An MXP entity for the tag table (cMUD's Entities page); a PRIVATE entity's value is null.</summary>
public sealed record MxpEntitySummary(string Name, string? Value, MxpElementOrigin Origin, bool IsPrivate);

/// <summary>An MXP element was closed: its name, attributes and plain-text content (for #MXPTRIG-style triggers).</summary>
public sealed record MxpElementEventArgs(string Name, IReadOnlyDictionary<string, string> Attributes, string Text);

/// <summary>An MXP entity was defined, changed or deleted.</summary>
/// <param name="Name">Entity name.</param>
/// <param name="Value">New value, or null if the entity was deleted.</param>
/// <param name="IsPrivate">PRIVATE: not to be shown to the user or scripts.</param>
/// <param name="IsPublished">PUBLISH: the MUD asks the client to expose it (azMUD also stores it as a variable).</param>
/// <param name="Description">DESC attribute, if any.</param>
public sealed record MxpEntityChange(string Name, string? Value, bool IsPrivate, bool IsPublished, string? Description);

public sealed class MxpOptions
{
    /// <summary>Reported in the &lt;VERSION&gt; reply.</summary>
    public string ClientName { get; set; } = "azMUD";

    public string ClientVersion { get; set; } = AzMud.Client.Telnet.TelnetSessionOptions.DefaultClientVersion;

    /// <summary>Used by &lt;H&gt;/&lt;HIGH&gt; to brighten colours.</summary>
    public AnsiPalette Palette { get; set; } = AnsiPalette.ZMud;

    /// <summary>Longer tags are shown as text.</summary>
    public int MaxTagLength { get; set; } = 8192;

    /// <summary>
    /// A line from the MUD that contained MXP markup but no visible text (e.g. &lt;!ELEMENT&gt; definitions) is not
    /// displayed as a blank line.
    /// </summary>
    public bool SuppressMarkupOnlyLines { get; set; } = true;

    /// <summary>Links (&lt;SEND&gt;, &lt;A&gt;) are underlined so they are recognisable (unless <see cref="Display"/> says otherwise).</summary>
    public bool UnderlineLinks { get; set; } = true;

    /// <summary>
    /// Loose MXP: interpret tags from servers that emit MXP markup without the Telnet handshake and without entering
    /// secure mode. All known elements (including the secure ones such as &lt;SEND&gt; and &lt;H2&gt;) are allowed in
    /// open mode, so the tags become links/formatting instead of showing literally. Off by default for standards
    /// compliance; a server that really sends "&lt;...&gt;" as text may still be affected when this is on.
    /// </summary>
    public bool Loose { get; set; }

    /// <summary>
    /// Skip MXP &lt;IMAGE&gt; tags whose url contains both "fullme" and "zmud" (PKUXKX fullme captcha images). No
    /// inline placeholder is emitted, so nothing is downloaded or drawn. Off by default.
    /// </summary>
    public bool BypassPkuxkxImage { get; set; }

    /// <summary>
    /// The user's MXP preferences (underlined links, tags shown for debugging, elements switched off, the line tags'
    /// properties), read as text arrives; the session shares one between its interpreters. Null: none.
    /// </summary>
    public MxpDisplayOptions? Display { get; set; }
}

/// <summary>Style overlay applied by an open MXP element on top of the ANSI style.</summary>
internal readonly record struct MxpStyle(RgbColor? Fore = null, RgbColor? Back = null, TextAttributes Add = TextAttributes.None, bool High = false, string? Link = null)
{
    public bool IsEmpty => Fore is null && Back is null && Add == 0 && !High && Link is null;

    public TextStyle Apply(TextStyle s, AnsiPalette palette)
    {
        if (IsEmpty) return s;
        var fg = Fore ?? s.Foreground;
        if (High) fg = Brighten(fg, palette);
        return new TextStyle(fg, Back ?? s.Background, s.Attributes | Add) { Link = Link ?? s.Link, Image = s.Image };
    }

    private static RgbColor Brighten(RgbColor c, AnsiPalette palette)
    {
        if (c.IsDefault) return palette[15];
        var i = palette.IndexOf(c);
        if (i is >= 0 and < 8) return palette[i + 8];
        return new RgbColor((byte)((c.R + 255) / 2), (byte)((c.G + 255) / 2), (byte)((c.B + 255) / 2));
    }
}

/// <summary>Built-in MXP element metadata.</summary>
internal sealed record MxpElementInfo(string Name, bool Open, bool Empty, string[] Attributes, string[] Flags)
{
    private static readonly Dictionary<string, MxpElementInfo> Table = Build();

    public static MxpElementInfo? Find(string name) => Table.GetValueOrDefault(name);

    public static IEnumerable<string> SupportedNames => Table.Keys.Where(k => !k.StartsWith('!')).Order();

    private static Dictionary<string, MxpElementInfo> Build()
    {
        var t = new Dictionary<string, MxpElementInfo>(StringComparer.OrdinalIgnoreCase);
        void Add(string names, bool open, bool empty, string attributes = "", string flags = "")
        {
            var a = attributes.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var f = flags.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var n in names.Split(' ')) t[n] = new MxpElementInfo(n, open, empty, a, f);
        }

        // Open (formatting) elements.
        Add("B BOLD STRONG I ITALIC EM U UNDERLINE S STRIKEOUT STRIKE H HIGH P", open: true, empty: false);
        Add("C COLOR", true, false, "fore back");
        Add("FONT", true, false, "face size color back");
        Add("BR SBR NOBR", true, true);

        // Secure elements.
        Add("A", false, false, "href hint expire");
        Add("SEND", false, false, "href hint prompt expire", "prompt");
        Add("EX", false, false, "href hint");
        Add("EXPIRE", false, true, "name");
        Add("VERSION", false, true, "styleversion");
        Add("SUPPORT", false, true);
        Add("USER PASSWORD", false, true);
        Add("IMAGE", false, true, "fname url t h w hspace vspace align", "ismap");
        Add("SOUND MUSIC", false, true, "fname v l p c t u");
        Add("GAUGE", false, true, "entity max caption color");
        Add("STAT", false, true, "entity max caption");
        Add("FRAME", false, true, "name action title internal align left top width height scrolling floating", "internal scrolling floating");
        Add("DEST", false, false, "name x y", "eol eof");
        Add("RELOCATE", false, true, "hostname port");
        Add("VAR V", false, false, "name desc", "private publish delete add remove");
        Add("H1 H2 H3 H4 H5 H6 SMALL TT", false, false);
        Add("HR", false, true);
        Add("RNAME RDESC REXITS RNUM", false, false);
        Add("MXP", false, true, "", "off");
        Add("!ELEMENT !EL", false, true, "name definition att tag flag", "open delete empty");
        Add("!ENTITY !EN", false, true, "name value desc", "private publish delete add remove");
        Add("!ATTLIST !AT", false, true, "name att");
        return t;
    }
}

/// <summary>A custom element defined with &lt;!ELEMENT&gt;.</summary>
internal sealed class MxpElementDefinition
{
    public required string Name { get; init; }

    /// <summary>The tags the element expands to, with &amp;attr; placeholders.</summary>
    public string Definition { get; set; } = "";

    /// <summary>Attribute names (in positional order) with default values.</summary>
    public List<(string Name, string Default)> Attributes { get; set; } = new();

    /// <summary>Line tag number (ESC [ n z, 20–99) that applies this element to a whole line.</summary>
    public int? LineTag { get; set; }

    /// <summary>FLAG: RoomName, RoomDesc, RoomExit, RoomNum, Prompt, or "set &lt;variable&gt;".</summary>
    public string? Flag { get; set; }

    public bool Open { get; set; }

    public bool Empty { get; set; }
}
