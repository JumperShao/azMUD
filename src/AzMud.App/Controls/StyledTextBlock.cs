using System.Windows.Input;
using AzMud.Core.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;

namespace AzMud.App.Controls;

/// <summary>
/// A <see cref="TextBlock"/> showing a <see cref="StyledLine"/>: each run in its colours and attributes (ANSI from
/// <c>%ansi</c>, MXP <c>&lt;color&gt;</c>, <c>&lt;b&gt;</c>...), with MXP <c>&lt;send&gt;</c> and <c>&lt;a&gt;</c> links
/// that run <see cref="LinkCommand"/> when clicked. Text in the default colour takes the block's
/// <see cref="TextBlock.Foreground"/>. Used by the status bar items and the status window.
/// </summary>
public sealed class StyledTextBlock : TextBlock
{
    public static readonly StyledProperty<StyledLine?> LineProperty =
        AvaloniaProperty.Register<StyledTextBlock, StyledLine?>(nameof(Line));

    public static readonly StyledProperty<ICommand?> LinkCommandProperty =
        AvaloniaProperty.Register<StyledTextBlock, ICommand?>(nameof(LinkCommand));

    private readonly List<(int Start, int End, string Link)> _links = [];

    static StyledTextBlock()
    {
        LineProperty.Changed.AddClassHandler<StyledTextBlock>((b, _) => b.Rebuild());
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    public StyledLine? Line { get => GetValue(LineProperty); set => SetValue(LineProperty, value); }

    /// <summary>Runs a clicked link (its <c>mxp:</c> target is the parameter).</summary>
    public ICommand? LinkCommand { get => GetValue(LinkCommandProperty); set => SetValue(LinkCommandProperty, value); }

    /// <summary>The links of the line: character ranges and their targets (tests).</summary>
    public IReadOnlyList<(int Start, int End, string Link)> Links => _links;

    private void Rebuild()
    {
        _links.Clear();
        var inlines = new InlineCollection();
        var position = 0;
        foreach (var run in Line?.Runs ?? (IEnumerable<AzMud.Core.Text.TextRun>)[])
        {
            if (run.Text.Length == 0) continue;
            var style = run.Style;
            var inline = new Run(run.Text);
            var fore = style.Foreground;
            var back = style.Background;
            if (style.Has(TextAttributes.Reverse)) (fore, back) = (back, fore);
            if (!fore.IsDefault) inline.Foreground = new SolidColorBrush(Color.FromRgb(fore.R, fore.G, fore.B));
            if (!back.IsDefault) inline.Background = new SolidColorBrush(Color.FromRgb(back.R, back.G, back.B));
            if (style.Has(TextAttributes.Bold)) inline.FontWeight = FontWeight.Bold;
            if (style.Has(TextAttributes.Italic)) inline.FontStyle = FontStyle.Italic;
            var decorations = new TextDecorationCollection();
            if (style.Has(TextAttributes.Underline) || style.Link is not null) decorations.AddRange(Avalonia.Media.TextDecorations.Underline);
            if (style.Has(TextAttributes.Strikethrough)) decorations.AddRange(Avalonia.Media.TextDecorations.Strikethrough);
            if (decorations.Count > 0) inline.TextDecorations = decorations;
            if (style.Link is { Length: > 0 } link) _links.Add((position, position + run.Text.Length, link));
            inlines.Add(inline);
            position += run.Text.Length;
        }
        Inlines = inlines;
    }

    /// <summary>The link under <paramref name="point"/> (in the block's coordinates), or null.</summary>
    public string? LinkAt(Point point)
    {
        if (_links.Count == 0) return null;
        if (_links.Count == 1 && _links[0].Start == 0 && _links[0].End >= (Line?.Length ?? 0)) return _links[0].Link;
        var hit = TextLayout.HitTestPoint(point - new Point(Padding.Left, Padding.Top));
        if (!hit.IsInside) return null;
        var index = hit.TextPosition;
        foreach (var (start, end, link) in _links)
            if (index >= start && index < end) return link;
        return null;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Cursor = LinkAt(e.GetPosition(this)) is not null ? new Cursor(StandardCursorType.Hand) : null;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton != MouseButton.Left || LinkAt(e.GetPosition(this)) is not { } link) return;
        if (LinkCommand is { } command && command.CanExecute(link))
        {
            command.Execute(link);
            e.Handled = true;
        }
    }
}
