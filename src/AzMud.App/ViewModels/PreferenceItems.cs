using System.Globalization;
using AzMud.App.Preferences;
using AzMud.App.Services;
using AzMud.Client.Ansi;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The window a preference row is in (the Preferences window, Map Preferences): where the row's values come from, whether
/// it can be edited, and what its edits change. The window stores the drafts on OK or Apply.
/// </summary>
public interface IPreferenceItemHost
{
    /// <summary>The window edits the session's own values (else the "All sessions" values).</summary>
    bool IsSessionScope { get; }

    /// <summary>The stored value a row shows when it has no draft.</summary>
    string Current(PreferenceDefinition d, bool session);

    bool HasSessionValue(PreferenceDefinition d);

    string? StoredSession(PreferenceDefinition d);

    string? StoredApp(PreferenceDefinition d);

    /// <summary>What a session inherits, counting an unapplied "All sessions" edit.</summary>
    string InheritedValue(PreferenceDefinition d);

    /// <summary>The value a suggestion button proposes, or null.</summary>
    string? Suggest(PreferenceDefinition d);

    IReadOnlyList<string> FontFamilies { get; }

    /// <summary>Why the preference cannot be edited now (the line under it), or null when it can.</summary>
    string? ReadOnlyReason(PreferenceDefinition d);

    /// <summary>The name after the label: the <c>%pref</c> ID, or where the value is kept; marked when it is azMUD's own.</summary>
    string IdText(PreferenceDefinition d);

    /// <summary>A line under the row's help (where it is saved, when that is not what its page says), or "".</summary>
    string Note(PreferenceDefinition d);

    /// <summary>A row was edited: the window's state (changes, errors) follows.</summary>
    void OnItemEdited();
}

/// <summary>
/// One preference in the Preferences window (or Map Preferences, <see cref="IPreferenceItemHost"/>): its editor's value for the scope shown (the draft when it was edited,
/// else the stored value), where the value comes from, and "reset to default". Edits stay drafts until the window's
/// OK or Apply; each scope ("All sessions", the session) has its own draft.
/// </summary>
public abstract partial class PreferenceItemViewModel : ViewModelBase
{
    private readonly Dictionary<bool, string?> _drafts = new(); // key: the session's value (true) or the app's (false); null = reset
    private bool _refreshing;

    protected PreferenceItemViewModel(IPreferenceItemHost owner, PreferenceDefinition definition)
    {
        Owner = owner;
        Definition = definition;
    }

    public IPreferenceItemHost Owner { get; }

    public PreferenceDefinition Definition { get; }

    public string Label => Definition.Label;

    public string Help => Definition.Help;

    public bool HasHelp => Definition.Help.Length > 0;

    /// <summary>The name scripts use, and where the name comes from.</summary>
    public string IdText => Owner.IdText(Definition);

    /// <summary>The group the item is listed in while searching.</summary>
    public string Location => $"{Definition.Category} › {Definition.Page}";

    /// <summary>The value being edited belongs to the session (the session scope, and a preference with per-session values).</summary>
    private bool EditsSession => Owner.IsSessionScope && Definition.HasProfileValue;

    /// <summary>
    /// The value in the editor: the draft for the scope shown, else the stored (effective) value. Setting it records a
    /// draft when it is valid (<see cref="Error"/> says why not).
    /// </summary>
    public string Value => _drafts.TryGetValue(EditsSession, out var draft) ? draft ?? ResetValue() : Owner.Current(Definition, EditsSession);

    [ObservableProperty] public partial string? Error { get; set; }

    public bool HasError => Error is not null;

    partial void OnErrorChanged(string? value) => OnPropertyChanged(nameof(HasError));

    /// <summary>Some scope has an edit that OK or Apply will store.</summary>
    public bool IsDirty => _drafts.Count > 0;

    /// <summary>The preference cannot be edited in the scope shown (a per-session one under "All sessions", or no session).</summary>
    public bool IsReadOnly => Owner.ReadOnlyReason(Definition) is not null;

    public bool IsEditable => !IsReadOnly;

