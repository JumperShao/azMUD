using System.Collections.ObjectModel;
using AzMud.Core.Model;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>A node's draft as Undo keeps it: a copy of the draft (null: no draft) and what the draft started from.</summary>
internal readonly record struct DraftState(SettingItem? Draft, string? BaseFingerprint);

/// <summary>
/// The package editor's Undo and Redo (Edit › Undo ⌘Z, Redo ⇧⌘Z). They work on the unsaved edits only, so Save still
/// commits and Revert still throws everything away: each step is the editor as it was before one edit — the tree (which
/// setting is where, the new, moved and deleted ones) and the nodes' drafts — and Undo puts it back, Redo the state
/// Undo left. Steps: New (a setting, class, window or module), Delete, Cut, Move Up/Down, a drag (move or copy) and the
/// tree menu's Copy to / Move to, Paste
/// and Import XML (all their settings, one step), and each change of a setting's field; typing into one field is one
/// step until another field, another setting or another edit comes. Undo works across selection changes: it selects the
/// setting it changed. Save and Revert clear both stacks (cMUD's help documents no undo for settings, only a text
/// box's Ctrl-Z, so azMUD keeps none past what was committed), and so do the package operations that act at once
/// (Load, Unload, reorder packages). Changes made outside the editor meanwhile are kept: the tree is reconciled
/// with the live settings after each Undo and Redo.
/// </summary>
public sealed partial class SettingsEditorViewModel
{
    /// <summary>The most steps kept; the oldest go first.</summary>
    internal const int UndoLimit = 200;

    private readonly List<UndoStep> _undo = [];
    private readonly Stack<UndoStep> _redo = new();
    private (SettingNodeViewModel Node, string Field)? _typing;
    private int _undoGroup;
    private bool _restoring;

    private sealed record UndoStep(string Description, EditorState State, SettingNodeViewModel? Node);

    /// <summary>The tree, the nodes' flags and drafts, and the sets Save applies, at one moment.</summary>
    private sealed class EditorState
    {
        public required List<SettingNodeViewModel> Roots { get; init; }
        public Dictionary<ClassNodeViewModel, List<SettingNodeViewModel>> Children { get; } = new(ReferenceEqualityComparer.Instance);
        public List<(SettingNodeViewModel Node, ClassNodeViewModel? Parent, bool IsNew, bool IsMoved, DraftState Draft)> Nodes { get; } = [];
        public required HashSet<SettingItem> Deleted { get; init; }
        public required HashSet<ClassFolder> OrderEdited { get; init; }
        public required HashSet<ClassFolder> Touched { get; init; }
        public required bool StructureDirty { get; init; }
        public required SettingNodeViewModel? Selected { get; init; }
    }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>"Undo Delete", "Undo Name"… (the toolbar's tooltip), or "Undo".</summary>
    public string UndoText => _undo.Count > 0 ? $"Undo {_undo[^1].Description}" : "Undo";

    public string RedoText => _redo.Count > 0 ? $"Redo {_redo.Peek().Description}" : "Redo";

    /// <summary>Undo steps kept (tests).</summary>
    internal int UndoCount => _undo.Count;

    /// <summary>Edit › Undo: the editor as it was before the last edit.</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    public void Undo()
    {
        if (_undo.Count == 0) return;
        var step = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Push(step with { State = Capture() });
        Restore(step.State, step.Node);
        StatusText = $"Undone: {step.Description}.";
    }

    /// <summary>Edit › Redo: the edit Undo took back.</summary>
    [RelayCommand(CanExecute = nameof(CanRedo))]
    public void Redo()
    {
        if (_redo.Count == 0) return;
        var step = _redo.Pop();
        _undo.Add(step with { State = Capture() });
        Restore(step.State, step.Node);
        StatusText = $"Redone: {step.Description}.";
    }

    /// <summary>Forgets every step (Save, Revert, a package loaded or unloaded).</summary>
    internal void ClearUndo()
    {
        _undo.Clear();
        _redo.Clear();
        _typing = null;
        OnUndoChanged();
    }

    /// <summary>The field being typed into is left (its text box lost the focus): the next typing is a step of its own.</summary>
    public void EndTyping() => _typing = null;

    /// <summary>Before a change to the tree (new, delete, move, copy, paste): records the editor as it is.</summary>
    private void RecordStructure(string description)
    {
        if (_restoring || _undoGroup > 0) return;
        Push(new UndoStep(description, Capture(), null));
        _typing = null;
    }

    /// <summary>
    /// Several changes to the tree as one step (Paste, Import XML: every setting added): records once, and the edits
    /// inside record nothing until the scope is disposed.
    /// </summary>
    private UndoScope UndoGroup(string description)
    {
        RecordStructure(description);
        _undoGroup++;
        return new UndoScope(this);
    }

    internal readonly struct UndoScope(SettingsEditorViewModel owner) : IDisposable
    {
        public void Dispose() => owner._undoGroup--;
    }

    /// <summary>One undo step for a folder toggle that also changes every folder below it.</summary>
    internal UndoScope GroupFolderToggle() => UndoGroup("Enabled");

    /// <summary>
    /// Before a field of <paramref name="node"/> changes (<see cref="SettingNodeViewModel.BeforeEdit"/>): records the
    /// editor as it is, unless the same text field of the same setting is still being typed into (one step per field change).
    /// </summary>
    internal void RecordFieldEdit(SettingNodeViewModel node, string field, bool typing)
    {
        if (_restoring || _undoGroup > 0) return;
        if (typing && _typing is { } t && ReferenceEquals(t.Node, node) && t.Field == field && _undo.Count > 0) return;
        Push(new UndoStep(FieldName(field), Capture(), node));
        _typing = typing ? (node, field) : null;
    }

    private void Push(UndoStep step)
    {
        _undo.Add(step);
        if (_undo.Count > UndoLimit) _undo.RemoveAt(0);
        _redo.Clear();
        OnUndoChanged();
    }

    private void OnUndoChanged()
    {
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(UndoText));
        OnPropertyChanged(nameof(RedoText));
    }

