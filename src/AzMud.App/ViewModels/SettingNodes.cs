using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using AzMud.App.Controls;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>Value lists for the editor combo boxes.</summary>
public static class EnumLists
{
    public static IReadOnlyList<ScriptLanguage> ScriptLanguages { get; } = Enum.GetValues<ScriptLanguage>();
    public static IReadOnlyList<TriggerPatternType> PatternTypes { get; } = Enum.GetValues<TriggerPatternType>();
    public static IReadOnlyList<TriggerConditionType> ConditionTypes { get; } = Enum.GetValues<TriggerConditionType>();
    public static IReadOnlyList<VariableType> VariableTypes { get; } = Enum.GetValues<VariableType>();
    public static IReadOnlyList<ClassObjectType> ClassObjectTypes { get; } = Enum.GetValues<ClassObjectType>();
    public static IReadOnlyList<ButtonType> ButtonTypes { get; } = Enum.GetValues<ButtonType>();

    /// <summary>Map directions for a <see cref="DirectionSetting"/>: "none" (not a map direction) and every <see cref="Direction"/>.</summary>
    public static IReadOnlyList<DirectionChoice> MapDirections { get; } =
        [DirectionChoice.None, .. Enum.GetValues<Direction>().Select(d => new DirectionChoice(d, d.ToString()))];
}

/// <summary>An entry of the map-direction combo box; <see cref="Value"/> null is "none".</summary>
public sealed record DirectionChoice(Direction? Value, string Label)
{
    public static DirectionChoice None { get; } = new(null, "none");

    public static DirectionChoice For(Direction? value) => EnumLists.MapDirections.First(c => c.Value == value);

    public override string ToString() => Label;
}

/// <summary>Helpers for editing string lists as delimited text.</summary>
internal static class ListText
{
    public static string Join(IEnumerable<string> list, char separator) =>
        string.Join(separator == ',' ? ", " : separator.ToString(), list);

    /// <summary>The trimmed, non-empty entries of <paramref name="text"/>.</summary>
    public static string[] Parse(string? text, char separator) =>
        (text ?? "").Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Replaces <paramref name="list"/> with the trimmed, non-empty entries of <paramref name="text"/>; false if unchanged.</summary>
    public static bool Set(List<string> list, string? text, char separator)
    {
        var items = Parse(text, separator);
        if (items.SequenceEqual(list)) return false;
        list.Clear();
        list.AddRange(items);
        return true;
    }
}

/// <summary>
/// A node in the settings tree. <see cref="Model"/> is the live setting (or, for a node added in the editor, the new
/// setting that joins the tree on Save). The editor never writes to it directly: the first edit makes a
/// <see cref="Draft"/> (a shallow copy), every property reads <see cref="Current"/> (the draft if there is one), and
/// <see cref="SettingsEditorViewModel.Save"/> copies the draft into the live setting. While there is no draft the node
/// follows the live setting, so changes made by scripts show up at once.
/// </summary>
public abstract partial class SettingNodeViewModel : ViewModelBase
{
    private bool _isExpanded;
    private bool _isFilteredIn = true;
    private string? _baseFingerprint;

    protected SettingNodeViewModel(SettingItem model, SettingsEditorViewModel owner)
    {
        Model = model;
        Owner = owner;
    }

    /// <summary>The live setting (or the new setting, for <see cref="IsNew"/>).</summary>
    public SettingItem Model { get; }

    protected SettingsEditorViewModel Owner { get; }

    /// <summary>Unsaved edits: a copy of the setting's own properties, or null.</summary>
    public SettingItem? Draft { get; private set; }

    /// <summary>What the editor shows: the draft, or the live setting.</summary>
    public SettingItem Current => Draft ?? Model;

    /// <summary>The node has unsaved edits of its own properties.</summary>
    public bool IsModified => Draft is not null;

    /// <summary>Added in the editor; joins the live tree on Save.</summary>
    public bool IsNew { get; internal set; }

    /// <summary>Moved to another class in the editor (drag and drop); the live setting moves on Save.</summary>
    public bool IsMoved { get; internal set; }

    /// <summary>The live setting changed (a script, the command line) while this node had unsaved edits.</summary>
    [ObservableProperty] public partial bool HasExternalChange { get; internal set; }

    /// <summary>What <see cref="HasExternalChange"/> says.</summary>
    [ObservableProperty] public partial string ExternalChangeText { get; internal set; } = "";

    public ClassNodeViewModel? Parent { get; internal set; }

    public SettingKind Kind => Model.Kind;

    public bool IsClass => Model.Kind == SettingKind.Class;

    /// <summary>Child nodes (classes only).</summary>
    public virtual ObservableCollection<SettingNodeViewModel>? Children => null;

    /// <summary>
    /// The children the tree shows: none while the editor lists settings without class folders; sorted with View › Sort by
    /// Name or Sort by Priority (the settings keep their order).
    /// </summary>
    public IEnumerable<SettingNodeViewModel>? TreeChildren => Owner.ShowClassFolders && Children is { } c ? Owner.Sorted(c) : null;

    public bool IsExpanded { get => _isExpanded; set => SetProperty(ref _isExpanded, value); }

    /// <summary>The row's level in the tree (its indent): 0 for <see cref="SettingsEditorViewModel.TreeRoots"/> (<see cref="SettingTreeRows"/>).</summary>
    public int TreeDepth { get => _treeDepth; internal set => SetProperty(ref _treeDepth, value); }

    /// <summary>The row has an expander: a class with something in it the tree shows (<see cref="SettingTreeRows"/>).</summary>
    public bool HasTreeChildren { get => _hasTreeChildren; internal set => SetProperty(ref _hasTreeChildren, value); }

    private int _treeDepth;
    private bool _hasTreeChildren;