    /// <summary>
    /// The value differs from what it inherits (cMUD's "bold changed options"): the session's own value in the session
    /// scope, a value other than the default otherwise.
    /// </summary>
    public bool IsChanged => EditsSession && Definition.Scope == PreferenceScope.ProfileWithAppDefault
        ? SessionHasOwnValue
        : !string.Equals(Value, Definition.Default, StringComparison.Ordinal);

    public FontWeight LabelWeight => IsChanged ? FontWeight.Bold : FontWeight.Normal;

    private bool SessionHasOwnValue => _drafts.TryGetValue(true, out var draft) ? draft is not null : Owner.HasSessionValue(Definition);

    /// <summary>Where the value comes from, for the line under the editor.</summary>
    public string SourceText
    {
        get
        {
            if (Owner.ReadOnlyReason(Definition) is { } reason) return reason;
            if (Definition.Scope == PreferenceScope.App)
                return Owner.IsSessionScope ? "Applies to all sessions." : IsChanged ? "Changed from the default." : "Default.";
            if (Definition.Scope == PreferenceScope.Profile) return IsChanged ? "Set for this session." : "Default.";
            if (!Owner.IsSessionScope) return IsChanged ? "Changed from the default; sessions without their own value use it." : "Default.";
            if (SessionHasOwnValue) return "Set for this session.";
            var inherited = Owner.InheritedValue(Definition);
            return string.Equals(inherited, Definition.Default, StringComparison.Ordinal)
                ? "Inherited: the default."
                : $"Inherited from All sessions: {Describe(inherited)}.";
        }
    }

    /// <summary>
    /// The line the row shows under the help, when where the value comes from says more than the row's marks (bold, the
    /// dot) do: an inherited value other than the default, or why the row cannot be edited; else empty.
    /// </summary>
    public string SourceNote
    {
        get
        {
            if (IsReadOnly) return SourceText;
            if (Owner.Note(Definition) is { Length: > 0 } note) return note;
            if (!EditsSession || Definition.Scope != PreferenceScope.ProfileWithAppDefault || SessionHasOwnValue) return "";
            return string.Equals(Owner.InheritedValue(Definition), Definition.Default, StringComparison.Ordinal) ? "" : SourceText;
        }
    }

    public bool HasSourceNote => SourceNote.Length > 0;

    /// <summary>In a session's scope, the preference is application-wide (the row's globe: editing it changes every session).</summary>
    public bool AppliesToAllSessions => Owner.IsSessionScope && Definition.Scope == PreferenceScope.App;

    public string TimingText => Definition.Timing switch
    {
        PreferenceTiming.NewText => "Applies to text received from now on.",
        PreferenceTiming.NextConnection => "Applies from the next connection.",
        PreferenceTiming.NextUse => "Applies the next time it is used.",
        _ => "",
    };

    public bool HasTiming => TimingText.Length > 0;

    /// <summary>The editor is small (a switch, one character): it stays beside the label in a narrow window.</summary>
    public bool HasSmallEditor => Definition.Kind is PreferenceKind.Bool or PreferenceKind.Char;

    /// <summary>"Reset to default" (or, for a session's value, back to the inherited one).</summary>
    public bool CanReset => IsEditable && IsChanged;

    public string ResetTip => EditsSession && Definition.Scope == PreferenceScope.ProfileWithAppDefault
        ? "Use the All sessions value again"
        : $"Reset to the default ({Describe(Definition.Default)})";

    [RelayCommand]
    private void Reset()
    {
        if (!IsEditable) return;
        Record(null);
    }

    /// <summary>The suggestion button's caption (null when the preference has none).</summary>
    public string? SuggestionCaption => Definition.Suggestion?.Caption;

    public bool HasSuggestion => Definition.Suggestion is not null && IsEditable;

    public bool CanSuggest => HasSuggestion && Owner.Suggest(Definition) is not null;

    [RelayCommand]
    private void Suggest()
    {
        if (Owner.Suggest(Definition) is { } value) SetValue(value);
    }

    /// <summary>Sets the editor's value as though typed (a colour scheme sets its colours' drafts).</summary>
    internal void SetDraft(string value) => SetValue(value);

