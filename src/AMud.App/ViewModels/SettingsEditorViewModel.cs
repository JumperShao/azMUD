using System.Collections.ObjectModel;
using AMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// cMUD "Package Editor"-style editor for a profile's settings tree. Edits apply to the live model immediately;
/// <paramref name="changed"/> is invoked for each edit (→ session.NotifySettingsChanged) and <paramref name="save"/>
/// persists the profile.
/// </summary>
public sealed partial class SettingsEditorViewModel : ViewModelBase
{
    private readonly Action<SettingItem?> _changed;
    private readonly Action _save;

    public SettingsEditorViewModel(Profile profile, Action<SettingItem?> changed, Action save)
    {
        Profile = profile;
        _changed = changed;
        _save = save;
        Nodes = new ObservableCollection<SettingNodeViewModel>(profile.Root.Children.Select(c => SettingNodeViewModel.Create(c, this)));
        foreach (var n in Nodes.OfType<ClassNodeViewModel>()) n.IsExpanded = true;
        Selected = Nodes.FirstOrDefault(n => n.IsShownInTree);
    }

    /// <summary>
    /// Brings the tree up to date with the profile after changes made outside the editor (#ALIAS, #TRIGGER, #VAR, Lua,
    /// imports): adds, removes and reorders nodes, keeping existing nodes (and so selection and expansion).
    /// </summary>
    public void Sync()
    {
        Reconcile(Nodes, Profile.Root.Children, null);
        if (Selected is { } selected && FindNode(Nodes, selected.Model) is null)
            Selected = Nodes.FirstOrDefault(n => n.IsShownInTree);
    }