    /// <summary>The tree's rows (<see cref="SettingTreeRows"/>) follow the changes that add, remove or move rows.</summary>
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(IsExpanded) or nameof(IsVisibleInTree) or nameof(TreeChildren)) Owner.InvalidateTreeRows();
    }

    /// <summary>
    /// Shown in the tree: false for a class with the cMUD <c>hidden</c> option (<see cref="ClassFlags.Hidden"/>), unless
    /// the editor's "Show hidden" is on. Its contents are hidden with it.
    /// </summary>
    public bool IsShownInTree => Owner.ShowHidden || Current is not ClassFolder { } c || !c.Has(ClassFlags.Hidden);

    /// <summary>Passes the kind filter, the search and the package tab (a class passes when something inside it does).</summary>
    public bool IsFilteredIn
    {
        get => _isFilteredIn;
        internal set
        {
            if (SetProperty(ref _isFilteredIn, value)) OnPropertyChanged(nameof(IsVisibleInTree));
        }
    }

    /// <summary>The tree item is visible: <see cref="IsShownInTree"/> and <see cref="IsFilteredIn"/>.</summary>
    public bool IsVisibleInTree => IsShownInTree && IsFilteredIn;

    /// <summary>
    /// Drawn greyed only when this item's own switch is off. A folder does not grey what is inside it: toggling a
    /// folder writes every item in its subtree, so an item's own state is the whole story.
    /// </summary>
    public bool IsGreyed => !Current.Enabled;

    // ------------------------------------------------------------------ drafts

    /// <summary>The draft, created on the first edit.</summary>
    protected SettingItem Edit()
    {
        if (Draft is not null) return Draft;
        _baseFingerprint = SettingSnapshot.Fingerprint(Model);
        Draft = SettingFactory.ShallowCopy(Model);
        OnDraftChanged();
        return Draft;
    }

    /// <summary>Sets a property of the draft; false (and no draft) when the value is unchanged.</summary>
    protected bool Set<TItem, T>(Func<TItem, T> get, Action<TItem, T> set, T value, [CallerMemberName] string? property = null)
        where TItem : SettingItem
    {
        if (EqualityComparer<T>.Default.Equals(get((TItem)Current), value)) return false;
        BeforeEdit(property, typing: typeof(T) == typeof(string));
        set((TItem)Edit(), value);
        OnPropertyChanged(property);
        Edited();
        return true;
    }

    /// <summary>Sets an extension of the draft (<c>button.left</c>...): null removes it; false (and no draft) when unchanged.</summary>
    protected bool SetExtension(string key, string? value, [CallerMemberName] string? property = null) =>
        Set<SettingItem, string?>(m => m.GetExtension(key), (m, v) => m.SetExtension(key, v), value, property);

    /// <summary>
    /// An edit of <paramref name="field"/> is about to change the draft: the editor's Undo records the state before it
    /// (<paramref name="typing"/>: a text field, whose edits one after another are one step).
    /// </summary>
    internal void BeforeEdit(string? field, bool typing = false) => Owner.RecordFieldEdit(this, field ?? "", typing);

    /// <summary>Replaces a string list of the draft with the entries of <paramref name="text"/>; false when unchanged.</summary>
    protected bool SetList<TItem>(Func<TItem, List<string>> list, string? text, char separator, [CallerMemberName] string? property = null)
        where TItem : SettingItem
    {
        var items = ListText.Parse(text, separator);
        if (items.SequenceEqual(list((TItem)Current))) return false;
        BeforeEdit(property, typing: true);
        var target = list((TItem)Edit());
        target.Clear();
        target.AddRange(items);
        OnPropertyChanged(property);
        Edited();
        return true;
    }

    /// <summary>
    /// Replaces the draft's properties with <paramref name="source"/>'s (the XML tab, the wizards). The id, parent and
    /// children stay.
    /// </summary>
    public void ApplyContent(SettingItem source)
    {
        BeforeEdit("content");
        Edit().CopyFrom(source);
        AfterContentReplaced();
        Edited();
    }

    /// <summary>Called after the whole content changed (revert, reload, XML); re-reads every property.</summary>
    protected virtual void AfterContentReplaced() => OnPropertyChanged(string.Empty);

    /// <summary>Save: copies the draft into the live setting. Returns true when there was one.</summary>
    internal bool Commit()
    {
        if (Draft is null) return false;
        Model.CopyFrom(Draft);
        Draft = null;
        _baseFingerprint = null;
        HasExternalChange = false;
        OnDraftChanged();
        return true;
    }

    /// <summary>Throws the unsaved edits of this node away (Revert, Reload).</summary>
    public void DiscardDraft()
    {
        var had = Draft is not null;
        Draft = null;
        _baseFingerprint = null;
        HasExternalChange = false;
        if (had) OnDraftChanged();
        AfterContentReplaced();
    }

    /// <summary>The draft as it is now, copied (for Undo).</summary>
    internal DraftState CaptureDraft() => new(Draft is null ? null : SettingFactory.ShallowCopy(Draft), _baseFingerprint);

    /// <summary>Undo and Redo: the draft becomes <paramref name="state"/> again (a copy of it; no draft for none).</summary>
    internal void RestoreDraft(DraftState state)
    {
        if (state.Draft is null && Draft is null) return;
        if (state.Draft is not null && Draft is not null && state.BaseFingerprint == _baseFingerprint
            && SettingSnapshot.Fingerprint(state.Draft) == SettingSnapshot.Fingerprint(Draft)) return;
        var had = Draft is not null;
        Draft = state.Draft is null ? null : SettingFactory.ShallowCopy(state.Draft);
        _baseFingerprint = state.Draft is null ? null : state.BaseFingerprint;
        if (had != (Draft is not null)) OnDraftChanged();
        AfterContentReplaced();
        RefreshGreyed();
    }

    /// <summary>"Keep mine": the unsaved edits stay and will overwrite the outside change on Save.</summary>
    internal void AcceptExternalChange()
    {
        if (Draft is not null) _baseFingerprint = SettingSnapshot.Fingerprint(Model);
        HasExternalChange = false;
    }

    private void OnDraftChanged()
    {
        OnPropertyChanged(nameof(IsModified));
        OnPropertyChanged(nameof(Draft));
        Owner.OnNodeModifiedChanged(this);
    }

    /// <summary>
    /// The live setting changed outside the editor (a script, the command line, an import). Without a draft every
    /// bound property is re-read, so the panel follows it; with a draft the edits are kept and, when the live setting
    /// really differs from what the draft started from, <see cref="HasExternalChange"/> is set.
    /// </summary>
    internal void RefreshFromModel()
    {
        if (Draft is null)
        {
            OnPropertyChanged(string.Empty);
            OnRefreshed();
            return;
        }
        if (_baseFingerprint is not null && SettingSnapshot.Fingerprint(Model) != _baseFingerprint)
        {
            ExternalChangeText = Model.Parent is null && !IsNew
                ? "Deleted outside the editor. Save adds it again."
                : "Changed outside the editor since you started editing it.";
            HasExternalChange = true;
        }
    }

    /// <summary>The live setting was deleted outside the editor while this node had a draft: it is kept (Save adds it again).</summary>
    internal void MarkDeletedOutside()
    {
        IsNew = true;
        ExternalChangeText = "Deleted outside the editor. Save adds it again.";
        HasExternalChange = true;
    }

    /// <summary>Re-read derived state after the live setting changed (e.g. the trigger states).</summary>
    protected virtual void OnRefreshed() { }

    internal void RefreshShown()
    {
        OnPropertyChanged(nameof(IsShownInTree));
        OnPropertyChanged(nameof(IsVisibleInTree));
        if (Children is { } children)
            foreach (var child in children) child.RefreshShown();
    }

    internal void RefreshTreeChildren()
    {
        OnPropertyChanged(nameof(TreeChildren));
        if (Children is { } children)
            foreach (var child in children) child.RefreshTreeChildren();
    }

    internal void NotifyClassPath() => OnPropertyChanged(nameof(ClassPath));

    internal void RefreshGreyed()
    {
        OnPropertyChanged(nameof(IsGreyed));
        if (Children is { } children)
            foreach (var child in children) child.RefreshGreyed();
    }

    // ------------------------------------------------------------------ common properties

    public string Name
    {
        get => Current.Name;
        set => Set<SettingItem, string>(m => m.Name, (m, v) => m.Name = v, value ?? "");
    }

    public bool Enabled
    {
        get => Current.Enabled;
        set
        {
            if (Current.Enabled == value) return;
            // A class toggle applies to the whole subtree (#CLASS semantics), all in one undo step.
            using (Owner.GroupFolderToggle())
            {
                ApplyEnabledTree(value);
                RefreshGreyed();
            }
        }
    }

    /// <summary>Writes <paramref name="value"/> to this setting and, for a class, to every node below it.</summary>
    private void ApplyEnabledTree(bool value)
    {
        Set<SettingItem, bool>(m => m.Enabled, (m, v) => m.Enabled = v, value, nameof(Enabled));
        if (Current is ClassFolder && Children is { } children)
            foreach (var child in children)
                child.ApplyEnabledTree(value);
    }

    public decimal? Priority
    {
        get => Current.Priority;
        set => Set<SettingItem, int>(m => m.Priority, (m, v) => m.Priority = v, (int)(value ?? 0));
    }

    public string? Comment
    {
        get => Current.Comment;
        set => Set<SettingItem, string?>(m => m.Comment, (m, v) => m.Comment = v, string.IsNullOrEmpty(value) ? null : value);
    }

    /// <summary>cMUD "Not saved": the setting works for the session but is not persisted.</summary>
    public bool Transient
    {
        get => Current.Transient;
        set => Set<SettingItem, bool>(m => m.Transient, (m, v) => m.Transient = v, value);
    }

    /// <summary>Main text shown in the tree.</summary>
    public abstract string Label { get; }

    /// <summary>Secondary, dimmed text shown in the tree (script preview, value...).</summary>
    public virtual string Detail => "";

    /// <summary>The editor header: <c>Alias: eb</c>.</summary>
    public string HeaderTitle => $"{KindName}: {Label}";

    /// <summary>Text the search box looks in: the label, name, pattern, script, value...</summary>
    public virtual string SearchText => Label + "\n" + Name;

    /// <summary>The script shown on the Compiled Code tab (null: the kind has none).</summary>
    public virtual string? CompiledSource => null;

    /// <summary>The language of <see cref="CompiledSource"/>.</summary>
    public virtual ScriptLanguage CompiledLanguage => ScriptLanguage.ZScript;

    /// <summary>Short badge text identifying the kind.</summary>
    public string Badge => BadgeFor(Kind);

    public static string BadgeFor(SettingKind kind) => kind switch
    {
        SettingKind.Alias => "A",
        SettingKind.Trigger => "T",
        SettingKind.Variable => "V",
        SettingKind.Alarm => "⏱",
        SettingKind.Macro => "K",
        SettingKind.Button => "B",
        SettingKind.Event => "E",
        SettingKind.Path => "P",
        SettingKind.Gauge => "G",
        SettingKind.StatusBar => "S",
        SettingKind.Function => "F",
        SettingKind.Menu => "M",
        SettingKind.TabWord => "⇥",
        SettingKind.Direction => "D",
        SettingKind.Location => "L",
        _ => "",
    };

    public virtual string KindName => KindNameFor(Kind);

    public static string KindNameFor(SettingKind kind) => kind switch
    {
        SettingKind.Class => "Class folder",
        SettingKind.Macro => "Macro (key)",
        SettingKind.Event => "Event handler",
        SettingKind.StatusBar => "Status bar item",
        SettingKind.Menu => "Menu item",
        SettingKind.TabWord => "Tab word",
        SettingKind.Location => "Location marker",
        var k => k.ToString(),
    };

    public string ClassPath
    {
        get
        {
            var names = new List<string>();
            for (var p = Parent; p is not null; p = p.Parent) names.Insert(0, p.Name);
            return names.Count == 0 ? "(root)" : string.Join('/', names);
        }
    }

    protected void Edited()
    {
        // A draft changed back to what it started from is no draft.
        if (Draft is not null && _baseFingerprint is not null && !HasExternalChange && SettingSnapshot.Fingerprint(Draft) == _baseFingerprint)
        {
            Draft = null;
            _baseFingerprint = null;
            OnDraftChanged();
        }
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(IsGreyed));
        OnEdited();
        Owner.OnItemEdited(this);
    }

    /// <summary>A property changed in the editor (derived state such as script markers is recomputed).</summary>
    protected virtual void OnEdited() { }

    protected static string Preview(string? script)
    {
        if (string.IsNullOrEmpty(script)) return "";
        var s = script.ReplaceLineEndings(" ⏎ ");
        return s.Length > 60 ? s[..60] + "…" : s;
    }

    public static SettingNodeViewModel Create(SettingItem item, SettingsEditorViewModel owner) => item switch
    {
        ClassFolder c => new ClassNodeViewModel(c, owner),
        Alias a => new AliasNodeViewModel(a, owner),
        Trigger t => new TriggerNodeViewModel(t, owner),
        Variable v => new VariableNodeViewModel(v, owner),
        Alarm al => new AlarmNodeViewModel(al, owner),
        Macro m => new MacroNodeViewModel(m, owner),
        Button b => new ButtonNodeViewModel(b, owner),
        EventSetting e => new EventNodeViewModel(e, owner),
        PathSetting p => new PathNodeViewModel(p, owner),
        Gauge g => new GaugeNodeViewModel(g, owner),
        StatusBarItem s => new StatusBarNodeViewModel(s, owner),
        FunctionSetting f => new FunctionNodeViewModel(f, owner),
        MenuItem mi => new MenuItemNodeViewModel(mi, owner),
        TabWord tw => new TabWordNodeViewModel(tw, owner),
        DirectionSetting d => new DirectionNodeViewModel(d, owner),
        LocationSetting l => new LocationNodeViewModel(l, owner),
        _ => throw new NotSupportedException(item.GetType().Name),
    };
}

