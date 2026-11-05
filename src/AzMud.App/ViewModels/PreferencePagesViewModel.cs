using System.Collections.ObjectModel;
using AzMud.App.Preferences;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// What the Preferences window and Map Preferences share, as cMUD's windows do: the categories in a list on the left,
/// each category's pages as tabs across the top, the page's rows (<see cref="PreferenceItemViewModel"/>) in groups, a
/// search across every page, and OK / Apply / Cancel. Rows keep their edits as drafts; nothing is stored until OK or
/// Apply (<see cref="StoreDrafts"/>). The windows are their rows' <see cref="IPreferenceItemHost"/>.
/// </summary>
public abstract partial class PreferencePagesViewModel : ViewModelBase
{
    private PreferencePageNode? _selectedNode;
    private PreferencePageNode? _selectedCategory;
    private bool _switchingCategory;

    /// <summary>Every row of the window.</summary>
    public abstract IReadOnlyCollection<PreferenceItemViewModel> Items { get; }

    /// <summary>The row of a preference id, or null.</summary>
    public PreferenceItemViewModel? Item(string id) => Items.FirstOrDefault(i => i.Definition.Answers(id));

    /// <summary>Sets the categories and shows <paramref name="page"/> (null or not found: the first page).</summary>
    protected void Initialize(IReadOnlyList<PreferencePageNode> nodes, string? page)
    {
        Nodes = nodes;
        SelectedNode = Find(page) ?? Nodes[0];
    }

    // ------------------------------------------------------------------ navigation and search

    /// <summary>The categories (the list on the left), each with its pages.</summary>
    public IReadOnlyList<PreferencePageNode> Nodes { get; private set; } = [];

