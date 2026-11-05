using AzMud.App.ViewModels;
using Dock.Model.Mvvm.Controls;

namespace AzMud.App.Docking;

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
    /// <summary>A button bar (#BUTTON; there are four).</summary>
    ButtonBar,
    /// <summary>The status window (#STWIN).</summary>
    StatusWindow,
    /// <summary>The script debugger (#DEBUG).</summary>
    Debugger,
    /// <summary>The Room Properties pane (the current room and the compass).</summary>
    RoomPane,
    /// <summary>The Claude assistant's chat (azMUD's own).</summary>
    Claude,
    /// <summary>The package editor (cMUD's Package Editor).</summary>
    Editor,
}

/// <summary>Where a tool goes when it is opened and has no remembered place (and after Layout › Reset Layout).</summary>
public enum ToolHome
{
    Right,
    Bottom,
    /// <summary>The thin strip under the output (the status strip).</summary>
    StatusStrip,
    /// <summary>A button bar's strip, on the edge its <c>ToolbarN</c> preference names.</summary>
    ButtonBar,
    /// <summary>The status window's column at the right.</summary>
    StatusWindow,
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
    public const string StatusWindow = "statuswindow";

    /// <summary>The id of button bar <paramref name="number"/> (1 is <see cref="ButtonBar"/>, as before there were four).</summary>
    public static string ButtonBarOf(int number) => number <= 1 ? ButtonBar : ButtonBar + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public const string Debugger = "debugger";
    public const string RoomPane = "roomproperties";
    public const string Claude = "claude";
    public const string Editor = "editor";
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

    /// <summary>Above the output (#MAKEWINDOW's <c>internal|align=top</c>).</summary>
    public const string Top = "dock.top";
    public const string StatusStrip = "dock.status";
    public const string ButtonBar = "dock.buttons";
    public const string StatusWindow = "dock.statuswindow";

    /// <summary>The home dock of button bar <paramref name="number"/> (1 is <see cref="ButtonBar"/>).</summary>
    public static string ButtonBarOf(int number) => number <= 1 ? ButtonBar : ButtonBar + number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The home dock of a button bar, or null for other docks.</summary>
    public static bool IsButtonBar(string? id) => id is not null && id.StartsWith(ButtonBar, StringComparison.Ordinal);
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

    /// <summary>The view model the tool's view binds to (null while it has none: the package editor before it is opened).</summary>
    public abstract object? Content { get; }

    /// <summary>Where the tool opens when it has no remembered place.</summary>
    public virtual ToolHome Home => ToolHome.Bottom;

    /// <summary>The name shown in the View menu and in a floating window's title.</summary>
    public virtual string MenuTitle => Title;

    /// <summary>Layout › Lock Layout: a locked tool cannot be dragged, docked elsewhere, floated or pinned.</summary>
    internal void SetLocked(bool locked)
    {
        CanDrag = !locked;
        CanDrop = !locked;
        CanFloat = !locked;
        CanPin = !locked;
    }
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

/// <summary>A button bar (#BUTTON): shown while it has buttons, on the edge its <c>ToolbarN</c> preference names.</summary>
public sealed class ButtonBarTool(ButtonBarViewModel bar) : SessionTool(ToolIds.ButtonBarOf(bar.Number), bar.Number == 1 ? "Buttons" : $"Buttons {bar.Number}")
{
    public ButtonBarViewModel Bar { get; } = bar;
    public override ToolKind Kind => ToolKind.ButtonBar;
    public override object Content => Bar;
    public override ToolHome Home => ToolHome.ButtonBar;
    public override string MenuTitle => Bar.Number == 1 ? "Button Bar" : $"Button Bar {Bar.Number}";
}

/// <summary>The status window (#STWIN): shown while it has something to show, at the right by default.</summary>
public sealed class StatusWindowTool(StatusWindowViewModel window) : SessionTool(ToolIds.StatusWindow, "Status Window")
{
    public StatusWindowViewModel Window { get; } = window;
    public override ToolKind Kind => ToolKind.StatusWindow;
    public override object Content => Window;
    public override ToolHome Home => ToolHome.StatusWindow;
}

/// <summary>
/// The Room Properties pane (cMUD 3's dockable Room Properties: "dock the Room Properties window below the mapper"): the
/// current room and the compass. It opens docked at the right, with the map.
/// </summary>
public sealed class RoomPaneTool(RoomPaneViewModel pane) : SessionTool(ToolIds.RoomPane, "Room Properties")
{
    public RoomPaneViewModel Pane { get; } = pane;
    public override ToolKind Kind => ToolKind.RoomPane;
    public override object Content => Pane;
    public override ToolHome Home => ToolHome.Right;
}

/// <summary>
/// The Claude assistant (Tools › Claude Assistant, the package editor's Ask Claude, #CLAUDE): a conversation with Claude
/// Code about the session's settings. It opens docked at the right.
/// </summary>
public sealed class ClaudeTool(ClaudeChatViewModel chat) : SessionTool(ToolIds.Claude, "Claude")
{
    public ClaudeChatViewModel Chat { get; } = chat;
    public override ToolKind Kind => ToolKind.Claude;
    public override object Content => Chat;
    public override ToolHome Home => ToolHome.Right;
    public override string MenuTitle => "Claude Assistant";
}

/// <summary>
/// The package editor (cMUD's Package Editor: Tools › Package Editor, the toolbar's Settings, #EDITOR): the session's
/// settings editor (<see cref="SettingsEditorViewModel"/>, made when it is first opened and kept while the session is
/// open, so it opens again at once). It opens in its own window, the size of cMUD's editor, and docks, tabs, pins and
/// floats as the other tools do; the Claude pane can be docked into its window. Closing it with unsaved edits asks Save /
/// Discard / Cancel first (<see cref="ConfirmClose"/>).
/// </summary>
public sealed class EditorTool() : SessionTool(ToolIds.Editor, "Package Editor")
{
    private SettingsEditorViewModel? _editor;

    /// <summary>The session's editor (null until it is first opened; another one when the session's profile changed).</summary>
    public SettingsEditorViewModel? Editor
    {
        get => _editor;
        set
        {
            if (!SetProperty(ref _editor, value)) return;
            OnPropertyChanged(nameof(Content));
        }
    }

    public override ToolKind Kind => ToolKind.Editor;
    public override object? Content => Editor;
    public override ToolHome Home => ToolHome.Float;

    /// <summary>
    /// Whether the tool may close now (its ×, its menu's Close, its window's close button): false while the editor has
    /// unsaved edits, after asking Save / Discard / Cancel (the answer closes it). Set by the session.
    /// </summary>
    public Func<bool>? ConfirmClose { get; set; }

    public override bool OnClose() => ConfirmClose?.Invoke() ?? true;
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
