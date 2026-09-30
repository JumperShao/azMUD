using System.Xml;
using AMud.Core.Model;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using AvaloniaEdit.Rendering;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Platform;

namespace AMud.App.Controls;

/// <summary>A problem to underline in a <see cref="ScriptEditor"/>: a character range of the text.</summary>
public sealed record EditorMarker(int Offset, int Length, string Message, bool IsError);

/// <summary>
/// Script editor used by the settings editor. Wraps AvaloniaEdit's <see cref="TextEditor"/> and exposes a bindable
/// <see cref="Text"/>. <see cref="Language"/> selects the highlighting definition (see <see cref="ScriptHighlighting"/>),
/// or <see cref="HighlightingName"/> one of AvaloniaEdit's built-in ones (e.g. <c>XML</c>). <see cref="Markers"/> are
/// underlined with a wavy line (syntax errors from the script parser), and <see cref="CaretLine"/> /
/// <see cref="CaretColumn"/> report the caret for the status bar.
/// </summary>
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

    private readonly TextEditor _editor;
    private readonly MarkerRenderer _markers;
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
        _editor.TextArea.Caret.PositionChanged += (_, _) => UpdateCaret();
        _markers = new MarkerRenderer(this);
        _editor.TextArea.TextView.BackgroundRenderers.Add(_markers);
        Content = _editor;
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

    /// <summary>Focuses the text and puts the caret at <paramref name="offset"/>.</summary>
    public void FocusAt(int offset)
    {
        _editor.TextArea.Caret.Offset = Math.Clamp(offset, 0, _editor.Document.TextLength);
        _editor.TextArea.Focus();
    }

    protected override void OnGotFocus(Avalonia.Input.FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        UpdateCaret();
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
            _editor.SyntaxHighlighting = HighlightingName is { Length: > 0 } name
                ? HighlightingManager.Instance.GetDefinition(name)
                : ScriptHighlighting.For(Language);
        else if (change.Property == ShowLineNumbersProperty) _editor.ShowLineNumbers = ShowLineNumbers;
        else if (change.Property == IsReadOnlyProperty) _editor.IsReadOnly = IsReadOnly;
        else if (change.Property == WordWrapProperty) _editor.WordWrap = WordWrap;
        else if (change.Property == MarkersProperty || change.Property == ErrorBrushProperty || change.Property == WarningBrushProperty)
            _editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
    }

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

/// <summary>Loads the bundled .xshd highlighting definitions (Assets/Highlighting) once per language.</summary>
public static class ScriptHighlighting
{
    private static readonly Dictionary<ScriptLanguage, IHighlightingDefinition?> Cache = new();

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
            using var stream = AssetLoader.Open(new Uri($"avares://AMud.App/Assets/Highlighting/{file}"));
            using var reader = XmlReader.Create(stream);
            def = HighlightingLoader.Load(reader, HighlightingManager.Instance);
        }
        catch (Exception ex) when (ex is IOException or XmlException or HighlightingDefinitionInvalidException)
        {
            System.Diagnostics.Trace.WriteLine($"aMUD: highlighting {file} failed: {ex.Message}");
            def = null;
        }
        Cache[language] = def;
        return def;
    }
}