public sealed class ClassNodeViewModel : SettingNodeViewModel
{
    public ClassNodeViewModel(ClassFolder folder, SettingsEditorViewModel owner) : base(folder, owner)
    {
        Folder = folder;
        Children = [];
        foreach (var child in folder.Children)
        {
            var node = owner.CreateNode(child);
            node.Parent = this;
            Children.Add(node);
        }
        Children.CollectionChanged += (_, _) => owner.InvalidateTreeRows();
    }

    /// <summary>The live class.</summary>
    public ClassFolder Folder { get; }

    private ClassFolder M => (ClassFolder)Current;

    public override ObservableCollection<SettingNodeViewModel> Children { get; }

    public override string Label => Name.Length == 0 ? "(unnamed class)" : Name;

    public override string Detail =>
        (M.ObjectType == ClassObjectType.Class ? "" : KindName.ToLowerInvariant() + (Children.Count > 0 ? " · " : ""))
        + (Children.Count == 0 ? "" : $"{Children.Count}");

    public override string KindName => M.ObjectType switch
    {
        ClassObjectType.Window => "Window",
        ClassObjectType.Module => "Module",
        ClassObjectType.Map => "Map object",
        _ => "Class folder",
    };

    public override string? CompiledSource => M.OnEnableScript.Length > 0 || M.OnDisableScript.Length > 0
        ? M.OnEnableScript + (M.OnDisableScript.Length > 0 ? "\n" + M.OnDisableScript : "")
        : "";

    public override ScriptLanguage CompiledLanguage => M.ScriptLanguage;

    public bool EnableOnConnect { get => Has(ClassFlags.EnableOnConnect); set => SetFlag(ClassFlags.EnableOnConnect, value); }
    public bool DisableOnConnect { get => Has(ClassFlags.DisableOnConnect); set => SetFlag(ClassFlags.DisableOnConnect, value); }
    public bool Remove { get => Has(ClassFlags.Remove); set => SetFlag(ClassFlags.Remove, value); }
    public bool Hidden
    {
        get => Has(ClassFlags.Hidden);
        set
        {
            SetFlag(ClassFlags.Hidden, value);
            OnPropertyChanged(nameof(IsShownInTree));
            OnPropertyChanged(nameof(IsVisibleInTree));
        }
    }
    public bool SubMenu { get => Has(ClassFlags.SubMenu); set => SetFlag(ClassFlags.SubMenu, value); }
    public bool SetDefault { get => Has(ClassFlags.SetDefault); set => SetFlag(ClassFlags.SetDefault, value); }

    /// <summary>Class folder, window, module or map object.</summary>
    public ClassObjectType ObjectType
    {
        get => M.ObjectType;
        set
        {
            if (!Set<ClassFolder, ClassObjectType>(m => m.ObjectType, (m, v) => m.ObjectType = v, value)) return;
            OnPropertyChanged(nameof(IsModule));
            OnPropertyChanged(nameof(KindName));
        }
    }

    /// <summary>Shortcut for <see cref="ObjectType"/> == <see cref="ClassObjectType.Module"/>.</summary>
    public bool IsModule
    {
        get => M.ObjectType == ClassObjectType.Module;
        set => ObjectType = value ? ClassObjectType.Module : M.ObjectType == ClassObjectType.Module ? ClassObjectType.Class : M.ObjectType;
    }

    public string OnEnableScript
    {
        get => M.OnEnableScript;
        set => Set<ClassFolder, string>(m => m.OnEnableScript, (m, v) => m.OnEnableScript = v, value ?? "");
    }

    public string OnDisableScript
    {
        get => M.OnDisableScript;
        set => Set<ClassFolder, string>(m => m.OnDisableScript, (m, v) => m.OnDisableScript = v, value ?? "");
    }

    /// <summary>Language of the OnEnable/OnDisable scripts.</summary>
    public ScriptLanguage ScriptLanguage
    {
        get => M.ScriptLanguage;
        set => Set<ClassFolder, ScriptLanguage>(m => m.ScriptLanguage, (m, v) => m.ScriptLanguage = v, value);
    }

    /// <summary>A package loaded with #LOAD (or the session's package list): edits are saved back to its file.</summary>
    public bool IsLoadedPackage => Folder.GetExtension(Services.PackageLoader.PackageExtension) is not null;

    internal void ChildrenChanged() => OnPropertyChanged(nameof(Detail));

    private bool Has(ClassFlags f) => (M.Flags & f) == f;

    private void SetFlag(ClassFlags f, bool on, [CallerMemberName] string? property = null)
    {
        var flags = on ? M.Flags | f : M.Flags & ~f;
        Set<ClassFolder, ClassFlags>(m => m.Flags, (m, v) => m.Flags = v, flags, property);
    }
}

/// <summary>A setting with a script: the Script Text, Wizard and Compiled Code tabs apply.</summary>
public abstract class ScriptedNodeViewModel(ScriptedSetting model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    private string? _markersFor;
    private ScriptLanguage _markersLanguage;
    private IReadOnlyList<EditorMarker> _markers = [];

    private ScriptedSetting S => (ScriptedSetting)Current;

    public string Script
    {
        get => S.Script;
        set => Set<ScriptedSetting, string>(m => m.Script, (m, v) => m.Script = v, value ?? "");
    }

    public ScriptLanguage Language
    {
        get => S.Language;
        set
        {
            if (Set<ScriptedSetting, ScriptLanguage>(m => m.Language, (m, v) => m.Language = v, value)) OnPropertyChanged(nameof(ScriptMarkers));
        }
    }

    public override string Detail => Preview(Script);

    public override string SearchText => base.SearchText + "\n" + Script;

    public override string? CompiledSource => Script;

    public override ScriptLanguage CompiledLanguage => Language;

    /// <summary>Syntax errors (and warnings) of the script, underlined in the script editor.</summary>
    public IReadOnlyList<EditorMarker> ScriptMarkers
    {
        get
        {
            if (_markersFor != Script || _markersLanguage != Language)
            {
                _markersFor = Script;
                _markersLanguage = Language;
                _markers = ScriptAnalysis.Markers(Script, Language);
            }
            return _markers;
        }
    }

    protected override void OnEdited() => OnPropertyChanged(nameof(ScriptMarkers));
}

public sealed class AliasNodeViewModel(Alias model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    private Alias M => (Alias)Current;

    public override string Label => Name.Length == 0 ? "(unnamed alias)" : Name;

    public bool IsRegex
    {
        get => M.IsRegex;
        set => Set<Alias, bool>(m => m.IsRegex, (m, v) => m.IsRegex = v, value);
    }

    /// <summary>Comma-separated named parameters ($target, $n).</summary>
    public string ParametersText
    {
        get => ListText.Join(M.Parameters, ',');
        set => SetList<Alias>(m => m.Parameters, value, ',');
    }

    /// <summary>zMUD "Auto append": unused arguments are appended to the expansion.</summary>
    public bool AutoAppend
    {
        get => M.AutoAppend;
        set => Set<Alias, bool>(m => m.AutoAppend, (m, v) => m.AutoAppend = v, value);
    }

    /// <summary>cMUD "Parse arguments"; off passes the arguments as one unparsed string.</summary>
    public bool ParseArguments
    {
        get => M.ParseArguments;
        set => Set<Alias, bool>(m => m.ParseArguments, (m, v) => m.ParseArguments = v, value);
    }
}

public sealed partial class TriggerNodeViewModel : ScriptedNodeViewModel
{
    public TriggerNodeViewModel(Trigger model, SettingsEditorViewModel owner) : base(model, owner)
    {
        Conditions = [];
        RebuildConditions();
    }

    internal Trigger CurrentTrigger => (Trigger)Current;

    internal Trigger EditTrigger() => (Trigger)Edit();

    private Trigger M => CurrentTrigger;

    public override string Label => M.Pattern.Length > 0 ? M.Pattern : Name.Length > 0 ? Name : "(empty pattern)";

    public override string SearchText => base.SearchText + "\n" + M.Pattern + string.Concat(M.Conditions.Select(c => "\n" + c.Pattern + "\n" + c.Script));

    public string Pattern
    {
        get => M.Pattern;
        set => Set<Trigger, string>(m => m.Pattern, (m, v) => m.Pattern = v, value ?? "");
    }

    public TriggerPatternType PatternType
    {
        get => M.PatternType;
        set
        {
            if (Set<Trigger, TriggerPatternType>(m => m.PatternType, (m, v) => m.PatternType = v, value)) OnPropertyChanged(nameof(IsRegex));
        }
    }

    /// <summary>The pattern is a regular expression.</summary>
    public bool IsRegex
    {
        get => M.PatternType == TriggerPatternType.Regex;
        set => PatternType = value ? TriggerPatternType.Regex : TriggerPatternType.ZMud;
    }

    /// <summary>Type of state 0. Choosing <see cref="TriggerConditionType.CommandInput"/> also sets the On input flag.</summary>
    public TriggerConditionType TriggerType
    {
        get => M.TriggerType;
        set
        {
            if (EqualityComparer<TriggerConditionType>.Default.Equals(M.TriggerType, value)) return;
            if (value == TriggerConditionType.CommandInput && !Has(TriggerFlags.OnInput)) OnInput = true;
            Set<Trigger, TriggerConditionType>(m => m.TriggerType, (m, v) => m.TriggerType = v, value);
        }
    }

