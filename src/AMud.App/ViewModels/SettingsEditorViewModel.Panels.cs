using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using AMud.App.Services;
using AMud.Core.Model;
using AMud.Import;
using AMud.Import.Xml;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>The tabs at the bottom of the editor panel.</summary>
public enum EditorTab { Script, Pattern, Wizard, Compiled, Xml, Test }

public sealed record EditorTabItem(EditorTab Tab, string Header)
{
    public override string ToString() => Header;
}

/// <summary>A button of the kind filter bar on the left (cMUD's filter buttons).</summary>
public sealed partial class KindFilterViewModel(SettingKind kind, SettingsEditorViewModel owner) : ViewModelBase
{
    public SettingKind Kind { get; } = kind;

    public string Badge => Kind == SettingKind.Class ? "▣" : SettingNodeViewModel.BadgeFor(Kind);

    public string Tip => Kind switch
    {
        SettingKind.Class => "Classes",
        SettingKind.Alias => "Aliases",
        SettingKind.Alarm => "Alarms",
        SettingKind.Macro => "Macros (keys)",
        SettingKind.Event => "Event handlers",
        SettingKind.StatusBar => "Status bar items",
        SettingKind.Menu => "Menu items",
        SettingKind.TabWord => "Tab words",
        SettingKind.Location => "Location markers",
        SettingKind.Path => "Paths",
        var k => k + "s",
    } + " (⌘-click to combine)";

    [ObservableProperty] public partial bool IsChecked { get; internal set; }

    /// <summary>A click: shows only this kind; with <paramref name="additive"/> (⌘/Ctrl held) toggles it.</summary>
    [RelayCommand]
    public void Toggle(bool additive = false) => owner.ToggleKindFilter(this, additive);
}

public enum PackageTabKind { All, Session, Package }

/// <summary>A package tab: All, the session's own settings, or a package (a loaded package or a window/module object).</summary>
public sealed partial class PackageTabViewModel(string name, PackageTabKind kind, ClassNodeViewModel? node) : ViewModelBase
{
    public string Name { get; } = name;

    public PackageTabKind Kind { get; } = kind;

    public ClassNodeViewModel? Node { get; } = node;

    /// <summary>Loaded with #LOAD or the session's package list (edits are written back to the package on Save).</summary>
    public bool IsLoadedPackage => Node?.IsLoadedPackage == true;

    public string? File => Node?.Folder.GetExtension(PackageLoader.PackageExtension);

    public string Tip => Kind switch
    {
        PackageTabKind.All => "Every setting of the session and its packages",
        PackageTabKind.Session => "The session's own settings",
        _ when IsLoadedPackage => $"Package {Name}: {File}",
        _ => $"{Node?.KindName} {Name}",
    };

    /// <summary>The top-level node belongs to this tab.</summary>
    public bool Contains(SettingNodeViewModel top) => Kind switch
    {
        PackageTabKind.All => true,
        PackageTabKind.Session => !SettingsEditorViewModel.IsPackageNode(top),
        _ => ReferenceEquals(top, Node),
    };

    public override string ToString() => Name;
}

/// <summary>An entry of the class selector above the tree ("(root)" or a class).</summary>
public sealed record ClassChoice(string Label, ClassNodeViewModel? Node)
{
    public override string ToString() => Label;
}

public sealed partial class SettingsEditorViewModel
{
    private readonly ConditionalWeakTable<TriggerNodeViewModel, PatternWizardViewModel> _patternWizards = new();
    private readonly ConditionalWeakTable<ScriptedNodeViewModel, ScriptWizardViewModel> _scriptWizards = new();
    private readonly ConditionalWeakTable<TriggerNodeViewModel, TriggerTesterViewModel> _triggerTesters = new();
    private bool _xmlEdited;
    private bool _settingXml;

    // ------------------------------------------------------------------ packages

