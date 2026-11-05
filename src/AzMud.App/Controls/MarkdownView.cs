using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;

namespace AzMud.App.Controls;

/// <summary>
/// Shows Markdown (<see cref="MarkdownParser"/>) as Avalonia controls: paragraphs and headings as selectable text with
/// bold, italic, struck-out and <c>code</c> runs and clickable links; lists with their bullets or numbers, nested; quotes;
/// code blocks in the monospaced font with their language and a Copy button; tables; rules. Every text can be selected and
/// copied (⌘C / Ctrl+C, Edit › Copy). The look comes from the theme's brushes and the classes the parts get
/// (<c>mdHeading1</c>… <c>mdCodeBlock</c>, <c>mdQuote</c>, <c>mdTable</c>), styled where the view is used.
/// </summary>
public sealed class MarkdownView : StackPanel
{
    public static readonly StyledProperty<string?> MarkdownProperty = AvaloniaProperty.Register<MarkdownView, string?>(nameof(Markdown));

    static MarkdownView()
    {
        MarkdownProperty.Changed.AddClassHandler<MarkdownView>((view, _) => view.Rebuild());
    }

    public MarkdownView()
    {
        Spacing = 6;
        ActualThemeVariantChanged += (_, _) => Rebuild();
    }

    public string? Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    private void Rebuild()
    {
        Children.Clear();
        foreach (var block in MarkdownParser.Parse(Markdown)) Children.Add(Build(block));
    }

    private IBrush? Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;

    private FontFamily Mono =>
        this.TryFindResource("MonospaceFontFamily", ActualThemeVariant, out var value) && value is FontFamily f ? f : FontFamily.Default;

    private Control Build(MdBlock block)
    {
        switch (block)
        {
            case MdParagraph p:
                return Text(p.Inlines);
            case MdHeading h:
            {
                var text = Text(h.Inlines);
                text.Classes.Add("mdHeading" + Math.Min(h.Level, 3));
                text.FontWeight = FontWeight.SemiBold;
                text.FontSize = h.Level switch { 1 => 17, 2 => 15, _ => 13.5 };
                text.Margin = new Thickness(0, 4, 0, 0);
                return text;
            }
            case MdList list:
            {
                var panel = new StackPanel { Spacing = 3 };
                for (var i = 0; i < list.Items.Count; i++)
                {
                    var item = list.Items[i];
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
                    var marker = new TextBlock
                    {
                        Text = list.Start is { } start ? $"{start + i}." : "•",
                        Margin = new Thickness(2, 0, 8, 0),
                        MinWidth = list.Start is null ? 10 : 18,
                        TextAlignment = list.Start is null ? TextAlignment.Center : TextAlignment.Right,
                        Foreground = Brush("SubtleForegroundBrush"),
                    };
                    row.Children.Add(marker);
                    var content = new StackPanel { Spacing = 3 };
                    content.Children.Add(Text(item.Inlines));
                    foreach (var child in item.Children) content.Children.Add(Build(child));
                    Grid.SetColumn(content, 1);
                    row.Children.Add(content);
                    panel.Children.Add(row);
                }
                return panel;
            }
            case MdQuote quote:
            {
                var inner = new StackPanel { Spacing = 4 };
                foreach (var b in quote.Blocks) inner.Children.Add(Build(b));
                var border = new Border
                {
                    BorderBrush = Brush("ChromeBorderBrush"), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(10, 2, 0, 2),
                    Child = inner,
                };
                border.Classes.Add("mdQuote");
                return border;
            }
            case MdCodeBlock code:
                return CodeBlock(code);
            case MdTable table:
                return Table(table);
            case MdRule:
                return new Border { Height = 1, Background = Brush("ChromeBorderBrush"), Margin = new Thickness(0, 4) };
            default:
                return new TextBlock();
        }
    }

