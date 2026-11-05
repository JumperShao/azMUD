using AzMud.App.Spelling;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace AzMud.App.Controls;

/// <summary>
/// The command line's spell checking (cMUD's as-you-type check: misspelled words get a wavy underline, a right-click
/// on one offers suggestions, Learn and Ignore) and the paste hook (cMUD's colour syntax: text copied from the output
/// is pasted with the MUD's colour codes).
/// </summary>
public sealed partial class CommandTextBox
{
    /// <summary>The spell checking of the command line; null: none.</summary>
    public static readonly StyledProperty<CommandLineSpelling?> SpellingProperty =
        AvaloniaProperty.Register<CommandTextBox, CommandLineSpelling?>(nameof(Spelling));

    /// <summary>Turns pasted text into what is inserted (null: the clipboard's text as it is).</summary>
    public static readonly StyledProperty<Func<string, string?>?> PasteTransformProperty =
        AvaloniaProperty.Register<CommandTextBox, Func<string, string?>?>(nameof(PasteTransform));

    /// <summary>The squiggles' colour.</summary>
    public static readonly StyledProperty<IBrush?> SpellingBrushProperty =
        AvaloniaProperty.Register<CommandTextBox, IBrush?>(nameof(SpellingBrush), Brushes.Red);

    private SpellingAdorner? _adorner;
    private TextPresenter? _presenter;
    private IReadOnlyList<Misspelling> _misspellings = [];
    private string _checkedText = "";
    private bool _recheckQueued;

    public CommandLineSpelling? Spelling
    {
        get => GetValue(SpellingProperty);
        set => SetValue(SpellingProperty, value);
    }

    public Func<string, string?>? PasteTransform
    {
        get => GetValue(PasteTransformProperty);
        set => SetValue(PasteTransformProperty, value);
    }

    public IBrush? SpellingBrush
    {
        get => GetValue(SpellingBrushProperty);
        set => SetValue(SpellingBrushProperty, value);
    }

