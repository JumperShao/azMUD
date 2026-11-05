using System.Net;
using System.Text;
using AzMud.Client.Ansi;
using AzMud.Core.Text;

namespace AzMud.Client.Logging;

public enum LogFormat
{
    /// <summary>Plain text, colours discarded.</summary>
    PlainText,
    /// <summary>Text with ANSI escape sequences (viewable with <c>less -R</c>, replayable).</summary>
    Ansi,
    /// <summary>A standalone HTML document with inline colours.</summary>
    Html,
}

/// <summary>Writes session output to a log in plain-text, ANSI or HTML form.</summary>
public sealed class LogWriter : IDisposable, IAsyncDisposable
{
    private readonly TextWriter _writer;
    private readonly bool _ownsWriter;
    private readonly AnsiEncoder _encoder;
    private bool _disposed;
    private bool _headerWritten;

    public LogWriter(TextWriter writer, LogFormat format, AnsiPalette? palette = null, bool ownsWriter = true)
    {
        _writer = writer;
        _ownsWriter = ownsWriter;
        Format = format;
        Palette = palette ?? AnsiPalette.ZMud;
        _encoder = new AnsiEncoder(Palette);
    }

    /// <summary>Opens (appending to) a log file. HTML logs are always created afresh.</summary>
    public static LogWriter Create(string path, LogFormat format, AnsiPalette? palette = null) => Create(path, format, palette, false);

    /// <summary>Opens (appending to) a log file; <paramref name="timestamps"/> sets <see cref="IncludeTimestamps"/>.</summary>
    public static LogWriter Create(string path, LogFormat format, AnsiPalette? palette, bool timestamps)
    {
        var append = format != LogFormat.Html;
        var stream = new FileStream(path, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read);
        return new LogWriter(new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true }, format, palette)
        {
            IncludeTimestamps = timestamps,
        };
    }

    public LogFormat Format { get; }

    public AnsiPalette Palette { get; }

    /// <summary>Prefix each line with its timestamp.</summary>
    public bool IncludeTimestamps { get; init; }

    /// <summary>
    /// Formats the timestamp between the brackets (cMUD: the window's time format; the client sets it); null:
    /// <c>HH:mm:ss</c>.
    /// </summary>
    public Func<DateTime, string>? TimestampFormatter { get; set; }

    /// <summary>Default foreground/background used for HTML output.</summary>
    public RgbColor HtmlForeground { get; init; } = RgbColor.FromHex("#C0C0C0");
    public RgbColor HtmlBackground { get; init; } = RgbColor.FromHex("#000000");

    public void WriteLine(StyledLine line)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureHeader();
        var stamp = !IncludeTimestamps ? ""
            : TimestampFormatter is { } format ? $"[{format(line.Timestamp)}] "
            : $"[{line.Timestamp.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)}] ";
        switch (Format)
        {
            case LogFormat.PlainText:
                _writer.WriteLine(stamp + line.Text);
                break;
            case LogFormat.Ansi:
                _writer.WriteLine(stamp + _encoder.Encode(line));
                break;
            case LogFormat.Html:
                _writer.WriteLine(WebUtility.HtmlEncode(stamp) + ToHtml(line));
                break;
        }
    }

    public void Flush() => _writer.Flush();

    /// <summary>Renders a line as HTML spans.</summary>
    public string ToHtml(StyledLine line)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < line.SpanCount; i++)
        {
            var run = line.SpanAt(i);
            var text = WebUtility.HtmlEncode(line.Text.Substring(run.Start, run.Length));
            var css = Css(run.Style);
            var link = run.Style.Link;
            if (link is not null) sb.Append("<a href=\"").Append(WebUtility.HtmlEncode(link)).Append("\">");
            if (css.Length > 0) sb.Append("<span style=\"").Append(css).Append("\">").Append(text).Append("</span>");
            else sb.Append(text);
            if (link is not null) sb.Append("</a>");
        }
        return sb.ToString();
    }

    private string Css(TextStyle style)
    {
        var fg = style.Foreground;
        var bg = style.Background;
        if (style.Has(TextAttributes.Reverse))
        {
            (fg, bg) = (bg.IsDefault ? HtmlBackground : bg, fg.IsDefault ? HtmlForeground : fg);
        }
        var parts = new List<string>();
        if (!fg.IsDefault) parts.Add("color:" + fg.ToHex());
        if (!bg.IsDefault) parts.Add("background:" + bg.ToHex());
        if (style.Has(TextAttributes.Bold)) parts.Add("font-weight:bold");
        if (style.Has(TextAttributes.Faint)) parts.Add("opacity:0.6");
        if (style.Has(TextAttributes.Italic)) parts.Add("font-style:italic");
        var decorations = new List<string>();
        if (style.Has(TextAttributes.Underline)) decorations.Add("underline");
        if (style.Has(TextAttributes.Strikethrough)) decorations.Add("line-through");
        if (decorations.Count > 0) parts.Add("text-decoration:" + string.Join(' ', decorations));
        return string.Join(';', parts);
    }

    // Written lazily so that init-only properties (colours) are honoured.
    private void EnsureHeader()
    {
        if (_headerWritten || Format != LogFormat.Html) return;
        _headerWritten = true;
        _writer.WriteLine("<!DOCTYPE html>");
        _writer.WriteLine("<html><head><meta charset=\"utf-8\"><title>azMUD log</title></head>");
        _writer.WriteLine($"<body style=\"background:{HtmlBackground.ToHex()};color:{HtmlForeground.ToHex()}\"><pre style=\"font-family:monospace\">");
    }

    public void Dispose()
    {
        if (_disposed) return;
        EnsureHeader();
        _disposed = true;
        if (Format == LogFormat.Html) _writer.WriteLine("</pre></body></html>");
        _writer.Flush();
        if (_ownsWriter) _writer.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
