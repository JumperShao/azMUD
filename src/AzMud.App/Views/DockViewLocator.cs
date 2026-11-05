using AzMud.App.Docking;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace AzMud.App.Views;

/// <summary>
/// Builds the views of a session's dockables (registered in <c>App.axaml</c>'s data templates): the output document and
/// each tool kind. No reflection, so the trimmed app needs nothing extra. Dock caches each view per dockable (control
/// recycling, see <see cref="SessionView"/>), so a tool keeps its view when it moves between docks and windows.
/// </summary>
public sealed class DockViewLocator : IDataTemplate
{
    public bool Match(object? data) => data is SessionTool or OutputDocument;

    public Control? Build(object? data) => data switch
    {
        OutputDocument document => new OutputDocumentView { DataContext = document.Session },
        MapTool map => new MapPanel { DataContext = map.Mapper },
        NamedWindowTool window => new NamedWindowView { DataContext = window.Window },
        StatusStripTool strip => new StatusStripView { DataContext = strip.Strip },
        ButtonBarTool buttons => new ButtonBarView { DataContext = buttons.Bar },
        StatusWindowTool window => new StatusWindowView { DataContext = window.Window },
        DebuggerTool debugger => new DebuggerView { DataContext = debugger.Debugger },
        RoomPaneTool pane => new RoomPaneView { DataContext = pane.Pane },
        ClaudeTool claude => new ClaudeChatView { DataContext = claude.Chat },
        EditorTool editor => EditorShell(editor),
        _ => null,
    };

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<EditorTool, SettingsEditorView> EditorViews = new();

    /// <summary>
    /// The package editor's pane in a shell of its own: the pane is made once per tool and moves into each new shell (its
    /// tool floated, docked, closed and opened again), keeping its tree, its panels and its scroll positions, and not
    /// built again (with a large profile that takes a while). Dock's view cache cannot do this for it: it cannot take a
    /// view out of the deferred presenter it was shown in once that presenter's window or dock has gone.
    /// </summary>
    private static Decorator EditorShell(EditorTool tool)
    {
        var view = EditorViews.GetValue(tool, EditorView);
        if (view.Parent is Decorator old) old.Child = null;
        return new Decorator { Child = view };
    }

    /// <summary>The package editor's pane, showing the session's editor (another one when the session's profile changed).</summary>
    private static SettingsEditorView EditorView(EditorTool tool)
    {
        var view = new SettingsEditorView { ProvidesDialogs = true, DataContext = tool.Editor };
        tool.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EditorTool.Editor)) view.DataContext = tool.Editor;
        };
        return view;
    }
}

/// <summary>Converters for the dock styles (<c>Styles/Dock.axaml</c>).</summary>
public static class DockConverters
{
    /// <summary>True for a count above one (the document tabs show only then).</summary>
    public static Avalonia.Data.Converters.FuncValueConverter<int, bool> MoreThanOne { get; } = new(count => count > 1);

    /// <summary>The dock (the first value) while it shows a tool (the second value is its active tool), else null.</summary>
    public static Avalonia.Data.Converters.FuncMultiValueConverter<object?, object?> DockWithActiveTool { get; } =
        new(values =>
        {
            var list = values.ToList();
            return list.Count == 2 && list[1] is Dock.Model.Core.IDockable ? list[0] : null;
        });
}
