using System.Globalization;
using AzMud.App.Preferences;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AzMud.App.ViewModels;

/// <summary>What Map Preferences edits: the map (its <c>.ini</c>), the zone it shows (its grid) and the session.</summary>
/// <param name="Map">The session's map; null when none is open (the map's options are then read only).</param>
/// <param name="Zone">The zone the map panel shows (its grid spacing is on Interface); null: none.</param>
/// <param name="Preferences">The session's preferences (<see cref="PreferencesContext.Session"/> null: none open).</param>
public sealed record MapPreferencesContext(MapService? Map, MapZone? Zone, PreferencesContext Preferences);

/// <summary>
/// Map Preferences, cMUD's mapper preferences window (<c>docs/reference/cmud-map-preferences-ui.md</c>): its categories
/// and tabs (<see cref="MapPreferenceCatalog"/>), opened by the map panel's Edit › Map Properties (at Appearance),
/// Config › Configuration Settings (at Configuration › Room Name), its ⋯ menu and the Preferences window's Mapper
/// page. Some options are the map's (its <c>.ini</c>, shared by every session that uses it, and the displayed zone's
/// grid) and some the session's (<c>%pref</c>); each tab says where its options are saved and a row saved elsewhere
/// says so. Unlike cMUD, which applies each change at once, nothing is stored until OK or Apply (the user's rule for
/// azMUD); Cancel discards what was not applied.
/// </summary>
public sealed partial class MapPreferencesViewModel : PreferencePagesViewModel, IPreferenceItemHost
{
    private readonly MapPreferencesContext _context;
    private readonly List<PreferenceItemViewModel> _items = [];
    private readonly Dictionary<PreferenceDefinition, (MapPreferenceStore Store, bool IsAzMud, MapPreferenceTab Tab)> _info = new();
    private readonly Dictionary<string, List<PreferenceGroupViewModel>> _pages = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MapPreferenceStore> _primary = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<string>? _fonts;

    /// <param name="page">A category or "Category/Page" to show first; null: Appearance, or Configuration without a map
    /// (only the session's options can be edited then).</param>
    public MapPreferencesViewModel(MapPreferencesContext context, string? page = null)
    {
        _context = context;
        foreach (var tab in MapPreferenceCatalog.Tabs)
        {
            var groups = new List<PreferenceGroupViewModel>();
            foreach (var group in tab.Groups)
            {
                var items = new List<PreferenceItemViewModel>();
                foreach (var id in group.Ids)
                {
                    if (Resolve(id) is not { } found) continue;
                    var (definition, store) = found;
                    _info[definition] = (store, group.IsAzMud, tab);
                    var item = PreferenceItemViewModel.Create(this, definition);
                    _items.Add(item);
                    items.Add(item);
                }
                if (items.Count > 0) groups.Add(new PreferenceGroupViewModel(group.Title?.Replace("{zone}", ZoneName, StringComparison.Ordinal) ?? "", items));
            }
            _pages[tab.Path] = groups;
            // The tab's scope line names where most of its options are saved; the others say so on their row.
            _primary[tab.Path] = groups.SelectMany(g => g.Items).GroupBy(i => _info[i.Definition].Store)
                .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        }
        var nodes = MapPreferenceCatalog.Layout
            .Select(c => new PreferencePageNode(c.Category, null,
                c.Pages.Select(p => new PreferencePageNode(c.Category, p, isAzMud: MapPreferenceCatalog.AzMudPages.Contains($"{c.Category}/{p}"))).ToList(),
                isAzMud: false))
            .ToList();
        Initialize(nodes, page ?? (context.Map is null ? "Configuration" : MapPreferenceCatalog.AppearancePath));
    }

