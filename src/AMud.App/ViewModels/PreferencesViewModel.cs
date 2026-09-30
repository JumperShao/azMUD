using System.Collections.ObjectModel;
using AMud.App.Preferences;
using AMud.App.Services;
using AMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>What the Preferences window edits: the registry's values, and the session it can edit (if any).</summary>
public sealed class PreferencesContext(PreferenceService service, Profile? session, string? sessionName)
{
    public PreferenceService Service { get; } = service;

    /// <summary>The session whose own values the "This session" scope edits; null when no session is open.</summary>
    public Profile? Session { get; } = session;

    public string SessionName { get; } = sessionName ?? session?.Name ?? "";

    /// <summary>Values the suggestion buttons offer, by preference id (they depend on the running session).</summary>
    public IReadOnlyDictionary<string, Func<string?>> Suggestions { get; init; } = new Dictionary<string, Func<string?>>();

    /// <summary>The installed font families (for the font editors); none when null.</summary>
    public Func<IReadOnlyList<string>>? FontFamilies { get; init; }

    /// <summary>Opens a web page (Help: cMUD's knowledge base); nothing when null.</summary>
    public Action<Uri>? OpenUri { get; init; }
}

/// <summary>
/// The Preferences window, laid out as cMUD's (<c>docs/reference/cmud-preferences-ui.md</c>): the categories in a list
/// on the left, each category's pages as tabs across the top, and Set as Default, Reset, OK, Apply, Cancel and Help at
/// the bottom. aMUD adds a search across every page and the scope ("All sessions" or the session's own values, which
/// inherit the others). Nothing is stored until OK or Apply.
/// </summary>
public sealed partial class PreferencesViewModel : ViewModelBase
{
    private readonly PreferencesContext _context;
    private readonly Dictionary<PreferenceDefinition, PreferenceItemViewModel> _items = new();
    private IReadOnlyList<string>? _fonts;
    private PreferencePageNode? _selectedNode;
    private PreferencePageNode? _selectedCategory;
    private bool _switchingCategory;

    /// <param name="page">A category or "Category/Page" to show first (null: the first category; older page names are
    /// mapped, see <see cref="PreferenceCatalog.ResolvePage"/>).</param>
    /// <param name="sessionScope">Start with the session's values (when there is a session).</param>
    public PreferencesViewModel(PreferencesContext context, string? page = null, bool sessionScope = false)
    {
        _context = context;
        foreach (var d in context.Service.Catalog.Definitions.Where(d => !d.Hidden))
            _items[d] = PreferenceItemViewModel.Create(this, d);
        Nodes = PreferenceCatalog.Layout
            .Select(c => new PreferencePageNode(c.Category, null,
                c.Pages.Where(pg => _items.Keys.Any(d => d.Category == c.Category && d.Page == pg))
                    .Select(pg => new PreferencePageNode(c.Category, pg)).ToList()))
            .Where(n => n.Children.Count > 0)
            .ToList();
        IsSessionScope = sessionScope && context.Session is not null;
        SelectedNode = Find(page) ?? Nodes[0];
    }

    public PreferenceService Service => _context.Service;

    /// <summary>cMUD's "Preferences for Module: name": the session's name in its scope, else All sessions.</summary>
    public string WindowTitle => IsSessionScope ? $"Preferences for {_context.SessionName}" : "Preferences for All sessions";

    // ------------------------------------------------------------------ navigation and search

