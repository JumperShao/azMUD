using AzMud.Core.Text;

namespace AzMud.App.Output;

/// <summary>
/// The last text copied from an output view, with its colours, so that pasting it into the command line can turn the
/// colours into the MUD's colour codes (cMUD's colour syntax). The clipboard only holds the plain text; the colours
/// are used when the clipboard still holds exactly that text.
/// </summary>
public static class OutputClipboard
{
    private static (string Text, IReadOnlyList<StyledLine> Lines)? _last;

    /// <summary>Remembers a copy from the output.</summary>
    public static void Remember(string text, IReadOnlyList<StyledLine> lines) => _last = (text, lines);

    /// <summary>The coloured lines of <paramref name="clipboardText"/> when it is the last copy from the output, else null.</summary>
    public static IReadOnlyList<StyledLine>? LinesFor(string clipboardText) =>
        _last is { } last && string.Equals(last.Text.ReplaceLineEndings("\n"), clipboardText.ReplaceLineEndings("\n"), StringComparison.Ordinal) ? last.Lines : null;

    public static void Clear() => _last = null;
}