    /// <summary>A tab's id: the map's <c>.ini</c> option, the zone's grid (when a zone is shown) or the session's preference.</summary>
    private (PreferenceDefinition, MapPreferenceStore)? Resolve(string id)
    {
        if (MapPreferenceCatalog.IniOption(id) is { } ini) return (ini.Definition, MapPreferenceStore.Ini);
        if (MapPreferenceCatalog.ZoneOptions.FirstOrDefault(d => d.Id == id) is { } zone)
            return _context.Zone is null ? null : (zone, MapPreferenceStore.Zone);
        if (MapPreferenceCatalog.LinkKindOptions.FirstOrDefault(d => d.Id == id) is { } door) return (door, MapPreferenceStore.LinkKind);
        return Service.Catalog.Find(id) is { } d ? (d, MapPreferenceStore.Session) : null;
    }

    public string Title => "Map Preferences";

    private PreferenceService Service => _context.Preferences.Service;

    private Core.Model.Profile? Profile => _context.Preferences.Session;

    private MapService? Map => _context.Map;

    private string ZoneName => _context.Zone?.Name is { Length: > 0 } n ? n : _context.Zone is { } z ? "Zone " + z.Id : "";

    /// <summary>The map's <c>.ini</c> file name (null: no map, or a map not saved to a file yet).</summary>
    private string? IniName => Map?.Database.FilePath is { } file ? Path.GetFileName(Path.ChangeExtension(file, ".ini")) : null;

    /// <summary>What the window edits, for the header: the map and the session.</summary>
    public string ContextText
    {
        get
        {
            var map = Map is null ? "No map open"
                : Map.Database.FilePath is { } file ? "Map: " + Path.GetFileNameWithoutExtension(file) : "Map: not saved yet";
            return Profile is null ? map : $"{map} · Session: {_context.Preferences.SessionName}";
        }
    }

    public override IReadOnlyCollection<PreferenceItemViewModel> Items => _items;

    /// <summary>Where an option is saved.</summary>
    public MapPreferenceStore StoreOf(PreferenceDefinition d) => _info[d].Store;

    /// <summary>The tab an item is on ("Category/Page").</summary>
    public string TabOf(PreferenceItemViewModel item) => _info[item.Definition].Tab.Path;

    protected override IEnumerable<PreferenceGroupViewModel> PageGroups(PreferencePageNode page) => _pages.GetValueOrDefault(page.Path) ?? [];

    /// <summary>The search's matches by tab (Map Preferences' tab, not the preference's page in the Preferences window).</summary>
    protected override IEnumerable<PreferenceGroupViewModel> SearchGroups(IReadOnlyList<string> words) =>
        _items.Where(i => i.Matches(words)).GroupBy(i => _info[i.Definition].Tab)
            .Select(g => new PreferenceGroupViewModel(g.Key.Category == g.Key.Page ? g.Key.Page : $"{g.Key.Category} › {g.Key.Page}", g.ToList()));

    protected override void OnRebuilt()
    {
        OnPropertyChanged(nameof(ScopeText));
        OnPropertyChanged(nameof(HasScopeText));
    }

    // ------------------------------------------------------------------ where the options are saved

    /// <summary>
    /// The line at the top of the tab: where its options are saved ("Saved in AardMap.ini: every session that uses this
    /// map", "Saved with this session"), and the rows saved elsewhere; empty while searching (each row says it then).
    /// </summary>
    public string ScopeText
    {
        get
        {
            if (IsSearching || SelectedNode is not { } node || !_primary.TryGetValue(node.Path, out var primary)) return "";
            var others = (_pages.GetValueOrDefault(node.Path) ?? []).SelectMany(g => g.Items).Where(i => _info[i.Definition].Store != primary)
                .GroupBy(i => _info[i.Definition].Store)
                .Select(g => $"{string.Join(", ", g.Select(i => i.Label))}: {StoreText(g.Key, full: false)}.");
            return string.Join(" ", others.Prepend(StoreText(primary, full: true) + "."));
        }
    }

    public bool HasScopeText => ScopeText.Length > 0;