    /// <summary>State-0 parameter (loop count, telnet option...), depending on <see cref="TriggerType"/>.</summary>
    public decimal? Param
    {
        get => M.Param;
        set => Set<Trigger, int>(m => m.Param, (m, v) => m.Param = v, (int)(value ?? 0));
    }

    /// <summary>cMUD "Line Color": the line must start in this colour (name, number or #rrggbb). Empty = any.</summary>
    public string? LineColor
    {
        get => M.LineColor;
        set => Set<Trigger, string?>(m => m.LineColor, (m, v) => m.LineColor = v, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    public bool OnLine { get => Has(TriggerFlags.OnLine); set => SetFlag(TriggerFlags.OnLine, value); }
    public bool OnPrompt { get => Has(TriggerFlags.OnPrompt); set => SetFlag(TriggerFlags.OnPrompt, value); }
    public bool OnInput { get => Has(TriggerFlags.OnInput); set => SetFlag(TriggerFlags.OnInput, value); }
    public bool CaseSensitive { get => Has(TriggerFlags.CaseSensitive); set => SetFlag(TriggerFlags.CaseSensitive, value); }
    public bool MatchColor { get => Has(TriggerFlags.MatchColor); set => SetFlag(TriggerFlags.MatchColor, value); }
    public bool RepeatMatches { get => Has(TriggerFlags.RepeatMatches); set => SetFlag(TriggerFlags.RepeatMatches, value); }
    public bool StopFurther { get => Has(TriggerFlags.StopFurther); set => SetFlag(TriggerFlags.StopFurther, value); }
    public bool Temporary { get => Has(TriggerFlags.Temporary); set => SetFlag(TriggerFlags.Temporary, value); }
    public bool Verbatim { get => Has(TriggerFlags.Verbatim); set => SetFlag(TriggerFlags.Verbatim, value); }

    /// <summary>cMUD "Trigger on trigger": the inverse of <see cref="TriggerFlags.NoTriggerOnTrigger"/>.</summary>
    public bool TriggerOnTrigger { get => !Has(TriggerFlags.NoTriggerOnTrigger); set => SetFlag(TriggerFlags.NoTriggerOnTrigger, !value); }

    /// <summary>Additional states (cMUD multi-state triggers); state 0 is the trigger itself.</summary>
    public ObservableCollection<TriggerConditionViewModel> Conditions { get; }

    public bool HasConditions => Conditions.Count > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveConditionCommand))]
    public partial TriggerConditionViewModel? SelectedCondition { get; set; }

    [RelayCommand]
    private void AddCondition()
    {
        BeforeEdit("states");
        EditTrigger().Conditions.Add(new TriggerCondition());
        RebuildConditions();
        SelectedCondition = Conditions.LastOrDefault();
        Edited();
    }

    private bool HasSelectedCondition() => SelectedCondition is not null;

    [RelayCommand(CanExecute = nameof(HasSelectedCondition))]
    private void RemoveCondition()
    {
        if (SelectedCondition is not { } vm) return;
        BeforeEdit("states");
        EditTrigger().Conditions.RemoveAt(vm.Index);
        RebuildConditions();
        SelectedCondition = Conditions.LastOrDefault();
        Edited();
    }

    internal void ConditionEdited() => Edited();

    private void RebuildConditions()
    {
        var selected = SelectedCondition?.Index;
        Conditions.Clear();
        for (var i = 0; i < M.Conditions.Count; i++) Conditions.Add(new TriggerConditionViewModel(this, i));
        OnPropertyChanged(nameof(HasConditions));
        SelectedCondition = selected is { } s && s < Conditions.Count ? Conditions[s] : null;
    }

    protected override void AfterContentReplaced()
    {
        base.AfterContentReplaced();
        RebuildConditions();
    }

    protected override void OnRefreshed()
    {
        if (Conditions.Count != M.Conditions.Count) RebuildConditions();
        else
            foreach (var c in Conditions) c.Refresh();
    }

    /// <summary>The trigger's options as edited (the tester matches with them, as the trigger processor does).</summary>
    internal TriggerFlags Flags => M.Flags;

    /// <summary>The Pattern box's wizard button: the Pattern Wizard tab (cMUD's Pattern tab).</summary>
    [RelayCommand]
    private void ShowPatternWizard() => Owner.ShowTab(this, EditorTab.Pattern);

    /// <summary>The Pattern box's tester button: the Test Pattern tab (cMUD's Trigger Tester).</summary>
    [RelayCommand]
    private void ShowTester() => Owner.ShowTab(this, EditorTab.Test);

    /// <summary>The script box's wizard button: the Script Wizard (cMUD's Wizard tab).</summary>
    [RelayCommand]
    private void ShowScriptWizard() => Owner.ShowTab(this, EditorTab.Wizard);

    private bool Has(TriggerFlags f) => (M.Flags & f) == f;

    private void SetFlag(TriggerFlags f, bool on, [CallerMemberName] string? property = null)
    {
        var flags = on ? M.Flags | f : M.Flags & ~f;
        Set<Trigger, TriggerFlags>(m => m.Flags, (m, v) => m.Flags = v, flags, property);
    }
}

/// <summary>One additional state of a trigger; reads and edits the state of the trigger's draft by position.</summary>
public sealed class TriggerConditionViewModel(TriggerNodeViewModel owner, int index) : ViewModelBase
{
    internal int Index { get; } = index;

    public TriggerCondition Model => owner.CurrentTrigger.Conditions[Index];

    private TriggerCondition EditModel() => owner.EditTrigger().Conditions[Index];

    public int State => Index + 1;

    public string Summary => $"State {State}: {Model.ConditionType}" + (Model.Pattern.Length > 0 ? $" — {Model.Pattern}" : "");

    public string Pattern
    {
        get => Model.Pattern;
        set => Set(c => c.Pattern, (c, v) => c.Pattern = v, value ?? "");
    }

    public TriggerPatternType PatternType
    {
        get => Model.PatternType;
        set => Set(c => c.PatternType, (c, v) => c.PatternType = v, value);
    }

    public TriggerConditionType ConditionType
    {
        get => Model.ConditionType;
        set => Set(c => c.ConditionType, (c, v) => c.ConditionType = v, value);
    }

    public decimal? Param
    {
        get => Model.Param;
        set => Set(c => c.Param, (c, v) => c.Param = v, (int)(value ?? 0));
    }

    /// <summary>cMUD "Line Color" of this state. Empty = any.</summary>
    public string? LineColor
    {
        get => Model.LineColor;
        set => Set(c => c.LineColor, (c, v) => c.LineColor = v, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    public string Script
    {
        get => Model.Script;
        set => Set(c => c.Script, (c, v) => c.Script = v, value ?? "");
    }

    public ScriptLanguage Language
    {
        get => Model.Language;
        set => Set(c => c.Language, (c, v) => c.Language = v, value);
    }

    internal void Refresh() => OnPropertyChanged(string.Empty);

    private void Set<T>(Func<TriggerCondition, T> get, Action<TriggerCondition, T> set, T value, [CallerMemberName] string? property = null)
    {
        if (EqualityComparer<T>.Default.Equals(get(Model), value)) return;
        owner.BeforeEdit($"state {State} {property}", typing: typeof(T) == typeof(string));
        set(EditModel(), value);
        OnPropertyChanged(property);
        OnPropertyChanged(nameof(Summary));
        owner.ConditionEdited();
    }
}

/// <summary>The shape of one node of a variable's value: a leaf holds text, a record or list holds children.</summary>
public enum VariableValueKind
{
    Leaf,
    Record,
    List,
}

/// <summary>
/// A node in a variable's value tree. A database record's children are key/value nodes; a string list's children are
/// items. Values that themselves look like records or lists (cMUD's <c>{a|b}</c> and <c>k=v|…</c>) become branches, so
/// the editor can show and rename each level. Every edit writes the whole value back through the owning variable node.
/// </summary>
public sealed partial class VariableValueNodeViewModel : ViewModelBase
{
    private readonly VariableNodeViewModel _owner;
    private readonly VariableValueKind _kind;
    private string _key;
    private string _text;

    public VariableValueNodeViewModel(VariableNodeViewModel owner, VariableValueKind kind, string key, string text,
        VariableValueNodeViewModel? parent = null)
    {
        _owner = owner;
        _kind = kind;
        _key = key;
        _text = text;
        Parent = parent;
        Rebuild();
    }

    public ObservableCollection<VariableValueNodeViewModel> Children { get; } = [];

    private bool _isExpanded;

    /// <summary>Bound to TreeViewItem.IsExpanded so the expand/collapse buttons can drive the tree.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    /// <summary>The containing record or list (null for the root node).</summary>
    public VariableValueNodeViewModel? Parent { get; }

    /// <summary>The node's position among its siblings (0 based).</summary>
    public int Index { get; internal set; }

    public VariableValueKind Kind => _kind;

    public bool IsBranch => _kind != VariableValueKind.Leaf;

    /// <summary>Only a child of a record has a name that can be renamed; list items are unnamed.</summary>
    public bool CanRename => Parent?.Kind == VariableValueKind.Record;

    public string Key
    {
        get => _key;
        set
        {
            if (_key == value) return;
            _key = value ?? "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(Label));
            _owner.NodeEdited();
        }
    }

    /// <summary>The raw text of a leaf. On a branch <see cref="Children"/> is the source of truth.</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value ?? "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(Label));
            _owner.NodeEdited();
        }
    }

    public string Label => CanRename
        ? (_key.Length > 0 ? _key : "(unnamed key)")
        : _kind switch
        {
            VariableValueKind.Record => $"record ({Children.Count})",
            VariableValueKind.List => $"list ({Children.Count})",
            _ => _text.Length > 0 ? _text : "(empty)",
        };

