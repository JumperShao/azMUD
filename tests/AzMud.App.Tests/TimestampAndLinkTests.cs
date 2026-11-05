using AzMud.App.Controls;
using AzMud.App.Output;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Core.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;

namespace AzMud.App.Tests;

/// <summary>cMUD's timestamps in the output (ShowTime, DeltaTime, the time format, #STYLE 3) and clickable web addresses.</summary>
public class TimestampAndLinkTests
{
    private static readonly DateTime At = new(2026, 9, 30, 14, 5, 9, 250);

    private static (Window Window, MudTextView View, OutputBuffer Buffer) Render(params StyledLine[] lines)
    {
        var buffer = new OutputBuffer(30_000);
        buffer.AppendRange(lines);
        var view = new MudTextView { Buffer = buffer, FontSize = 13, FontFamily = FontFamily.Default };
        var window = new Window { Content = view, Width = 600, Height = 300 };
        window.Show();
        Ui.Drain();
        return (window, view, buffer);
    }

    [Fact]
    public void Timestamps_use_the_time_format_or_the_delta()
    {
        Assert.Equal("14:05:09", OutputTimestamps.Format(At, "hh:nn:ss"));
        Assert.Equal("14:05:09.250", OutputTimestamps.Format(At, "hh:nn:ss.zzz"));
        Assert.Equal("2026-09-30 2:05 pm", OutputTimestamps.Format(At, "yyyy-mm-dd h:nn am/pm"));
        Assert.Equal("14:05:09", OutputTimestamps.Format(At, "")); // the default
        var first = new StyledLine("a") { Timestamp = At };
        var second = new StyledLine("b") { Timestamp = At.AddTicks(41_250) }; // 4.125 ms
        Assert.Equal("+0.004125", OutputTimestamps.Delta(second, first));
        Assert.Equal("", OutputTimestamps.Delta(first, null));
    }

    [AvaloniaFact]
    public void The_timestamp_column_moves_the_text_and_copies_with_the_stamps()
    {
        var (window, view, _) = Render(new StyledLine("You see a sword.") { Timestamp = At }, new StyledLine("It glows.") { Timestamp = At.AddSeconds(2) });
        var columns = view.Columns;
        Assert.Equal(0, view.Gutter);
        view.ShowTimestamps = true;
        Ui.Drain();
        Assert.True(view.Gutter > 0);
        Assert.True(view.Columns < columns); // NAWS reports the width left for the text
        window.CaptureRenderedFrame()?.Dispose();
        Assert.Equal(2, view.TimestampLayoutCount);

        view.SelectAll();
        Assert.Equal("You see a sword.\nIt glows.", view.GetSelectedText());
        Assert.Equal("14:05:09 You see a sword.\n14:05:11 It glows.", view.GetSelectedText(timestamps: true));
        view.TimestampFormat = "hh:nn:ss.zzz";
        Assert.StartsWith("14:05:09.250 You see", view.GetSelectedText(timestamps: true));
        view.DeltaTimestamps = true;
        Assert.Equal(" You see a sword.\n+2.000000 It glows.", view.GetSelectedText(timestamps: true));

        // A right-click in the text still finds the word, past the column.
        OutputClick? clicked = null;
        view.Clicked += (_, c) => clicked = c;
        window.CaptureRenderedFrame()?.Dispose();
        var y = window.Bounds.Height - view.Padding.Bottom - view.RowHeight / 2;
        window.MouseDown(new Avalonia.Point(view.Padding.Left + view.Gutter + 1, y), MouseButton.Right);
        window.MouseUp(new Avalonia.Point(view.Padding.Left + view.Gutter + 1, y), MouseButton.Right);
        Assert.Equal("It", clicked?.Word);
        window.Close();
    }