    private string StoreText(MapPreferenceStore store, bool full) => store switch
    {
        MapPreferenceStore.Ini when Map is null => full ? "Saved in the map's .ini: open a map to change these" : "saved in the map's .ini (no map is open)",
        MapPreferenceStore.Ini when IniName is null => full ? "Saved with the map (not saved to a file yet): every session that uses this map" : "saved with the map",
        MapPreferenceStore.Ini => full ? $"Saved in {IniName}: every session that uses this map" : $"saved in {IniName}",
        MapPreferenceStore.Zone => $"{(full ? "Saved" : "saved")} with the zone {ZoneName}, in the map",
        MapPreferenceStore.LinkKind => $"{(full ? "Saved" : "saved")} in the map, as its door link kinds' scripts (Edit › Link Kinds)",
        _ when Profile is null => full ? "Saved with the session: open one to change these" : "saved with the session (none is open)",
        _ => full ? "Saved with this session" : "saved with this session",
    };

    // ------------------------------------------------------------------ values (the rows' host)

    /// <summary>One value per option: the map's, the zone's or the session's (no "All sessions" level here).</summary>
    public bool IsSessionScope => true;

    public override string Current(PreferenceDefinition d, bool session) => StoredSession(d) ?? d.Default;

    public override bool HasSessionValue(PreferenceDefinition d) => StoredSession(d) is not null;

    /// <summary>The option's stored value: the map's or the zone's (always set), the session's (null: the default).</summary>
    public override string? StoredSession(PreferenceDefinition d) => StoreOf(d) switch
    {
        MapPreferenceStore.Ini => Map is { } map ? MapPreferenceCatalog.IniOption(d.Id)!.Get(map.Preferences) : null,
        MapPreferenceStore.Zone => _context.Zone is { } zone
            ? MapPreferenceCatalog.SpacingValue(d.Id == MapPreferenceCatalog.GridXId ? zone.GridXInc : zone.GridYInc)
            : null,
        MapPreferenceStore.LinkKind => Map is { } m ? MapPreferenceCatalog.DoorKindOf(d.Id, m.Database)?.Script : null,
        _ => Profile is { } p ? Service.Stored(d, p) : null,
    };

    public override string? StoredApp(PreferenceDefinition d) => null;

    public override string InheritedValue(PreferenceDefinition d) => d.Default;

    public override string? Suggest(PreferenceDefinition d) => _context.Preferences.Suggestions.TryGetValue(d.Id, out var get) ? get() : null;

    public override IReadOnlyList<string> FontFamilies => _fonts ??= _context.Preferences.FontFamilies?.Invoke() ?? [];

    public override string? ReadOnlyReason(PreferenceDefinition d) => StoreOf(d) switch
    {
        MapPreferenceStore.Ini or MapPreferenceStore.LinkKind when Map is null => "No map is open: open one to change the map's preferences.",
        // The door strings and the zone's grid are in the map database: Edit map is the master switch for changing it.
        MapPreferenceStore.LinkKind or MapPreferenceStore.Zone when Map is { Editor.CanWrite: false } =>
            "Saved in the map: turn on Edit map to change it.",
        MapPreferenceStore.LinkKind when MapPreferenceCatalog.DoorKindOf(d.Id, Map!.Database) is null =>
            $"The map has no {(d.Id == MapPreferenceCatalog.LockedDoorStringId ? "locked door" : "door")} link kind: add one in Edit › Link Kinds.",
        MapPreferenceStore.Session when Profile is null => "No session is open: these are saved with a session.",
        _ => null,
    };

    /// <summary>Where the value is kept (the <c>.ini</c> key, the zone's field, the <c>%pref</c> ID), and azMUD's own options marked.</summary>
    public override string IdText(PreferenceDefinition d)
    {
        var (store, isAzMud, _) = _info[d];
        var name = store switch
        {
            MapPreferenceStore.Ini => $"ini: {d.Id}",
            MapPreferenceStore.Zone => $"zone: {d.Id}",
            MapPreferenceStore.LinkKind => "link kind: " + ((Map is { } m ? MapPreferenceCatalog.DoorKindOf(d.Id, m.Database)?.Name : null)
                                                            ?? (d.Id == MapPreferenceCatalog.LockedDoorStringId ? "Locked Door" : "Door")),
            _ => $"%pref({d.Id})",
        };
        // cMUD's own preferences (Slow walking) are cMUD's even on a tab where cMUD's window does not have them.
        return isAzMud && !d.IsCmud ? name + " · azMUD" : name;
    }