    public string Summary => _kind switch
    {
        VariableValueKind.Record => $"Record: {Children.Count} key{(Children.Count == 1 ? "" : "s")}",
        VariableValueKind.List => $"List: {Children.Count} item{(Children.Count == 1 ? "" : "s")}",
        _ => _text,
    };

    /// <summary>Re-reads the children after the value changed outside this node.</summary>
    internal void Rebuild()
    {
        Children.Clear();
        if (_kind == VariableValueKind.Record)
        {
            var i = 0;
            foreach (var (key, value) in AzMud.ZScript.Runtime.ZFormat.ParseRecord(_text))
            {
                var text = value.AsString();
                Children.Add(new VariableValueNodeViewModel(_owner, Detect(text), key, text, this) { Index = i++ });
            }
        }
        else if (_kind == VariableValueKind.List)
        {
            var i = 0;
            foreach (var item in AzMud.ZScript.Runtime.ZFormat.ParseList(_text))
            {
                var text = item.AsString();
                Children.Add(new VariableValueNodeViewModel(_owner, Detect(text), "", text, this) { Index = i++ });
            }
        }
        Renumber();
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(Summary));
    }

    /// <summary>A value that holds a record/list becomes a branch; braces and quotes are unwrapped first.</summary>
    private static VariableValueKind Detect(string text)
    {
        var inner = AzMud.ZScript.Runtime.ZFormat.UnquoteItem(text);
        if (!ReferenceEquals(inner, text) && inner.Length > 0) text = inner;
        if (AzMud.ZScript.Runtime.ZFormat.LooksLikeRecord(text)) return VariableValueKind.Record;
        if (AzMud.ZScript.Runtime.ZFormat.SplitItems(text).Count > 1) return VariableValueKind.List;
        return VariableValueKind.Leaf;
    }

    /// <summary>Renumber the siblings after an add, delete or move.</summary>
    internal void Renumber()
    {
        for (var i = 0; i < Children.Count; i++) Children[i].Index = i;
        OnPropertyChanged(nameof(Summary));
    }

    /// <summary>The node's value in cMUD's text format, braces marking nested collections.</summary>
    internal string Serialize()
    {
        if (!IsBranch) return _text;
        var parts = Children.Select(child => _kind == VariableValueKind.Record
            ? $"{EncodeKey(child.Key)}={EncodeValue(child.Serialize(), child.IsBranch)}"
            : EncodeValue(child.Serialize(), child.IsBranch));
        return string.Join("|", parts);
    }

    private static string EncodeKey(string key) =>
        key.IndexOfAny(['=', '|', '{', '}', '"']) >= 0 ? Quote(key) : key;

    private static string EncodeValue(string text, bool branch)
    {
        if (branch) return "{" + text + "}";
        return text.Contains('|') || text.StartsWith('"') ? Quote(text) : text;
    }

    private static string Quote(string text) => "\"" + text.Replace("\"", "\"\"") + "\"";
}

/// <summary>
/// A row of the variable editor's table (cMUD's string list and database record editors): an item of a string list, or
/// a key and its value. The last row is blank: typing into it adds a row (<see cref="IsNew"/>).
/// </summary>
public sealed partial class VariableRowViewModel(VariableNodeViewModel owner, string key, string value, bool isNew) : ViewModelBase
{
    private string _key = key;
    private string _value = value;

    public VariableNodeViewModel Owner { get; } = owner;

    private bool _isNew = isNew;

    /// <summary>The blank row at the end, where a new item is typed.</summary>
    public bool IsNew
    {
        get => _isNew;
        internal set
        {
            if (!SetProperty(ref _isNew, value)) return;
            OnPropertyChanged(nameof(KeyPlaceholder));
            OnPropertyChanged(nameof(ValuePlaceholder));
        }
    }

    /// <summary>What the blank row's boxes say.</summary>
    public string KeyPlaceholder => IsNew ? "new key…" : "";

    public string ValuePlaceholder => IsNew ? (Owner.IsRecord ? "its value" : "type to add an item…") : "";

    /// <summary>The row's number (cMUD numbers the rows; the new row has none).</summary>
    [ObservableProperty] public partial string Number { get; internal set; } = "";

    /// <summary>The key (database records).</summary>
    public string Key
    {
        get => _key;
        set
        {
            if (!SetProperty(ref _key, value ?? "")) return;
            Owner.RowEdited(this);
        }
    }

    /// <summary>The item (string lists) or the key's value (records).</summary>
    public string Value
    {
        get => _value;
        set
        {
            if (!SetProperty(ref _value, value ?? "")) return;
            Owner.RowEdited(this);
        }
    }
}

