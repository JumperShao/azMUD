using System.Net;
using System.Text;
using AzMud.Client.Ansi;
using AzMud.Client.Logging;
using AzMud.Core.Text;
using Avalonia.Input;
using Avalonia.Input.Platform;

namespace AzMud.App.Output;

/// <summary>How output is copied or saved: plain text, HTML with inline colours, or text with ANSI escape codes.</summary>
public enum OutputCopyFormat
{
    Text,
    Html,
    Ansi,
}

/// <summary>Renders output lines as plain text, ANSI or HTML (copying with colours, File › Save Buffer…).</summary>
public static class OutputFormatter
{
    /// <summary>The format for a file name: <c>.htm(l)</c> HTML, <c>.ans</c>/<c>.ansi</c> ANSI, anything else text.</summary>
    public static OutputCopyFormat FormatFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".htm" or ".html" => OutputCopyFormat.Html,
        ".ans" or ".ansi" => OutputCopyFormat.Ansi,
        _ => OutputCopyFormat.Text,
    };

    public static string ToText(IEnumerable<StyledLine> lines) => string.Join('\n', lines.Select(l => l.Text));

    public static string ToAnsi(IEnumerable<StyledLine> lines, AnsiPalette? palette = null)
    {
        var encoder = new AnsiEncoder(palette ?? AnsiPalette.ZMud);
        return string.Join('\n', lines.Select(encoder.Encode));
    }

    /// <summary>An HTML fragment: a <c>&lt;pre&gt;</c> with the default colours and one span per styled run.</summary>
    public static string ToHtmlFragment(IEnumerable<StyledLine> lines, RgbColor? foreground = null, RgbColor? background = null)
    {
        var fg = foreground ?? RgbColor.FromHex("#C0C0C0");
        var bg = background ?? RgbColor.FromHex("#000000");
        var writer = new LogWriter(TextWriter.Null, LogFormat.Html) { HtmlForeground = fg, HtmlBackground = bg };
        var sb = new StringBuilder();
        sb.Append("<pre style=\"font-family:Menlo,Consolas,monospace;background:").Append(bg.ToHex()).Append(";color:")
            .Append(fg.ToHex()).Append("\">");
        var first = true;
        foreach (var line in lines)
        {
            if (!first) sb.Append('\n');
            first = false;
            sb.Append(writer.ToHtml(line));
        }
        return sb.Append("</pre>").ToString();
    }

    /// <summary>A standalone HTML document of the lines.</summary>
    public static string ToHtmlDocument(IEnumerable<StyledLine> lines, string title, RgbColor? foreground = null, RgbColor? background = null)
    {
        var bg = background ?? RgbColor.FromHex("#000000");
        return "<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\"><title>" + WebUtility.HtmlEncode(title) + "</title></head>\n" +
               $"<body style=\"margin:0;background:{bg.ToHex()}\">" + ToHtmlFragment(lines, foreground, background) + "</body></html>\n";
    }

    public static string Format(IEnumerable<StyledLine> lines, OutputCopyFormat format, string title = "azMUD output") => format switch
    {
        OutputCopyFormat.Html => ToHtmlDocument(lines, title),
        OutputCopyFormat.Ansi => ToAnsi(lines),
        _ => ToText(lines),
    };

    /// <summary>Writes the lines to a file in the format its extension implies.</summary>
    public static async Task SaveAsync(string path, IReadOnlyList<StyledLine> lines, string title = "azMUD output")
    {
        var text = Format(lines, FormatFor(path), title);
        if (!text.EndsWith('\n')) text += "\n";
        await File.WriteAllTextAsync(path, text, new UTF8Encoding(false));
    }

    /// <summary>
    /// Puts the lines on the clipboard. Text and ANSI are plain text. HTML is offered as HTML (the platform's HTML
    /// format: <c>public.html</c>, Windows' <c>HTML Format</c>, <c>text/html</c>) with the plain text as a fallback.
    /// </summary>
    public static async Task CopyAsync(IClipboard clipboard, IReadOnlyList<StyledLine> lines, OutputCopyFormat format)
    {
        if (format != OutputCopyFormat.Html)
        {
            await clipboard.SetTextAsync(format == OutputCopyFormat.Ansi ? ToAnsi(lines) : ToText(lines));
            return;
        }
        var fragment = ToHtmlFragment(lines);
        var item = new DataTransferItem();
        item.SetText(ToText(lines));
        if (OperatingSystem.IsWindows())
            item.Set(DataFormat.CreateBytesPlatformFormat("HTML Format"), WindowsHtmlClipboard(fragment));
        else
            item.Set(DataFormat.CreateStringPlatformFormat(OperatingSystem.IsMacOS() ? "public.html" : "text/html"), fragment);
        var data = new DataTransfer();
        data.Add(item);
        await clipboard.SetDataAsync(data);
    }

    /// <summary>The Windows CF_HTML clipboard format: a header with byte offsets, then the HTML (UTF-8).</summary>
    internal static byte[] WindowsHtmlClipboard(string fragment)
    {
        const string header = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        const string pre = "<html><body>\r\n<!--StartFragment-->";
        const string post = "<!--EndFragment-->\r\n</body></html>";
        var headerLength = Encoding.UTF8.GetByteCount(string.Format(header, 0, 0, 0, 0));
        var startHtml = headerLength;
        var startFragment = startHtml + Encoding.UTF8.GetByteCount(pre);
        var endFragment = startFragment + Encoding.UTF8.GetByteCount(fragment);
        var endHtml = endFragment + Encoding.UTF8.GetByteCount(post);
        return Encoding.UTF8.GetBytes(string.Format(header, startHtml, endHtml, startFragment, endFragment) + pre + fragment + post);
    }
}
