using AMud.App.Docking;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace AMud.App.Views;

/// <summary>
/// Builds the views of a session's dockables (registered in <c>App.axaml</c>'s data templates): the output document and
/// each tool kind. No reflection, so the trimmed app needs nothing extra. Dock caches each view per dockable (control
/// recycling, see <see cref="SessionView"/>), so a tool keeps its view when it moves between docks and windows.
/// </summary>
public sealed class DockViewLocator : IDataTemplate
{
    public bool Match(object? data) => data is SessionTool or OutputDocument or EditorDocument;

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
        // The package editor's panels, as they are (they keep their own data context: the editor).
        EditorDocument editor => editor.View as Control,
        _ => null,
    };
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
