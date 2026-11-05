using System.Xml;
using AzMud.App.Scripting;
using AzMud.Core.Model;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using AvaloniaEdit.Rendering;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace AzMud.App.Controls;

/// <summary>A problem to underline in a <see cref="ScriptEditor"/>: a character range of the text.</summary>
public sealed record EditorMarker(int Offset, int Length, string Message, bool IsError);

/// <summary>
/// Script editor used by the settings editor. Wraps AvaloniaEdit's <see cref="TextEditor"/> and exposes a bindable
/// <see cref="Text"/>. <see cref="Language"/> selects the highlighting definition (see <see cref="ScriptHighlighting"/>),
/// or <see cref="HighlightingName"/> one of AvaloniaEdit's built-in ones (e.g. <c>XML</c>). <see cref="Markers"/> are
/// underlined with a wavy line (syntax errors from the script parser), and <see cref="CaretLine"/> /
/// <see cref="CaretColumn"/> report the caret for the status bar.
/// </summary>
/// <remarks>
/// With a <see cref="ScriptAssistance"/> (the inherited <see cref="AssistanceProperty"/>, set by the package editor) a
/// zScript or Lua script gets cMUD's editor help: a completion list while typing <c>#</c>, <c>%</c>, <c>@</c>, <c>$</c> or
/// <c>zs.</c> names (Ctrl+Space opens it anywhere), the syntax of the command or function the caret is in under the
/// text, folding of <c>{}</c> blocks with indentation guides, the matching brace highlighted, and F1 for the reference at the caret; and cMUD's
/// variable and alias links: hovering over <c>@var</c> (an alias, a function...) shows its value, and ⌘-click (Ctrl+click
/// on Windows and Linux; F12 at the caret) opens that setting (<see cref="ScriptAssistance.LinkAt"/>). The
/// window's <see cref="ScriptEditorSettings"/> (the inherited <see cref="SettingsProperty"/>: the package editor's Editor
/// menu) switch the highlighting, completion while typing, the hint line, line numbers, folding and word wrap, and
/// <see cref="OpenFind"/> / <see cref="FindNext"/> are the menu's Find, Replace and Find Again (AvaloniaEdit's search panel).
/// </remarks>
public sealed class ScriptEditor : UserControl
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<ScriptEditor, string?>(nameof(Text), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<ScriptLanguage> LanguageProperty =
        AvaloniaProperty.Register<ScriptEditor, ScriptLanguage>(nameof(Language));

    public static readonly StyledProperty<string?> HighlightingNameProperty =
        AvaloniaProperty.Register<ScriptEditor, string?>(nameof(HighlightingName));

    public static readonly StyledProperty<bool> ShowLineNumbersProperty =
        AvaloniaProperty.Register<ScriptEditor, bool>(nameof(ShowLineNumbers), true);

    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<ScriptEditor, bool>(nameof(IsReadOnly));

    public static readonly StyledProperty<bool> WordWrapProperty =
        AvaloniaProperty.Register<ScriptEditor, bool>(nameof(WordWrap));

    public static readonly StyledProperty<IReadOnlyList<EditorMarker>?> MarkersProperty =
        AvaloniaProperty.Register<ScriptEditor, IReadOnlyList<EditorMarker>?>(nameof(Markers));

    public static readonly StyledProperty<int> CaretLineProperty =
        AvaloniaProperty.Register<ScriptEditor, int>(nameof(CaretLine), 1, defaultBindingMode: BindingMode.OneWayToSource);

    public static readonly StyledProperty<int> CaretColumnProperty =
        AvaloniaProperty.Register<ScriptEditor, int>(nameof(CaretColumn), 1, defaultBindingMode: BindingMode.OneWayToSource);

    public static readonly StyledProperty<IBrush?> ErrorBrushProperty =
        AvaloniaProperty.Register<ScriptEditor, IBrush?>(nameof(ErrorBrush), Brushes.Red);

    public static readonly StyledProperty<IBrush?> WarningBrushProperty =
        AvaloniaProperty.Register<ScriptEditor, IBrush?>(nameof(WarningBrush), Brushes.Orange);

    /// <summary>
    /// The editor help (completion, hints, F1) for the scripts below the element it is set on (the package editor window):
    /// inherited, so every script editor of the window uses it.
    /// </summary>
    public static readonly AttachedProperty<ScriptAssistance?> AssistanceProperty =
        AvaloniaProperty.RegisterAttached<ScriptEditor, AvaloniaObject, ScriptAssistance?>("Assistance", inherits: true);

    public static ScriptAssistance? GetAssistance(AvaloniaObject element) => element.GetValue(AssistanceProperty);

    public static void SetAssistance(AvaloniaObject element, ScriptAssistance? value) => element.SetValue(AssistanceProperty, value);

    /// <summary>
    /// The Editor menu's switches (highlighting, completion, tips, line numbers, folding, word wrap, spelling) for the
    /// script editors below the element it is set on (the package editor window): inherited, like <see cref="AssistanceProperty"/>.
    /// </summary>
    public static readonly AttachedProperty<ScriptEditorSettings?> SettingsProperty =
        AvaloniaProperty.RegisterAttached<ScriptEditor, AvaloniaObject, ScriptEditorSettings?>("Settings", inherits: true);

    public static ScriptEditorSettings? GetSettings(AvaloniaObject element) => element.GetValue(SettingsProperty);

    public static void SetSettings(AvaloniaObject element, ScriptEditorSettings? value) => element.SetValue(SettingsProperty, value);

    private readonly TextEditor _editor;
    private readonly MarkerRenderer _markers;
    private readonly BraceRenderer _braces;
    private readonly LinkRenderer _links;
    private readonly IndentGuideRenderer _guides;
    private readonly Border _hintBar;
    private readonly TextBlock _hintText;
    private readonly DispatcherTimer _foldTimer;
    private FoldingManager? _folding;
    private CompletionWindow? _completion;
    private bool _syncing;

    public ScriptEditor()
    {
        _editor = new TextEditor
        {
            ShowLineNumbers = true,
            LineNumbersMargin = new Thickness(6, 0, 8, 0),
            WordWrap = false,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            SyntaxHighlighting = ScriptHighlighting.For(ScriptLanguage.ZScript),
        };
        _editor.Options.ConvertTabsToSpaces = true;
        _editor.Options.IndentationSize = 2;
        _editor.Classes.Add("script");
        _editor.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            _syncing = true;
            try { SetCurrentValue(TextProperty, _editor.Text); }
            finally { _syncing = false; }
        };
        _editor.TextArea.Caret.PositionChanged += (_, _) => OnCaretMoved();
        _editor.TextArea.TextEntered += OnTextEntered;
        _editor.TextArea.AddHandler(KeyDownEvent, OnEditorKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _markers = new MarkerRenderer(this);
        _braces = new BraceRenderer(this);
        _guides = new IndentGuideRenderer(this);
        _editor.TextArea.TextView.BackgroundRenderers.Add(_guides);
        _editor.TextArea.TextView.BackgroundRenderers.Add(_markers);
        _editor.TextArea.TextView.BackgroundRenderers.Add(_braces);
        _editor.TextArea.TextView.BackgroundRenderers.Add(new AzMud.App.Spelling.ScriptSpellingRenderer(_editor)); // SpellCheckEditor
        _links = new LinkRenderer(this);
        _editor.TextArea.TextView.BackgroundRenderers.Add(_links);
        _editor.TextArea.PointerMoved += OnTextPointerMoved;
        _editor.TextArea.PointerExited += (_, _) => SetHover(null, false);
        _editor.TextArea.AddHandler(PointerPressedEvent, OnTextPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _editor.Document.TextChanged += (_, _) =>
        {
            ScheduleFolding();
            SetHover(null, false); // the link's offsets are stale
        };

        _hintText = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5 };
        _hintText.Classes.Add("scriptHint");
        _hintBar = new Border { Child = _hintText, IsVisible = false, Padding = new Thickness(8, 3) };
        _hintBar.Classes.Add("scriptHint");
        var panel = new DockPanel();
        DockPanel.SetDock(_hintBar, Avalonia.Controls.Dock.Bottom);
        panel.Children.Add(_hintBar);
        panel.Children.Add(_editor);
        Content = panel;

        _foldTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _foldTimer.Tick += (_, _) =>
        {
            _foldTimer.Stop();
            UpdateFoldings();
        };
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public ScriptLanguage Language { get => GetValue(LanguageProperty); set => SetValue(LanguageProperty, value); }
    public string? HighlightingName { get => GetValue(HighlightingNameProperty); set => SetValue(HighlightingNameProperty, value); }
    public bool ShowLineNumbers { get => GetValue(ShowLineNumbersProperty); set => SetValue(ShowLineNumbersProperty, value); }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    public bool WordWrap { get => GetValue(WordWrapProperty); set => SetValue(WordWrapProperty, value); }
    public IReadOnlyList<EditorMarker>? Markers { get => GetValue(MarkersProperty); set => SetValue(MarkersProperty, value); }
    public int CaretLine { get => GetValue(CaretLineProperty); set => SetValue(CaretLineProperty, value); }
    public int CaretColumn { get => GetValue(CaretColumnProperty); set => SetValue(CaretColumnProperty, value); }
    public IBrush? ErrorBrush { get => GetValue(ErrorBrushProperty); set => SetValue(ErrorBrushProperty, value); }
    public IBrush? WarningBrush { get => GetValue(WarningBrushProperty); set => SetValue(WarningBrushProperty, value); }

    /// <summary>The wrapped AvaloniaEdit editor (tests, focus).</summary>
    internal TextEditor Editor => _editor;

    /// <summary>The open completion list (tests), or null.</summary>
    internal CompletionWindow? CompletionPopup => _completion;

    /// <summary>The parameter hint under the text (tests), or null when none is shown.</summary>
    internal string? HintText => _hintBar.IsVisible ? _hintText.Text : null;

    /// <summary>The folded blocks the editor offers (tests).</summary>
    internal IReadOnlyList<(int Start, int End)> Foldings =>
        _folding?.AllFoldings.Select(f => (f.StartOffset, f.EndOffset)).ToList() ?? [];

    /// <summary>The indentation guides are drawn (tests): a script, with Show folding on.</summary>
    internal bool IndentGuidesShown => _guides.IsShown;

    /// <summary>The columns of the guides drawn on each line (tests).</summary>
    internal IReadOnlyList<IReadOnlyList<int>> IndentGuides => _guides.Guides;

    /// <summary>The brace at the caret and its partner, as highlighted (tests), or null.</summary>
    internal (int Brace, int? Partner)? BraceMatch => _braces.Match;

    /// <summary>The script help, when this is a script (not XML) and the package editor supplies it.</summary>
    private ScriptAssistance? Assistance => HighlightingName is { Length: > 0 } ? null : GetValue(AssistanceProperty);

    /// <summary>The window's Editor menu switches, or null (everything on, as the properties say).</summary>
    private ScriptEditorSettings? Settings => GetValue(SettingsProperty);

    private ScriptEditorSettings? _settings;
    private bool _attached;

    /// <summary>The line numbers are shown (tests): <see cref="ShowLineNumbers"/> and the Editor menu's switch.</summary>
    internal bool LineNumbersShown => _editor.ShowLineNumbers;

    /// <summary>The text wraps (tests).</summary>
    internal bool WrapsWords => _editor.WordWrap;

    /// <summary>The text is highlighted (tests).</summary>
    internal bool IsHighlighted => _editor.SyntaxHighlighting is not null;

    /// <summary>The find bar (AvaloniaEdit's search panel) is open (tests).</summary>
    internal bool IsFindOpen => _editor.SearchPanel is { IsOpened: true };

    /// <summary>Edit › Find in the script: opens the find bar (with the replace field for <paramref name="replace"/>).</summary>
    public void OpenFind(bool replace)
    {
        if (_editor.SearchPanel is not { } search) return;
        search.IsReplaceMode = replace && !IsReadOnly;
        search.Open();
        if (_editor.TextArea.Selection is { IsEmpty: false, IsMultiline: false } selection) search.SearchPattern = selection.GetText();
    }

    /// <summary>Closes the find bar (tests).</summary>
    internal void CloseFind() => _editor.SearchPanel?.Close();

    /// <summary>Find Again: the next match of the find bar's text (the find bar opens when it has none yet).</summary>
    public void FindNext()
    {
        if (_editor.SearchPanel is not { } search) return;
        if (string.IsNullOrEmpty(search.SearchPattern)) OpenFind(replace: false);
        else search.FindNext();
    }

    /// <summary>Refresh the rendering after the Editor menu's switches changed.</summary>
    private void ApplySettings()
    {
        var s = Settings;
        _editor.ShowLineNumbers = ShowLineNumbers && (s?.ShowLineNumbers ?? true);
        _editor.WordWrap = WordWrap || (s?.WordWrap ?? false);
        ApplyHighlighting();
        var folds = HighlightingName is not { Length: > 0 } && (s?.ShowFolding ?? true) && _attached;
        if (folds && _folding is null)
        {
            _folding = FoldingManager.Install(_editor.TextArea);
            UpdateFoldings();
        }
        else if (!folds && _folding is not null)
        {
            FoldingManager.Uninstall(_folding);
            _folding = null;
        }
        UpdateHint();
        _editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
        _editor.TextArea.TextView.InvalidateLayer(KnownLayer.Background);
    }

    private void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => ApplySettings();

    /// <summary>Focuses the text and puts the caret at <paramref name="offset"/>.</summary>
    /// <summary>Where the caret is in the script.</summary>
    public int CaretOffset => _editor.TextArea.Caret.Offset;

    /// <summary>Types <paramref name="text"/> at <paramref name="offset"/> (one undo step) and puts the caret after it.</summary>
    public void InsertAt(int offset, string text)
    {
        offset = Math.Clamp(offset, 0, _editor.Document.TextLength);
        _editor.Document.Insert(offset, text);
        FocusAt(offset + text.Length);
    }

    public void FocusAt(int offset)
    {
        _editor.TextArea.Caret.Offset = Math.Clamp(offset, 0, _editor.Document.TextLength);
        _editor.TextArea.Focus();
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        UpdateCaret();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ScriptHighlighting.Changed += OnHighlightingChanged;
        _attached = true;
        Subscribe(Settings);
        ApplySettings();
        UpdateFoldings();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ScriptHighlighting.Changed -= OnHighlightingChanged;
        _attached = false;
        Subscribe(null);
        _foldTimer.Stop();
        _completion?.Close();
        if (_folding is { } folding)
        {
            FoldingManager.Uninstall(folding);
            _folding = null;
        }
    }

    private void OnHighlightingChanged() => Dispatcher.UIThread.Post(ApplyHighlighting);

    private void Subscribe(ScriptEditorSettings? settings)
    {
        if (ReferenceEquals(settings, _settings)) return;
        if (_settings is { } old) old.PropertyChanged -= OnSettingsChanged;
        _settings = settings;
        if (settings is not null) settings.PropertyChanged += OnSettingsChanged;
    }

    private void ApplyHighlighting()
    {
        _editor.SyntaxHighlighting = Settings is { SyntaxHighlighting: false } ? null
            : HighlightingName is { Length: > 0 } name ? HighlightingManager.Instance.GetDefinition(name)
            : ScriptHighlighting.For(Language);
        // cMUD's stxBackground and stxText (Preferences › Styles › Syntax Editor); the theme's without them.
        if (HighlightingName is not { Length: > 0 } && ScriptHighlighting.Background is { } back) _editor.Background = back;
        else _editor.ClearValue(TextEditor.BackgroundProperty);
        if (HighlightingName is not { Length: > 0 } && ScriptHighlighting.Foreground is { } fore) _editor.Foreground = fore;
        else _editor.ClearValue(TextEditor.ForegroundProperty);
    }

    private void OnCaretMoved()
    {
        UpdateCaret();
        _braces.Update();
        UpdateHint();
    }

    private void UpdateCaret()
    {
        SetCurrentValue(CaretLineProperty, _editor.TextArea.Caret.Line);
        SetCurrentValue(CaretColumnProperty, _editor.TextArea.Caret.Column);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty && !_syncing)
        {
            var text = Text ?? "";
            if (_editor.Text != text)
            {
                _syncing = true;
                try { _editor.Text = text; }
                finally { _syncing = false; }
            }
        }
        else if (change.Property == LanguageProperty || change.Property == HighlightingNameProperty)
        {
            ApplyHighlighting();
            UpdateFoldings();
        }
        else if (change.Property == ShowLineNumbersProperty || change.Property == WordWrapProperty) ApplySettings();
        else if (change.Property == IsReadOnlyProperty) _editor.IsReadOnly = IsReadOnly;
        else if (change.Property == SettingsProperty)
        {
            if (_attached) Subscribe(Settings);
            ApplySettings();
        }
        else if (change.Property == MarkersProperty || change.Property == ErrorBrushProperty || change.Property == WarningBrushProperty)
            _editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
        else if (change.Property == AssistanceProperty) UpdateHint();
    }

    // ------------------------------------------------------------------ keys: F1, Ctrl+Space

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1 && e.KeyModifiers == KeyModifiers.None && Assistance is { } help)
        {
            // cMUD: "F1 help on cursor command or function".
            help.ShowHelp(HelpTopic());
            e.Handled = true;
        }
        else if (e.Key == Key.F12 && e.KeyModifiers == KeyModifiers.None && Assistance is not null)
        {
            // The keyboard's ⌘-click: open the setting named at the caret.
            e.Handled = FollowLinkAt(_editor.TextArea.Caret.Offset);
        }
        else if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.Control && !IsReadOnly)
        {
            e.Handled = ShowCompletion(explicitRequest: true);
        }
    }

    /// <summary>The help topic at the caret (F1).</summary>
    internal string? HelpTopic() => ScriptAssistance.HelpTopicAt(_editor.Text, _editor.TextArea.Caret.Offset, Language);

    // ------------------------------------------------------------------ links: hover for the value, ⌘-click to open

    /// <summary>The modifier that turns a name into a link to click: ⌘ on macOS, Ctrl elsewhere.</summary>
    private static readonly KeyModifiers LinkModifier = AzMud.App.Services.PlatformInfo.IsMacOS ? KeyModifiers.Meta : KeyModifiers.Control;

    private ScriptLink? _hover;
    private bool _hoverActive;
    private bool _cursorSaved;
    private Cursor? _textCursor;
    private Cursor? _handCursor;

    /// <summary>The link under the pointer (tests), or null.</summary>
    internal ScriptLink? HoverLink => _hover;

    /// <summary>The link under the pointer is underlined with the hand cursor: the link modifier is held (tests).</summary>
    internal bool IsLinkActive => _hoverActive;

    /// <summary>The tooltip shown for the link under the pointer (tests), or null.</summary>
    internal string? HoverTip => ToolTip.GetTip(_editor.TextArea.TextView) as string;

    /// <summary>The link at a character offset (the one there or just after), or null: F12, and tests.</summary>
    internal ScriptLink? LinkAt(int offset)
    {
        if (Assistance is not { } help) return null;
        var text = _editor.Text;
        return help.LinkAt(text, offset, Language) ?? (offset < text.Length ? help.LinkAt(text, offset + 1, Language) : null);
    }

    /// <summary>Opens the setting named at <paramref name="offset"/>; false when there is none (F12).</summary>
    internal bool FollowLinkAt(int offset)
    {
        if (Assistance is not { } help || LinkAt(offset) is not { } link) return false;
        SetHover(null, false);
        return help.FollowLink(link);
    }

    /// <summary>The link under a point of the text view (its own coordinates), only while the pointer is over the name.</summary>
    internal ScriptLink? LinkAtPoint(Point point)
    {
        if (Assistance is null || HighlightingName is { Length: > 0 }) return null;
        var textView = _editor.TextArea.TextView;
        if (!textView.VisualLinesValid || textView.GetPosition(point + textView.ScrollOffset) is not { } position) return null;
        var offset = _editor.Document.GetOffset(position.Location);
        foreach (var at in new[] { offset, offset - 1 })
        {
            if (at < 0 || LinkAt(at) is not { } link) continue;
            var segment = new TextSegment { StartOffset = link.Start, Length = link.Length };
            if (BackgroundGeometryBuilder.GetRectsForSegment(textView, segment).Any(r => r.Contains(point))) return link;
        }
        return null;
    }

    private void OnTextPointerMoved(object? sender, PointerEventArgs e) =>
        SetHover(LinkAtPoint(e.GetPosition(_editor.TextArea.TextView)), (e.KeyModifiers & LinkModifier) != 0);

    private void OnTextPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if ((e.KeyModifiers & LinkModifier) == 0 || !e.GetCurrentPoint(_editor.TextArea).Properties.IsLeftButtonPressed) return;
        if (Assistance is not { } help || LinkAtPoint(e.GetPosition(_editor.TextArea.TextView)) is not { } link) return;
        SetHover(null, false);
        if (help.FollowLink(link)) e.Handled = true;
    }

    /// <summary>
    /// Shows <paramref name="link"/>'s tooltip (a variable's value, what an alias or function runs), and with the link
    /// modifier held underlines it under a hand cursor; null hides them.
    /// </summary>
    internal void SetHover(ScriptLink? link, bool modifier)
    {
        var active = modifier && link is not null && Assistance?.OpenSetting is not null;
        if (link == _hover && active == _hoverActive) return;
        var view = _editor.TextArea.TextView;
        if (link != _hover)
        {
            ToolTip.SetIsOpen(view, false);
            ToolTip.SetTip(view, link?.Tip);
            if (link is not null && IsEffectivelyVisible) ToolTip.SetIsOpen(view, true);
        }
        _hover = link;
        _hoverActive = active;
        if (!_cursorSaved)
        {
            _textCursor = view.Cursor;
            _cursorSaved = true;
        }
        view.Cursor = active ? _handCursor ??= new Cursor(StandardCursorType.Hand) : _textCursor;
        view.InvalidateLayer(KnownLayer.Selection);
    }

    // ------------------------------------------------------------------ completion

    private void OnTextEntered(object? sender, TextInputEventArgs e)
    {
        if (IsReadOnly || Assistance is null || string.IsNullOrEmpty(e.Text) || Settings is { ShowCompletion: false }) return;
        if (_completion is not null) return; // the open list filters itself as the word grows
        var c = e.Text[^1];
        if (char.IsLetter(c) || c == '.') ShowCompletion(explicitRequest: false);
    }

    /// <summary>Opens the completion list for the word at the caret; false when nothing completes there.</summary>
    internal bool ShowCompletion(bool explicitRequest)
    {
        if (Assistance is not { } help) return false;
        var caret = _editor.TextArea.Caret.Offset;
        if (help.Complete(_editor.Text, caret, Language, explicitRequest) is not { Items.Count: > 0 } completion) return false;
        _completion?.Close();
        var window = new CompletionWindow(_editor.TextArea)
        {
            StartOffset = completion.Start,
            EndOffset = caret,
            CloseWhenCaretAtBeginning = true,
            // In the window's overlay layer (the list is part of the window: screenshots, no separate OS popup).
            ShouldUseOverlayLayer = true,
        };
        window.CompletionList.Width = 280; // room for "#ALARM  (#ALA)"
        foreach (var item in completion.Items) window.CompletionList.CompletionData.Add(new CompletionEntry(item));
        window.CompletionList.SelectItem(completion.Prefix);
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_completion, window)) _completion = null;
            UpdateHint();
        };
        _completion = window;
        window.Show();
        return true;
    }

    /// <summary>Accepts the selected completion (tests: as Enter or Tab would).</summary>
    internal void AcceptCompletion()
    {
        if (_completion is not { } window) return;
        var item = window.CompletionList.SelectedItem ?? window.CompletionList.CurrentList?.FirstOrDefault();
        if (item is not null)
            item.Complete(_editor.TextArea, new TextSegment { StartOffset = window.StartOffset, EndOffset = window.EndOffset }, EventArgs.Empty);
        window.Hide();
    }

    /// <summary>An item of the completion list: the label, and the syntax and summary beside the list.</summary>
    private sealed class CompletionEntry(ScriptCompletionItem item) : ICompletionData
    {
        public IImage? Image => null;
        public string Text => item.Text;
        public object Content => item.Label;
        public object? Description =>
            item.Signature is null && item.Description is null ? null
            : string.Join("\n", new[] { item.Signature, item.Description }.Where(s => !string.IsNullOrEmpty(s)));
        public double Priority => 0;

        public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs) =>
            textArea.Document.Replace(completionSegment, item.Text);
    }

    // ------------------------------------------------------------------ the parameter hint

    private void UpdateHint()
    {
        var hint = Assistance is { } help && !IsReadOnly && Settings is not { ShowSyntaxTips: false } ? help.SignatureAt(_editor.Text, _editor.TextArea.Caret.Offset, Language) : null;
        _hintText.Text = hint?.Text;
        _hintBar.IsVisible = hint is not null;
    }

    // ------------------------------------------------------------------ folding

    private void ScheduleFolding()
    {
        if (_folding is null) return;
        _foldTimer.Stop();
        _foldTimer.Start();
    }

    private void UpdateFoldings()
    {
        if (_folding is not { } folding) return;
        var text = _editor.Text;
        var blocks = HighlightingName is { Length: > 0 } ? [] : ScriptText.Blocks(text, Language);
        folding.UpdateFoldings(blocks.Select(b => new NewFolding(b.Start, b.End) { Name = FoldName(text, b) }), -1);
    }

    private static string FoldName(string text, ScriptBlock block) =>
        text[block.Start] == '{' ? "{…}" : text[block.Start..Math.Min(text.Length, text.IndexOfAny([' ', '\n', '('], block.Start) is var s and >= 0 ? s : text.Length)] + " …";

    /// <summary>Folds updated now (tests; they are otherwise updated shortly after a change).</summary>
    internal void RefreshFoldings() => UpdateFoldings();

    // ------------------------------------------------------------------ drawing

    /// <summary>Highlights the bracket at the caret and its partner (red when it has none).</summary>
    private sealed class BraceRenderer(ScriptEditor owner) : IBackgroundRenderer
    {
        public KnownLayer Layer => KnownLayer.Selection;

        public (int Brace, int? Partner)? Match { get; private set; }

        public void Update()
        {
            var editor = owner._editor;
            var match = owner.HighlightingName is { Length: > 0 } ? null : ScriptText.MatchBrace(editor.Text, editor.TextArea.Caret.Offset, owner.Language);
            if (match == Match) return;
            Match = match;
            editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
        }

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (Match is not { } match || textView.Document is not { } document) return;
            var good = match.Partner is not null;
            var brush = owner.FindBrush(good ? "ScriptBraceMatchBrush" : "ScriptBraceMismatchBrush") ?? new SolidColorBrush(good ? Color.FromArgb(0x60, 0x5A, 0x8F, 0xE8) : Color.FromArgb(0x70, 0xE0, 0x50, 0x50));
            foreach (var offset in match.Partner is { } partner ? new[] { match.Brace, partner } : [match.Brace])
            {
                if (offset < 0 || offset >= document.TextLength) continue;
                foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, new TextSegment { StartOffset = offset, Length = 1 }))
                    drawingContext.DrawRectangle(brush, null, rect.Inflate(new Thickness(0.5, 0)), 2, 2);
            }
        }
    }

    /// <summary>
    /// cMUD's indentation guides, drawn with the folding (Show folding): a faint line down from under the start of each line
    /// that encloses indented ones (<see cref="ScriptText.IndentGuides"/>).
    /// </summary>
    private sealed class IndentGuideRenderer(ScriptEditor owner) : IBackgroundRenderer
    {
        private string? _text;
        private IReadOnlyList<IReadOnlyList<int>> _guides = [];

        public KnownLayer Layer => KnownLayer.Background;

        public bool IsShown => owner.HighlightingName is not { Length: > 0 } && (owner.Settings?.ShowFolding ?? true);

        public IReadOnlyList<IReadOnlyList<int>> Guides
        {
            get
            {
                var text = owner._editor.Text;
                if (!ReferenceEquals(text, _text))
                {
                    _text = text;
                    _guides = ScriptText.IndentGuides(text, owner._editor.Options.IndentationSize);
                }
                return _guides;
            }
        }

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (!IsShown || textView.VisualLines.Count == 0) return;
            var guides = Guides;
            var brush = owner.FindBrush("ScriptIndentGuideBrush") ?? new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80));
            var pen = new Pen(brush, 1);
            var space = textView.WideSpaceWidth;
            foreach (var line in textView.VisualLines)
            {
                var number = line.FirstDocumentLine.LineNumber - 1;
                if (number < 0 || number >= guides.Count || guides[number].Count == 0) continue;
                var top = line.VisualTop - textView.ScrollOffset.Y;
                var bottom = top + line.Height;
                foreach (var column in guides[number])
                {
                    var x = Math.Round(column * space - textView.ScrollOffset.X) + 0.5;
                    if (x < 0) continue;
                    drawingContext.DrawLine(pen, new Point(x, top), new Point(x, bottom));
                }
            }
        }
    }

    /// <summary>Underlines the link under the pointer while the link modifier is held.</summary>
    private sealed class LinkRenderer(ScriptEditor owner) : IBackgroundRenderer
    {
        public KnownLayer Layer => KnownLayer.Selection;

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (owner._hover is not { } link || !owner._hoverActive || textView.Document is not { } document) return;
            if (link.Start < 0 || link.Start + link.Length > document.TextLength) return;
            var brush = owner.FindBrush("EditorAccentBrush") ?? new SolidColorBrush(Color.FromRgb(0x5A, 0x8F, 0xE8));
            var pen = new Pen(brush, 1);
            foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, new TextSegment { StartOffset = link.Start, Length = link.Length }))
                drawingContext.DrawLine(pen, new Point(rect.Left, rect.Bottom - 0.5), new Point(rect.Right, rect.Bottom - 0.5));
        }
    }

    private IBrush? FindBrush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : null;

    /// <summary>Draws a wavy underline under each marker.</summary>
    private sealed class MarkerRenderer(ScriptEditor owner) : IBackgroundRenderer
    {
        public KnownLayer Layer => KnownLayer.Selection;

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (owner.Markers is not { Count: > 0 } markers || textView.Document is not { } document) return;
            foreach (var marker in markers)
            {
                var start = Math.Clamp(marker.Offset, 0, document.TextLength);
                var length = Math.Clamp(marker.Length, 0, document.TextLength - start);
                if (length == 0 && start > 0)
                {
                    start--; // at the end: underline the last character
                    length = 1;
                }
                if (length == 0) continue;
                var brush = (marker.IsError ? owner.ErrorBrush : owner.WarningBrush) ?? Brushes.Red;
                var pen = new Pen(brush, 1.2);
                var segment = new TextSegment { StartOffset = start, Length = length };
                foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, segment))
                {
                    var geometry = new StreamGeometry();
                    using (var ctx = geometry.Open())
                    {
                        var y = rect.Bottom - 1;
                        ctx.BeginFigure(new Point(rect.Left, y), false);
                        var up = true;
                        for (var x = rect.Left + 2; x <= rect.Right + 0.1; x += 2)
                        {
                            ctx.LineTo(new Point(x, up ? y - 2 : y));
                            up = !up;
                        }
                        ctx.EndFigure(false);
                    }
                    drawingContext.DrawGeometry(null, pen, geometry);
                }
            }
        }
    }
}

