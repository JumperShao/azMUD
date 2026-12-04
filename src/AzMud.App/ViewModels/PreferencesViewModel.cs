using AzMud.App.Preferences;
using AzMud.App.Services;
using AzMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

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

    /// <summary>
    /// Opens the session's Map Preferences at a page ("Category/Page"; null: its first), for the pages that moved there
    /// (<see cref="PreferenceCatalog.LinkPages"/>); nothing when null.
    /// </summary>
    public Func<string?, Task>? OpenMapPreferences { get; init; }

    /// <summary>
    /// Whether an optional feature is there (<see cref="PreferenceDefinition.Feature"/>: the Agents page needs Claude Code);
    /// none are when null.
    /// </summary>
    public Func<string, bool>? FeatureAvailable { get; init; }

    /// <summary>
    /// Opens the app icon picker with an icon selected (App icon's Choose Icon…); the icon picked, or null when it was
    /// cancelled. The App icon row has no button when null.
    /// </summary>
    public Func<string, Task<string?>>? PickAppIcon { get; init; }

    /// <summary>
    /// Opens the folder picker for the data-directory page ("Application/Data directory"); the picked folder, or null
    /// when cancelled. The page is not offered when null.
    /// </summary>
    public Func<string, Task<string?>>? PickDataFolder { get; init; }
}

/// <summary>
/// The Preferences window, laid out as cMUD's (<c>docs/reference/cmud-preferences-ui.md</c>): the categories in a list
/// on the left, each category's pages as tabs across the top, and Set as Default, Reset, OK, Apply, Cancel and Help at
/// the bottom. azMUD adds a search across every page and the scope ("All sessions" or the session's own values, which
/// inherit the others). Nothing is stored until OK or Apply. The mapper's preferences are in Map Preferences
/// (<see cref="MapPreferencesViewModel"/>); the pages they had here open it (<see cref="PreferenceCatalog.LinkPages"/>).
/// </summary>
public sealed partial class PreferencesViewModel : PreferencePagesViewModel, IPreferenceItemHost
{
    private readonly PreferencesContext _context;
    private readonly Dictionary<PreferenceDefinition, PreferenceItemViewModel> _items = new();
    private IReadOnlyList<string>? _fonts;

    /// <param name="page">A category or "Category/Page" to show first (null: the first category; older page names are
    /// mapped, see <see cref="PreferenceCatalog.ResolvePage"/>).</param>
    /// <param name="sessionScope">Start with the session's values (when there is a session).</param>
    public PreferencesViewModel(PreferencesContext context, string? page = null, bool sessionScope = false)
    {
        _context = context;
        foreach (var d in context.Service.Catalog.Definitions.Where(d => !d.Hidden && !d.MapPreference
                     && (d.Feature is null || context.FeatureAvailable?.Invoke(d.Feature) == true)))
            _items[d] = PreferenceItemViewModel.Create(this, d);
        var nodes = PreferenceCatalog.Layout
            .Select(c => new PreferencePageNode(c.Category, null,
                c.Pages.Where(pg => PreferenceCatalog.LinkPages.ContainsKey($"{c.Category}/{pg}") ||
                                    $"{c.Category}/{pg}" == PreferenceCatalog.DataDirectoryPage ||
                                    _items.Keys.Any(d => d.Category == c.Category && d.Page == pg))
                    .Select(pg => new PreferencePageNode(c.Category, pg)).ToList()))
            .Where(n => n.Children.Count > 0)
            .ToList();
        IsSessionScope = sessionScope && context.Session is not null;
        Initialize(nodes, page);
        DataDirectory = new DataDirectoryViewModel(context.PickDataFolder);
    }

    public PreferenceService Service => _context.Service;

    /// <summary>cMUD's "Preferences for Module: name": the session's name in its scope, else All sessions.</summary>
    public string WindowTitle => IsSessionScope ? $"Preferences for {_context.SessionName}" : "Preferences for All sessions";

    /// <summary>All the window's items (hidden preferences, and the mapper's, excepted).</summary>
    public override IReadOnlyCollection<PreferenceItemViewModel> Items => _items.Values;

    protected override string ResolvePath(string path) => PreferenceCatalog.ResolvePage(path);

    protected override IEnumerable<PreferenceGroupViewModel> PageGroups(PreferencePageNode page) =>
        InGroups(PreferenceCatalog.PageGroups.GetValueOrDefault(page.Path) ?? [],
            _items.Values.Where(i => i.Definition.Category == page.Category && i.Definition.Page == page.Page));

    protected override void OnPageShown()
    {
        OnPropertyChanged(nameof(HelpUri));
        OnPropertyChanged(nameof(Link));
        OnPropertyChanged(nameof(LinkText));
        OnPropertyChanged(nameof(LinkCaption));
        OnPropertyChanged(nameof(IsDataDirectoryPage));
        OnPropertyChanged(nameof(ShowLinkCard));
        OnPropertyChanged(nameof(ShowScopeHint));
        OpenLinkCommand.NotifyCanExecuteChanged();
    }

