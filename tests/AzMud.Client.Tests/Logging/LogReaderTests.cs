using AzMud.Client.Ansi;
using AzMud.Client.Logging;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Logging;

/// <summary>The log viewer's reader: text, ANSI and HTML logs back into coloured lines.</summary>
public class LogReaderTests
{
    private static StyledLine Coloured()
    {
        var line = new StyledLine();
        line.Append("Red ", new TextStyle(AnsiPalette.ZMud[1], RgbColor.Default));
        line.Append("bold", new TextStyle(AnsiPalette.ZMud[3], RgbColor.Default, TextAttributes.Bold));
        line.Append(" & plain <tag>", TextStyle.Default);
        return line;
    }

    private static string Written(LogFormat format, params StyledLine[] lines)
    {
        var writer = new StringWriter();
        using (var log = new LogWriter(writer, format, ownsWriter: false))
            foreach (var l in lines) log.WriteLine(l);
        return writer.ToString();
    }

    [Fact]
    public void An_ansi_log_has_its_colours_back()
    {
        var text = Written(LogFormat.Ansi, Coloured(), new StyledLine("second line"));
        var lines = LogReader.Read(text, LogFormat.Ansi);
        Assert.Equal(["Red bold & plain <tag>", "second line"], lines.Select(l => l.Text));
        Assert.Equal(AnsiPalette.ZMud[1], lines[0].StyleAt(0).Foreground);
        Assert.True(lines[0].StyleAt(4).Has(TextAttributes.Bold) || lines[0].StyleAt(4).Foreground != AnsiPalette.ZMud[1]);
        Assert.True(lines[0].StyleAt(lines[0].Text.IndexOf('&')).Foreground.IsDefault);
    }

    [Fact]
    public void A_plain_text_log_is_plain()
    {
        var lines = LogReader.Read("one\r\ntwo\nthree", LogFormat.PlainText);
        Assert.Equal(["one", "two", "three"], lines.Select(l => l.Text));
        Assert.All(lines, l => Assert.True(l.StyleAt(0).Foreground.IsDefault));
    }

    [Fact]
    public void An_html_log_written_by_azMUD_reads_back_with_its_colours()
    {
        var link = new StyledLine();
        link.Append("see ", TextStyle.Default);
        link.Append("the site", TextStyle.Default with { Link = "https://example.com/a?b=1&c=2" });
        var html = Written(LogFormat.Html, Coloured(), new StyledLine(""), link);
        Assert.Equal(LogFormat.Html, LogReader.Detect("log.txt", html)); // by its content, too
        var lines = LogReader.Read(html, LogFormat.Html);
        Assert.Equal(["Red bold & plain <tag>", "", "see the site"], lines.Select(l => l.Text));
        Assert.Equal(AnsiPalette.ZMud[1], lines[0].StyleAt(0).Foreground);
        Assert.True(lines[0].StyleAt(4).Has(TextAttributes.Bold));
        Assert.Equal(AnsiPalette.ZMud[3], lines[0].StyleAt(4).Foreground);
        Assert.Equal("https://example.com/a?b=1&c=2", lines[2].StyleAt(5).Link);
    }

    [Fact]
    public void A_font_tag_html_log_as_cMUD_and_zMUD_wrote_them_is_read_too()
    {
        const string html = """
            <html><head><title>Log</title><style>body { color: white }</style></head>
            <body bgcolor="black"><font color="#FF0000">Danger</font> <b>bold</b><br><font color=lime>go</font>&nbsp;on<br>
            <span style="background-color: rgb(0, 0, 128); font-style: italic">night</span></body></html>
            """;
        var lines = LogReader.Read(html, LogFormat.Html);
        Assert.Equal(["Danger bold", "go on", "night"], lines.Select(l => l.Text.Trim()));
        Assert.Equal(RgbColor.FromHex("#FF0000"), lines[0].StyleAt(0).Foreground);
        Assert.True(lines[0].StyleAt(lines[0].Text.IndexOf("bold", StringComparison.Ordinal)).Has(TextAttributes.Bold));
        Assert.Equal(RgbColor.FromHex("#00FF00"), lines[1].StyleAt(0).Foreground);
        var night = lines[2].StyleAt(lines[2].Text.IndexOf('n'));
        Assert.Equal(RgbColor.FromHex("#000080"), night.Background);
        Assert.True(night.Has(TextAttributes.Italic));
    }

    [Fact]
    public void Files_are_read_as_utf8_or_latin1()
    {
        var path = Path.Combine(Path.GetTempPath(), $"azmud-log-{Guid.NewGuid():N}.log");
        try
        {
            File.WriteAllBytes(path, [0x63, 0x61, 0x66, 0xE9, 0x0A]); // "café" in Latin-1: not valid UTF-8
            Assert.Equal("café", LogReader.ReadFile(path)[0].Text);
            File.WriteAllText(path, "\u001b[1;31mcafé\u001b[0m\n");
            var line = LogReader.ReadFile(path)[0];
            Assert.Equal("café", line.Text);
            Assert.False(line.StyleAt(0).Foreground.IsDefault);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