    private Control CodeBlock(MdCodeBlock code)
    {
        var text = new SelectableTextBlock
        {
            Text = code.Code, FontFamily = Mono, FontSize = 11.5, TextWrapping = TextWrapping.Wrap,
        };
        text.Classes.Add("mdCode");
        var copy = new Button
        {
            Content = new PathIcon { Data = this.TryFindResource("EditorIconCopy", ActualThemeVariant, out var icon) ? icon as Geometry : null, Width = 11, Height = 11 },
            Padding = new Thickness(4, 2), MinHeight = 0, MinWidth = 0, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        copy.Classes.Add("mdCopy");
        ToolTip.SetTip(copy, "Copy");
        copy.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) await clipboard.SetTextAsync(code.Code);
            ToolTip.SetTip(copy, "Copied");
        };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
        DockPanel.SetDock(copy, Avalonia.Controls.Dock.Right);
        header.Children.Add(copy);
        header.Children.Add(new TextBlock
        {
            Text = code.Language, FontSize = 10.5, Foreground = Brush("SubtleForegroundBrush"), VerticalAlignment = VerticalAlignment.Center,
        });
        var panel = new DockPanel();
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        panel.Children.Add(header);
        panel.Children.Add(text);
        var border = new Border
        {
            Background = Brush("MudOutputBackgroundBrush"), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 4, 6, 6),
            Child = panel,
        };
        border.Classes.Add("mdCodeBlock");
        return border;
    }

    private Control Table(MdTable table)
    {
        var columns = Math.Max(table.Header.Count, table.Rows.Count == 0 ? 0 : table.Rows.Max(r => r.Count));
        var grid = new Grid();
        for (var c = 0; c < columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        void Row(IReadOnlyList<IReadOnlyList<MdInline>> cells, int row, bool header)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var c = 0; c < columns; c++)
            {
                var text = Text(c < cells.Count ? cells[c] : []);
                if (header) text.FontWeight = FontWeight.SemiBold;
                var cell = new Border
                {
                    BorderBrush = Brush("ChromeBorderBrush"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 3, 14, 3),
                    Child = text,
                };
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }
        Row(table.Header, 0, header: true);
        for (var r = 0; r < table.Rows.Count; r++) Row(table.Rows[r], r + 1, header: false);
        grid.Classes.Add("mdTable");
        return new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    }

    /// <summary>Selectable text with the inlines' runs; links open in the browser when clicked (not when text is being selected).</summary>
    private MarkdownTextBlock Text(IReadOnlyList<MdInline> inlines)
    {
        var block = new MarkdownTextBlock { TextWrapping = TextWrapping.Wrap };
        var collection = new InlineCollection();
        var offset = 0;
        void Add(IEnumerable<MdInline> items, FontWeight? weight, FontStyle? style, TextDecorationCollection? decorations, string? link)
        {
            foreach (var inline in items)
                switch (inline)
                {
                    case MdText t:
                        collection.Add(Run(t.Text, weight, style, decorations, link));
                        break;
                    case MdCode c:
                        var code = Run(c.Code, weight, style, decorations, link);
                        code.FontFamily = Mono;
                        code.FontSize = 11.5;
                        code.Background = Brush("MudOutputBackgroundBrush");
                        collection.Add(code);
                        break;
                    case MdStrong s:
                        Add(s.Children, FontWeight.Bold, style, decorations, link);
                        break;
                    case MdEmphasis e:
                        Add(e.Children, weight, FontStyle.Italic, decorations, link);
                        break;
                    case MdStrike x:
                        Add(x.Children, weight, style, TextDecorations.Strikethrough, link);
                        break;
                    case MdLink l:
                        Add(l.Children, weight, style, TextDecorations.Underline, l.Url);
                        break;
                    case MdLineBreak:
                        collection.Add(Run("\n", null, null, null, null));
                        break;
                }
        }
        Run Run(string text, FontWeight? weight, FontStyle? style, TextDecorationCollection? decorations, string? link)
        {
            var run = new Run(text);
            if (weight is { } w) run.FontWeight = w;
            if (style is { } st) run.FontStyle = st;
            if (decorations is not null) run.TextDecorations = decorations;
            if (link is not null)
            {
                run.Foreground = Brush("MudLinkBrush") ?? Brush("EditorAccentBrush");
                block.Links.Add((offset, offset + text.Length, link));
            }
            offset += text.Length;
            return run;
        }
        Add(inlines, null, null, null, null);
        block.Inlines = collection;
        return block;
    }
}

/// <summary>Selectable text whose link runs (<see cref="Links"/>: character ranges) open when clicked.</summary>
public sealed class MarkdownTextBlock : SelectableTextBlock
{
    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    /// <summary>The links: the start and end of each in the text, and its address.</summary>
    public List<(int Start, int End, string Url)> Links { get; } = [];

    private string? LinkAt(Point point)
    {
        if (Links.Count == 0) return null;
        var hit = TextLayout.HitTestPoint(point - new Point(Padding.Left, Padding.Top));
        if (!hit.IsInside) return null;
        var index = hit.TextPosition;
        foreach (var (start, end, url) in Links)
            if (index >= start && index < end) return url;
        return null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Cursor = LinkAt(e.GetPosition(this)) is not null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (SelectionStart != SelectionEnd || e.InitialPressMouseButton != MouseButton.Left) return;
        if (LinkAt(e.GetPosition(this)) is { } url && Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https" or "mailto")
            _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(uri);
    }
}
