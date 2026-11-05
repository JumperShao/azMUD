using AzMud.Core.Text;

namespace AzMud.Client.Tests.Text;

/// <summary>
/// <see cref="StyledLine"/>'s compact storage (one string, a small array of runs) behind its list of
/// <see cref="TextRun"/>s: edits through either give the same line as before, and run views follow the line.
/// </summary>
public class StyledLineTests
{
    private static readonly TextStyle Red = new(new RgbColor(255, 0, 0), RgbColor.Default);
    private static readonly TextStyle Green = new(new RgbColor(0, 255, 0), RgbColor.Default);
    private static readonly TextStyle Blue = new(new RgbColor(0, 0, 255), RgbColor.Default, TextAttributes.Bold);

    private static List<(string Text, TextStyle Style)> Runs(StyledLine line) => line.Runs.Select(r => (r.Text, r.Style)).ToList();

    private static StyledLine Line(params (string Text, TextStyle Style)[] runs)
    {
        var line = new StyledLine();
        foreach (var (text, style) in runs) line.Runs.Add(new TextRun(text, style));
        return line;
    }

    [Fact]
    public void Append_joins_runs_of_the_same_style_and_skips_empty_text()
    {
        var line = new StyledLine();
        line.Append("ab", Red);
        line.Append("", Green);
        line.Append("cd", Red);
        line.Append("ef", Green);
        Assert.Equal("abcdef", line.Text);
        Assert.Equal(6, line.Length);
        Assert.Equal([("abcd", Red), ("ef", Green)], Runs(line));
        Assert.Equal(new LineSpan(4, 2, Green), line.SpanAt(1));
    }

    [Fact]
    public void The_span_constructor_takes_lengths_that_add_up_to_the_text()
    {
        var line = new StyledLine("hello world", [new StyleSpan(6, Red), new StyleSpan(5, Green)]);
        Assert.Equal([("hello ", Red), ("world", Green)], Runs(line));
        Assert.Throws<ArgumentException>(() => new StyledLine("hello", [new StyleSpan(3, Red)]));
    }

    [Fact]
    public void Replace_splits_runs_inserts_the_replacement_and_drops_empty_runs()
    {
        var line = Line(("You hit ", Red), ("the orc", Green), ("!", Blue));
        line.Replace(4, 3, "smash");
        Assert.Equal("You smash the orc!", line.Text);
        Assert.Equal([("You ", Red), ("smash", Red), (" ", Red), ("the orc", Green), ("!", Blue)], Runs(line));

        line.Replace(0, 4, "", Green); // the run that becomes empty goes
        Assert.Equal([("smash", Red), (" ", Red), ("the orc", Green), ("!", Blue)], Runs(line));

        line.Replace(line.Length, 0, "?", Blue); // at the end
        Assert.Equal("smash the orc!?", line.Text);
        Assert.Equal(("?", Blue), Runs(line)[^1]);
    }

    [Fact]
    public void Restyle_changes_only_the_range()
    {
        var line = new StyledLine("abcdef", Red);
        line.Restyle(2, 2, s => s with { Foreground = Green.Foreground });
        Assert.Equal([("ab", Red), ("cd", Green), ("ef", Red)], Runs(line));
        Assert.Equal(Green, line.StyleAt(3));
        Assert.Equal(Red, line.StyleAt(99)); // past the end: the last run's
        Assert.Equal(TextStyle.Default, new StyledLine().StyleAt(0));
    }

    [Fact]
    public void A_run_read_from_the_list_changes_the_line()
    {
        var line = Line(("one ", Red), ("two ", Green), ("three", Blue));
        var two = line.Runs[1];
        two.Text = "2 ";
        two.Style = Red;
        Assert.Equal("one 2 three", line.Text);
        Assert.Equal([("one ", Red), ("2 ", Red), ("three", Blue)], Runs(line));
        Assert.Equal(new LineSpan(6, 5, Blue), line.SpanAt(2)); // later runs moved

        // As with the old list: setting every run's text while enumerating (the status bar strips a marker so).
        foreach (var run in line.Runs) run.Text = run.Text.ToUpperInvariant();
        Assert.Equal("ONE 2 THREE", line.Text);
    }

    [Fact]
    public void A_run_added_to_the_list_stays_tied_to_its_place()
    {
        var line = new StyledLine();
        var run = new TextRun("abc", Red);
        line.Runs.Add(run);
        line.Runs.Insert(0, new TextRun(">", Green));
        Assert.Equal(">abc", line.Text);
        Assert.Equal(-1, line.Runs.IndexOf(run)); // the runs moved: it no longer stands for a run of the line
        run.Text = "zzz";
        Assert.Equal(">abc", line.Text);

        var tied = new TextRun("!", Blue);
        line.Runs.Add(tied);
        tied.Text = "?";
        Assert.Equal(">abc?", line.Text);
        Assert.True(line.Runs.Remove(tied));
        Assert.Equal(">abc", line.Text);
        line.Runs.Clear();
        Assert.Equal("", line.Text);
        Assert.Empty(line.Runs);
    }

    [Fact]
    public void A_view_of_a_run_keeps_its_values_after_the_line_is_split_differently()
    {
        var line = new StyledLine("abcdef", Red);
        var view = line.Runs[0];
        line.Restyle(0, 3, _ => Green); // splits the run
        Assert.Equal("abcdef", view.Text); // as it was
        view.Text = "x"; // no longer changes the line
        Assert.Equal("abcdef", line.Text);
        Assert.Equal([("abc", Green), ("def", Red)], Runs(line));
    }

    [Fact]
    public void Enumerating_fails_if_runs_are_added_meanwhile()
    {
        var line = Line(("a", Red), ("b", Green));
        Assert.Throws<InvalidOperationException>(() =>
        {
            foreach (var _ in line.Runs) line.Runs.Add(new TextRun("c", Blue));
        });
    }

    [Fact]
    public void Clone_shares_nothing_mutable_and_Version_follows_changes()
    {
        var line = Line(("ab", Red), ("cd", Green));
        var copy = line.Clone();
        var version = line.Version;
        copy.Restyle(0, 1, _ => Blue);
        copy.Runs[1].Text = "x";
        Assert.Equal([("ab", Red), ("cd", Green)], Runs(line));
        Assert.Equal(version, line.Version);
        Assert.Equal("axcd", copy.Text);

        line.Runs[0].Style = Blue;
        Assert.NotEqual(version, line.Version);
        version = line.Version;
        line.Append("e", Green);
        Assert.NotEqual(version, line.Version);
    }

    [Fact]
    public void Styles_with_links_are_kept_as_given()
    {
        var link = Red with { Link = "mxp:send:look" };
        var line = new StyledLine("look", link);
        line.Append(" here", Red);
        Assert.Equal("mxp:send:look", line.Runs[0].Style.Link);
        Assert.Null(line.Runs[1].Style.Link);
        Assert.Equal(link, line.StyleAt(0));
    }
}