    /// <summary>An edit from the editor: validated, then kept as the draft for the scope shown.</summary>
    protected void SetValue(string? raw)
    {
        if (_refreshing || !IsEditable) return;
        if (Definition.Check(raw) is { } error)
        {
            Error = error;
            Owner.OnItemEdited();
            return;
        }
        Error = null;
        // What the user typed stays in the editor (trailing spaces, a colour name); the draft is the canonical value.
        Record(Definition.Normalize(raw), refreshEditor: false);
    }

    private void Record(string? value, bool refreshEditor = true)
    {
        var session = EditsSession;
        // A session value equal to what it inherits is no value of its own (cMUD keeps the differences).
        if (value is not null && session && Definition.Scope == PreferenceScope.ProfileWithAppDefault &&
            string.Equals(value, Owner.InheritedValue(Definition), StringComparison.Ordinal))
            value = null;
        // No edit when it leaves the stored value as it is: the session's own value (or none), else the effective value.
        bool same;
        if (session && Definition.Scope == PreferenceScope.ProfileWithAppDefault)
            same = string.Equals(value, Owner.StoredSession(Definition), StringComparison.Ordinal);
        else
            same = string.Equals(value ?? Definition.Default,
                (session ? Owner.StoredSession(Definition) : Owner.StoredApp(Definition)) ?? Definition.Default, StringComparison.Ordinal);
        if (same) _drafts.Remove(session);
        else _drafts[session] = value;
        Error = null;
        Refresh(refreshEditor);
        Owner.OnItemEdited();
    }

    /// <summary>
    /// Set as Default for this row: the session's own value (stored, or its draft) becomes the All sessions draft and the
    /// session's own value is removed (it inherits the new default). Only preferences with both levels; false when there
    /// was nothing to do.
    /// </summary>
    internal bool MakeSessionValueTheDefault()
    {
        if (Definition.Scope != PreferenceScope.ProfileWithAppDefault) return false;
        var stored = Owner.StoredSession(Definition);
        var own = _drafts.TryGetValue(true, out var draft) ? draft : stored;
        if (own is null) return false;
        // The All sessions value: no draft when it is already that value.
        if (string.Equals(own, Owner.StoredApp(Definition) ?? Definition.Default, StringComparison.Ordinal)) _drafts.Remove(false);
        else _drafts[false] = own;
        // The session's own value goes (a removal to store when it has one; else there is nothing to store).
        if (stored is not null) _drafts[true] = null;
        else _drafts.Remove(true);
        Error = null;
        return true;
    }

    /// <summary>What a reset shows: the inherited value for a session's value, else the default.</summary>
    private string ResetValue() => EditsSession && Definition.Scope == PreferenceScope.ProfileWithAppDefault ? Owner.InheritedValue(Definition) : Definition.Default;

    /// <summary>The edits OK or Apply store: (the session's value?, the value; null = remove).</summary>
    internal IEnumerable<(bool Session, string? Value)> Drafts => _drafts.Select(d => (d.Key, d.Value));

    /// <summary>The app's draft (what sessions inherit once applied), when there is one.</summary>
    internal bool TryGetAppDraft(out string? value) => _drafts.TryGetValue(false, out value);

    internal void ClearDrafts()
    {
        _drafts.Clear();
        Error = null;
    }