    private void Reconcile(ObservableCollection<SettingNodeViewModel> nodes, IReadOnlyList<SettingItem> items, ClassNodeViewModel? parent)
    {
        var existing = new Dictionary<object, SettingNodeViewModel>(ReferenceEqualityComparer.Instance);
        foreach (var node in nodes) existing[node.Model] = node;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (!existing.TryGetValue(item, out var node))
            {
                node = SettingNodeViewModel.Create(item, this);
                node.Parent = parent;
                nodes.Insert(Math.Min(i, nodes.Count), node);
                continue;
            }
            var index = nodes.IndexOf(node);
            if (index != i) nodes.Move(index, i);
            node.RefreshFromModel(all: !ReferenceEquals(node, Selected));
            if (node is ClassNodeViewModel folder) Reconcile(folder.Children, folder.Folder.Children, folder);
        }
        while (nodes.Count > items.Count) nodes.RemoveAt(nodes.Count - 1);
        parent?.RefreshFromModel(all: false);
    }

    /// <summary>Show classes with the cMUD <c>hidden</c> option (and their contents) in the tree.</summary>
    [ObservableProperty] public partial bool ShowHidden { get; set; }

    partial void OnShowHiddenChanged(bool value)
    {
        foreach (var node in Nodes) node.RefreshShown();
        if (!value && Selected is { } selected && !IsShown(selected)) Selected = Nodes.FirstOrDefault(n => n.IsShownInTree);
    }

    /// <summary>
    /// Selects the node of <paramref name="item"/> (#EDITOR), expanding its classes and showing hidden classes if it is
    /// in one. False when the item is not in the tree.
    /// </summary>
    public bool SelectItem(SettingItem item)
    {
        var node = FindNode(Nodes, item);
        if (node is null) return false;
        if (!IsShown(node)) ShowHidden = true;
        for (var p = node.Parent; p is not null; p = p.Parent) p.IsExpanded = true;
        Selected = node;
        return true;
    }

    private static SettingNodeViewModel? FindNode(IEnumerable<SettingNodeViewModel> nodes, SettingItem item)
    {
        foreach (var n in nodes)
        {
            if (ReferenceEquals(n.Model, item)) return n;
            if (n.Children is { } children && FindNode(children, item) is { } found) return found;
        }
        return null;
    }

    /// <summary>The node and all its parents are shown in the tree.</summary>
    public static bool IsShown(SettingNodeViewModel node)
    {
        for (SettingNodeViewModel? n = node; n is not null; n = n.Parent)
            if (!n.IsShownInTree) return false;
        return true;
    }

    public Profile Profile { get; }

    public string Title => $"Settings — {Profile.Name}{(IsDirty ? " (unsaved)" : "")}";

    public ObservableCollection<SettingNodeViewModel> Nodes { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand), nameof(MoveUpCommand), nameof(MoveDownCommand))]
    public partial SettingNodeViewModel? Selected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial bool IsDirty { get; set; }

    public string Summary
    {
        get
        {
            var all = Profile.Root.Descendants().ToList();
            return $"{all.Count(i => i.Kind != SettingKind.Class)} settings in {all.Count(i => i.Kind == SettingKind.Class)} classes";
        }
    }

    internal void OnItemEdited(SettingNodeViewModel node)
    {
        IsDirty = true;
        _changed(node.Model);
    }

    [RelayCommand]
    private void Add(SettingKind kind)
    {
        var parentNode = Selected as ClassNodeViewModel ?? Selected?.Parent;
        var folder = parentNode?.Folder ?? Profile.Root;
        var siblings = parentNode?.Children ?? Nodes;

        SettingItem item = kind switch
        {
            SettingKind.Class => new ClassFolder { Name = "New class" },
            SettingKind.Alias => new Alias { Name = "newalias" },
            SettingKind.Trigger => new Trigger { Pattern = "some text" },
            SettingKind.Variable => new Variable { Name = "newvar" },
            SettingKind.Alarm => new Alarm { TimeSpec = "*60" },
            SettingKind.Macro => new Macro { Key = "F12" },
            SettingKind.Button => new Button { Caption = "Button" },
            SettingKind.Event => new EventSetting { EventName = "onConnect" },
            SettingKind.Path => new PathSetting { Name = "newpath" },
            SettingKind.Gauge => new Gauge { Caption = "Gauge" },
            SettingKind.StatusBar => new StatusBarItem { Name = "status" },
            SettingKind.Function => new FunctionSetting { Name = "newfunc" },
            SettingKind.Menu => new MenuItem { Caption = "New menu item" },
            SettingKind.TabWord => new TabWord { Name = "newword" },
            SettingKind.Direction => new DirectionSetting { Character = "x" },
            SettingKind.Location => new LocationSetting { Name = "newlocation" },
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        // Insert after the selected leaf, else append to the class.
        var index = Selected is not null && Selected is not ClassNodeViewModel && Selected.Parent == parentNode
            ? siblings.IndexOf(Selected) + 1
            : siblings.Count;
        folder.Insert(index, item);
        var node = SettingNodeViewModel.Create(item, this);
        node.Parent = parentNode;
        siblings.Insert(index, node);
        if (parentNode is not null)
        {
            parentNode.IsExpanded = true;
            parentNode.ChildrenChanged();
        }
        Selected = node;
        Touched(item);
    }

    private bool HasSelection() => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Delete()
    {
        if (Selected is not { } node) return;
        var siblings = node.Parent?.Children ?? Nodes;
        var folder = node.Parent?.Folder ?? Profile.Root;
        var index = siblings.IndexOf(node);
        folder.Remove(node.Model);
        siblings.Remove(node);
        node.Parent?.ChildrenChanged();
        Selected = siblings.Count > 0 ? siblings[Math.Min(index, siblings.Count - 1)] : node.Parent;
        Touched(null);
    }

    private bool CanMoveUp() => Selected is { } n && (n.Parent?.Children ?? Nodes).IndexOf(n) > 0;
    private bool CanMoveDown() => Selected is { } n && (n.Parent?.Children ?? Nodes) is var s && s.IndexOf(n) < s.Count - 1;

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => Move(-1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => Move(+1);

    [RelayCommand]
    private void Save()
    {
        _save();
        IsDirty = false;
    }

    private void Move(int delta)
    {
        if (Selected is not { } node) return;
        var siblings = node.Parent?.Children ?? Nodes;
        var folder = node.Parent?.Folder ?? Profile.Root;
        var index = siblings.IndexOf(node);
        var target = index + delta;
        if (target < 0 || target >= siblings.Count) return;
        folder.Remove(node.Model);
        folder.Insert(target, node.Model);
        siblings.Move(index, target);
        Selected = node;
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
        Touched(node.Model);
    }

    private void Touched(SettingItem? item)
    {
        IsDirty = true;
        OnPropertyChanged(nameof(Summary));
        _changed(item);
    }
}
