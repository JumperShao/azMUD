using System.Globalization;
using AMud.App.ViewModels;
using CommunityToolkit.Mvvm.Input;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm.Controls;

namespace AMud.App.Docking;

/// <summary>The package editor's own content (the tree and the setting's panels) as the document of its dock layout.</summary>
public sealed class EditorDocument : Document
{
    public EditorDocument(object view)
    {
        View = view;
        Id = "editor";
        Title = "Settings";
        CanClose = false;
        CanFloat = false;
        CanDrag = false;
        CanPin = false;
        CanDockAsDocument = false;
        DockCapabilityOverrides = new DockCapabilityOverrides();
    }

    /// <summary>The editor's panels (the window's own controls, shown as they are).</summary>
    public object View { get; }
}

/// <summary>Where the Claude pane is in a package editor window.</summary>
public enum EditorPanePlacement
{
    Closed,
    Right,
    Bottom,
    /// <summary>Auto Hide: a tab on the window's right edge that flies out.</summary>
    Pinned,
    Floating,
}

/// <summary>
/// The package editor window's dock layout: the editor itself as the document, and the session's Claude pane as a tool
/// that docks at the right (where Ask Claude opens it) or the bottom, auto-hides at the edge, floats in its own window
/// or closes, as the session window's tools do (Dock's tool header ▾ and its pin). Where it was is remembered for the next
/// editor window (<see cref="State"/>, kept in the app preferences by the window).
/// </summary>
public sealed class EditorDockLayout
{
    private IToolDock? _dock;

    public EditorDockLayout(object editorView, ClaudeChatViewModel chat, string? state = null)
    {
        Factory = new SessionDockFactory { WindowTitle = _ => "Claude" };
        Document = new EditorDocument(editorView);
        Claude = new ClaudeTool(chat);
        Factory.CloseTool = d =>
        {
            if (d is not ClaudeTool) return false;
            Close();
            return true;
        };
        Factory.FloatToolCommand = new RelayCommand<IDockable?>(_ => Float());
        Factory.DockToolCommand = new RelayCommand<IDockable?>(_ => Dock(EditorPanePlacement.Right));
        Factory.DockToolRightCommand = new RelayCommand<IDockable?>(_ => Dock(EditorPanePlacement.Right));
        Factory.DockToolBottomCommand = new RelayCommand<IDockable?>(_ => Dock(EditorPanePlacement.Bottom));
        Factory.DockToolTopCommand = new RelayCommand<IDockable?>(_ => Dock(EditorPanePlacement.Bottom));
        Root = BuildRoot();
        Restore(state);
    }

    public SessionDockFactory Factory { get; }

    public IRootDock Root { get; }

    public EditorDocument Document { get; }

    public ClaudeTool Claude { get; }

    private IProportionalDock Main => (IProportionalDock)Root.VisibleDockables![0];

    private IRootDock BuildRoot()
    {
        var root = Factory.CreateRootDock();
        root.Id = "root";
        root.Title = "root";
        root.IsCollapsable = false;
        root.VisibleDockables = Factory.CreateList<IDockable>();
        root.Windows = Factory.CreateList<IDockWindow>();
        var main = Factory.CreateProportionalDock();
        main.Id = DockIds.Main;
        main.Orientation = Orientation.Horizontal;
        main.IsCollapsable = false;
        main.VisibleDockables = Factory.CreateList<IDockable>();
        var documents = Factory.CreateDocumentDock();
        documents.Id = DockIds.Documents;
        documents.IsCollapsable = false;
        documents.CanCreateDocument = false;
        documents.CanCloseLastDockable = false;
        documents.VisibleDockables = Factory.CreateList<IDockable>();
        documents.VisibleDockables.Add(Document);
        documents.ActiveDockable = Document;
        main.VisibleDockables.Add(documents);
        main.ActiveDockable = documents;
        root.VisibleDockables.Add(main);
        root.ActiveDockable = main;
        root.DefaultDockable = main;
        Factory.InitLayout(root);
        return root;
    }

