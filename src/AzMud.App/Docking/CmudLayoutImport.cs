using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace AzMud.App.Docking;

/// <summary>
/// Reads a cMUD session's docking layout (<c>&lt;mud&gt;.xly</c>, written by the Developer Express docking manager; see
/// <c>docs/formats/cmud-other-files.md</c> §3) into a <see cref="LayoutState"/>: which windows were docked where, tabbed
/// together or floating, with their sizes.
/// </summary>
/// <remarks>
/// cMUD's windows become azMUD's tools by caption: the session's own window (its caption is the session name, else the
/// biggest docked window) is the output, a caption with "map" in it the map, "Status Window" the status window, and any
/// other caption a named window of that name (cMUD's #WIN windows are identified by name). cMUD's own tool windows
/// (the package editor, the help reference, "TempDock", Room Properties) are left out, as are the windows it lists as
/// closed (the top-level <c>Controls</c> element). A layout with nothing docked in the main form (every window floating)
/// gives the session window alone in the main window and the others floating. A container's children are side by side or stacked depending on their screen
/// rectangles, and share it in proportion to their sizes.
/// </remarks>
public static class CmudLayoutImport
{
    private static readonly HashSet<string> CmudOwnWindows = new(StringComparer.OrdinalIgnoreCase)
    {
        "Editor", "Package Editor", "Settings Editor", "Reference", "Help", "TempDock", "Debugger", "Script Debugger",
        "Room Properties", "Map Properties", "Tree Panel", "Class Panel", "Editor Panel", // the package editor's own panes (settings.xly)
    };