    public ObservableCollection<PackageTabViewModel> Packages { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSharedPackage), nameof(SharedPackageNote))]
    [NotifyCanExecuteChangedFor(nameof(UnloadPackageCommand), nameof(MovePackageUpCommand), nameof(MovePackageDownCommand))]
    public partial PackageTabViewModel? SelectedPackage { get; set; }

    partial void OnSelectedPackageChanged(PackageTabViewModel? value)
    {
        _currentClass = null;
        OnPropertyChanged(nameof(CurrentClass));
        RefreshClassChoices();
        ApplyFilter();
        if (Selected is { } s && !InScope(s)) Selected = FirstVisible();
    }

    /// <summary>A top-level class that is a package of its own: a loaded package, or a window, module or map object.</summary>
    public static bool IsPackageNode(SettingNodeViewModel node) =>
        node is ClassNodeViewModel c && (c.IsLoadedPackage || c.Folder.ObjectType != ClassObjectType.Class);

    public bool IsSharedPackage => SelectedPackage?.IsLoadedPackage == true;

    public string SharedPackageNote => IsSharedPackage
        ? $"Shared package: Save writes it back to {SelectedPackage!.File}. Other sessions that use it get the changes when they load it again."
        : "";

    private void RefreshPackages()
    {
        var selected = SelectedPackage;
        var packages = Nodes.Where(IsPackageNode).Cast<ClassNodeViewModel>().Select(c => new PackageTabViewModel(c.Label, PackageTabKind.Package, c)).ToList();
        var session = Profile.Name.Length > 0 ? Profile.Name : "Session";
        if (packages.Any(p => string.Equals(p.Name, session, StringComparison.OrdinalIgnoreCase))) session += " (session)";
        var tabs = new List<PackageTabViewModel> { new("All", PackageTabKind.All, null), new(session, PackageTabKind.Session, null) };
        tabs.AddRange(packages);
        var same = tabs.Count == Packages.Count && tabs.Zip(Packages).All(p => p.First.Kind == p.Second.Kind && ReferenceEquals(p.First.Node, p.Second.Node) && p.First.Name == p.Second.Name);
        if (same) return;
        Packages.Clear();
        foreach (var t in tabs) Packages.Add(t);
        SelectedPackage = selected is null ? Packages[0]
            : Packages.FirstOrDefault(p => p.Kind == selected.Kind && ReferenceEquals(p.Node, selected.Node)) ?? Packages[0];
    }

    private PackageLibrary Library => new(Options.PackageLibraryDirectory ?? AppPaths.PackagesDirectory);

    /// <summary>Asks for a file to open (title, filters); set by the view.</summary>
    public Func<string, IReadOnlyList<FileFilter>, Task<string?>>? PickFile { get; set; }

    /// <summary>Asks for a file to save (title, suggested name, filters); set by the view.</summary>
    public Func<string, string, IReadOnlyList<FileFilter>, Task<string?>>? PickSaveFile { get; set; }

    /// <summary>Asks for a line of text (question, default); set by the view.</summary>
    public Func<string, string?, Task<string?>>? Prompt { get; set; }

    /// <summary>Packages in the shared library (Library ▾).</summary>
    public ObservableCollection<LibraryPackageItemViewModel> LibraryPackages { get; } = [];

    [RelayCommand]
    public void RefreshLibrary()
    {
        LibraryPackages.Clear();
        var loaded = PackageLoader.GetPaths(Profile);
        try
        {
            foreach (var p in Library.List())
                LibraryPackages.Add(new LibraryPackageItemViewModel(p, loaded.Contains(p.Name, StringComparer.OrdinalIgnoreCase), this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = "The package library could not be read: " + ex.Message;
        }
        OnPropertyChanged(nameof(HasLibraryPackages));
    }

    public bool HasLibraryPackages => LibraryPackages.Count > 0;

    /// <summary>Load Package…: a package file is copied into the shared library and loaded into this session.</summary>
    [RelayCommand]
    private async Task LoadPackage()
    {
        if (PickFile is null) return;
        var path = await PickFile("Load Package", [new FileFilter("cMUD packages and exports", ["*.pkg", "*.xml", "*.txt", "*.json"])]);
        if (path is null) return;
        try
        {
            var package = Library.Import(path);
            LoadLibraryPackage(package.Name);
        }
        catch (Exception ex) when (ex is SettingsImportException or IOException or UnauthorizedAccessException)
        {
            StatusText = "Package not loaded: " + ex.Message;
        }
    }

    /// <summary>Loads library package <paramref name="name"/> into the session (#LOAD) and records it in the session's package list.</summary>
    public bool LoadLibraryPackage(string name)
    {
        try
        {
            var module = PackageLoader.Load(Profile, name, AppPaths.SessionDirectory(Profile), Library);
            if (!PackageLoader.GetPaths(Profile).Contains(name, StringComparer.OrdinalIgnoreCase)) PackageLoader.AddLibraryPackage(Profile, name);
            _changed(null);
            _save();
            Sync();
            if (Packages.FirstOrDefault(p => p.Node?.Folder == module) is { } tab) SelectedPackage = tab;
            StatusText = $"Package {name} loaded.";
            RefreshLibrary();
            return true;
        }
        catch (Exception ex) when (ex is SettingsImportException or IOException or UnauthorizedAccessException)
        {
            StatusText = "Package not loaded: " + ex.Message;
            return false;
        }
    }

    private bool CanUnload() => SelectedPackage?.IsLoadedPackage == true;

    /// <summary>Unloads the selected package from the session (#UNLOAD) and takes it off the session's package list.</summary>
    [RelayCommand(CanExecute = nameof(CanUnload))]
    private async Task UnloadPackage()
    {
        if (SelectedPackage is not { IsLoadedPackage: true, Node: { } node } tab) return;
        if (Walk([node]).Any(n => n.IsModified || n.IsNew || n.IsMoved) && Ask is not null)
        {
            var answer = await Ask($"The package {tab.Name} has unsaved changes. Unload it and lose them?", ["Unload", "Cancel"]);
            if (answer != 0) return;
        }
        var file = tab.File;
        PackageLoader.Unload(Profile, node.Folder.Name);
        var name = node.Folder.Name;
        PackageLoader.SetPaths(Profile, PackageLoader.GetPaths(Profile).Where(p =>
            !string.Equals(p, name, StringComparison.OrdinalIgnoreCase) && !string.Equals(p, file, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(PackageLoader.NameOf(p), name, StringComparison.OrdinalIgnoreCase)));
        foreach (var n in Walk([node])) _modified.Remove(n);
        _touchedPackages.Remove(node.Folder);
        _changed(null);
        _save();
        Sync();
        SelectedPackage = Packages[0];
        StatusText = $"Package {name} unloaded.";
        RefreshLibrary();
    }

    private int LoadedIndex(int delta)
    {
        if (SelectedPackage is not { IsLoadedPackage: true, Node: { } node }) return -1;
        var loaded = PackageLoader.Loaded(Profile).ToList();
        var i = loaded.IndexOf(node.Folder);
        return i < 0 || i + delta < 0 || i + delta >= loaded.Count ? -1 : i;
    }

    private bool CanMovePackageUp() => LoadedIndex(-1) >= 0;

    private bool CanMovePackageDown() => LoadedIndex(+1) >= 0;

    /// <summary>Moves the selected package up the session's package list (cMUD's load order; earlier packages come first).</summary>
    [RelayCommand(CanExecute = nameof(CanMovePackageUp))]
    private void MovePackageUp() => MovePackage(-1);

    /// <summary>Moves the selected package down the session's package list.</summary>
    [RelayCommand(CanExecute = nameof(CanMovePackageDown))]
    private void MovePackageDown() => MovePackage(+1);

    /// <summary>
    /// Moves the selected loaded package <paramref name="delta"/> places in the session's package list, as cMUD's Up/Down
    /// buttons do: the list (<see cref="PackageLoader.GetPaths"/>, the order packages load in when the session opens) and
    /// the modules' order in the session (which decides between settings of the same name) change together.
    /// </summary>
    public bool MovePackage(int delta)
    {
        if (LoadedIndex(delta) is var i && i < 0 || SelectedPackage?.Node is not { } node) return false;
        var loaded = PackageLoader.Loaded(Profile).ToList();
        var other = loaded[i + delta];
        var target = Profile.Root.Children.ToList().IndexOf(other);
        Profile.Root.Remove(node.Folder);
        if (delta > 0) target = Profile.Root.Children.ToList().IndexOf(other) + 1;
        Profile.Root.Insert(Math.Clamp(target, 0, Profile.Root.Children.Count), node.Folder);
        PackageLoader.SetPaths(Profile, PackageLoader.OrderPaths(Profile));
        _changed(null);
        _save();
        Sync();
        if (Packages.FirstOrDefault(p => p.Node?.Folder == node.Folder) is { } tab) SelectedPackage = tab;
        StatusText = $"Package {node.Folder.Name} moved {(delta < 0 ? "up" : "down")}.";
        return true;
    }

    /// <summary>New Package…: an empty package in the shared library, loaded into this session.</summary>
    [RelayCommand]
    private async Task NewPackage()
    {
        var name = Prompt is null ? "New package" : await Prompt("Name of the new package:", "");
        if (string.IsNullOrWhiteSpace(name)) return;
        CreatePackage(name.Trim());
    }

    public bool CreatePackage(string name)
    {
        try
        {
            if (Library.Contains(name))
            {
                StatusText = $"A package called {name} already exists in the library.";
                return false;
            }
            Library.Save(name, new Profile { Name = name });
            return LoadLibraryPackage(name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = "Package not created: " + ex.Message;
            return false;
        }
    }

    /// <summary>Export…: the selected class, or the selected package tab, as a cMUD package, cMUD XML or native JSON.</summary>
    [RelayCommand]
    private async Task Export()
    {
        if (PickSaveFile is null) return;
        var (name, items) = ExportTarget();
        var path = await PickSaveFile($"Export {name}", name + ".pkg",
            [new FileFilter("cMUD package", ["*.pkg"]), new FileFilter("cMUD XML", ["*.xml"]), new FileFilter("aMUD package", ["*.json"])]);
        if (path is not null) ExportTo(path);
    }

    /// <summary>
    /// What Export writes: the selected class, else the package tab's settings (always the tab's with
    /// <paramref name="selectedClass"/> false: File › Save Package As, Export XML (All)).
    /// </summary>
    public (string Name, IReadOnlyList<SettingItem> Items) ExportTarget(bool selectedClass = true)
    {
        if (selectedClass && Selected is ClassNodeViewModel { IsNew: false } c) return (c.Label, [c.Folder]);
        return SelectedPackage switch
        {
            { Kind: PackageTabKind.Package, Node: { } n } => (n.Label, n.Folder.Children.ToList()),
            { Kind: PackageTabKind.Session } => (Profile.Name, Profile.Root.Children.Where(i => _map.TryGetValue(i, out var node) && !IsPackageNode(node)).ToList()),
            _ => (Profile.Name, Profile.Root.Children.ToList()),
        };
    }

    public bool ExportTo(string path, bool selectedClass = true)
    {
        var (name, items) = ExportTarget(selectedClass);
        try
        {
            PackageExport.Export(items, path, name);
            StatusText = $"Exported {name} to {path}" + (IsDirty ? " (unsaved changes are not included)." : ".");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            StatusText = "Export failed: " + ex.Message;
            return false;
        }
    }

    // ------------------------------------------------------------------ filters

    public IReadOnlyList<KindFilterViewModel> KindFilters { get; }

    /// <summary>Filters by name, pattern, script and value (⌘F).</summary>
    [ObservableProperty] public partial string SearchText { get; set; } = "";

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    /// <summary>Show class folders (cMUD's top filter button); off lists the settings without their classes.</summary>
    [ObservableProperty] public partial bool ShowClassFolders { get; set; } = true;

    partial void OnShowClassFoldersChanged(bool value)
    {
        foreach (var n in Nodes) n.RefreshTreeChildren();
        ApplyFilter();
    }

    public bool IsKindFiltered => KindFilters.Any(f => f.IsChecked);

    private bool IsFiltering => IsKindFiltered || SearchText.Trim().Length > 0;

    internal void ToggleKindFilter(KindFilterViewModel filter, bool additive)
    {
        if (additive) filter.IsChecked = !filter.IsChecked;
        else
        {
            var only = filter.IsChecked && KindFilters.Count(f => f.IsChecked) == 1;
            foreach (var f in KindFilters) f.IsChecked = !only && ReferenceEquals(f, filter);
        }
        OnPropertyChanged(nameof(IsKindFiltered));
        ApplyFilter();
    }

    /// <summary>The All button: every kind, and the search cleared.</summary>
    [RelayCommand]
    public void ClearFilters()
    {
        foreach (var f in KindFilters) f.IsChecked = false;
        OnPropertyChanged(nameof(IsKindFiltered));
        if (SearchText.Length > 0) SearchText = "";
        else ApplyFilter();
    }

    /// <summary>
    /// cMUD's View › Aliases, Triggers...: only the settings of <paramref name="kind"/> are listed (every kind when null),
    /// the search cleared.
    /// </summary>
    public void ShowOnly(SettingKind? kind)
    {
        foreach (var f in KindFilters) f.IsChecked = f.Kind == kind;
        OnPropertyChanged(nameof(IsKindFiltered));
        if (SearchText.Length > 0) SearchText = "";
        else ApplyFilter();
    }

    [RelayCommand]
    private void ToggleClassFolders() => ShowClassFolders = !ShowClassFolders;

    private bool Matches(SettingNodeViewModel node)
    {
        if (IsKindFiltered && !KindFilters.Any(f => f.IsChecked && f.Kind == node.Kind)) return false;
        var search = SearchText.Trim();
        return search.Length == 0 || node.SearchText.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Recomputes which nodes the tree shows (kind filter, search, package tab, class selector).</summary>
    public void ApplyFilter()
    {
        var filtering = IsFiltering;
        foreach (var top in Nodes)
        {
            var inTab = SelectedPackage?.Contains(top) ?? true;
            if (!inTab)
            {
                Filter(top, filtering, forceHidden: true);
                continue;
            }
            Filter(top, filtering, forceHidden: false);
        }
        UpdateTreeRoots();
    }

    private bool Filter(SettingNodeViewModel node, bool filtering, bool forceHidden)
    {
        if (node is ClassNodeViewModel c)
        {
            var any = false;
            foreach (var child in c.Children) any |= Filter(child, filtering, forceHidden);
            var visible = !forceHidden && (!filtering || any || Matches(node));
            if (visible && filtering && any) c.IsExpanded = true;
            c.IsFilteredIn = visible;
            return visible && (any || Matches(node) || !filtering);
        }
        var shown = !forceHidden && (!filtering || Matches(node));
        node.IsFilteredIn = shown;
        return shown;
    }

    /// <summary>What the tree shows at its top level.</summary>
    [ObservableProperty] public partial IEnumerable<SettingNodeViewModel> TreeRoots { get; private set; } = [];

    private void UpdateTreeRoots()
    {
        IEnumerable<SettingNodeViewModel> roots;
        var scope = ScopeChildren();
        if (ShowClassFolders) roots = SortOrder == TreeSortOrder.None ? scope : Sorted(scope);
        else
            roots = Sorted(Walk(scope).Where(n => !n.IsClass && n.IsFilteredIn && IsShown(n)).ToList());
        if (SortOrder != TreeSortOrder.None) ResortTree();
        if (!ReferenceEquals(roots, TreeRoots)) TreeRoots = roots;
    }

    private IEnumerable<SettingNodeViewModel> ScopeChildren()
    {
        if (CurrentClass is { } c) return c.Children;
        if (SelectedPackage is { Kind: PackageTabKind.Package, Node: { } n })
        {
            if (_packageRoot.Count != 1 || !ReferenceEquals(_packageRoot[0], n))
            {
                _packageRoot.Clear();
                _packageRoot.Add(n);
            }
            n.IsExpanded = true;
            return _packageRoot;
        }
        return Nodes;
    }

    private readonly ObservableCollection<SettingNodeViewModel> _packageRoot = [];

    private bool InScope(SettingNodeViewModel node)
    {
        var top = node;
        while (top.Parent is not null) top = top.Parent;
        return (SelectedPackage?.Contains(top) ?? true) && (CurrentClass is null || IsInside(node, CurrentClass));
    }

    /// <summary>The class selector ("(root)" and the classes of the package tab).</summary>
    public ObservableCollection<ClassChoice> ClassChoices { get; } = [];

    private ClassNodeViewModel? _currentClass;

    /// <summary>The class the tree is rooted at (null: the whole package tab).</summary>
    public ClassNodeViewModel? CurrentClass
    {
        get => _currentClass;
        set
        {
            if (ReferenceEquals(_currentClass, value)) return;
            _currentClass = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedClassChoice));
            ApplyFilter();
        }
    }

    public ClassChoice? SelectedClassChoice
    {
        get => ClassChoices.FirstOrDefault(c => ReferenceEquals(c.Node, CurrentClass)) ?? ClassChoices.FirstOrDefault();
        set => CurrentClass = value?.Node;
    }

    private void RefreshClassChoices()
    {
        ClassChoices.Clear();
        ClassChoices.Add(new ClassChoice("(root)", null));
        void Add(IEnumerable<SettingNodeViewModel> nodes, int depth)
        {
            foreach (var c in nodes.OfType<ClassNodeViewModel>())
            {
                ClassChoices.Add(new ClassChoice(new string(' ', depth * 3) + c.Label, c));
                Add(c.Children, depth + 1);
            }
        }
        Add(Nodes.Where(n => SelectedPackage?.Contains(n) ?? true), 0);
        OnPropertyChanged(nameof(SelectedClassChoice));
    }

    // ------------------------------------------------------------------ the editor panel

    partial void OnSelectedChanged(SettingNodeViewModel? oldValue, SettingNodeViewModel? newValue)
    {
        if (oldValue is not null) oldValue.PropertyChanged -= OnSelectedNodeChanged;
        if (newValue is not null) newValue.PropertyChanged += OnSelectedNodeChanged;
        OnPropertyChanged(nameof(ShowExternalChangeNotice));
        OnPropertyChanged(nameof(ExternalChangeText));
        _xmlEdited = false;
        XmlError = null;
        RebuildTabs();
        OnPropertyChanged(nameof(PatternWizard));
        OnPropertyChanged(nameof(ScriptWizard));
        OnPropertyChanged(nameof(TriggerTester));
        OnPropertyChanged(nameof(HasSelectionValue));
        OnPropertyChanged(nameof(IsSelectionInSharedPackage));
        NotifySelectionCommands();
        RefreshPanels();
    }

    /// <summary>The bottom tabs of the selected setting (Compiled Code and XML with View › Show advanced tabs).</summary>
    private void RebuildTabs()
    {
        var newValue = Selected;
        var tabs = new List<EditorTabItem>();
        if (newValue is not null)
        {
            tabs.Add(new EditorTabItem(EditorTab.Script, newValue switch
            {
                ScriptedNodeViewModel => "Script Text",
                VariableNodeViewModel => "Value",
                ClassNodeViewModel => "Scripts",
                _ => "Settings",
            }));
            if (newValue is TriggerNodeViewModel) tabs.Add(new EditorTabItem(EditorTab.Pattern, "Pattern"));
            if (newValue is ScriptedNodeViewModel) tabs.Add(new EditorTabItem(EditorTab.Wizard, "Wizard"));
            if (ShowAdvancedTabs && newValue.CompiledSource is not null) tabs.Add(new EditorTabItem(EditorTab.Compiled, "Compiled Code"));
            if (ShowAdvancedTabs) tabs.Add(new EditorTabItem(EditorTab.Xml, "XML"));
            // cMUD's Test Pattern tab (the Trigger Tester).
            if (newValue is TriggerNodeViewModel) tabs.Add(new EditorTabItem(EditorTab.Test, "Test Pattern"));
        }
        var previous = ActiveTab?.Tab;
        AvailableTabs = tabs;
        ActiveTab = tabs.FirstOrDefault(t => t.Tab == previous && t.Tab is EditorTab.Compiled or EditorTab.Xml or EditorTab.Test) ?? tabs.FirstOrDefault();
    }

    public bool HasSelectionValue => Selected is not null;

    private void OnSelectedNodeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingNodeViewModel.HasExternalChange) or nameof(SettingNodeViewModel.ExternalChangeText) or "" or null)
        {
            OnPropertyChanged(nameof(ShowExternalChangeNotice));
            OnPropertyChanged(nameof(ExternalChangeText));
        }
    }

    /// <summary>The selected setting changed outside the editor while it had unsaved edits (Reload / Keep mine).</summary>
    public bool ShowExternalChangeNotice => Selected?.HasExternalChange == true;

    public string ExternalChangeText => Selected?.ExternalChangeText ?? "";

    /// <summary>The selected setting is in a loaded (shared) package.</summary>
    public bool IsSelectionInSharedPackage
    {
        get
        {
            var top = Selected;
            while (top?.Parent is not null) top = top.Parent;
            return top is ClassNodeViewModel { IsLoadedPackage: true };
        }
    }

    [ObservableProperty] public partial IReadOnlyList<EditorTabItem> AvailableTabs { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsScriptTab), nameof(IsPatternTab), nameof(IsWizardTab), nameof(IsCompiledTab), nameof(IsXmlTab), nameof(IsTestTab))]
    public partial EditorTabItem? ActiveTab { get; set; }

    partial void OnActiveTabChanged(EditorTabItem? value)
    {
        OnPropertyChanged(nameof(IsMorePanelVisible));
        OnPropertyChanged(nameof(MoreLabel));
        if (value?.Tab == EditorTab.Wizard) ScriptWizard?.Load();
        RefreshPanels();
    }

    public bool IsScriptTab => ActiveTab?.Tab == EditorTab.Script;
    public bool IsPatternTab => ActiveTab?.Tab == EditorTab.Pattern;
    public bool IsWizardTab => ActiveTab?.Tab == EditorTab.Wizard;
    public bool IsCompiledTab => ActiveTab?.Tab == EditorTab.Compiled;
    public bool IsXmlTab => ActiveTab?.Tab == EditorTab.Xml;
    public bool IsTestTab => ActiveTab?.Tab == EditorTab.Test;

    /// <summary>Shows a tab of the selected setting (if it has it).</summary>
    public void SelectTab(EditorTab tab)
    {
        if (AvailableTabs.FirstOrDefault(t => t.Tab == tab) is { } item) ActiveTab = item;
    }

    /// <summary>A setting's own button for one of its tabs (the wizard and tester buttons of the trigger panel).</summary>
    internal void ShowTab(SettingNodeViewModel node, EditorTab tab)
    {
        if (!ReferenceEquals(Selected, node)) Selected = node;
        SelectTab(tab);
    }

    /// <summary>cMUD's More/Less options panel; stays open while other settings are selected.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MoreLabel), nameof(IsMorePanelVisible))]
    public partial bool ShowMoreOptions { get; set; } = true;

    /// <summary>
    /// The options panel is shown: <see cref="ShowMoreOptions"/>, except on the wizard tabs, which need the room (cMUD
    /// warns that the wizard may not fit with the panel open); More there opens it anyway.
    /// </summary>
    public bool IsMorePanelVisible => ShowMoreOptions && (_moreOnWizard || !(IsPatternTab || IsWizardTab));

    private bool _moreOnWizard;

    public string MoreLabel => IsMorePanelVisible ? "Less ▾" : "More ▴";

    [RelayCommand]
    private void ToggleMore()
    {
        if (IsPatternTab || IsWizardTab)
        {
            _moreOnWizard = !IsMorePanelVisible;
            if (_moreOnWizard) ShowMoreOptions = true;
        }
        else ShowMoreOptions = !ShowMoreOptions;
        OnPropertyChanged(nameof(IsMorePanelVisible));
        OnPropertyChanged(nameof(MoreLabel));
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CaretText))]
    public partial int CaretLine { get; set; } = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CaretText))]
    public partial int CaretColumn { get; set; } = 1;

    public string CaretText => $"Line: {CaretLine}  Col: {CaretColumn}";

    private bool HideWizard => Options.GetHideWizard?.Invoke() ?? false;

    /// <summary>The Pattern Wizard of the selected trigger.</summary>
    public PatternWizardViewModel? PatternWizard => Selected is TriggerNodeViewModel t
        ? _patternWizards.GetValue(t, node =>
        {
            var w = new PatternWizardViewModel(node, Options.RecentLines, TestCompiler);
            w.NextRequested += (_, _) => SelectTab(EditorTab.Wizard);
            return w;
        })
        : null;

    /// <summary>The Trigger Tester (Test Pattern tab) of the selected trigger.</summary>
    public TriggerTesterViewModel? TriggerTester => Selected is TriggerNodeViewModel t
        ? _triggerTesters.GetValue(t, node => new TriggerTesterViewModel(node, Options.RecentLines, TestCompiler))
        : null;

    /// <summary>The session's pattern compiler (the trigger processor's), else one without a session.</summary>
    private AMud.Core.Scripting.IPatternCompiler TestCompiler() => Options.PatternCompiler?.Invoke() ?? PatternTesting.StandaloneCompiler();

    /// <summary>The Script Wizard of the selected scripted setting.</summary>
    public ScriptWizardViewModel? ScriptWizard => Selected is ScriptedNodeViewModel s
        ? _scriptWizards.GetValue(s, node => new ScriptWizardViewModel(node, Options.GetHideWizard, Options.SetHideWizard))
        : null;

    /// <summary>The Compiled Code tab of the selected setting.</summary>
    [ObservableProperty] public partial CompiledCodeResult? CompiledCode { get; private set; }

    /// <summary>The XML tab: the selected setting in cMUD XML (editable except for classes).</summary>
    [ObservableProperty] public partial string XmlText { get; set; } = "";

    partial void OnXmlTextChanged(string value)
    {
        if (!_settingXml) _xmlEdited = true;
    }

    [ObservableProperty] public partial string? XmlError { get; private set; }

    /// <summary>A class's XML holds the whole class; it is shown but not applied back.</summary>
    public bool IsXmlEditable => Selected is not null and not ClassNodeViewModel;

    /// <summary>The panels that depend on the selected setting's content (Compiled Code, XML).</summary>
    private void RefreshPanels()
    {
        OnPropertyChanged(nameof(IsXmlEditable));
        if (Selected is not { } node)
        {
            CompiledCode = null;
            SetXml("");
            return;
        }
        if (IsCompiledTab) CompiledCode = ScriptAnalysis.Analyze(node);
        if (IsXmlTab && !_xmlEdited) SetXml(XmlFor(node));
    }

    private void SetXml(string xml)
    {
        _settingXml = true;
        try { XmlText = xml; }
        finally { _settingXml = false; }
    }

    /// <summary>The cMUD XML of a node (a class with its contents, a setting as edited).</summary>
    public static string XmlFor(SettingNodeViewModel node)
    {
        try
        {
            var item = node is ClassNodeViewModel c ? c.Folder : node.Current;
            return CmudXmlWriter.Write(new Profile(), [item]);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return $"<!-- {ex.Message} -->";
        }
    }

    /// <summary>Apply XML: parses the XML tab with the cMUD XML reader into the selected setting's draft.</summary>
    [RelayCommand]
    private void ApplyXmlText() => ApplyXml();

    public bool ApplyXml()
    {
        if (Selected is not { } node || node is ClassNodeViewModel) return false;
        try
        {
            var result = CmudXmlReader.Read(XmlText);
            var items = result.Profile.Root.Children;
            if (items.Count != 1)
            {
                XmlError = $"The XML must hold exactly one setting (it has {items.Count}).";
                return false;
            }
            if (items[0].GetType() != node.Model.GetType())
            {
                XmlError = $"The XML is a {SettingNodeViewModel.KindNameFor(items[0].Kind).ToLowerInvariant()}, not a {node.KindName.ToLowerInvariant()}.";
                return false;
            }
            XmlError = null;
            node.ApplyContent(items[0]);
            _xmlEdited = false;
            RefreshPanels();
            return true;
        }
        catch (SettingsImportException ex)
        {
            XmlError = ex.Message;
            return false;
        }
    }

    /// <summary>Throw the XML edits away and show the setting's XML again.</summary>
    [RelayCommand]
    private void ResetXml()
    {
        _xmlEdited = false;
        XmlError = null;
        RefreshPanels();
    }

    [RelayCommand]
    private void ShowCompiled() => SelectTab(EditorTab.Compiled);
}

/// <summary>A package of the shared library in the Library ▾ list.</summary>
public sealed partial class LibraryPackageItemViewModel(LibraryPackage package, bool loaded, SettingsEditorViewModel owner) : ViewModelBase
{
    public LibraryPackage Package { get; } = package;

    public string Name => Package.Name;

    public bool IsLoaded { get; } = loaded;

    public string Detail => IsLoaded ? "loaded" : Package.IsNative ? "aMUD package" : "cMUD package";

    [RelayCommand(CanExecute = nameof(CanLoad))]
    private void Load() => owner.LoadLibraryPackage(Name);

    private bool CanLoad() => !IsLoaded;
}