    /// <summary>A row saved elsewhere than its tab says; cMUD's Slow walking options say where cMUD has them.</summary>
    public override string Note(PreferenceDefinition d)
    {
        var (store, _, tab) = _info[d];
        var notes = new List<string>();
        if (_primary.TryGetValue(tab.Path, out var primary) && store != primary)
        {
            var text = StoreText(store, full: false);
            notes.Add(char.ToUpperInvariant(text[0]) + text[1..] + ".");
        }
        if (d.Category == "Scripting") notes.Add($"Also in Preferences › {d.Category} › {d.Page}, where cMUD has it.");
        return string.Join(" ", notes);
    }

    // ------------------------------------------------------------------ OK, Apply

    /// <summary>Why the last OK or Apply stored nothing (the map's <c>.ini</c> could not be written), or null.</summary>
    [ObservableProperty] public partial string? Error { get; set; }

    /// <summary>Something was stored (OK or Apply), even if the window was then cancelled.</summary>
    public bool HasApplied { get; private set; }

    /// <summary>Raised after OK or Apply stored the drafts (the map panel redraws the map and its menus).</summary>
    public event Action? Applied;

    /// <summary>
    /// Writes the drafts: the map's options to its <c>.ini</c> (<see cref="MapService.SavePreferences"/>, only the changed
    /// keys), the grid spacing to the zone (one undo step), the session's through the registry (saved with the profile;
    /// the session applies them). Nothing is stored when the <c>.ini</c> cannot be written.
    /// </summary>
    protected override bool StoreDrafts()
    {
        Error = null;
        var drafts = _items.SelectMany(i => i.Drafts.Select(d => (i.Definition, Value: d.Value ?? i.Definition.Default, Raw: d.Value))).ToList();
        var ini = drafts.Where(d => StoreOf(d.Definition) == MapPreferenceStore.Ini).ToList();
        if (ini.Count > 0 && Map is { } map)
        {
            var p = map.Preferences.Clone();
            foreach (var (d, value, _) in ini) MapPreferenceCatalog.IniOption(d.Id)!.Set(p, value);
            try
            {
                map.SavePreferences(p);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Error = "The map's preferences could not be saved: " + ex.Message;
                return false;
            }
        }
        var grid = drafts.Where(d => StoreOf(d.Definition) == MapPreferenceStore.Zone).ToList();
        if (grid.Count > 0 && Map is { } m && _context.Zone is { } zone && m.Database.Zones.Contains(zone.Id))
        {
            int Spacing(string id, int current) =>
                grid.FirstOrDefault(g => g.Definition.Id == id) is { Definition: not null } g
                    ? int.Parse(g.Value, CultureInfo.InvariantCulture)
                    : current > 0 ? current : MapZone.DefaultRoomSize;
            int x = Spacing(MapPreferenceCatalog.GridXId, zone.GridXInc), y = Spacing(MapPreferenceCatalog.GridYId, zone.GridYInc);
            using (m.Editor.Group("Grid spacing"))
            {
                m.Editor.SetProperty(zone, nameof(MapZone.GridXInc), x);
                m.Editor.SetProperty(zone, nameof(MapZone.GridYInc), y);
            }
        }
        var doors = drafts.Where(d => StoreOf(d.Definition) == MapPreferenceStore.LinkKind).ToList();
        if (doors.Count > 0 && Map is { } dm)
            using (dm.Editor.Group("Door strings"))
                foreach (var (d, value, _) in doors)
                    if (MapPreferenceCatalog.DoorKindOf(d.Id, dm.Database) is { } kind) dm.Editor.SetProperty(kind, nameof(MapExitKind.Script), value.Trim());
        var session = drafts.Where(d => StoreOf(d.Definition) == MapPreferenceStore.Session).ToList();
        if (session.Count > 0 && Profile is { } profile)
            Service.Apply(session.Select(d => new PreferenceEdit(d.Definition, profile, d.Raw)));
        HasApplied = true;
        Applied?.Invoke();
        return true;
    }
}
