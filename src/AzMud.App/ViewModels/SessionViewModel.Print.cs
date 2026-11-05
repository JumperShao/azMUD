using AzMud.App.Output;
using AzMud.Core.Text;
using Avalonia.Media;

namespace AzMud.App.ViewModels;

/// <summary>
/// File › Print (cMUD's Print: "the current screen, buffer, or selection. You can also toggle color or B&amp;W"): the
/// lines go to the system print dialog as the output's HTML export (<see cref="OutputPrinter"/>,
/// <see cref="Services.IWindowService.PrintHtmlAsync"/>).
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>
    /// The output view's lines for a scope: the screen (the lines it shows) or the selection. Set by the view; without it
    /// the screen is the last rows of the scrollback and there is no selection.
    /// </summary>
    public Func<PrintScope, IReadOnlyList<StyledLine>>? PrintLinesProvider { get; set; }

    /// <summary>The lines File › Print prints for <paramref name="scope"/>.</summary>
    public IReadOnlyList<StyledLine> LinesToPrint(PrintScope scope)
    {
        if (scope == PrintScope.Scrollback)
        {
            var lines = new List<StyledLine>(Output.Count + 1);
            for (var i = Output.FirstIndex; i < Output.EndIndex; i++) lines.Add(Output[i]);
            if (Output.Prompt is { } prompt) lines.Add(prompt);
            return lines;
        }
        if (PrintLinesProvider?.Invoke(scope) is { } shown) return shown;
        if (scope == PrintScope.Selection) return [];
        var rows = TerminalRows > 0 ? TerminalRows : 40;
        var screen = new List<StyledLine>();
        for (var i = Math.Max(Output.FirstIndex, Output.EndIndex - rows); i < Output.EndIndex; i++) screen.Add(Output[i]);
        return screen;
    }

    /// <summary>Prints the screen, the selection or the scrollback, in colour or in black and white; false when there was nothing to print.</summary>
    public async Task<bool> PrintAsync(PrintScope scope, bool colour)
    {
        var lines = LinesToPrint(scope);
        if (lines.Count == 0)
        {
            StatusText = scope == PrintScope.Selection ? "Select some text in the output to print it." : "There is nothing to print.";
            return false;
        }
        var title = $"{(SessionName.Length > 0 ? SessionName : "azMUD")} — {scope switch { PrintScope.Screen => "screen", PrintScope.Selection => "selection", _ => "scrollback" }}";
        var foreground = Rgb(OutputForeground) ?? OutputPrinter.DefaultForeground;
        var background = Rgb(OutputBackground) ?? OutputPrinter.DefaultBackground;
        var html = OutputPrinter.ToPrintHtml(lines, title, colour, foreground, background);
        StatusText = await Shell.Windows.PrintHtmlAsync(html, title, colour ? background : null);
        return true;
    }

    private static RgbColor? Rgb(IBrush? brush) => brush is ISolidColorBrush { Color: var c } ? new RgbColor(c.R, c.G, c.B) : null;
}