/// <summary>
/// A variable. A string list or a database record (cMUD's String list and Database record types) is edited in a table,
/// as cMUD's variable editor does: one row per item, or a key and a value per row, with insert, delete and move, and a
/// blank last row to add to the end. <see cref="ShowAsText"/> shows the value as text instead.
/// </summary>
public sealed partial class VariableNodeViewModel(Variable model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    private readonly ObservableCollection<VariableRowViewModel> _rows = [];
    private (string Value, VariableType Type)? _rowsSource; // what the rows were read from (null: not read yet)
    private bool _writingRows;
    private bool _showAsText;
    private VariableRowViewModel? _selectedRow;
    private VariableValueNodeViewModel? _treeRoot;
    private VariableValueNodeViewModel? _selectedNode;
    private bool _writingTree;

    private Variable M => (Variable)Current;

    public override string Label => Name.Length == 0 ? "(unnamed variable)" : Name;
    public override string Detail => Preview(M.Value);
    public override string SearchText => base.SearchText + "\n" + M.Value;

    public string Value
    {
        get => M.Value;
        set => Set<Variable, string>(m => m.Value, (m, v) => m.Value = v, value ?? "");
    }

    public VariableType Type
    {
        get => M.Type;
        set => Set<Variable, VariableType>(m => m.Type, (m, v) => m.Type = v, value);
    }

    /// <summary>A database record: the table has a Key column.</summary>
    public bool IsRecord => M.Type == VariableType.Record;

    /// <summary>The value is edited in the table: a string list or a database record (and not <see cref="ShowAsText"/>).</summary>
    public bool ShowTable => M.Type is VariableType.StringList or VariableType.Record && !_showAsText;

    /// <summary>The value as text: every other type, or a list or record with "Edit as text".</summary>
    public bool ShowText => !ShowTable;

    /// <summary>The type has a table (string list, database record): the switch between the table and the text is shown.</summary>
    public bool HasTable => M.Type is VariableType.StringList or VariableType.Record;

    /// <summary>azMUD's "Edit as text": the list or record as its text (<c>a|b|c</c>, <c>key=value|…</c>).</summary>
    public bool ShowAsText
    {
        get => _showAsText;
        set
        {
            if (_showAsText == value) return;
            _showAsText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowTable));
            OnPropertyChanged(nameof(ShowText));
            if (!value)
            {
                RebuildRows();
                RebuildTree();
            }
        }
    }

    /// <summary>The table's rows, the blank new row last.</summary>
    public ObservableCollection<VariableRowViewModel> Rows
    {
        get
        {
            if (_rowsSource is null) RebuildRows();
            return _rows;
        }
    }

    /// <summary>The row the insert, delete and move buttons work on (the one last typed in).</summary>
    public VariableRowViewModel? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (SetProperty(ref _selectedRow, value)) NotifyRowCommands();
        }
    }

    /// <summary>"3 items", "2 keys".</summary>
    public string RowsSummary
    {
        get
        {
            var count = Rows.Count(r => !r.IsNew);
            return IsRecord ? $"{count} key{(count == 1 ? "" : "s")}" : $"{count} item{(count == 1 ? "" : "s")}";
        }
    }

    // ------------------------------------------------------------------ value tree

    /// <summary>The root of the value tree. A table variable (record or list) is shown as a tree.</summary>
    public VariableValueNodeViewModel TreeRoot
    {
        get
        {
            if (_treeRoot is null) RebuildTree();
            return _treeRoot!;
        }
    }

    /// <summary>The tree node whose name/value the right-most editor shows.</summary>
    public VariableValueNodeViewModel? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (!SetProperty(ref _selectedNode, value)) return;
            NotifyNodeCommands();
            OnPropertyChanged(nameof(NodeName));
            OnPropertyChanged(nameof(NodeValue));
            OnPropertyChanged(nameof(NodeSummary));
            OnPropertyChanged(nameof(CanRenameNode));
            OnPropertyChanged(nameof(CanEditNodeValue));
            OnPropertyChanged(nameof(ShowNodeValue));
            OnPropertyChanged(nameof(ShowNodeSummary));
        }
    }

    public string NodeName
    {
        get => SelectedNode?.Key ?? "";
        set
        {
            if (SelectedNode is null || SelectedNode.Key == value) return;
            SelectedNode.Key = value ?? "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(NodeSummary));
        }
    }

    public string NodeValue
    {
        get => SelectedNode?.Text ?? "";
        set
        {
            if (SelectedNode is null || SelectedNode.Text == value) return;
            SelectedNode.Text = value ?? "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(NodeSummary));
        }
    }

    public string NodeSummary => SelectedNode?.Summary ?? "Select a node to edit it.";

    public bool CanRenameNode => SelectedNode?.CanRename == true;

    public bool CanEditNodeValue => SelectedNode is { IsBranch: false };

    public bool ShowNodeValue => SelectedNode is not null && CanEditNodeValue;

    public bool ShowNodeSummary => SelectedNode is not null && !CanEditNodeValue;

    /// <summary>Re-reads the value tree after the value changed outside the tree (text, type, XML, Undo).</summary>
    internal void RebuildTree()
    {
        if (_writingTree) return;
        var kind = M.Type == VariableType.Record ? VariableValueKind.Record
            : M.Type == VariableType.StringList ? VariableValueKind.List
            : VariableValueKind.Leaf;
        _treeRoot = new VariableValueNodeViewModel(this, kind, M.Name, M.Value);
        _selectedNode = null;
        OnPropertyChanged(nameof(TreeRoot));
        OnPropertyChanged(nameof(SelectedNode));
        OnPropertyChanged(nameof(NodeName));
        OnPropertyChanged(nameof(NodeValue));
        OnPropertyChanged(nameof(NodeSummary));
        OnPropertyChanged(nameof(CanRenameNode));
        OnPropertyChanged(nameof(CanEditNodeValue));
        OnPropertyChanged(nameof(ShowNodeValue));
        OnPropertyChanged(nameof(ShowNodeSummary));
        NotifyNodeCommands();
    }

    /// <summary>A node was edited: the whole value is written back from the tree.</summary>
    internal void NodeEdited() => WriteTree();

    private void WriteTree()
    {
        if (_treeRoot is null) return;
        _writingTree = true;
        try
        {
            Set<Variable, string>(m => m.Value, (m, v) => m.Value = v, _treeRoot.Serialize(), "Value");
        }
        finally { _writingTree = false; }
        NotifyNodeCommands();
    }

    private void NodeCommand(Action change)
    {
        Owner.EndTyping();
        change();
        WriteTree();
        Owner.EndTyping();
    }

    /// <summary>+ : a key in a record, an item in a list; on a leaf it adds beside it in its parent.</summary>
    [RelayCommand]
    private void AddNode()
    {
        var parent = SelectedNode switch
        {
            null => TreeRoot,
            { IsBranch: true } branch => branch,
            { Parent: not null } leaf => leaf.Parent!,
            _ => TreeRoot,
        };
        if (!parent.IsBranch) return;
        VariableValueNodeViewModel node;
        if (parent.Kind == VariableValueKind.Record)
        {
            var taken = parent.Children.Select(c => c.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var name = "new key";
            for (var i = 2; taken.Contains(name); i++) name = $"new key {i}";
            node = new VariableValueNodeViewModel(this, VariableValueKind.Leaf, name, "", parent);
        }
        else node = new VariableValueNodeViewModel(this, VariableValueKind.Leaf, "", "", parent);
        NodeCommand(() =>
        {
            parent.Children.Add(node);
            parent.Renumber();
        });
        SelectedNode = node;
    }

    private bool CanDeleteNode() => SelectedNode?.Parent is not null;

    /// <summary>− : the selected node and its subtree.</summary>
    [RelayCommand(CanExecute = nameof(CanDeleteNode))]
    private void DeleteNode()
    {
        if (SelectedNode is not { Parent: not null } node) return;
        var parent = node.Parent!;
        var next = node.Index + 1 < parent.Children.Count ? parent.Children[node.Index + 1]
            : node.Index > 0 ? parent.Children[node.Index - 1] : parent;
        NodeCommand(() =>
        {
            parent.Children.Remove(node);
            parent.Renumber();
        });
        SelectedNode = next;
    }

    private bool CanMoveNodeUp() => SelectedNode is { Parent: not null } node && node.Index > 0;

    private bool CanMoveNodeDown() =>
        SelectedNode is { Parent: not null } node && node.Index < node.Parent!.Children.Count - 1;

    [RelayCommand(CanExecute = nameof(CanMoveNodeUp))]
    private void MoveNodeUp() => MoveNode(-1);

    [RelayCommand(CanExecute = nameof(CanMoveNodeDown))]
    private void MoveNodeDown() => MoveNode(1);

    private void MoveNode(int by)
    {
        if (SelectedNode is not { Parent: not null } node) return;
        var parent = node.Parent!;
        var to = node.Index + by;
        if (to < 0 || to >= parent.Children.Count) return;
        NodeCommand(() =>
        {
            parent.Children.Move(node.Index, to);
            parent.Renumber();
        });
        SelectedNode = node;
    }

    /// <summary>Expand all branches so the whole value tree is visible.</summary>
    [RelayCommand]
    private void ExpandAll() => SetExpanded(true);

    /// <summary>Collapse all branches so only the top-level nodes are visible.</summary>
    [RelayCommand]
    private void CollapseAll() => SetExpanded(false);

    private void SetExpanded(bool expanded)
    {
        Expand(TreeRoot);

        void Expand(VariableValueNodeViewModel node)
        {
            if (node.IsBranch) node.IsExpanded = expanded;
            foreach (var child in node.Children) Expand(child);
        }
    }

    private void NotifyNodeCommands()
    {
        DeleteNodeCommand.NotifyCanExecuteChanged();
        MoveNodeUpCommand.NotifyCanExecuteChanged();
        MoveNodeDownCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Reads the rows from the value (after it changed other than through the table).</summary>
    internal void RebuildRows()
    {
        if (_writingRows || _rowsSource == (M.Value, M.Type)) return;
        _rowsSource = (M.Value, M.Type);
        _rows.Clear();
        if (HasTable)
        {
            try
            {
                if (IsRecord)
                    foreach (var (key, value) in AzMud.ZScript.Runtime.ZFormat.ParseRecord(M.Value)) _rows.Add(new VariableRowViewModel(this, key, value.AsString(), false));
                else
                    foreach (var item in AzMud.ZScript.Runtime.ZFormat.ParseList(M.Value)) _rows.Add(new VariableRowViewModel(this, "", item.AsString(), false));
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException)
            {
                _rows.Clear();
            }
            _rows.Add(new VariableRowViewModel(this, "", "", true));
        }
        _selectedRow = null;
        Renumber();
        OnPropertyChanged(nameof(SelectedRow));
        NotifyRowCommands();
    }

    /// <summary>A row was typed in: the value is written from the table (the new row becomes an item, and a new blank row follows).</summary>
    internal void RowEdited(VariableRowViewModel row)
    {
        if (row.IsNew)
        {
            row.IsNew = false;
            Rows.Add(new VariableRowViewModel(this, "", "", true));
        }
        SelectedRow = row;
        WriteRows();
    }

    /// <summary>The value written from the rows (cMUD's string list and record formats, quoting what needs it).</summary>
    private void WriteRows()
    {
        var rows = Rows.Where(r => !r.IsNew).ToList();
        var text = IsRecord
            ? AzMud.ZScript.Runtime.ZFormat.FormatRecord(new AzMud.ZScript.Runtime.ZRecord(rows.Where(r => r.Key.Trim().Length > 0)
                .Select(r => new KeyValuePair<string, AzMud.ZScript.Runtime.ZValue>(r.Key.Trim(), AzMud.ZScript.Runtime.ZValue.FromString(r.Value)))))
            : AzMud.ZScript.Runtime.ZFormat.FormatList(new AzMud.ZScript.Runtime.ZList(rows.Select(r => r.Value)));
        _writingRows = true;
        try { Value = text; }
        finally { _writingRows = false; }
        _rowsSource = (M.Value, M.Type);
        Renumber();
    }

    private void Renumber()
    {
        var n = 0;
        foreach (var row in _rows) row.Number = row.IsNew ? "" : (++n).ToString(System.Globalization.CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(RowsSummary));
    }

    private void NotifyRowCommands()
    {
        DeleteRowCommand.NotifyCanExecuteChanged();
        MoveRowUpCommand.NotifyCanExecuteChanged();
        MoveRowDownCommand.NotifyCanExecuteChanged();
    }

    /// <summary>A row edit by a button: an Undo step of its own.</summary>
    private void RowCommand(Action change)
    {
        Owner.EndTyping();
        change();
        WriteRows();
        Owner.EndTyping();
    }

    /// <summary>cMUD's +: a blank row before the selected one (at the end without one).</summary>
    [RelayCommand]
    private void InsertRow()
    {
        var at = SelectedRow is { IsNew: false } s ? Rows.IndexOf(s) : Rows.Count - 1;
        var row = new VariableRowViewModel(this, "", "", false);
        RowCommand(() => Rows.Insert(Math.Max(0, at), row));
        SelectedRow = row;
    }

    private bool CanChangeRow() => SelectedRow is { IsNew: false };

    /// <summary>cMUD's −: the selected row is deleted.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeRow))]
    private void DeleteRow()
    {
        if (SelectedRow is not { IsNew: false } row) return;
        var at = Rows.IndexOf(row);
        RowCommand(() => Rows.Remove(row));
        SelectedRow = Rows.Count > 1 ? Rows[Math.Min(at, Rows.Count - 2)] : null;
    }

    private bool CanMoveUp() => SelectedRow is { IsNew: false } row && Rows.IndexOf(row) > 0;

    private bool CanMoveDown() => SelectedRow is { IsNew: false } row && Rows.IndexOf(row) < Rows.Count - 2;

    /// <summary>The selected row one place up (cMUD drags the number to reorder).</summary>
    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveRowUp() => MoveRow(-1);

    /// <summary>The selected row one place down.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveRowDown() => MoveRow(1);

    private void MoveRow(int by)
    {
        if (SelectedRow is not { IsNew: false } row) return;
        var at = Rows.IndexOf(row);
        var to = at + by;
        if (to < 0 || to > Rows.Count - 2) return;
        RowCommand(() => Rows.Move(at, to));
        NotifyRowCommands();
    }

    /// <summary>The value changed other than through the table (the text, the type, XML, Undo): the rows follow.</summary>
    protected override void OnEdited()
    {
        OnPropertyChanged(nameof(IsRecord));
        OnPropertyChanged(nameof(ShowTable));
        OnPropertyChanged(nameof(ShowText));
        OnPropertyChanged(nameof(HasTable));
        RebuildRows();
        RebuildTree();
    }

    protected override void AfterContentReplaced()
    {
        base.AfterContentReplaced();
        RebuildRows();
        RebuildTree();
    }

    protected override void OnRefreshed()
    {
        RebuildRows();
        RebuildTree();
    }

    public string? DefaultValue
    {
        get => M.DefaultValue;
        set => Set<Variable, string?>(m => m.DefaultValue, (m, v) => m.DefaultValue = v, value);
    }

    public bool UseDefault
    {
        get => M.UseDefault;
        set => Set<Variable, bool>(m => m.UseDefault, (m, v) => m.UseDefault = v, value);
    }

    /// <summary>A string list kept sorted.</summary>
    public bool Sorted
    {
        get => M.Sorted;
        set => Set<Variable, bool>(m => m.Sorted, (m, v) => m.Sorted = v, value);
    }

    /// <summary>Comma-separated parameters of a #VARFUNC inline function ($a, $b).</summary>
    public string ParametersText
    {
        get => ListText.Join(M.Parameters, ',');
        set => SetList<Variable>(m => m.Parameters, value, ',');
    }
}

public sealed class AlarmNodeViewModel(Alarm model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    private Alarm M => (Alarm)Current;

    public override string Label => M.TimeSpec.Length > 0 ? M.TimeSpec + (Name.Length > 0 ? $" ({Name})" : "") : Name;

    public string TimeSpec
    {
        get => M.TimeSpec;
        set => Set<Alarm, string>(m => m.TimeSpec, (m, v) => m.TimeSpec = v, value ?? "");
    }

    public bool Temporary
    {
        get => M.Temporary;
        set => Set<Alarm, bool>(m => m.Temporary, (m, v) => m.Temporary = v, value);
    }
}

public sealed class MacroNodeViewModel(Macro model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    private Macro M => (Macro)Current;

    public override string Label => M.Key.Length == 0 ? "(no key)" : M.Key;

    /// <summary>Key in zMUD notation; <see cref="SettingItem.Name"/> is the key for macros.</summary>
    public string Key
    {
        get => M.Key;
        set
        {
            if (Set<Macro, string>(m => m.Key, (m, v) => m.Key = v, value ?? "")) OnPropertyChanged(nameof(Name));
        }
    }

    /// <summary>Send the commands to the MUD (cleared = cMUD <c>nosend</c>).</summary>
    public bool Send { get => M.Has(MacroOptions.Send); set => SetOption(MacroOptions.Send, value); }

    /// <summary>Append the commands to the command line instead of executing them.</summary>
    public bool Append { get => M.Has(MacroOptions.Append); set => SetOption(MacroOptions.Append, value); }

    /// <summary>Daisy chain: when the command line is not empty the key is typed into it instead.</summary>
    public bool DaisyChain { get => M.Has(MacroOptions.DaisyChain); set => SetOption(MacroOptions.DaisyChain, value); }

    private void SetOption(MacroOptions o, bool on, [CallerMemberName] string? property = null)
    {
        var options = on ? M.Options | o : M.Options & ~o;
        Set<Macro, MacroOptions>(m => m.Options, (m, v) => m.Options = v, options, property);
    }
}

public sealed class ButtonNodeViewModel(Button model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    private Button M => (Button)Current;

    public override string Label => M.Caption.Length > 0 ? M.Caption : Name.Length > 0 ? Name : "(no caption)";

    public string Caption
    {
        get => M.Caption;
        set => Set<Button, string>(m => m.Caption, (m, v) => m.Caption = v, value ?? "");
    }

    public ButtonType Type
    {
        get => M.Type;
        set
        {
            if (Set<Button, ButtonType>(m => m.Type, (m, v) => m.Type = v, value)) OnPropertyChanged(nameof(IsToggle));
        }
    }

    /// <summary>Derived from <see cref="Type"/>.</summary>
    public bool IsToggle
    {
        get => M.IsToggle;
        set
        {
            if (Set<Button, bool>(m => m.IsToggle, (m, v) => m.IsToggle = v, value)) OnPropertyChanged(nameof(Type));
        }
    }

    /// <summary>Variable holding the button state (toggle on/off, multi-state index).</summary>
    public string? Variable
    {
        get => M.Variable;
        set => Set<Button, string?>(m => m.Variable, (m, v) => m.Variable = v, string.IsNullOrEmpty(value) ? null : value);
    }

    public string? ToolTip
    {
        get => M.ToolTip;
        set => Set<Button, string?>(m => m.ToolTip, (m, v) => m.ToolTip = v, string.IsNullOrEmpty(value) ? null : value);
    }

    /// <summary>cMUD's Value: an expression that sets the button's state (0 off, 1 on; a multi-state button's state number).</summary>
    public string? ValueExpression
    {
        get => ButtonAppearance.ValueExpression(M);
        set => Set<Button, string?>(ButtonAppearance.ValueExpression, ButtonAppearance.SetValueExpression, string.IsNullOrWhiteSpace(value) ? null : value);
    }

    public string? OffCaption
    {
        get => M.OffCaption;
        set => Set<Button, string?>(m => m.OffCaption, (m, v) => m.OffCaption = v, value);
    }

    public string? OffScript
    {
        get => M.OffScript;
        set => Set<Button, string?>(m => m.OffScript, (m, v) => m.OffScript = v, value);
    }

    /// <summary>cMUD's Toolbar: the button bar, 1–4, or 0 for a button floating over the MUD output.</summary>
    public decimal? Toolbar
    {
        get => ButtonAppearance.Toolbar(M) ?? 1;
        set => Set<Button, int>(m => ButtonAppearance.Toolbar(m) ?? 1, ButtonAppearance.SetToolbar, Math.Clamp((int)(value ?? 1), 0, 4));
    }

    /// <summary>cMUD's Auto Position: after the previous button; off, at <see cref="Left"/> and <see cref="Top"/>.</summary>
    public bool AutoPosition
    {
        get => ButtonAppearance.IsAutoPosition(M);
        set => Set<Button, bool>(ButtonAppearance.IsAutoPosition, ButtonAppearance.SetAutoPosition, value);
    }

    /// <summary>Pixels from the left of the bar (or of the output, Toolbar 0) with Auto Position off.</summary>
    public decimal? Left
    {
        get => (decimal)ButtonAppearance.Position(M).Left;
        set => SetExtension("button.left", Pixels(value));
    }

    /// <summary>Pixels from the top of the bar (or of the output) with Auto Position off.</summary>
    public decimal? Top
    {
        get => (decimal)ButtonAppearance.Position(M).Top;
        set => SetExtension("button.top", Pixels(value));
    }

    private static string Pixels(decimal? value) =>
        ((int)Math.Clamp(value ?? 0, 0, 10000)).ToString(System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class EventNodeViewModel(EventSetting model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    private EventSetting M => (EventSetting)Current;

    /// <summary>The event name, followed by the handler ID when there is one.</summary>
    public override string Label =>
        (M.EventName.Length == 0 ? "(no event)" : M.EventName) + (Name.Length > 0 ? $" ({Name})" : "");

    /// <summary>The event handled; <see cref="SettingNodeViewModel.Name"/> is the handler's optional ID.</summary>
    public string EventName
    {
        get => M.EventName;
        set => Set<EventSetting, string>(m => m.EventName, (m, v) => m.EventName = v, value ?? "");
    }

    /// <summary>Comma-separated parameter names ($param1,$param2).</summary>
    public string ParametersText
    {
        get => ListText.Join(M.Parameters, ',');
        set => SetList<EventSetting>(m => m.Parameters, value, ',');
    }
}

/// <summary>
/// A path (cMUD's path editor): the speedwalk, with the direction buttons, the trashcan, Reverse, Expand and Collapse,
/// and the keypad adding directions where the caret is (<see cref="SettingsEditorViewModel.PathKeypadEnabled"/>). Each
/// button is an Undo step of its own.
/// </summary>
public sealed partial class PathNodeViewModel(PathSetting model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    private int _caret;

    private PathSetting M => (PathSetting)Current;

    public override string Label => Name.Length == 0 ? "(unnamed path)" : Name;
    public override string Detail => Preview(M.Speedwalk);
    public override string SearchText => base.SearchText + "\n" + M.Speedwalk;

    public string Speedwalk
    {
        get => M.Speedwalk;
        set => Set<PathSetting, string>(m => m.Speedwalk, (m, v) => m.Speedwalk = v, value ?? "");
    }

    /// <summary>The caret in the speedwalk box: where the buttons and the keypad add and delete directions.</summary>
    public int SpeedwalkCaret
    {
        get => Math.Clamp(_caret, 0, Speedwalk.Length);
        set => SetProperty(ref _caret, value);
    }

    /// <summary>cMUD's Enable Keypad: the keypad keys add their directions to the speedwalk (for every path of the editor).</summary>
    public bool KeypadEnabled
    {
        get => Owner.PathKeypadEnabled;
        set
        {
            if (Owner.PathKeypadEnabled == value) return;
            Owner.PathKeypadEnabled = value;
            OnPropertyChanged();
        }
    }

    /// <summary>The session's speedwalk directions (its <c>#DIR</c> settings, or cMUD's English directions).</summary>
    private AzMud.ZScript.Runtime.DirectionTable Directions => AzMud.ZScript.Runtime.DirectionTable.For(Owner.Profile);

    /// <summary>A path edit by a button: an Undo step of its own, the caret at <paramref name="caret"/>.</summary>
    private void Change(string path, int caret)
    {
        Owner.EndTyping();
        Speedwalk = path;
        Owner.EndTyping();
        SpeedwalkCaret = caret;
    }

    /// <summary>A direction button: that direction's speedwalk character goes in at the caret (<c>(in)</c> without one).</summary>
    [RelayCommand]
    public void AddDirection(Direction direction)
    {
        var step = Directions.StepFor(direction);
        var at = SpeedwalkCaret;
        Change(Speedwalk.Insert(at, step), at + step.Length);
    }

    /// <summary>The trashcan: the direction before the caret is taken off (one less of a counted one).</summary>
    [RelayCommand]
    public void DeleteDirection()
    {
        var (path, caret) = Directions.DeleteStepBefore(Speedwalk, SpeedwalkCaret);
        if (path != Speedwalk) Change(path, caret);
    }

    /// <summary>Reverse: the way back (<c>2nh</c> becomes <c>l2s</c>).</summary>
    [RelayCommand]
    public void ReversePath()
    {
        var path = Directions.Reverse(Speedwalk);
        Change(path, path.Length);
    }

    /// <summary>Expand: <c>3n</c> becomes <c>nnn</c>.</summary>
    [RelayCommand]
    public void ExpandPath()
    {
        var path = Directions.ExpandCounts(Speedwalk);
        Change(path, path.Length);
    }

    /// <summary>Collapse: <c>nnn</c> becomes <c>3n</c>.</summary>
    [RelayCommand]
    public void CollapsePath()
    {
        var path = Directions.CollapseCounts(Speedwalk);
        Change(path, path.Length);
    }

    /// <summary>The keypad's directions (zMUD's: 8 north… 7 north-west, - up, + down), as the path editor's keypad adds them.</summary>
    public static Direction? KeypadDirection(Avalonia.Input.Key key) => key switch
    {
        Avalonia.Input.Key.NumPad8 => Direction.North,
        Avalonia.Input.Key.NumPad2 => Direction.South,
        Avalonia.Input.Key.NumPad4 => Direction.West,
        Avalonia.Input.Key.NumPad6 => Direction.East,
        Avalonia.Input.Key.NumPad7 => Direction.NorthWest,
        Avalonia.Input.Key.NumPad9 => Direction.NorthEast,
        Avalonia.Input.Key.NumPad1 => Direction.SouthWest,
        Avalonia.Input.Key.NumPad3 => Direction.SouthEast,
        Avalonia.Input.Key.Subtract => Direction.Up,
        Avalonia.Input.Key.Add => Direction.Down,
        _ => null,
    };

    /// <summary>A key pressed in the speedwalk box: with the keypad enabled, a keypad direction goes in. True when it did.</summary>
    public bool HandleKeypad(Avalonia.Input.Key key, int caret)
    {
        if (!KeypadEnabled || KeypadDirection(key) is not { } direction) return false;
        SpeedwalkCaret = caret;
        AddDirection(direction);
        return true;
    }
}

public sealed class GaugeNodeViewModel(Gauge model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    private Gauge M => (Gauge)Current;

    public override string Label => M.Caption.Length > 0 ? M.Caption : Name;
    public override string SearchText => base.SearchText + "\n" + M.ValueExpression + "\n" + M.MaxExpression;

    public string Caption
    {
        get => M.Caption;
        set => Set<Gauge, string>(m => m.Caption, (m, v) => m.Caption = v, value ?? "");
    }

    public string ValueExpression
    {
        get => M.ValueExpression;
        set => Set<Gauge, string>(m => m.ValueExpression, (m, v) => m.ValueExpression = v, value ?? "");
    }

    public string MaxExpression
    {
        get => M.MaxExpression;
        set => Set<Gauge, string>(m => m.MaxExpression, (m, v) => m.MaxExpression = v, value ?? "");
    }

    /// <summary>Value at or below which the gauge shows its low colour.</summary>
    public string? LowExpression
    {
        get => M.LowExpression;
        set => Set<Gauge, string?>(m => m.LowExpression, (m, v) => m.LowExpression = v, string.IsNullOrEmpty(value) ? null : value);
    }

    public string? Color
    {
        get => M.Color;
        set => Set<Gauge, string?>(m => m.Color, (m, v) => m.Color = v, string.IsNullOrEmpty(value) ? null : value);
    }
}

public sealed class StatusBarNodeViewModel(StatusBarItem model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    private StatusBarItem M => (StatusBarItem)Current;

    public override string Label => Name.Length == 0 ? "(status item)" : Name;
    public override string Detail => Preview(M.Expression);
    public override string SearchText => base.SearchText + "\n" + M.Expression;

    public string Expression
    {
        get => M.Expression;
        set => Set<StatusBarItem, string>(m => m.Expression, (m, v) => m.Expression = v, value ?? "");
    }
}

public sealed class FunctionNodeViewModel(FunctionSetting model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    private FunctionSetting M => (FunctionSetting)Current;

    public override string Label => Name.Length == 0 ? "(unnamed function)" : Name;

    /// <summary>Comma-separated named parameters ($a, $b).</summary>
    public string ParametersText
    {
        get => ListText.Join(M.Parameters, ',');
        set => SetList<FunctionSetting>(m => m.Parameters, value, ',');
    }
}

public sealed class MenuItemNodeViewModel(MenuItem model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    private MenuItem M => (MenuItem)Current;

    public override string Label =>
        M.IsSeparator ? "──── (separator)" : M.Caption.Length > 0 ? M.Caption : Name.Length > 0 ? Name : "(no caption)";

    /// <summary>Displayed text (expanded when the menu is shown); "-" is a separator.</summary>
    public string Caption
    {
        get => M.Caption;
        set => Set<MenuItem, string>(m => m.Caption, (m, v) => m.Caption = v, value ?? "");
    }

    /// <summary>Name of the menu class whose items form this item's submenu.</summary>
    public string? SubMenuClass
    {
        get => M.SubMenuClass;
        set => Set<MenuItem, string?>(m => m.SubMenuClass, (m, v) => m.SubMenuClass = v, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }
}

public sealed class TabWordNodeViewModel(TabWord model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    private TabWord M => (TabWord)Current;

    public override string Label => Name.Length == 0 ? "(no word)" : Name;
    public override string Detail => Preview(M.Value);
    public override string SearchText => base.SearchText + "\n" + M.Value;

    /// <summary>Optional value substituted when the whole word is typed and Tab is pressed.</summary>
    public string? Value
    {
        get => M.Value;
        set => Set<TabWord, string?>(m => m.Value, (m, v) => m.Value = v, string.IsNullOrEmpty(value) ? null : value);
    }
}

public sealed class DirectionNodeViewModel(DirectionSetting model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    private DirectionSetting M => (DirectionSetting)Current;

    public override string Label =>
        (M.Character.Length == 0 ? "(no character)" : M.Character) +
        (string.IsNullOrEmpty(M.ReverseCharacter) ? "" : " ⇄ " + M.ReverseCharacter);

    public override string Detail =>
        Preview(string.Join(" | ", M.Commands) + (M.MapDirection is { } d ? $" · {d}" : ""));

    public override string SearchText => base.SearchText + "\n" + ListText.Join(M.Commands, '|');

    /// <summary>The speedwalk character; <see cref="SettingItem.Name"/> is the character for directions.</summary>
    public string Character
    {
        get => M.Character;
        set
        {
            if (Set<DirectionSetting, string>(m => m.Character, (m, v) => m.Character = v, value ?? "")) OnPropertyChanged(nameof(Name));
        }
    }

    public string? ReverseCharacter
    {
        get => M.ReverseCharacter;
        set => Set<DirectionSetting, string?>(m => m.ReverseCharacter, (m, v) => m.ReverseCharacter = v, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    /// <summary>The mapper direction; <see cref="DirectionChoice.None"/> when it is not a map direction.</summary>
    public DirectionChoice MapDirection
    {
        get => DirectionChoice.For(M.MapDirection);
        set => Set<DirectionSetting, Direction?>(m => m.MapDirection, (m, v) => m.MapDirection = v, value?.Value);
    }

    /// <summary>'|'-separated MUD commands; the first is what speedwalking sends.</summary>
    public string CommandsText
    {
        get => ListText.Join(M.Commands, '|');
        set => SetList<DirectionSetting>(m => m.Commands, value, '|');
    }
}

public sealed class LocationNodeViewModel(LocationSetting model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    private LocationSetting M => (LocationSetting)Current;

    public override string Label => Name.Length == 0 ? "(unnamed location)" : Name;
    public override string Detail => M.RoomId is { } id ? $"room {id}" : "";

    /// <summary>Map room key; empty = unknown.</summary>
    public decimal? RoomId
    {
        get => M.RoomId;
        set => Set<LocationSetting, int?>(m => m.RoomId, (m, v) => m.RoomId = v, value is { } id ? (int)id : null);
    }

    /// <summary>Marker colour as #rrggbb. Text that is not a colour is ignored.</summary>
    public string ColorText
    {
        get => M.Color.ToHex();
        set
        {
            if (!TryParseColor(value, out var color)) return;
            Set<LocationSetting, RgbColor>(m => m.Color, (m, v) => m.Color = v, color);
        }
    }

    /// <summary>GUID of the map object the location belongs to; empty = none.</summary>
    public string? MapGuid
    {
        get => M.MapGuid;
        set => Set<LocationSetting, string?>(m => m.MapGuid, (m, v) => m.MapGuid = v, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    internal static bool TryParseColor(string? text, out RgbColor color)
    {
        color = default;
        var hex = (text ?? "").Trim().TrimStart('#');
        if (hex.Length is not (3 or 6) || !hex.All(Uri.IsHexDigit)) return false;
        color = RgbColor.FromHex(hex);
        return true;
    }
}