    /// <summary>The category shown (the list's selection). Choosing one shows its first page.</summary>
    public PreferencePageNode? SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            // The list clears its selection while it is rebuilt: the category shown stays.
            if (value is null || ReferenceEquals(value, _selectedCategory)) return;
            _selectedCategory = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Pages));
            OnPropertyChanged(nameof(ShowTabs));
            if (!_switchingCategory && SelectedNode?.Category != value.Category) SelectedNode = value.Children.FirstOrDefault() ?? value;
        }
    }

    /// <summary>The selected category's pages (the tabs).</summary>
    public IReadOnlyList<PreferencePageNode> Pages => SelectedCategory?.Children ?? [];

    /// <summary>The tabs show when the category has more than one page (cMUD's Sounds has none), and not while searching.</summary>
    public bool ShowTabs => !IsSearching && Pages.Count > 1;

    /// <summary>
    /// The page shown (the selected tab). Setting a category shows its first page; setting a page of another category
    /// selects that category too. Choosing a page ends the search.
    /// </summary>
    public PreferencePageNode? SelectedNode
    {
        get => _selectedNode;
        set
        {
            // The tab strip clears its selection while its pages change: the page shown stays.
            if (value is null || _switchingCategory) return;
            if (value.Page is null) value = value.Children.FirstOrDefault() ?? value;
            if (Nodes.FirstOrDefault(n => n.Category == value.Category) is { } category && !ReferenceEquals(category, _selectedCategory))
            {
                // The tabs change first. The page is set after: the tab strip's binding reads the page back while its
                // items change, and would not show a page it read before the page was one of its items.
                _switchingCategory = true;
                try
                {
                    SelectedCategory = category;
                }
                finally
                {
                    _switchingCategory = false;
                }
            }
            _selectedNode = value;
            OnPropertyChanged();
            OnPageShown();
            if (SearchText.Length > 0) SearchText = ""; // Rebuild runs from there
            else Rebuild();
        }
    }

    /// <summary>The page shown changed (before its rows are built).</summary>
    protected virtual void OnPageShown() { }

    /// <summary>Filters the preferences of every page (label, help, id, category and page).</summary>
    [ObservableProperty] public partial string SearchText { get; set; } = "";

    partial void OnSearchTextChanged(string value)
    {
        Rebuild();
        OnPropertyChanged(nameof(ShowTabs));
    }

    public bool IsSearching => SearchText.Trim().Length > 0;

    /// <summary>What the page area shows: the selected page, or the search results by page.</summary>
    public ObservableCollection<PreferenceGroupViewModel> Groups { get; } = [];

    /// <summary>Where the page area is ("Category › Page"), or what the search found.</summary>
    [ObservableProperty] public partial string Heading { get; set; } = "";

    [ObservableProperty] public partial bool HasNoResults { get; set; }

    /// <summary>Every item in <see cref="Groups"/>.</summary>
    public IEnumerable<PreferenceItemViewModel> VisibleItems => Groups.SelectMany(g => g.Items);

    /// <summary>Shows a category (its first page) or "Category/Page".</summary>
    public bool ShowPage(string path)
    {
        if (Find(path) is not { } node) return false;
        SelectedNode = node;
        return true;
    }

    /// <summary>The "Category/Page" (or "Category") a path names now; the Preferences window maps older names.</summary>
    protected virtual string ResolvePath(string path) => string.Join('/', path.Split('/', 2, StringSplitOptions.TrimEntries));

    /// <summary>The node of a category or page (a page the category does not show: the category), or null.</summary>
    protected PreferencePageNode? Find(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var parts = ResolvePath(path).Split('/', 2, StringSplitOptions.TrimEntries);
        var category = Nodes.FirstOrDefault(n => string.Equals(n.Category, parts[0], StringComparison.OrdinalIgnoreCase));
        if (category is null || parts.Length == 1) return category;
        return category.Children.FirstOrDefault(n => string.Equals(n.Page, parts[1], StringComparison.OrdinalIgnoreCase)) ?? category;
    }

    /// <summary>A page's rows, in their groups.</summary>
    protected abstract IEnumerable<PreferenceGroupViewModel> PageGroups(PreferencePageNode page);

    /// <summary>The rows that match every word of a search, grouped by the page they are on.</summary>
    protected virtual IEnumerable<PreferenceGroupViewModel> SearchGroups(IReadOnlyList<string> words) =>
        Items.Where(i => i.Matches(words)).GroupBy(i => i.Location).Select(g => new PreferenceGroupViewModel(g.Key, g.ToList()));

    private void Rebuild()
    {
        Groups.Clear();
        var words = SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length > 0)
        {
            foreach (var group in SearchGroups(words)) Groups.Add(group);
            var count = Groups.Sum(g => g.Items.Count);
            Heading = count == 0 ? $"No preferences match \"{SearchText.Trim()}\"" : $"{count} preference{(count == 1 ? "" : "s")} match \"{SearchText.Trim()}\"";
            HasNoResults = count == 0;
        }
        else if (SelectedNode is { Page: { } page } node)
        {
            foreach (var group in PageGroups(node)) Groups.Add(group);
            Heading = $"{node.Category} › {page}";
            HasNoResults = false;
        }
        OnPropertyChanged(nameof(IsSearching));
        OnPropertyChanged(nameof(PageTitle));
        OnRebuilt();
        foreach (var item in VisibleItems) item.Refresh();
    }

    /// <summary>The page area was rebuilt (a page, or the search results).</summary>
    protected virtual void OnRebuilt() { }

    /// <summary>
    /// Items in groups: a new group starts at each of <paramref name="starts"/>' ids (with its title, if any); a page not
    /// split is one group.
    /// </summary>
    protected static IEnumerable<PreferenceGroupViewModel> InGroups(IReadOnlyList<(string FirstId, string? Title)> starts, IEnumerable<PreferenceItemViewModel> items)
    {
        var title = "";
        var group = new List<PreferenceItemViewModel>();
        foreach (var item in items)
        {
            var start = starts.Select((s, i) => (s, i)).FirstOrDefault(x => string.Equals(x.s.FirstId, item.Definition.Id, StringComparison.OrdinalIgnoreCase));
            if (start.s.FirstId is not null)
            {
                if (group.Count > 0) yield return new PreferenceGroupViewModel(title, group);
                title = start.s.Title ?? "";
                group = [];
            }
            group.Add(item);
        }
        if (group.Count > 0) yield return new PreferenceGroupViewModel(title, group);
    }

    /// <summary>The page area's title: the category shown, or what the search found.</summary>
    public string PageTitle => IsSearching ? Heading : SelectedCategory?.Category ?? "";

    // ------------------------------------------------------------------ the rows' host (IPreferenceItemHost, with the windows' IsSessionScope)

    public abstract string Current(PreferenceDefinition d, bool session);

    public abstract bool HasSessionValue(PreferenceDefinition d);

    public abstract string? StoredSession(PreferenceDefinition d);

    public abstract string? StoredApp(PreferenceDefinition d);

    public abstract string InheritedValue(PreferenceDefinition d);

    public abstract string? Suggest(PreferenceDefinition d);

    public abstract IReadOnlyList<string> FontFamilies { get; }

    public abstract string? ReadOnlyReason(PreferenceDefinition d);

    public abstract string IdText(PreferenceDefinition d);

    public virtual string Note(PreferenceDefinition d) => "";

    /// <summary>An item was edited: the window's state (changes, errors) follows.</summary>
    public virtual void OnItemEdited()
    {
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(ChangeCount));
        OnPropertyChanged(nameof(ChangesText));
        OnPropertyChanged(nameof(HasErrors));
        ApplyCommand.NotifyCanExecuteChanged();
        OkCommand.NotifyCanExecuteChanged();
    }

    // ------------------------------------------------------------------ OK, Apply, Cancel

    public bool HasChanges => Items.Any(i => i.IsDirty);

    public int ChangeCount => Items.Sum(i => i.Drafts.Count());

    public string ChangesText => ChangeCount switch
    {
        0 => "No changes.",
        1 => "1 change: OK or Apply stores it.",
        var n => $"{n} changes: OK or Apply stores them.",
    };

    public bool HasErrors => Items.Any(i => i.HasError);

    /// <summary>The window was closed with OK.</summary>
    public bool Accepted { get; private set; }

    /// <summary>Raised to close the window (true: OK).</summary>
    public event Action<bool>? CloseRequested;

    /// <summary>Stores every row's drafts; false (nothing more is done, the drafts stay) when they could not be stored.</summary>
    protected abstract bool StoreDrafts();

    private bool CanApply() => HasChanges && !HasErrors;

    /// <summary>Stores every draft and applies it.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply() => Store();

    private bool Store()
    {
        var stored = StoreDrafts();
        if (stored)
        {
            foreach (var item in Items) item.ClearDrafts();
            foreach (var item in Items) item.Refresh();
        }
        OnItemEdited();
        return stored;
    }

    [RelayCommand]
    private void Ok()
    {
        if (HasErrors) return;
        if (HasChanges && !Store()) return;
        Accepted = true;
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(false);
}