    [AvaloniaFact]
    public void Twenty_thousand_lines_lay_out_only_what_is_visible()
    {
        var lines = Enumerable.Range(0, 20_000).Select(i => new StyledLine($"line {i} of the scrollback") { Timestamp = At.AddMilliseconds(i) }).ToArray();
        var (window, view, buffer) = Render(lines);
        view.ShowTimestamps = true;
        view.DeltaTimestamps = true;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 10; i++)
        {
            view.ScrollRows(37);
            window.CaptureRenderedFrame()?.Dispose();
        }
        sw.Stop();
        Assert.True(view.TimestampLayoutCount < 1000, $"{view.TimestampLayoutCount} timestamps laid out");
        Assert.True(view.LayoutCount < 1000);
        Assert.True(sw.ElapsedMilliseconds < 5000, $"{sw.ElapsedMilliseconds} ms for 10 frames");
        Assert.Equal(20_000, buffer.Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task ShowTime_and_the_View_menu_switch_the_session_s_column()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Stamps");
        Assert.False(s.ShowTimestamps);
        s.Input.Submit("#CALL %pref(ShowTime, 1);#CALL %pref(TimeFormat, \"hh:nn\")");
        Ui.Drain();
        Assert.True(s.ShowTimestamps);
        Assert.Equal("hh:nn", s.TimestampFormat);
        Assert.Equal("1", s.Session!.Profile.Options["pref.ShowTime"]);
        h.ViewModel.ToggleTimestampsCommand.Execute(null);
        Assert.False(s.ShowTimestamps);
        Assert.False(h.ViewModel.ShowTimestamps);
        h.ViewModel.Prefs.Set("DeltaTime", null, "1");
        Assert.True(s.DeltaTimestamps);
        s.Input.Submit("#STYLE 3 fore:#FF0000");
        Ui.Drain();
        Assert.Equal(Colors.Red, ((ISolidColorBrush)s.TimestampForeground!).Color);
    }

    [AvaloniaFact]
    public async Task Log_timestamps_use_the_time_format()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Logged");
        h.ViewModel.Prefs.Set("LogTimestamps", s.Session!.Profile, "1");
        h.ViewModel.Prefs.Set("TimeFormat", s.Session.Profile, "\"t=\"hh");
        var path = h.Dir.File("stamped.txt");
        Assert.True(s.StartLog(path));
        h.ServerSend(s, "hello there\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(s).Contains("hello there"), what: "the line");
        s.StopLog();
        var text = await File.ReadAllTextAsync(path);
        Assert.Matches(@"^\[t=\d\d\] hello there", text);
    }

    // ------------------------------------------------------------------ web addresses

    [Fact]
    public void Web_addresses_are_found_in_plain_text()
    {
        List<string> Links(string text) => OutputUrls.Find(new StyledLine(text))?.Select(u => u.Link).ToList() ?? [];
        Assert.Equal(["https://www.aardwolf.com/help"], Links("See https://www.aardwolf.com/help."));
        Assert.Equal(["http://www.zuggsoft.com"], Links("Visit www.zuggsoft.com, then log in"));
        Assert.Equal(["https://en.wikipedia.org/wiki/MUD_(game)"], Links("(https://en.wikipedia.org/wiki/MUD_(game))"));
        Assert.Empty(Links("no links here: azmud@example.com, foo.www.bar, http://"));
        // A run that is a link already (MXP) is left alone.
        var mxp = new StyledLine();
        mxp.Append("www.example.com", TextStyle.Default with { Link = "mxp:send?cmd=look" });
        Assert.Null(OutputUrls.Find(mxp));

        var line = new StyledLine("go to http://mud.example:4000/x now");
        var segments = OutputUrls.Segments(line, urls: true).ToList();
        Assert.Equal(["go to ", "http://mud.example:4000/x", " now"], segments.Select(x => x.Text));
        Assert.Equal("http://mud.example:4000/x", segments[1].Style.Link);
        Assert.Single(OutputUrls.Segments(line, urls: false));
    }

    [AvaloniaFact]
    public async Task A_clicked_web_address_opens_in_the_browser_unless_the_preference_is_off()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Urls");
        Assert.True(s.DetectUrls);
        s.OpenLinkCommand.Execute("http://www.aardwolf.com");
        Assert.Equal(new Uri("http://www.aardwolf.com"), h.Windows.OpenedUris.Single());
        h.ViewModel.Prefs.Set("UrlLinks", null, "0");
        Assert.False(s.DetectUrls);
    }

    [Fact]
    public void Link_tooltips_are_the_mxp_hints()
    {
        Assert.Equal("buy", OutputUrls.LinkToolTip("mxp:send?cmd=buy%20bread&cmd=steal%20bread&hint=buy&hint=steal"));
        Assert.Equal("look", OutputUrls.LinkToolTip("mxp:send?cmd=look"));
        Assert.Equal("https://x.example/", OutputUrls.LinkToolTip("https://x.example/"));
        Assert.Null(OutputUrls.LinkToolTip(SessionViewModel.CancelReconnectLink));
    }
}