/// <summary>
/// Loads the bundled .xshd highlighting definitions (Assets/Highlighting) once per language, with the editor colours of
/// the preferences (cMUD's <c>stx…</c> IDs, Preferences › Styles › Syntax Editor) in place of the built-in ones.
/// </summary>
public static class ScriptHighlighting
{
    private static readonly Dictionary<ScriptLanguage, IHighlightingDefinition?> Cache = new();
    private static IReadOnlyDictionary<string, string> _colors = new Dictionary<string, string>();

    /// <summary>
    /// Which named colour of which definition each editor colour preference sets (cMUD's <c>stx</c> IDs). zScript's
    /// variables and <c>%1</c> parameters share stxVariable; Lua's keywords take stxCommand and its library names stxFunction.
    /// </summary>
    public static IReadOnlyDictionary<string, (string ZScript, string? Lua)[]> ColorMap { get; } = new Dictionary<string, (string, string?)[]>
    {
        ["stxComment"] = [("Comment", "Comment")],
        ["stxCommand"] = [("Command", "Keyword")],
        ["stxVariable"] = [("Variable", null), ("Param", null)],
        ["stxFunction"] = [("Function", "Builtin")],
        ["stxOperator"] = [("Operator", null)],
        ["stxLogical"] = [("Logical", null)],
        ["stxDelim"] = [("Brace", null)],
    };