    /// <summary>The scope changed or values were stored: show the current value (in the editor too, unless it is being typed in).</summary>
    public void Refresh(bool editor = true)
    {
        _refreshing = true;
        try
        {
            OnPropertyChanged(nameof(Value));
            if (editor) OnValueChanged();
            else OnDraftChanged();
            OnPropertyChanged(nameof(IsChanged));
            OnPropertyChanged(nameof(LabelWeight));
            OnPropertyChanged(nameof(SourceText));
            OnPropertyChanged(nameof(SourceNote));
            OnPropertyChanged(nameof(HasSourceNote));
            OnPropertyChanged(nameof(AppliesToAllSessions));
            OnPropertyChanged(nameof(CanReset));
            OnPropertyChanged(nameof(ResetTip));
            OnPropertyChanged(nameof(IsReadOnly));
            OnPropertyChanged(nameof(IsEditable));
            OnPropertyChanged(nameof(IsDirty));
            OnPropertyChanged(nameof(HasSuggestion));
            OnPropertyChanged(nameof(CanSuggest));
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <summary>Raises the change notifications of the typed editor properties.</summary>
    protected abstract void OnValueChanged();

    /// <summary>The draft changed while the user types: previews follow, the editor's text is left alone.</summary>
    protected virtual void OnDraftChanged() { }

    /// <summary>A value as the user sees it (the choice's caption, on/off).</summary>
    protected virtual string Describe(string value) => value.Length == 0 ? "none" : value;

    /// <summary>True when the item matches every word of a search.</summary>
    public bool Matches(IReadOnlyList<string> words)
    {
        var d = Definition;
        var text = string.Join(' ', d.Label, d.Help, d.Id, string.Join(' ', d.Aliases), d.Category, d.Page, d.Keywords);
        return words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The editor for a definition.</summary>
    public static PreferenceItemViewModel Create(IPreferenceItemHost owner, PreferenceDefinition d) => d.Kind switch
    {
        PreferenceKind.Bool => new BoolPreferenceItem(owner, d),
        PreferenceKind.Integer => new IntegerPreferenceItem(owner, d),
        PreferenceKind.Choice when d.Id == PreferenceCatalog.AppIconId && owner is PreferencesViewModel window
            => new AppIconPreferenceItem(window, d),
        PreferenceKind.Choice => new ChoicePreferenceItem(owner, d),
        PreferenceKind.Color => new ColorPreferenceItem(owner, d),
        PreferenceKind.Font => new FontPreferenceItem(owner, d),
        PreferenceKind.MultilineText => new MultilinePreferenceItem(owner, d),
        PreferenceKind.Scheme => new SchemePreferenceItem((PreferencesViewModel)owner, d), // only the Preferences window has schemes
        _ => new TextPreferenceItem(owner, d),
    };
}

/// <summary>An on/off preference (a check box).</summary>
public sealed class BoolPreferenceItem(IPreferenceItemHost owner, PreferenceDefinition definition) : PreferenceItemViewModel(owner, definition)
{
    public bool IsChecked
    {
        get => Value == "1";
        set => SetValue(PreferenceValues.Bool(value));
    }

    protected override void OnValueChanged() => OnPropertyChanged(nameof(IsChecked));

    protected override string Describe(string value) => value == "1" ? "on" : "off";
}

/// <summary>A whole number in a range (a spin box).</summary>
public sealed class IntegerPreferenceItem(IPreferenceItemHost owner, PreferenceDefinition definition) : PreferenceItemViewModel(owner, definition)
{
    public decimal? Number
    {
        get => decimal.TryParse(Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : null;
        set => SetValue(value?.ToString(CultureInfo.InvariantCulture));
    }

    public decimal Minimum => Definition.Min;

    public decimal Maximum => Definition.Max;

    public decimal Increment => Definition.Step;

    public string Unit => Definition.Unit ?? "";

    protected override void OnValueChanged() => OnPropertyChanged(nameof(Number));
}

/// <summary>One of a list of choices (a drop-down).</summary>
public sealed class ChoicePreferenceItem(IPreferenceItemHost owner, PreferenceDefinition definition) : PreferenceItemViewModel(owner, definition)
{
    public IReadOnlyList<PreferenceChoice> Choices => Definition.Choices;

    public PreferenceChoice? Selected
    {
        get => Choices.FirstOrDefault(c => string.Equals(c.Value, Value, StringComparison.OrdinalIgnoreCase));
        set
        {
            if (value is not null) SetValue(value.Value);
        }
    }

    protected override void OnValueChanged() => OnPropertyChanged(nameof(Selected));

    protected override string Describe(string value) =>
        Choices.FirstOrDefault(c => string.Equals(c.Value, value, StringComparison.OrdinalIgnoreCase))?.Caption ?? value;
}

/// <summary>
/// App icon: the icon chosen, as a picture with its name, and Choose Icon…, which opens the icon picker (the one asked at
/// the first launch). The icon picked there is this row's edit, kept with OK like any other.
/// </summary>
public sealed partial class AppIconPreferenceItem(PreferencesViewModel owner, PreferenceDefinition definition) : PreferenceItemViewModel(owner, definition)
{
    /// <summary>The icon chosen (the draft's while one is pending).</summary>
    public Avalonia.Media.Imaging.Bitmap? Picture => AppIcons.Picture(AppIcons.Find(Value).Id);

    public string Caption => AppIcons.Find(Value).Name;

    public bool CanChoose => IsEditable && owner.CanPickAppIcon;

    protected override void OnValueChanged()
    {
        OnPropertyChanged(nameof(Picture));
        OnPropertyChanged(nameof(Caption));
    }

    protected override string Describe(string value) => AppIcons.Find(value).Name;

    [RelayCommand]
    private async Task Choose()
    {
        if (!CanChoose) return;
        if (await owner.PickAppIconAsync(AppIcons.Find(Value).Id) is { } id) SetValue(id);
    }
}

/// <summary>
/// The colour scheme (cMUD's Schemes page): picking one sets the drafts of every colour it names, so the page shows them
/// before OK; "Save as" keeps the colours shown under a name (for all sessions), "Delete" removes a saved scheme.
/// </summary>
public sealed partial class SchemePreferenceItem(PreferencesViewModel owner, PreferenceDefinition definition) : PreferenceItemViewModel(owner, definition)
{
    private PreferencesViewModel Window => owner;

    public IReadOnlyList<ColorScheme> Schemes => Window.Service.ColorSchemes.All;

    public ColorScheme? Selected
    {
        get => Window.Service.ColorSchemes.Find(Value);
        set
        {
            if (value is null || !IsEditable || string.Equals(value.Name, Value, StringComparison.OrdinalIgnoreCase)) return;
            SetValue(value.Name);
            Window.ApplySchemeDrafts(value);
        }
    }

    /// <summary>What the scheme shown is (built-in schemes say what they are).</summary>
    public string Description => Selected is { } s ? s.IsBuiltIn ? s.Description : "Saved colour scheme." : "Colours of your own (no saved scheme has them).";

    /// <summary>The name "Save as" uses.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveAsCommand))]
    public partial string NewName { get; set; } = "";

    public bool CanDelete => Selected is { IsBuiltIn: false } && IsEditable;

    private bool CanSaveAs() => IsEditable && NewName.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSaveAs))]
    private void SaveAs()
    {
        if (Window.SaveScheme(NewName) is not { } saved) return;
        NewName = "";
        OnPropertyChanged(nameof(Schemes));
        SetValue(saved.Name);
    }

    [RelayCommand]
    private void Delete()
    {
        if (Selected is not { IsBuiltIn: false } scheme) return;
        Window.DeleteScheme(scheme.Name);
        OnPropertyChanged(nameof(Schemes));
        SetValue(ColorSchemeLibrary.DefaultName);
    }

    protected override void OnValueChanged() => OnDraftChanged();

    protected override void OnDraftChanged()
    {
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(CanDelete));
    }
}

