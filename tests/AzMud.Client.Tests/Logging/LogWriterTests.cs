using AzMud.Client.Ansi;
using AzMud.Client.Logging;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Logging;

public class LogWriterTests
{
    private static StyledLine Line(string ansi) => AnsiParser.ParseLines(ansi).Single();

    [Fact]
    public void Plain_text_log()
    {
        var sw = new StringWriter();
        using (var log = new LogWriter(sw, LogFormat.PlainText, ownsWriter: false))
        {
            log.WriteLine(Line("\x1B[31mred\x1B[0m text"));
        }
        Assert.Equal("red text" + Environment.NewLine, sw.ToString());
    }

    [Fact]
    public void Ansi_log_keeps_colours()
    {
        var sw = new StringWriter();
        using var log = new LogWriter(sw, LogFormat.Ansi, ownsWriter: false);
        log.WriteLine(Line("\x1B[1;32mgo\x1B[0m!"));
        Assert.Equal("\x1B[1;32mgo\x1B[0m!" + Environment.NewLine, sw.ToString());
    }

    [Fact]
    public void Timestamps_are_optional()
    {
        var sw = new StringWriter();
        using var log = new LogWriter(sw, LogFormat.PlainText, ownsWriter: false) { IncludeTimestamps = true };
        log.WriteLine(new StyledLine("x") { Timestamp = new DateTime(2026, 1, 2, 13, 4, 5) });
        Assert.Equal("[13:04:05] x" + Environment.NewLine, sw.ToString());
    }

    [Fact]
    public void Html_log_is_a_complete_escaped_document()
    {
        var sw = new StringWriter();
        using (var log = new LogWriter(sw, LogFormat.Html, ownsWriter: false) { HtmlBackground = RgbColor.FromHex("#101010") })
        {
            log.WriteLine(Line("\x1B[1;4;31m<b>&\x1B[0m plain"));
            var linked = new StyledLine();
            linked.Append("site", TextStyle.Default with { Link = "http://x/?a=1&b=2" });
            log.WriteLine(linked);
            var reversed = new StyledLine();
            reversed.Append("rev", new TextStyle(RgbColor.Default, RgbColor.Default, TextAttributes.Reverse | TextAttributes.Italic | TextAttributes.Strikethrough));
            log.WriteLine(reversed);
        }
        var html = sw.ToString();
        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("background:#101010", html);
        Assert.Contains("<span style=\"color:#FF0000;font-weight:bold;text-decoration:underline\">&lt;b&gt;&amp;</span> plain", html);
        Assert.Contains("<a href=\"http://x/?a=1&amp;b=2\">site</a>", html);
        Assert.Contains("color:#101010;background:#C0C0C0;font-style:italic;text-decoration:line-through", html);
        Assert.EndsWith("</pre></body></html>" + Environment.NewLine, html);
    }

    [Fact]
    public void Writing_after_dispose_throws()
    {
        var log = new LogWriter(new StringWriter(), LogFormat.PlainText);
        log.Dispose();
        log.Dispose(); // idempotent
        Assert.Throws<ObjectDisposedException>(() => log.WriteLine(new StyledLine("x")));
    }

    [Fact]
    public void File_logs_append_text_and_recreate_html()
    {
        var dir = Directory.CreateTempSubdirectory("azmud-log-");
        try
        {
            var path = Path.Combine(dir.FullName, "session.log");
            using (var log = LogWriter.Create(path, LogFormat.PlainText)) log.WriteLine(new StyledLine("one"));
            using (var log = LogWriter.Create(path, LogFormat.PlainText)) log.WriteLine(new StyledLine("two"));
            Assert.Equal(["one", "two"], File.ReadAllLines(path));

            var htmlPath = Path.Combine(dir.FullName, "session.html");
            using (var log = LogWriter.Create(htmlPath, LogFormat.Html)) log.WriteLine(new StyledLine("first"));
            using (var log = LogWriter.Create(htmlPath, LogFormat.Html)) log.WriteLine(new StyledLine("second"));
            var html = File.ReadAllText(htmlPath);
            Assert.DoesNotContain("first", html);
            Assert.Contains("second", html);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Session_owned_log_file()
    {
        var dir = Directory.CreateTempSubdirectory("azmud-log-");
        try
        {
            var path = Path.Combine(dir.FullName, "s.log");
            var h = new Support.SessionHarness();
            h.Session.StartLog(path, LogFormat.PlainText);
            h.Receive("logged\r\n");
            h.Session.StopLog();
            h.Receive("not logged\r\n");
            await h.DisposeAsync();
            Assert.Equal(["logged"], File.ReadAllLines(path));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