    protected override void OnRebuilt()
    {
        OnPropertyChanged(nameof(HasLink));
        OnPropertyChanged(nameof(IsDataDirectoryPage));
        OnPropertyChanged(nameof(ShowLinkCard));
        OnPropertyChanged(nameof(ShowScopeHint));
    }

    // ------------------------------------------------------------------ pages that moved to Map Preferences

    /// <summary>The page shown moved to Map Preferences (the Mapper category, GMCP room data): where, and why; else null.</summary>
    public PreferenceLink? Link => SelectedNode is { } node && PreferenceCatalog.LinkPages.TryGetValue(node.Path, out var link) ? link : null;

    public string LinkText => Link?.Text ?? "";

    public string LinkCaption => Link?.Caption ?? "";

    /// <summary>The page area shows the link (not while searching).</summary>
    public bool HasLink => Link is not null && !IsSearching;

    /// <summary>The link card, only on its own pages (never on the data-directory card).</summary>
    public bool ShowLinkCard => HasLink && !IsDataDirectoryPage;

    /// <summary>The scope hint, on ordinary pages without a link and not on the data-directory card.</summary>
    public bool ShowScopeHint => !HasLink && !IsDataDirectoryPage;

    private bool CanOpenLink() => Link is not null && _context.OpenMapPreferences is not null;

    /// <summary>The App icon row can open the icon picker.</summary>
    public bool CanPickAppIcon => _context.PickAppIcon is not null;

    /// <summary>The icon picker, with <paramref name="current"/> selected: the icon picked, or null.</summary>
    public Task<string?> PickAppIconAsync(string current) =>
        _context.PickAppIcon?.Invoke(current) ?? Task.FromResult<string?>(null);

    /// <summary>Opens Map Preferences at the link's page; the rows are read again after it (it may have changed some).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenLink))]
    private async Task OpenLink()
    {
        if (Link is not { } link || _context.OpenMapPreferences is not { } open) return;
        await open(link.Target);
        foreach (var item in _items.Values) item.Refresh();
    }

    // ------------------------------------------------------------------ scope

    /// <summary>The data-directory card (Application/Data directory), separate from the registry's rows.</summary>
    public DataDirectoryViewModel DataDirectory { get; private set; } = null!;

    /// <summary>True while the data-directory card (not the registry rows) is shown.</summary>
    public bool IsDataDirectoryPage => SelectedNode?.Path == PreferenceCatalog.DataDirectoryPage;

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

    // ------------------------------------------------------------------ values (the rows' host)

    public override string Current(PreferenceDefinition d, bool session)
    {
        if (session && _context.Session is { } profile)
            return Service.Stored(d, profile) ?? (d.Scope == PreferenceScope.Profile ? d.Default : InheritedValue(d));
        return d.Scope == PreferenceScope.Profile ? d.Default : Service.Stored(d, null) ?? d.Default;
    }

    public override bool HasSessionValue(PreferenceDefinition d) => _context.Session is { } p && Service.Stored(d, p) is not null;

    public override string? StoredSession(PreferenceDefinition d) => _context.Session is { } p ? Service.Stored(d, p) : null;

    public override string? StoredApp(PreferenceDefinition d) => Service.Stored(d, null);

    public override string InheritedValue(PreferenceDefinition d)
    {
        if (d.Scope == PreferenceScope.Profile) return d.Default;
        if (_items.TryGetValue(d, out var item) && item.TryGetAppDraft(out var draft)) return draft ?? d.Default;
        return Service.Inherited(d);
    }

    public override string? Suggest(PreferenceDefinition d) => _context.Suggestions.TryGetValue(d.Id, out var get) ? get() : null;

    public override IReadOnlyList<string> FontFamilies => _fonts ??= _context.FontFamilies?.Invoke() ?? [];

    /// <summary>A per-session preference cannot be edited under "All sessions".</summary>
    public override string? ReadOnlyReason(PreferenceDefinition d) =>
        d.Scope == PreferenceScope.Profile && !IsSessionScope ? "Set per session: pick the session at the top to change it." : null;

    public override string IdText(PreferenceDefinition d) => d.IsCmud ? $"%pref({d.Id})" : $"%pref({d.Id}) · azMUD";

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

    // ------------------------------------------------------------------ Set as Default, Reset, OK, Apply, Cancel, Help

    /// <summary>Stores every draft (both scopes) and applies it: consumers react to the registry's change notification.</summary>
    protected override bool StoreDrafts()
    {
        var edits = new List<PreferenceEdit>();
        foreach (var item in _items.Values)
            foreach (var (session, value) in item.Drafts)
                edits.Add(new PreferenceEdit(item.Definition, session ? _context.Session : null, value));
        // The "All sessions" values first, so a session's value equal to the new inherited one is still stored as asked.
        Service.Apply(edits.OrderBy(e => e.Profile is null ? 0 : 1));
        return true;
    }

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