    /// <summary>"OffCaption" → "Off Caption"; the XML tab's and the wizards' whole-setting edits are "Edit".</summary>
    private static string FieldName(string field)
    {
        if (field.Length == 0 || field == "content") return "Edit";
        var text = new System.Text.StringBuilder();
        foreach (var c in field)
        {
            if (char.IsUpper(c) && text.Length > 0 && text[^1] != ' ') text.Append(' ');
            text.Append(text.Length == 0 ? char.ToUpperInvariant(c) : c);
        }
        return text.ToString().Replace("Text", "").Trim();
    }

    private EditorState Capture()
    {
        var state = new EditorState
        {
            Roots = [.. Nodes],
            Deleted = new HashSet<SettingItem>(_deleted, ReferenceEqualityComparer.Instance),
            OrderEdited = new HashSet<ClassFolder>(_orderEdited, ReferenceEqualityComparer.Instance),
            Touched = new HashSet<ClassFolder>(_touchedPackages, ReferenceEqualityComparer.Instance),
            StructureDirty = _structureDirty,
            Selected = Selected,
        };
        foreach (var n in AllNodes())
        {
            state.Nodes.Add((n, n.Parent, n.IsNew, n.IsMoved, n.CaptureDraft()));
            if (n is ClassNodeViewModel c) state.Children[c] = [.. c.Children];
        }
        return state;
    }

    /// <summary>
    /// Puts the editor back to <paramref name="state"/>, reconciles the tree with the live settings (what scripts changed
    /// meanwhile stays) and selects <paramref name="node"/> (a field's step), else the selection of that moment.
    /// </summary>
    private void Restore(EditorState state, SettingNodeViewModel? node)
    {
        _restoring = true;
        try
        {
            SetXmlEdited(false);
            // Out of every list first, so that no node is in two classes while the lists are put in order.
            RemoveUnwanted(Nodes, state.Roots);
            foreach (var (c, children) in state.Children) RemoveUnwanted(c.Children, children);
            Reorder(Nodes, state.Roots);
            foreach (var (c, children) in state.Children) Reorder(c.Children, children);
            _map.Clear();
            foreach (var (n, parent, isNew, isMoved, draft) in state.Nodes)
            {
                var moved = !ReferenceEquals(n.Parent, parent);
                n.Parent = parent;
                n.IsNew = isNew;
                n.IsMoved = isMoved;
                n.RestoreDraft(draft);
                if (moved)
                {
                    n.RefreshGreyed();
                    n.NotifyClassPath();
                }
                _map[n.Model] = n;
            }
            _modified.Clear();
            foreach (var (n, _, _, _, _) in state.Nodes)
                if (n.IsModified) _modified.Add(n);
            Replace(_deleted, state.Deleted);
            Replace(_orderEdited, state.OrderEdited);
            Replace(_touchedPackages, state.Touched);
            foreach (var n in _modified) TouchPackage(n);
            _structureDirty = state.StructureDirty;
            foreach (var c in state.Children.Keys) c.ChildrenChanged();
        }
        finally
        {
            _restoring = false;
            _typing = null;
        }
        RefreshPackages();
        Sync();
        var select = node ?? state.Selected;
        if (select is not null && ReferenceEquals(NodeOf(select.Model), select)) SelectItem(select.Model);
        else if (Selected is null || !ReferenceEquals(NodeOf(Selected.Model), Selected)) Selected = FirstVisible();
        OnUndoChanged();
    }

    private static void Replace<T>(HashSet<T> set, HashSet<T> from)
    {
        set.Clear();
        set.UnionWith(from);
    }

    /// <summary>Makes <paramref name="list"/> hold <paramref name="target"/> in order, moving rather than resetting (the tree keeps its items).</summary>
    private static void Reorder(ObservableCollection<SettingNodeViewModel> list, IReadOnlyList<SettingNodeViewModel> target)
    {
        if (list.SequenceEqual(target)) return;
        RemoveUnwanted(list, target);
        for (var i = 0; i < target.Count; i++)
        {
            if (i < list.Count && ReferenceEquals(list[i], target[i])) continue;
            var at = list.IndexOf(target[i]);
            if (at >= 0) list.Move(at, i);
            else list.Insert(i, target[i]);
        }
    }

    private static void RemoveUnwanted(ObservableCollection<SettingNodeViewModel> list, IReadOnlyList<SettingNodeViewModel> target)
    {
        var wanted = new HashSet<SettingNodeViewModel>(target, ReferenceEqualityComparer.Instance);
        for (var i = list.Count - 1; i >= 0; i--)
            if (!wanted.Contains(list[i])) list.RemoveAt(i);
    }
}
