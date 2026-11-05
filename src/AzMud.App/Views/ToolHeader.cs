using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>
/// A pane's own header row that becomes part of its floating window's title bar on macOS, as the package editor's
/// toolbar is its window's title bar: a pane opts in by naming its header (<see cref="HeaderProperty"/>, the Claude
/// pane's conversation and buttons row), and while the pane is the tool of a header that is its
/// <see cref="ToolHostWindow"/>'s title bar (<c>windowTitleBar</c>, Styles/Dock.axaml) the row moves into that header,
/// between the traffic lights and the Stay on Top pin and ▾, in place of the tool's title. One row instead of two.
/// </summary>
/// <remarks>
/// <para>
/// The row is moved, not copied: it leaves the pane and is the header's (slot <c>PART_ToolHeaderSlot</c>, added to every
/// tool header's title row) until the header stops being a title bar, the pane leaves that header (docked again, another
/// tool made active), the window closes, or the pane is shown anywhere else; then it goes back to its place in the pane.
/// While it is in the header its data context is the pane's, and its class <c>inToolHeader</c> fits it to the title bar.
/// Its empty parts still drag the window (Dock's <see cref="HostWindow"/> drags from anywhere on the header but its
/// buttons), and a double-click there zooms it (<see cref="ToolHostWindow"/>).
/// </para>
/// Docked in the main window, and on Windows and Linux (the system title bar), the pane keeps its own row.
/// </remarks>
public static class ToolHeader
{
    /// <summary>The pane's header row (a child of a panel in the pane) that may join its floating window's title bar.</summary>
    public static readonly AttachedProperty<Control?> HeaderProperty =
        AvaloniaProperty.RegisterAttached<Control, Control?>("Header", typeof(ToolHeader));

    /// <summary>Where a moved header row came from: its pane, the panel and the place in it.</summary>
    private sealed record Home(Control Pane, Panel Parent, int Index, IDisposable DataContext);

    private static readonly AttachedProperty<Home?> HomeProperty =
        AvaloniaProperty.RegisterAttached<Control, Home?>("Home", typeof(ToolHeader));

    /// <summary>A tool header's slot for a pane's row, its title (hidden while the slot holds a row) and its content.</summary>
    private sealed record Parts(Border Slot, Panel Title, Control Content);

    private static readonly AttachedProperty<Parts?> PartsProperty =
        AvaloniaProperty.RegisterAttached<ToolChromeControl, Parts?>("Parts", typeof(ToolHeader));

    public const string SlotName = "PART_ToolHeaderSlot";
    public const string LiftedClass = "inToolHeader";

    static ToolHeader()
    {
        // A pane shown anywhere but under the header that holds its row takes the row back (its floating window hidden
        // for another tab and the pane docked in the main window, say).
        HeaderProperty.Changed.AddClassHandler<Control>((pane, _) =>
        {
            pane.AttachedToVisualTree -= OnPaneAttached;
            pane.AttachedToVisualTree += OnPaneAttached;
        });
    }

    public static Control? GetHeader(Control pane) => pane.GetValue(HeaderProperty);

    public static void SetHeader(Control pane, Control? header) => pane.SetValue(HeaderProperty, header);

    /// <summary>The header's slot of a tool header, or null (a header from before its template).</summary>
    internal static Border? SlotOf(ToolChromeControl chrome) => chrome.GetValue(PartsProperty)?.Slot;

    /// <summary>The header row is in a tool header, out of its pane (tests).</summary>
    internal static bool IsLifted(Control header) => header.GetValue(HomeProperty) is not null;

