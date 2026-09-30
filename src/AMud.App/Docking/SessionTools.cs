using AMud.App.ViewModels;
using Dock.Model.Mvvm.Controls;

namespace AMud.App.Docking;

/// <summary>What a dockable panel of a session tab shows.</summary>
public enum ToolKind
{
    /// <summary>The MUD output and command line (the central document; always present).</summary>
    Output,
    /// <summary>The mapper panel.</summary>
    Map,
    /// <summary>A named window (#WIN, #CAPTURE, MXP &lt;DEST&gt;).</summary>
    NamedWindow,
    /// <summary>The gauges and status items (#GAUGE, #STATUS).</summary>
    StatusStrip,
    /// <summary>The button bar (#BUTTON).</summary>
    ButtonBar,
    /// <summary>The script debugger (#DEBUG).</summary>
    Debugger,
}

/// <summary>Where a tool goes when it is opened and has no remembered place (and after View › Reset Layout).</summary>
public enum ToolHome
{
    Right,
    Bottom,
    /// <summary>The thin strip under the output (the status strip).</summary>
    StatusStrip,
    /// <summary>The thin strip above the output (the button bar).</summary>
    ButtonBar,
    /// <summary>Its own floating window.</summary>
    Float,
}

/// <summary>The stable ids of the dockables, used by the saved layout (<see cref="LayoutState"/>).</summary>
public static class ToolIds
{
    public const string Output = "output";
    public const string Map = "map";
    public const string StatusStrip = "status";
    public const string ButtonBar = "buttons";
    public const string Debugger = "debugger";
    public const string WindowPrefix = "window:";

    /// <summary>The id of the named window <paramref name="name"/> (names are matched case-insensitively, as scripts do).</summary>
    public static string Window(string name) => WindowPrefix + name.Trim().ToLowerInvariant();

    /// <summary>The window name in a named-window id, or null for other ids.</summary>
    public static string? WindowName(string id) =>
        id.StartsWith(WindowPrefix, StringComparison.Ordinal) && id.Length > WindowPrefix.Length ? id[WindowPrefix.Length..] : null;
}

/// <summary>The ids of the docks tools are placed in by default (see <see cref="ToolHome"/>).</summary>
public static class DockIds
{
    public const string Main = "main";
    public const string Center = "center";
    public const string Documents = "documents";
    public const string Right = "dock.right";
    public const string Bottom = "dock.bottom";
    public const string StatusStrip = "dock.status";
    public const string ButtonBar = "dock.buttons";
}

/// <summary>
/// A dockable panel of a session tab (a Dock <see cref="Tool"/>): it can be docked at any edge, tabbed with others,
/// floated into its own window, pinned (auto-hidden at an edge), closed and opened again from the View menu. The view
/// is built by <c>Views/DockViewLocator</c> from <see cref="Kind"/> and <see cref="Content"/>.
/// </summary>
public abstract class SessionTool : Tool
{
    protected SessionTool(string id, string title)
    {
        Id = id;
        Title = title;
        CanClose = true;
        CanFloat = true;
        CanPin = true;
        CanDrag = true;
        CanDrop = true;
        DockCapabilityOverrides = new Dock.Model.Core.DockCapabilityOverrides();
    }

    public abstract ToolKind Kind { get; }

    /// <summary>The view model the tool's view binds to.</summary>
    public abstract object Content { get; }

    /// <summary>Where the tool opens when it has no remembered place.</summary>
    public virtual ToolHome Home => ToolHome.Bottom;

    /// <summary>The name shown in the View menu and in a floating window's title.</summary>
    public virtual string MenuTitle => Title;
}

/// <summary>The mapper panel.</summary>
public sealed class MapTool(MapperViewModel mapper) : SessionTool(ToolIds.Map, "Map")
{
    public MapperViewModel Mapper { get; } = mapper;
    public override ToolKind Kind => ToolKind.Map;
    public override object Content => Mapper;
    public override ToolHome Home => ToolHome.Right;
}

/// <summary>A named window (#WIN, #CAPTURE, MXP &lt;DEST&gt;).</summary>
public sealed class NamedWindowTool : SessionTool
{
    public NamedWindowTool(NamedWindowViewModel window) : base(ToolIds.Window(window.Name), window.Name) => Window = window;

    public NamedWindowViewModel Window { get; }
    public override ToolKind Kind => ToolKind.NamedWindow;
    public override object Content => Window;
    public override ToolHome Home => ToolHome.Bottom;
}

/// <summary>The gauges and status items (#GAUGE, #STATUS): shown while there is something to show.</summary>
public sealed class StatusStripTool(StatusStripViewModel strip) : SessionTool(ToolIds.StatusStrip, "Status")
{
    public StatusStripViewModel Strip { get; } = strip;
    public override ToolKind Kind => ToolKind.StatusStrip;
    public override object Content => Strip;
    public override ToolHome Home => ToolHome.StatusStrip;
    public override string MenuTitle => "Status Bar";
}

/// <summary>The button bar (#BUTTON): shown while the session has buttons.</summary>
public sealed class ButtonBarTool(SessionViewModel session) : SessionTool(ToolIds.ButtonBar, "Buttons")
{
    public SessionViewModel Session { get; } = session;
    public override ToolKind Kind => ToolKind.ButtonBar;
    public override object Content => Session;
    public override ToolHome Home => ToolHome.ButtonBar;
    public override string MenuTitle => "Button Bar";
}

/// <summary>The script debugger (#DEBUG, Window › Script Debugger); it opens in its own window.</summary>
public sealed class DebuggerTool(DebuggerViewModel debugger) : SessionTool(ToolIds.Debugger, "Script Debugger")
{
    public DebuggerViewModel Debugger { get; } = debugger;
    public override ToolKind Kind => ToolKind.Debugger;
    public override object Content => Debugger;
    public override ToolHome Home => ToolHome.Float;
}

/// <summary>
/// The central document: the MUD output with the find bar, #MESSAGE and #IMAGE, and the command line. It cannot be
/// closed, floated or moved; tools dock around it (or as documents next to it, which shows the document tabs).
/// </summary>
public sealed class OutputDocument : Document
{
    public OutputDocument(SessionViewModel session)
    {
        Session = session;
        Id = ToolIds.Output;
        Title = "Output";
        CanClose = false;
        CanFloat = false;
        CanDrag = false;
        CanPin = false;
        CanDockAsDocument = false;
        DockCapabilityOverrides = new Dock.Model.Core.DockCapabilityOverrides();
    }

    public SessionViewModel Session { get; }
}