    /// <summary>Where the pane is now.</summary>
    public EditorPanePlacement Placement
    {
        get
        {
            if (Root.RightPinnedDockables?.Contains(Claude) == true || Root.BottomPinnedDockables?.Contains(Claude) == true
                || Root.LeftPinnedDockables?.Contains(Claude) == true || Root.TopPinnedDockables?.Contains(Claude) == true)
                return EditorPanePlacement.Pinned;
            if (FloatingWindow is not null) return EditorPanePlacement.Floating;
            if (_dock is { } dock && dock.VisibleDockables?.Contains(Claude) == true)
                return dock.Alignment == Alignment.Bottom ? EditorPanePlacement.Bottom : EditorPanePlacement.Right;
            return EditorPanePlacement.Closed;
        }
    }

    private IDockWindow? FloatingWindow =>
        Root.Windows?.FirstOrDefault(w => w.Layout is { } layout && Contains(layout, Claude));

    private static bool Contains(IDock dock, IDockable target)
    {
        foreach (var child in dock.VisibleDockables ?? [])
            if (ReferenceEquals(child, target) || child is IDock sub && Contains(sub, target)) return true;
        return false;
    }

    /// <summary>
    /// Ask Claude: the pane in front, where it was last (docked at the right the first time): a closed pane opens, an
    /// Auto Hide one flies out, a floating one's window becomes the key window.
    /// </summary>
    public void Present()
    {
        switch (Placement)
        {
            case EditorPanePlacement.Closed:
                Dock(_lastDocked);
                break;
            case EditorPanePlacement.Pinned:
                Factory.PreviewPinnedDockable(Claude);
                break;
            case EditorPanePlacement.Floating:
                FloatingWindow?.SetActive();
                break;
            default:
                if (_dock is { } dock) dock.ActiveDockable = Claude;
                break;
        }
    }

    private EditorPanePlacement _lastDocked = EditorPanePlacement.Right;
    private double _proportion = 0.36;
    private (double X, double Y, double Width, double Height) _floatBounds = (double.NaN, double.NaN, 460, 640);

