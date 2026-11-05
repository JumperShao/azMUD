using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Threading;

namespace AzMud.App.ViewModels;

/// <summary>
/// The package editor's tree as the flat list of rows the window shows (a virtualizing list, so only the rows on screen
/// are built: a tree control makes a container for every visible node, which took a second or more with a few hundred
/// settings). The rows are <see cref="SettingsEditorViewModel.TreeRoots"/> depth first, a class's
/// <see cref="SettingNodeViewModel.TreeChildren"/> following it while it is <see cref="SettingNodeViewModel.IsExpanded"/>,
/// without the nodes that are not <see cref="SettingNodeViewModel.IsVisibleInTree"/> (and what is inside them). Each
/// row's <see cref="SettingNodeViewModel.TreeDepth"/> (its indent) and <see cref="SettingNodeViewModel.HasTreeChildren"/>
/// (its expander) are set as it is listed.
/// <para>
/// Anything that changes the rows (expanding, filtering, the package tab, the class selector, sorting, settings added,
/// deleted or moved) calls <see cref="Invalidate"/>; the rows are worked out again once, on the dispatcher, however many
/// changes came in (a filter changes every node), or at once with <see cref="Refresh"/>. The list changes by the rows
/// that differ (a class expanding inserts its rows), so the rows on screen keep their containers and the list its scroll
/// position; a large change (a new search) replaces the list in one go.
/// </para>
/// </summary>
public sealed class SettingTreeRows
{
    /// <summary>More inserted and removed rows than this: the list is replaced in one go (a reset) rather than row by row.</summary>
    private const int ResetThreshold = 400;

    private readonly SettingsEditorViewModel _owner;
    private bool _dirty = true;
    private bool _posted;

    internal SettingTreeRows(SettingsEditorViewModel owner)
    {
        _owner = owner;
        Refresh();
    }

    /// <summary>The rows, top to bottom.</summary>
    public RowCollection Rows { get; } = [];

    /// <summary>The rows were worked out again (the window selects the selection's row again: it may have come back).</summary>
    public event EventHandler? Refreshed;

    /// <summary>Something the rows depend on changed: they are worked out again on the dispatcher.</summary>
    internal void Invalidate()
    {
        _dirty = true;
        if (_posted) return;
        _posted = true;
        Dispatcher.UIThread.Post(() =>
        {
            _posted = false;
            Refresh();
        });
    }

    /// <summary>Works the rows out now if anything changed since they last were.</summary>
    public void Refresh()
    {
        // Asked again while the list is changing (a handler of its changes): the change under way finishes first, and the
        // rows are worked out again after it.
        if (_applying)
        {
            if (_dirty) Invalidate();
            return;
        }
        if (!_dirty) return;
        _dirty = false;
        var rows = new List<SettingNodeViewModel>(Math.Max(16, Rows.Count));
        Add(_owner.TreeRoots, 0, rows);
        _applying = true;
        try { Apply(rows); }
        finally { _applying = false; }
        Refreshed?.Invoke(this, EventArgs.Empty);
    }

    private bool _applying;

    private static void Add(IEnumerable<SettingNodeViewModel> nodes, int depth, List<SettingNodeViewModel> rows)
    {
        foreach (var node in nodes)
        {
            if (!node.IsVisibleInTree) continue;
            node.TreeDepth = depth;
            var children = node.TreeChildren;
            node.HasTreeChildren = children is not null && children.Any(c => c.IsVisibleInTree);
            rows.Add(node);
            if (node.IsExpanded && node.HasTreeChildren) Add(children!, depth + 1, rows);
        }
    }

    /// <summary>Changes <see cref="Rows"/> into <paramref name="rows"/>: the run of rows between the same first and last ones.</summary>
    private void Apply(List<SettingNodeViewModel> rows)
    {
        var old = Rows;
        var prefix = 0;
        while (prefix < old.Count && prefix < rows.Count && ReferenceEquals(old[prefix], rows[prefix])) prefix++;
        var suffix = 0;
        while (suffix < old.Count - prefix && suffix < rows.Count - prefix
               && ReferenceEquals(old[old.Count - 1 - suffix], rows[rows.Count - 1 - suffix])) suffix++;
        var removed = old.Count - prefix - suffix;
        var inserted = rows.Count - prefix - suffix;
        if (removed == 0 && inserted == 0) return;
        if (removed + inserted > ResetThreshold)
        {
            old.ResetTo(rows);
            return;
        }
        for (var i = removed - 1; i >= 0; i--) old.RemoveAt(prefix + i);
        for (var i = 0; i < inserted; i++) old.Insert(prefix + i, rows[prefix + i]);
    }

    /// <summary>The rows: an observable list that can also be replaced in one go.</summary>
    public sealed class RowCollection : ObservableCollection<SettingNodeViewModel>
    {
        internal void ResetTo(IReadOnlyList<SettingNodeViewModel> rows)
        {
            CheckReentrancy();
            Items.Clear();
            foreach (var row in rows) Items.Add(row);
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }
}