    /// <summary>The words marked now (tests).</summary>
    public IReadOnlyList<Misspelling> Misspellings => _misspellings;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _presenter = e.NameScope.Find<TextPresenter>("PART_TextPresenter");
        if (_presenter is not null) _presenter.LayoutUpdated += (_, _) => _adorner?.InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        PastingFromClipboard += OnPastingFromClipboard;
        ContextRequested += OnSpellingContextRequested;
        if (_adorner is null)
        {
            _adorner = new SpellingAdorner(this);
            SetValue(AdornerLayer.AdornerProperty, _adorner); // drawn over the text box, in its adorner layer
        }
        QueueRecheck();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        PastingFromClipboard -= OnPastingFromClipboard;
        ContextRequested -= OnSpellingContextRequested;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Checks the text again soon (typing does not wait for the checker).</summary>
    internal void QueueRecheck()
    {
        if (_recheckQueued) return;
        _recheckQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _recheckQueued = false;
            Recheck();
        }, DispatcherPriority.Background);
    }

    /// <summary>Checks the text now (a password or no spelling: nothing is marked).</summary>
    public void Recheck()
    {
        var text = Text ?? "";
        try { _misspellings = Spelling is { Enabled: true } spelling && PasswordChar == default ? spelling.Check(text) : []; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or InvalidDataException or DllNotFoundException or EntryPointNotFoundException)
        {
            _misspellings = []; // no dictionary: nothing is marked
        }
        _checkedText = text;
        _adorner?.InvalidateVisual();
    }

    private void OnSpellingPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == TextProperty || change.Property == SpellingProperty || change.Property == PasswordCharProperty) QueueRecheck();
    }

    // ------------------------------------------------------------------ auto-correct

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        // cMUD's Auto Correct: a space or punctuation after a word of the list replaces the word.
        if (e.Text is { Length: > 0 } typed && IsWordBreak(typed[^1]) && CaretIndex > 0) AutoCorrectAt(CaretIndex - 1);
    }

    private static bool IsWordBreak(char c) => c != '\'' && (char.IsWhiteSpace(c) || char.IsPunctuation(c) || char.IsSymbol(c));

    /// <summary>Corrects the word that ends at <paramref name="end"/> (auto-correct on, not a password); true when it did.</summary>
    internal bool AutoCorrectAt(int end)
    {
        if (Spelling is not { Enabled: true, AutoCorrect: true } spelling || PasswordChar != default) return false;
        var text = Text ?? "";
        if (spelling.Correct(text, end) is not { } corrected) return false;
        var caret = CaretIndex;
        Text = corrected.Text;
        CaretIndex = Math.Clamp(caret >= end ? caret + corrected.Shift : caret, 0, corrected.Text.Length);
        return true;
    }

    // ------------------------------------------------------------------ paste

    private async void OnPastingFromClipboard(object? sender, RoutedEventArgs e)
    {
        if (PasteTransform is not { } transform || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        e.Handled = true; // inserted below, after the clipboard is read
        try
        {
            var text = await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(clipboard);
            if (string.IsNullOrEmpty(text)) return;
            InsertText(transform(text) ?? text);
        }
        catch (Exception ex)
        {
            AzMud.App.Services.CrashReporter.Report("pasting into the command line", ex);
        }
    }

    /// <summary>
    /// Pastes the clipboard's text as it is, without <see cref="PasteTransform"/> (no colour codes): Shift with the paste
    /// (Ctrl+Shift+V, ⌘⇧V) or Edit › Paste without Colour Codes.
    /// </summary>
    public async void PastePlain()
    {
        if (IsReadOnly || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        try
        {
            var text = await Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(clipboard);
            if (!string.IsNullOrEmpty(text)) InsertText(text);
        }
        catch (Exception ex)
        {
            AzMud.App.Services.CrashReporter.Report("pasting into the command line", ex);
        }
    }

    /// <summary>Replaces the selection (or inserts at the caret) with <paramref name="text"/>.</summary>
    internal void InsertText(string text)
    {
        var current = Text ?? "";
        var start = Math.Clamp(Math.Min(SelectionStart, SelectionEnd), 0, current.Length);
        var end = Math.Clamp(Math.Max(SelectionStart, SelectionEnd), 0, current.Length);
        Text = current[..start] + text + current[end..];
        ClearSelection();
        CaretIndex = start + text.Length;
    }

    // ------------------------------------------------------------------ suggestions

    private void OnSpellingContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (Spelling is not { } spelling || _presenter is null || !e.TryGetPosition(_presenter, out var point)) return;
        var hit = _presenter.TextLayout.HitTestPoint(point);
        var index = hit.TextPosition;
        if (!hit.IsInside) return;
        var word = _misspellings.FirstOrDefault(m => index >= m.Start && index < m.Start + m.Length);
        if (word.Length == 0 || _checkedText != (Text ?? "")) return;
        var menu = new ContextMenu();
        var suggestions = spelling.Suggest(word);
        foreach (var s in suggestions)
        {
            var item = new MenuItem { Header = s, FontWeight = FontWeight.SemiBold };
            item.Click += (_, _) => Replace(word, s);
            menu.Items.Add(item);
        }
        if (suggestions.Count == 0)
            menu.Items.Add(new MenuItem { Header = word.IsName ? $"No {word.Word[..1]}-name “{word.Word[1..]}”" : "No suggestions", IsEnabled = false });
        else if (spelling.AddAutoCorrection is { } add)
        {
            // Addict's AutoCorrect menu: the word is replaced, and from now on corrected as it is typed.
            var auto = new MenuItem { Header = "Auto-Correct" };
            foreach (var s in suggestions)
            {
                var item = new MenuItem { Header = s };
                item.Click += (_, _) =>
                {
                    add(word.Word, s);
                    Replace(word, s);
                };
                auto.Items.Add(item);
            }
            menu.Items.Add(auto);
        }
        if (!word.IsName)
        {
            menu.Items.Add(new Separator());
            var learn = new MenuItem { Header = $"Learn “{word.Word}”" };
            learn.Click += (_, _) =>
            {
                spelling.Checker.Learn(word.Word);
                Recheck();
            };
            var ignore = new MenuItem { Header = "Ignore Spelling" };
            ignore.Click += (_, _) =>
            {
                spelling.Checker.Ignore(word.Word);
                Recheck();
            };
            menu.Items.Add(learn);
            menu.Items.Add(ignore);
        }
        menu.Items.Add(new Separator());
        foreach (var (header, action) in new (string, Action)[] { ("Cut", Cut), ("Copy", Copy), ("Paste", Paste) })
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        e.Handled = true;
        menu.Open(this);
    }

    /// <summary>Puts <paramref name="replacement"/> in place of a marked word.</summary>
    internal void Replace(Misspelling word, string replacement)
    {
        var current = Text ?? "";
        if (word.Start + word.Length > current.Length || current.Substring(word.Start, word.Length) != word.Word) return;
        Text = current[..word.Start] + replacement + current[(word.Start + word.Length)..];
        CaretIndex = word.Start + replacement.Length;
    }

    /// <summary>Draws the wavy underlines under the marked words, over the text box.</summary>
    private sealed class SpellingAdorner : Control
    {
        private readonly CommandTextBox _box;

        public SpellingAdorner(CommandTextBox box)
        {
            _box = box;
            IsHitTestVisible = false;
            ClipToBounds = true;
        }

        public override void Render(DrawingContext context)
        {
            if (_box._misspellings.Count == 0 || _box._presenter is not { } presenter || _box._checkedText != (_box.Text ?? "")) return;
            if (presenter.TranslatePoint(new Point(0, 0), this) is not { } origin) return;
            var pen = new Pen(_box.SpellingBrush ?? Brushes.Red, 1);
            var layout = presenter.TextLayout;
            foreach (var m in _box._misspellings)
                foreach (var r in layout.HitTestTextRange(m.Start, m.Length))
                {
                    var y = origin.Y + r.Bottom - 1;
                    var x = origin.X + r.Left;
                    var right = origin.X + r.Right;
                    var geometry = new StreamGeometry();
                    using (var g = geometry.Open())
                    {
                        g.BeginFigure(new Point(x, y), false);
                        var up = true;
                        for (var px = x + 2; px <= right; px += 2, up = !up) g.LineTo(new Point(px, up ? y - 2 : y));
                    }
                    context.DrawGeometry(null, pen, geometry);
                }
        }
    }
}