    /// <summary>Docks the pane at the right or the bottom of the editor.</summary>
    public void Dock(EditorPanePlacement where)
    {
        Remove();
        _lastDocked = where == EditorPanePlacement.Bottom ? EditorPanePlacement.Bottom : EditorPanePlacement.Right;
        var bottom = _lastDocked == EditorPanePlacement.Bottom;
        var dock = Factory.CreateToolDock();
        dock.Id = bottom ? DockIds.Bottom : DockIds.Right;
        dock.Title = dock.Id;
        dock.Alignment = bottom ? Alignment.Bottom : Alignment.Right;
        dock.Proportion = _proportion;
        dock.IsCollapsable = true;
        dock.VisibleDockables = Factory.CreateList<IDockable>();
        dock.Factory = Factory;
        _dock = dock;
        var main = Main;
        if (bottom != (main.Orientation == Orientation.Vertical)) main.Orientation = bottom ? Orientation.Vertical : Orientation.Horizontal;
        var dockables = main.VisibleDockables ??= Factory.CreateList<IDockable>();
        foreach (var sibling in dockables.Where(d => d is not IProportionalDockSplitter)) sibling.Proportion = 1 - _proportion;
        Factory.InsertDockable(main, Factory.CreateProportionalDockSplitter(), dockables.Count);
        Factory.InsertDockable(main, dock, dockables.Count);
        Factory.AddDockable(dock, Claude);
        dock.ActiveDockable = Claude;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The pane in its own window.</summary>
    public void Float()
    {
        if (Placement == EditorPanePlacement.Floating)
        {
            FloatingWindow?.SetActive();
            return;
        }
        Remove();
        if (Factory.CreateWindowFrom(Claude) is not { } window) return;
        if (window.Layout?.VisibleDockables?.FirstOrDefault() is IToolDock floating)
        {
            floating.Id = "";
            floating.GripMode = GripMode.Visible;
        }
        window.X = _floatBounds.X;
        window.Y = _floatBounds.Y;
        window.Width = _floatBounds.Width;
        window.Height = _floatBounds.Height;
        Factory.AddWindow(Root, window);
        window.Present(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Auto Hide: a tab at the editor's right edge.</summary>
    public void Pin()
    {
        if (Placement is EditorPanePlacement.Closed or EditorPanePlacement.Floating) Dock(EditorPanePlacement.Right);
        if (Placement != EditorPanePlacement.Pinned) Factory.PinDockable(Claude);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Closes the pane (the conversation stays: Ask Claude shows it again).</summary>
    public void Close()
    {
        Remove();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Remove()
    {
        Remember();
        if (Placement == EditorPanePlacement.Pinned) Factory.UnpinDockable(Claude);
        if (FloatingWindow is { } window)
        {
            window.Save();
            Factory.RemoveDockable(Claude, true);
            if (Root.Windows?.Contains(window) == true) Factory.RemoveWindow(window);
        }
        if (_dock is { } dock && dock.Owner is IProportionalDock main)
        {
            // The dock goes before it is empty, then the splitter beside it.
            Factory.RemoveDockable(dock, true);
            var dockables = main.VisibleDockables ?? [];
            foreach (var splitter in dockables.OfType<IProportionalDockSplitter>().ToList())
                if (dockables.IndexOf(splitter) == dockables.Count - 1 || dockables.Count <= 2)
                    Factory.RemoveDockable(splitter, false);
            foreach (var sibling in dockables) sibling.Proportion = double.NaN;
        }
        else if (Claude.Owner is IDock owner) Factory.RemoveDockable(Claude, true);
        _dock = null;
    }

    /// <summary>The pane's size and the floating window's place, kept for the next time it opens.</summary>
    private void Remember()
    {
        if (_dock is { } dock && double.IsFinite(dock.Proportion) && dock.Proportion is > 0.1 and < 0.9) _proportion = dock.Proportion;
        if (FloatingWindow is { } window)
        {
            window.Save();
            if (window.Width > 100 && window.Height > 100) _floatBounds = (window.X, window.Y, window.Width, window.Height);
        }
    }

    /// <summary>The pane was moved, closed, floated or pinned (the window saves <see cref="State"/>).</summary>
    public event EventHandler? Changed;

    /// <summary>Where the pane is, its share of the window and its floating bounds, as text for the preferences.</summary>
    public string State
    {
        get
        {
            Remember();
            var placement = Placement;
            var c = CultureInfo.InvariantCulture;
            return string.Join(';', placement.ToString(), _lastDocked.ToString(), _proportion.ToString("0.###", c),
                string.Join(',', new[] { _floatBounds.X, _floatBounds.Y, _floatBounds.Width, _floatBounds.Height }.Select(v => v.ToString("0.#", c))));
        }
    }

    private void Restore(string? state)
    {
        var parts = (state ?? "").Split(';');
        var c = CultureInfo.InvariantCulture;
        if (parts.Length > 1 && Enum.TryParse<EditorPanePlacement>(parts[1], out var docked)) _lastDocked = docked;
        if (parts.Length > 2 && double.TryParse(parts[2], NumberStyles.Float, c, out var proportion) && proportion is > 0.1 and < 0.9) _proportion = proportion;
        if (parts.Length > 3 && parts[3].Split(',') is [var x, var y, var w, var h]
            && double.TryParse(w, NumberStyles.Float, c, out var width) && double.TryParse(h, NumberStyles.Float, c, out var height) && width > 100 && height > 100)
            _floatBounds = (double.TryParse(x, NumberStyles.Float, c, out var px) ? px : double.NaN, double.TryParse(y, NumberStyles.Float, c, out var py) ? py : double.NaN, width, height);
        // Open as it was when the last editor window closed (closed: only Ask Claude opens it).
        if (parts.Length > 0 && Enum.TryParse<EditorPanePlacement>(parts[0], out var placement))
            switch (placement)
            {
                case EditorPanePlacement.Right or EditorPanePlacement.Bottom: Dock(placement); break;
                case EditorPanePlacement.Pinned: Dock(_lastDocked); Factory.PinDockable(Claude); break;
            }
    }
}