    /// <summary>The editor colour preferences that go into the definitions (the others are the editor's text and background).</summary>
    public static IReadOnlyList<string> PreferenceIds { get; } = ["stxBackground", "stxText", .. ColorMap.Keys];

    /// <summary>Raised when the colours change (every open script editor redraws).</summary>
    public static event Action? Changed;

    /// <summary>The editor's background (<c>stxBackground</c>), or null for the theme's.</summary>
    public static IBrush? Background { get; private set; }

    /// <summary>The editor's text colour (<c>stxText</c>), or null for the theme's.</summary>
    public static IBrush? Foreground { get; private set; }

    /// <summary>
    /// Applies the editor colours: <paramref name="colors"/> maps a preference id to <c>#RRGGBB</c> (empty or missing: the
    /// built-in colour). The definitions are loaded again with them, and open editors redraw.
    /// </summary>
    public static void Apply(IReadOnlyDictionary<string, string> colors)
    {
        var normalized = colors.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)).ToDictionary(kv => kv.Key, kv => kv.Value.Trim(), StringComparer.OrdinalIgnoreCase);
        if (normalized.Count == _colors.Count && normalized.All(kv => _colors.TryGetValue(kv.Key, out var v) && v == kv.Value)) return;
        _colors = normalized;
        Background = Brush(normalized.GetValueOrDefault("stxBackground"));
        Foreground = Brush(normalized.GetValueOrDefault("stxText"));
        Cache.Clear();
        Changed?.Invoke();
    }

    /// <summary>The colour a named colour of a definition has now (tests), or null.</summary>
    public static Color? ColorOf(ScriptLanguage language, string name) =>
        For(language)?.GetNamedColor(name)?.Foreground?.GetColor(null!) is { } c ? c : null;

    private static IBrush? Brush(string? value) => value is not null && Color.TryParse(value, out var c) ? new SolidColorBrush(c) : null;

    public static IHighlightingDefinition? For(ScriptLanguage language)
    {
        if (Cache.TryGetValue(language, out var def)) return def;
        var file = language switch
        {
            ScriptLanguage.Lua => "Lua.xshd",
            _ => "ZScript.xshd",
        };
        try
        {
            using var stream = AssetLoader.Open(new Uri($"avares://AzMud.App/Assets/Highlighting/{file}"));
            var xml = new XmlDocument();
            xml.Load(stream);
            ApplyColors(xml, language);
            using var reader = new XmlNodeReader(xml);
            def = HighlightingLoader.Load(reader, HighlightingManager.Instance);
        }
        catch (Exception ex) when (ex is IOException or XmlException or HighlightingDefinitionInvalidException)
        {
            System.Diagnostics.Trace.WriteLine($"azMUD: highlighting {file} failed: {ex.Message}");
            def = null;
        }
        Cache[language] = def;
        return def;
    }

    /// <summary>Sets the <c>&lt;Color name="…" foreground="…"&gt;</c> of the definition from the preferences.</summary>
    private static void ApplyColors(XmlDocument xml, ScriptLanguage language)
    {
        if (_colors.Count == 0) return;
        foreach (XmlElement color in xml.GetElementsByTagName("Color"))
        {
            var name = color.GetAttribute("name");
            foreach (var (id, targets) in ColorMap)
            {
                if (!_colors.TryGetValue(id, out var value) || !Color.TryParse(value, out var parsed)) continue;
                if (targets.Any(t => (language == ScriptLanguage.Lua ? t.Lua : t.ZScript) == name))
                    color.SetAttribute("foreground", $"#{parsed.R:X2}{parsed.G:X2}{parsed.B:X2}");
            }
        }
    }
}