    /// <summary>
    /// Adds the slot to a tool header's title row (once), beside the tool's title: the column the title is centred in,
    /// empty until a pane's row moves in.
    /// </summary>
    internal static void AddSlot(ToolChromeControl chrome, INameScope names)
    {
        if (names.Find<TextBlock>("PART_Title") is not { Parent: Panel { Parent: Grid row } title }) return;
        if (names.Find<Control>("PART_ContentPresenter") is not { } content) return;
        if (row.Children.OfType<Border>().Any(b => b.Name == SlotName)) return;
        var slot = new Border { Name = SlotName, IsVisible = false };
        chrome.SetValue(PartsProperty, new Parts(slot, title, content));
        Grid.SetColumn(slot, Grid.GetColumn(title));
        Grid.SetColumnSpan(slot, Grid.GetColumnSpan(title));
        row.Children.Insert(row.Children.IndexOf(title), slot);
        slot.DetachedFromVisualTree += (_, _) =>
        {
            // The header (its window) went away: the row goes back to its pane, after the detach is over.
            if (slot.Child is { } header) Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(slot.Child, header) && TopLevel.GetTopLevel(slot) is null) Restore(header);
            });
        };
    }

    /// <summary>
    /// Brings a tool header up to date: while it is a window's title bar it holds the row of the pane it shows (when that
    /// pane has one), and otherwise none; the tool's title shows while it holds no row.
    /// </summary>
    internal static void Update(ToolChromeControl chrome, bool titleBar)
    {
        if (chrome.GetValue(PartsProperty) is not { Slot: var slot, Title: var title } parts) return;
        var wanted = titleBar ? HeaderShownIn(parts.Content) : null;
        if (!ReferenceEquals(slot.Child, wanted))
        {
            if (slot.Child is { } lifted) Restore(lifted);
            if (wanted is not null) Lift(wanted, slot);
        }
        var holds = slot.Child is { IsVisible: true };
        if (slot.IsVisible != holds) slot.IsVisible = holds;
        if (title.IsVisible == holds) title.IsVisible = !holds;
    }

    /// <summary>The header row of the pane the tool header shows (the first pane under it that has one), or null.</summary>
    private static Control? HeaderShownIn(Control content)
    {
        // The pane is a few levels down (ToolControl, its DockableControl and presenters: 7 in Dock 12.1); panes' own
        // content (a UserControl's) is not searched.
        var pending = new Queue<(Visual Visual, int Depth)>([(content, 0)]);
        while (pending.TryDequeue(out var next))
        {
            if (next.Visual is Control control && GetHeader(control) is { } header) return header;
            if (next.Depth >= 10 || next.Visual is UserControl) continue;
            foreach (var child in next.Visual.GetVisualChildren()) pending.Enqueue((child, next.Depth + 1));
        }
        return null;
    }

    private static void Lift(Control header, Border slot)
    {
        if (header.Parent is not Panel parent) return;
        var pane = parent.GetSelfAndLogicalAncestors().OfType<Control>().FirstOrDefault(c => ReferenceEquals(GetHeader(c), header));
        if (pane is null) return;
        var index = parent.Children.IndexOf(header);
        parent.Children.RemoveAt(index);
        var dataContext = header.Bind(StyledElement.DataContextProperty, pane.GetObservable(StyledElement.DataContextProperty));
        header.SetValue(HomeProperty, new Home(pane, parent, index, dataContext));
        header.Classes.Add(LiftedClass);
        slot.Child = header;
    }

    /// <summary>Puts a moved header row back in its pane, where it was.</summary>
    private static void Restore(Control header)
    {
        if (header.GetValue(HomeProperty) is not { } home) return;
        if (header.Parent is Border slot && ReferenceEquals(slot.Child, header))
        {
            slot.Child = null;
            slot.IsVisible = false;
        }
        header.ClearValue(HomeProperty);
        header.Classes.Remove(LiftedClass);
        home.DataContext.Dispose();
        header.ClearValue(StyledElement.DataContextProperty);
        home.Parent.Children.Insert(Math.Min(home.Index, home.Parent.Children.Count), header);
    }

    private static void OnPaneAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is not Control pane || GetHeader(pane) is not { } header || header.GetValue(HomeProperty) is null) return;
        var chrome = header.FindAncestorOfType<ToolChromeControl>();
        if (chrome is null || !pane.GetVisualAncestors().Contains(chrome)) Restore(header);
    }
}