/// <summary>A line of text (or one character).</summary>
public class TextPreferenceItem(IPreferenceItemHost owner, PreferenceDefinition definition) : PreferenceItemViewModel(owner, definition)
{
    public string Text
    {
        get => Value;
        set => SetValue(value);
    }

    public string Placeholder => Definition.Placeholder ?? "";

    /// <summary>Passwords are masked.</summary>
    public char PasswordChar => Definition.IsSecret ? '•' : '\0';

    public int MaxLength => Definition.Kind == PreferenceKind.Char ? 1 : 0;

    /// <summary>A one-character editor stays small; the others have the window's width for text (its editor column).</summary>
    public bool IsChar => Definition.Kind == PreferenceKind.Char;

    /// <summary>Patterns and GMCP paths are code: shown in the monospaced font.</summary>
    public bool IsCode => Definition.Validate is not null || Definition.Keywords.Contains("azmud.gmcp", StringComparison.Ordinal);

    protected override void OnValueChanged() => OnPropertyChanged(nameof(Text));
}

/// <summary>Several lines of text (one entry per line).</summary>
public sealed class MultilinePreferenceItem(IPreferenceItemHost owner, PreferenceDefinition definition) : TextPreferenceItem(owner, definition);

/// <summary>A font family (a box that completes the installed fonts).</summary>
public sealed class FontPreferenceItem(IPreferenceItemHost owner, PreferenceDefinition definition) : PreferenceItemViewModel(owner, definition)
{
    public string Text
    {
        get => Value;
        set => SetValue(value);
    }