    /// <summary>The layout in the .xly file, or null when it cannot be read or has no main window.</summary>
    public static LayoutState? Read(string path, string? sessionName)
    {
        try
        {
            return Parse(File.ReadAllText(path), sessionName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The layout in <paramref name="xml"/> (the .xly text), or null when it has no main window.</summary>
    public static LayoutState? Parse(string xml, string? sessionName)
    {
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (XmlException) { return null; }
        if (doc.Root is not { Name.LocalName: "Docking" } docking) return null;
        var sites = docking.Element("Sites")?.Elements("Site").ToList() ?? [];
        var mainSite = sites.FirstOrDefault(s => (string?)s.Attribute("TypeId") == "0");
        if (mainSite is null) return null;

        LayoutState state;
        string? mainKey = null;
        if (mainSite.Element("Control") is { } mainControl)
        {
            mainKey = MainWindowKey(mainControl, sessionName);
            state = new LayoutState { Root = Convert(mainControl, mainKey) };
            if (state.Root is null || !Contains(state.Root, ToolIds.Output)) return null;
        }
        else
        {
            // Nothing docked in the main form (HasMainItem="false", the user's 2021 layout): the session window fills it,
            // and every other window floats.
            if (!sites.Any(s => (string?)s.Attribute("TypeId") != "0" && s.Element("Control") is not null)) return null;
            state = new LayoutState
            {
                Root = new LayoutNode { Type = LayoutNode.DocumentsType, Id = DockIds.Documents, Items = [new LayoutItem { Id = ToolIds.Output }] },
            };
        }
        foreach (var site in sites.Where(s => (string?)s.Attribute("TypeId") != "0"))
        {
            if (site.Element("Control") is not { } control || Convert(control, mainKey) is not { } node) continue;
            if (Contains(node, ToolIds.Output)) continue; // the main window floating: not something azMUD does
            var bounds = Rect((string?)site.Attribute("FormBounds")) ?? Rect((string?)control.Attribute("ScreenRect"));
            state.Windows.Add(new FloatingWindowState
            {
                Bounds = bounds is { } r ? new WindowBounds { X = r.Left, Y = r.Top, Width = r.Width, Height = r.Height } : new WindowBounds(),
                Root = node,
            });
        }
        return state;
    }

    /// <summary>The key of the session's window: its caption is the session name, else it is the biggest docked window.</summary>
    private static string? MainWindowKey(XElement mainControl, string? sessionName)
    {
        var leaves = mainControl.DescendantsAndSelf("Control").Where(c => !c.Elements("Control").Any()).ToList();
        var named = sessionName is { Length: > 0 }
            ? leaves.FirstOrDefault(c => string.Equals(((string?)c.Attribute("Caption"))?.Trim(), sessionName.Trim(), StringComparison.OrdinalIgnoreCase))
            : null;
        var main = named ?? leaves
            .Where(c => MapCaption((string?)c.Attribute("Caption"), null, null) is { } id && id != ToolIds.Map)
            .OrderByDescending(c => Rect((string?)c.Attribute("ScreenRect")) is { } r ? r.Width * r.Height : 0)
            .FirstOrDefault();
        return (string?)main?.Attribute("Key");
    }

    private static LayoutNode? Convert(XElement control, string? mainKey)
    {
        var children = control.Elements("Control").ToList();
        if (children.Count == 0)
        {
            if (MapCaption((string?)control.Attribute("Caption"), (string?)control.Attribute("Key"), mainKey) is not { } id) return null;
            return id == ToolIds.Output
                ? new LayoutNode { Type = LayoutNode.DocumentsType, Id = DockIds.Documents, Items = [new LayoutItem { Id = id }] }
                : new LayoutNode { Items = [Item(id, control)], Alignment = Alignment(control) };
        }

        // A tab container: its windows are tabs of one dock.
        if ((string?)control.Attribute("TypeId") == "3")
        {
            var items = new List<LayoutItem>();
            string? active = null;
            var current = int.TryParse((string?)control.Attribute("CurrentTab"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var tab) ? tab : -1;
            for (var i = 0; i < children.Count; i++)
            {
                if (MapCaption((string?)children[i].Attribute("Caption"), (string?)children[i].Attribute("Key"), mainKey) is not { } id) continue;
                items.Add(Item(id, children[i]));
                if (i == current) active = id;
            }
            if (items.Count == 0) return null;
            return items.Any(i => i.Id == ToolIds.Output)
                ? new LayoutNode { Type = LayoutNode.DocumentsType, Id = DockIds.Documents, Items = items, Active = active }
                : new LayoutNode { Items = items, Active = active, Alignment = Alignment(control) };
        }

        // A split: side by side or stacked, as the children's rectangles are.
        var parts = children.Select(c => (Node: Convert(c, mainKey), Rect: Rect((string?)c.Attribute("ScreenRect")))).Where(p => p.Node is not null).ToList();
        if (parts.Count == 0) return null;
        if (parts.Count == 1) return parts[0].Node;
        var horizontal = parts[0].Rect is { } a && parts[1].Rect is { } b && (b.Left >= a.Right - 8 || a.Left >= b.Right - 8);
        var total = parts.Sum(p => p.Rect is { } r ? (horizontal ? r.Width : r.Height) : 0);
        if (total > 0)
            foreach (var (node, rect) in parts)
                node!.Proportion = rect is { } r ? Math.Round((horizontal ? r.Width : r.Height) / total, 4) : null;
        return new LayoutNode
        {
            Type = LayoutNode.SplitType,
            Orientation = horizontal ? "horizontal" : "vertical",
            Children = parts.Select(p => p.Node!).ToList(),
        };
    }

    /// <summary>The azMUD tool id for a cMUD window caption, or null for cMUD's own windows and empty captions.</summary>
    internal static string? MapCaption(string? caption, string? key, string? mainKey)
    {
        if (key is not null && mainKey is not null && string.Equals(key, mainKey, StringComparison.OrdinalIgnoreCase)) return ToolIds.Output;
        caption = caption?.Trim();
        if (string.IsNullOrEmpty(caption) || CmudOwnWindows.Contains(caption)) return null;
        if (caption.Contains("map", StringComparison.OrdinalIgnoreCase)) return ToolIds.Map;
        if (caption.Equals("Status Window", StringComparison.OrdinalIgnoreCase))
            return ToolIds.StatusWindow;
        if (caption.Equals("Status", StringComparison.OrdinalIgnoreCase) || caption.Equals("Status Bar", StringComparison.OrdinalIgnoreCase))
            return ToolIds.StatusStrip;
        if (caption.Equals("Buttons", StringComparison.OrdinalIgnoreCase) || caption.Equals("Button Bar", StringComparison.OrdinalIgnoreCase))
            return ToolIds.ButtonBar;
        return ToolIds.Window(caption);
    }

    private static LayoutItem Item(string id, XElement control) =>
        new() { Id = id, Name = ToolIds.WindowName(id) is not null ? ((string?)control.Attribute("Caption"))?.Trim() : null };

    /// <summary>DevExpress alignments: 1 left, 2 top, 3 right, 4 bottom (0 fills the rest).</summary>
    private static string? Alignment(XElement control) => (string?)control.Attribute("Alignment") switch
    {
        "1" => "left",
        "2" => "top",
        "3" => "right",
        "4" => "bottom",
        _ => null,
    };

    private readonly record struct PixelRect(double Left, double Top, double Right, double Bottom)
    {
        public double Width => Right - Left;
        public double Height => Bottom - Top;
    }

    /// <summary>A "left;top;right;bottom" rectangle.</summary>
    private static PixelRect? Rect(string? text)
    {
        var parts = text?.Split(';');
        if (parts is not { Length: 4 }) return null;
        var values = new double[4];
        for (var i = 0; i < 4; i++)
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return null;
        return values[2] > values[0] && values[3] > values[1] ? new PixelRect(values[0], values[1], values[2], values[3]) : null;
    }

    private static bool Contains(LayoutNode node, string id) =>
        (node.Items?.Any(i => i.Id == id) ?? false) || (node.Children?.Any(c => Contains(c, id)) ?? false);
}
