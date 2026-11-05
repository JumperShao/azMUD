using System.Net;
using System.Text;
using AzMud.Core.Text;

namespace AzMud.App.Output;

/// <summary>What File › Print prints (cMUD's #CMD PrintScreen, PrintSelected, PrintScrollback).</summary>
public enum PrintScope
{
    /// <summary>The lines the output shows now.</summary>
    Screen,
    /// <summary>The selected text.</summary>
    Selection,
    /// <summary>The whole scrollback (and the prompt).</summary>
    Scrollback,
}

/// <summary>
/// The page File › Print sends to the system's print dialog: the HTML export of the lines (<see cref="OutputFormatter"/>,
/// File › Save Buffer's HTML) in a monospaced 9-point font that fits 80 columns on a page, wrapping longer lines. In
/// colour (cMUD's PrintColor) it keeps the output's colours and background; in black and white it is black text on
/// white paper.
/// </summary>
public static class OutputPrinter
{
    public static readonly RgbColor DefaultForeground = RgbColor.FromHex("#C0C0C0");
    public static readonly RgbColor DefaultBackground = RgbColor.FromHex("#000000");

    public static string ToPrintHtml(IReadOnlyList<StyledLine> lines, string title, bool colour, RgbColor? foreground = null, RgbColor? background = null)
    {
        var bg = background ?? DefaultBackground;
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\"><title>").Append(WebUtility.HtmlEncode(title)).Append("</title>\n")
            .Append("<style>pre { font-size: 9pt; line-height: 1.15; white-space: pre-wrap; margin: 0; padding: 0; } ")
            .Append("@media print { * { -webkit-print-color-adjust: exact; print-color-adjust: exact; } }</style></head>\n");
        if (colour)
        {
            sb.Append("<body style=\"margin:0;background:").Append(bg.ToHex()).Append("\">")
                .Append(OutputFormatter.ToHtmlFragment(lines, foreground ?? DefaultForeground, bg));
        }
        else
        {
            sb.Append("<body style=\"margin:0;background:#FFFFFF\"><pre style=\"font-family:Menlo,Consolas,monospace;color:#000000\">");
            var first = true;
            foreach (var line in lines)
            {
                if (!first) sb.Append('\n');
                first = false;
                sb.Append(WebUtility.HtmlEncode(line.Text));
            }
            sb.Append("</pre>");
        }
        return sb.Append("</body></html>\n").ToString();
    }
}