    public IReadOnlyList<string> FontFamilies => Owner.FontFamilies;

    public FontFamily PreviewFont => Value.Length > 0 ? new FontFamily(Value) : FontFamily.Default;

    protected override void OnValueChanged()
    {
        OnPropertyChanged(nameof(Text));
        OnDraftChanged();
    }

    protected override void OnDraftChanged() => OnPropertyChanged(nameof(PreviewFont));
}

/// <summary>A colour: a swatch, the <c>#RRGGBB</c> text and a palette to pick from.</summary>
public sealed partial class ColorPreferenceItem(IPreferenceItemHost owner, PreferenceDefinition definition) : PreferenceItemViewModel(owner, definition)
{
    /// <summary>The swatches offered: the 16 standard ANSI colours, plus "the theme's" for colours that may be empty.</summary>
    public IReadOnlyList<ColorSwatch> Swatches { get; } = BuildSwatches(definition.AllowEmpty);

    public string Text
    {
        get => Value;
        set => SetValue(value);
    }

    public string Placeholder => Definition.Placeholder ?? "#RRGGBB";

    public IBrush Brush => PreferenceValues.ParseColor(Value) is { } c ? new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)) : Brushes.Transparent;

    public bool IsEmpty => Value.Length == 0;

    [RelayCommand]
    private void Pick(ColorSwatch? swatch)
    {
        if (swatch is not null) SetValue(swatch.Value);
    }

    protected override void OnValueChanged()
    {
        OnPropertyChanged(nameof(Text));
        OnDraftChanged();
    }

    protected override void OnDraftChanged()
    {
        OnPropertyChanged(nameof(Brush));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private static IReadOnlyList<ColorSwatch> BuildSwatches(bool allowEmpty)
    {
        var list = new List<ColorSwatch>();
        if (allowEmpty) list.Add(new ColorSwatch("", "The theme's"));
        for (var ansi = 0; ansi < 16; ansi++)
        {
            var dos = PreferenceCatalog.DosOfAnsi(ansi);
            list.Add(new ColorSwatch(AnsiPalette.ZMud[ansi].ToHex(), PreferenceCatalog.DosColorNames[dos]));
        }
        return list;
    }
}

/// <summary>A colour offered by a colour preference's palette.</summary>
public sealed record ColorSwatch(string Value, string Name)
{
    public IBrush Brush => PreferenceValues.ParseColor(Value) is { } c ? new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)) : Brushes.Transparent;

    public string Tip => Value.Length == 0 ? Name : $"{Name} ({Value})";
}

/// <summary>A titled group of preferences: one page, or one page's matches while searching.</summary>
public sealed record PreferenceGroupViewModel(string Title, IReadOnlyList<PreferenceItemViewModel> Items);

/// <summary>A category of the window (the list on the left, with its pages) or one of its pages (a tab).</summary>
public sealed class PreferencePageNode : ViewModelBase
{
    private readonly bool? _isAzMud;

    /// <param name="isAzMud">azMUD's own page (null: as <see cref="PreferenceCatalog.AzMudPages"/> says).</param>
    public PreferencePageNode(string category, string? page, IReadOnlyList<PreferencePageNode>? children = null, bool? isAzMud = null)
    {
        Category = category;
        Page = page;
        Children = children ?? [];
        _isAzMud = isAzMud;
    }

    public string Category { get; }

    /// <summary>The page, or null for the category node (which shows all its pages).</summary>
    public string? Page { get; }

    public string Title => Page ?? Category;

    public IReadOnlyList<PreferencePageNode> Children { get; }

    /// <summary>azMUD's own page or category (cMUD has no such tab).</summary>
    public bool IsAzMud => _isAzMud ?? PreferenceCatalog.AzMudPages.Contains(Path);

    /// <summary>The tab's or category's hint: azMUD's own pages say so.</summary>
    public string? Tip => IsAzMud ? "azMUD's own page (cMUD has no such tab)" : null;

    /// <summary>The path used to open the window at this node: "Category" or "Category/Page".</summary>
    public string Path => Page is null ? Category : $"{Category}/{Page}";

    public override string ToString() => Path;
}