    /// <summary>The categories (the list on the left), each with its pages.</summary>
    public IReadOnlyList<PreferencePageNode> Nodes { get; }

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
            OnPropertyChanged(nameof(HelpUri));
            if (SearchText.Length > 0) SearchText = ""; // Rebuild runs from there
            else Rebuild();
        }
    }

    /// <summary>Filters the preferences of every page (label, help, %pref ID, category and page).</summary>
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

    /// <summary>All the window's items (hidden preferences excepted).</summary>
    public IReadOnlyCollection<PreferenceItemViewModel> Items => _items.Values;

    /// <summary>The item of a preference id, or null.</summary>
    public PreferenceItemViewModel? Item(string id) => _items.Values.FirstOrDefault(i => i.Definition.Answers(id));

    /// <summary>Shows a category (its first page) or "Category/Page"; older page names work too.</summary>
    public bool ShowPage(string path)
    {
        if (Find(path) is not { } node) return false;
        SelectedNode = node;
        return true;
    }

    /// <summary>The node of a category or page (a page the category does not show: the category), or null.</summary>
    private PreferencePageNode? Find(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var parts = PreferenceCatalog.ResolvePage(path).Split('/', 2, StringSplitOptions.TrimEntries);
        var category = Nodes.FirstOrDefault(n => string.Equals(n.Category, parts[0], StringComparison.OrdinalIgnoreCase));
        if (category is null || parts.Length == 1) return category;
        return category.Children.FirstOrDefault(n => string.Equals(n.Page, parts[1], StringComparison.OrdinalIgnoreCase)) ?? category;
    }

    private void Rebuild()
    {
        Groups.Clear();
        var words = SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length > 0)
        {
            foreach (var group in _items.Values.Where(i => i.Matches(words)).GroupBy(i => i.Location))
                Groups.Add(new PreferenceGroupViewModel(group.Key, group.ToList()));
            var count = Groups.Sum(g => g.Items.Count);
            Heading = count == 0 ? $"No preferences match \"{SearchText.Trim()}\"" : $"{count} preference{(count == 1 ? "" : "s")} match \"{SearchText.Trim()}\"";
            HasNoResults = count == 0;
        }
        else if (SelectedNode is { Page: { } page } node)
        {
            foreach (var group in InGroups(node.Path, _items.Values.Where(i => i.Definition.Category == node.Category && i.Definition.Page == page)))
                Groups.Add(group);
            Heading = $"{node.Category} › {page}";
            HasNoResults = false;
        }
        OnPropertyChanged(nameof(IsSearching));
        OnPropertyChanged(nameof(PageTitle));
        foreach (var item in VisibleItems) item.Refresh();
    }

    /// <summary>A page's items in its groups (<see cref="PreferenceCatalog.PageGroups"/>), each group's in order.</summary>
    private static IEnumerable<PreferenceGroupViewModel> InGroups(string path, IEnumerable<PreferenceItemViewModel> items)
    {
        var starts = PreferenceCatalog.PageGroups.GetValueOrDefault(path) ?? [];
        var title = "";
        var group = new List<PreferenceItemViewModel>();
        foreach (var item in items)
        {
            if (Array.FindIndex(starts, s => string.Equals(s.FirstId, item.Definition.Id, StringComparison.OrdinalIgnoreCase)) is var start and >= 0)
            {
                if (group.Count > 0) yield return new PreferenceGroupViewModel(title, group);
                title = starts[start].Title ?? "";
                group = [];
            }
            group.Add(item);
        }
        if (group.Count > 0) yield return new PreferenceGroupViewModel(title, group);
    }

    /// <summary>The page area's title: the category shown, or what the search found.</summary>
    public string PageTitle => IsSearching ? Heading : SelectedCategory?.Category ?? "";

    // ------------------------------------------------------------------ scope

    /// <summary>A session is open, so its own values can be edited.</summary>
    public bool HasSession => _context.Session is not null;

    public string SessionScopeCaption => HasSession ? $"This session: {_context.SessionName}" : "This session (none open)";

    /// <summary>The window edits the session's own values (else the "All sessions" values).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllSessionsScope), nameof(ScopeHint), nameof(WindowTitle))]
    [NotifyCanExecuteChangedFor(nameof(SetAsDefaultCommand))]
    public partial bool IsSessionScope { get; set; }

    public bool IsAllSessionsScope
    {
        get => !IsSessionScope;
        set => IsSessionScope = !value;
    }

    partial void OnIsSessionScopeChanged(bool value)
    {
        if (value && !HasSession)
        {
            IsSessionScope = false;
            return;
        }
        foreach (var item in _items.Values) item.Refresh();
    }

    public string ScopeHint => IsSessionScope
        ? "Values set here are this session's own; the others are inherited from All sessions. Bold: set for this session."
        : "The values every session uses unless it has its own. Bold: changed from the default.";

    // ------------------------------------------------------------------ values (for the items)

    /// <summary>The stored value an item shows when it has no draft.</summary>
    internal string Current(PreferenceDefinition d, bool session)
    {
        if (session && _context.Session is { } profile)
            return Service.Stored(d, profile) ?? (d.Scope == PreferenceScope.Profile ? d.Default : InheritedValue(d));
        return d.Scope == PreferenceScope.Profile ? d.Default : Service.Stored(d, null) ?? d.Default;
    }

    internal bool HasSessionValue(PreferenceDefinition d) => _context.Session is { } p && Service.Stored(d, p) is not null;

    internal string? StoredSession(PreferenceDefinition d) => _context.Session is { } p ? Service.Stored(d, p) : null;

    internal string? StoredApp(PreferenceDefinition d) => Service.Stored(d, null);

    /// <summary>What a session inherits, counting an unapplied "All sessions" edit.</summary>
    internal string InheritedValue(PreferenceDefinition d)
    {
        if (d.Scope == PreferenceScope.Profile) return d.Default;
        if (_items.TryGetValue(d, out var item) && item.TryGetAppDraft(out var draft)) return draft ?? d.Default;
        return Service.Inherited(d);
    }

    internal string? Suggest(PreferenceDefinition d) => _context.Suggestions.TryGetValue(d.Id, out var get) ? get() : null;

    internal IReadOnlyList<string> FontFamilies => _fonts ??= _context.FontFamilies?.Invoke() ?? [];

    /// <summary>A colour scheme was picked: its colours become the drafts of their rows, in the scope shown.</summary>
    internal void ApplySchemeDrafts(ColorScheme scheme)
    {
        foreach (var id in ColorSchemeLibrary.SchemeIds)
            if (Item(id) is { IsEditable: true } item) item.SetDraft(scheme.ValueFor(item.Definition));
    }

    /// <summary>"Save as": the colours shown (drafts included) become a saved scheme; null for an empty or built-in name.</summary>
    internal ColorScheme? SaveScheme(string name)
    {
        var scheme = Service.ColorSchemes.Save(name, d => Item(d.Id)?.Value ?? Service.Get(d, IsSessionScope ? _context.Session : null));
        if (scheme is not null) Service.SaveApp?.Invoke();
        return scheme;
    }

    internal void DeleteScheme(string name)
    {
        if (Service.ColorSchemes.Delete(name)) Service.SaveApp?.Invoke();
    }

    /// <summary>An item was edited: the window's state (changes, errors) follows.</summary>
    internal void OnItemEdited()
    {
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(ChangeCount));
        OnPropertyChanged(nameof(ChangesText));
        OnPropertyChanged(nameof(HasErrors));
        ApplyCommand.NotifyCanExecuteChanged();
        OkCommand.NotifyCanExecuteChanged();
    }

    // ------------------------------------------------------------------ Set as Default, Reset, OK, Apply, Cancel, Help

    public bool HasChanges => _items.Values.Any(i => i.IsDirty);

    public int ChangeCount => _items.Values.Sum(i => i.Drafts.Count());

    public string ChangesText => ChangeCount switch
    {
        0 => "No changes.",
        1 => "1 change: OK or Apply stores it.",
        var n => $"{n} changes: OK or Apply stores them.",
    };

    public bool HasErrors => _items.Values.Any(i => i.HasError);

    /// <summary>The window was closed with OK.</summary>
    public bool Accepted { get; private set; }

    /// <summary>Raised to close the window (true: OK).</summary>
    public event Action<bool>? CloseRequested;

    private bool CanApply() => HasChanges && !HasErrors;

    /// <summary>Stores every draft (both scopes) and applies it: consumers react to the registry's change notification.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        var edits = new List<PreferenceEdit>();
        foreach (var item in _items.Values)
            foreach (var (session, value) in item.Drafts)
                edits.Add(new PreferenceEdit(item.Definition, session ? _context.Session : null, value));
        // The "All sessions" values first, so a session's value equal to the new inherited one is still stored as asked.
        Service.Apply(edits.OrderBy(e => e.Profile is null ? 0 : 1));
        foreach (var item in _items.Values) item.ClearDrafts();
        foreach (var item in _items.Values) item.Refresh();
        OnItemEdited();
    }

    [RelayCommand]
    private void Ok()
    {
        if (HasErrors) return;
        if (HasChanges) Apply();
        Accepted = true;
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(false);

    /// <summary>
    /// Reset (cMUD's button, with the icon of its "Set colors to default"): every preference shown (the page, or the
    /// search results) goes back to what it inherits in the current scope, as drafts: a session's value to the All
    /// sessions value, an All sessions value to the default.
    /// </summary>
    [RelayCommand]
    private void ResetShown()
    {
        foreach (var item in VisibleItems.ToList())
            if (item.CanReset) item.ResetCommand.Execute(null);
    }

    private bool CanSetAsDefault() => IsSessionScope && HasSession;

    /// <summary>
    /// Set as Default: the session's own values become the All sessions values (the defaults every session inherits),
    /// and the session inherits them. Every preference with both levels that the session has a value of its own for
    /// (stored or edited) is included, on every page; drafts, stored by OK or Apply.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSetAsDefault))]
    private void SetAsDefault()
    {
        if (!CanSetAsDefault()) return;
        foreach (var item in _items.Values) item.MakeSessionValueTheDefault();
        foreach (var item in VisibleItems) item.Refresh();
        OnItemEdited();
    }

    /// <summary>Help: cMUD's knowledge base page for the page shown (<see cref="PreferenceCatalog.HelpTopic"/>).</summary>
    public Uri HelpUri => HelpLibrary.KnowledgeBaseUri(PreferenceCatalog.HelpTopic(SelectedNode?.Category ?? "", SelectedNode?.Page));

    [RelayCommand]
    private void Help() => _context.OpenUri?.Invoke(HelpUri);
}
