using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Avalonia;
using Avalonia.Media;

namespace AzMud.App.Spelling;

/// <summary>
/// cMUD's <c>SpellCheckEditor</c> for the script editor: misspelled words in quoted text ("...") and comments
/// (<c>//</c>, <c>/* */</c>, Lua's <c>--</c>) get a wavy underline. The commands, variables and names of a script are
/// not words, so the rest of the script is not checked.
/// </summary>
public sealed class ScriptSpellingRenderer(TextEditor editor, Func<ISpellChecker?>? checker = null) : IBackgroundRenderer
{
    /// <summary>The <c>SpellCheckEditor</c> preference (application-wide; off by default, as in cMUD).</summary>
    public static bool Enabled { get; set; }

    public KnownLayer Layer => KnownLayer.Selection;

    /// <summary>The words to underline in <paramref name="text"/>: (offset, length).</summary>
    public static IReadOnlyList<(int Offset, int Length)> Misspelled(string text, ISpellChecker checker)
    {
        var result = new List<(int, int)>();
        foreach (var (start, end) in TextSpans(text))
        {
            var i = start;
            while (i < end)
            {
                if (!char.IsLetter(text[i]))
                {
                    i++;
                    continue;
                }
                var s = i;
                while (i < end && (char.IsLetter(text[i]) || text[i] == '\'' && i + 1 < end && char.IsLetter(text[i + 1]))) i++;
                // Words next to script syntax (@var, %1, #cmd, $local, digits) are names, not words.
                var before = s > 0 ? text[s - 1] : ' ';
                var after = i < text.Length ? text[i] : ' ';
                if (before is '@' or '%' or '#' or '$' or '&' or '_' || char.IsDigit(before) || after is '_' or '(' || char.IsDigit(after)) continue;
                if (i - s > 1 && !checker.Check(text[s..i])) result.Add((s, i - s));
            }
        }
        return result;
    }

    /// <summary>The quoted text and comments of a script.</summary>
    private static IEnumerable<(int Start, int End)> TextSpans(string text)
    {
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '"')
            {
                var s = ++i;
                while (i < text.Length && text[i] != '"' && text[i] != '\n') i += text[i] == '~' || text[i] == '\\' ? 2 : 1;
                yield return (s, Math.Min(i, text.Length));
                i++;
            }
            else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/' || c == '-' && i + 1 < text.Length && text[i + 1] == '-')
            {
                var s = i += 2;
                while (i < text.Length && text[i] != '\n') i++;
                yield return (s, i);
            }
            else if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                var s = i += 2;
                var close = text.IndexOf("*/", i, StringComparison.Ordinal);
                i = close < 0 ? text.Length : close;
                yield return (s, i);
                i += 2;
            }
            else i++;
        }
    }

    private string? _checkedText;
    private IReadOnlyList<(int Offset, int Length)> _words = [];

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (!Enabled || textView.Document is not { } document || (checker?.Invoke() ?? SpellCheckers.Default) is not { } spell) return;
        var text = document.Text;
        if (!ReferenceEquals(text, _checkedText) && text != _checkedText)
        {
            _checkedText = text;
            _words = Misspelled(text, spell);
        }
        IBrush brush = Avalonia.Controls.ResourceNodeExtensions.TryFindResource(editor, "ErrorForegroundBrush", editor.ActualThemeVariant, out var v) && v is IBrush b
            ? b
            : Brushes.Red;
        var pen = new Pen(brush, 1);
        foreach (var (offset, length) in _words)
        {
            if (offset + length > document.TextLength) continue;
            foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, new TextSegment { StartOffset = offset, Length = length }))
            {
                var geometry = new StreamGeometry();
                using (var g = geometry.Open())
                {
                    var y = rect.Bottom - 1;
                    g.BeginFigure(new Point(rect.Left, y), false);
                    var up = true;
                    for (var x = rect.Left + 2; x <= rect.Right; x += 2, up = !up) g.LineTo(new Point(x, up ? y - 2 : y));
                }
                drawingContext.DrawGeometry(null, pen, geometry);
            }
        }
    }
}
