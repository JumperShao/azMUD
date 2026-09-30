using System.Collections.ObjectModel;
using AMud.App.Preferences;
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
}

/// <summary>
/// The Preferences window (cMUD's Preferences editor): the categories in a tree, a search across all of them, the
/// scope ("All sessions" or the session's own values, which inherit the others), and explicit OK / Apply / Cancel.
/// Nothing is stored until OK or Apply.
/// </summary>
public sealed partial class PreferencesViewModel : ViewModelBase
{
    private readonly PreferencesContext _context;
    private readonly Dictionary<PreferenceDefinition, PreferenceItemViewModel> _items = new();
    private IReadOnlyList<string>? _fonts;

    /// <param name="page">A category or "Category/Page" to show first (null: the first category).</param>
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
        var selected = Find(page) ?? Nodes[0];
        Nodes.First(n => n.Category == selected.Category).IsExpanded = true;
        SelectedNode = selected;
        Rebuild();
    }

    public PreferenceService Service => _context.Service;

    // ------------------------------------------------------------------ navigation and search

    /// <summary>The category tree: each category with its pages.</summary>
    public IReadOnlyList<PreferencePageNode> Nodes { get; }

    [ObservableProperty] public partial PreferencePageNode? SelectedNode { get; set; }

    partial void OnSelectedNodeChanged(PreferencePageNode? value)
    {
        if (value is null) return;
        // A page shows in the tree under its expanded category.
        if (value.Page is not null && Nodes.FirstOrDefault(n => n.Category == value.Category) is { } category) category.IsExpanded = true;
        if (SearchText.Length > 0) SearchText = ""; // choosing a page ends the search (Rebuild runs from there)
        else Rebuild();
    }

    /// <summary>Filters the preferences of every category (label, help, %pref ID, page).</summary>
    [ObservableProperty] public partial string SearchText { get; set; } = "";

    partial void OnSearchTextChanged(string value) => Rebuild();

    public bool IsSearching => SearchText.Trim().Length > 0;

    /// <summary>What the right-hand side shows: the selected page (or the category's pages), or the search results by page.</summary>
    public ObservableCollection<PreferenceGroupViewModel> Groups { get; } = [];

    /// <summary>The heading over the groups.</summary>
    [ObservableProperty] public partial string Heading { get; set; } = "";

    [ObservableProperty] public partial bool HasNoResults { get; set; }

    /// <summary>Every item in <see cref="Groups"/>.</summary>
    public IEnumerable<PreferenceItemViewModel> VisibleItems => Groups.SelectMany(g => g.Items);

    /// <summary>All the window's items (hidden preferences excepted).</summary>
    public IReadOnlyCollection<PreferenceItemViewModel> Items => _items.Values;

    /// <summary>The item of a preference id, or null.</summary>
    public PreferenceItemViewModel? Item(string id) => _items.Values.FirstOrDefault(i => i.Definition.Answers(id));

    /// <summary>Shows a category or "Category/Page".</summary>
    public bool ShowPage(string path)
    {
        if (Find(path) is not { } node) return false;
        SelectedNode = node;
        return true;
    }

    private PreferencePageNode? Find(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var parts = path.Split('/', 2, StringSplitOptions.TrimEntries);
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
        else if (SelectedNode is { } node)
        {
            var pages = node.Page is null ? node.Children.Select(c => c.Page!).ToList() : [node.Page];
            foreach (var page in pages)
                Groups.Add(new PreferenceGroupViewModel(node.Page is null ? page : "",
                    _items.Values.Where(i => i.Definition.Category == node.Category && i.Definition.Page == page).ToList()));
            Heading = node.Page is null ? node.Category : $"{node.Category} › {node.Page}";
            HasNoResults = false;
        }
        OnPropertyChanged(nameof(IsSearching));
        foreach (var item in VisibleItems) item.Refresh();
    }

    // ------------------------------------------------------------------ scope

    /// <summary>A session is open, so its own values can be edited.</summary>
    public bool HasSession => _context.Session is not null;

    public string SessionScopeCaption => HasSession ? $"This session: {_context.SessionName}" : "This session (none open)";

    /// <summary>The window edits the session's own values (else the "All sessions" values).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllSessionsScope), nameof(ScopeHint))]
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

    // ------------------------------------------------------------------ OK, Apply, Cancel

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

    /// <summary>Resets every preference shown (the page, or the search results) in the current scope.</summary>
    [RelayCommand]
    private void ResetShown()
    {
        foreach (var item in VisibleItems.ToList())
            if (item.CanReset) item.ResetCommand.Execute(null);
    }
}
