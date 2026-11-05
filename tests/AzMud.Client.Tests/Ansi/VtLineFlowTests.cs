using AzMud.Client.Ansi;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Ansi;

/// <summary>
/// VT100 emulation and the scrollback: the text in the scroll region still becomes lines (for triggers and the
/// scrollback), the rows outside it (a MUD's status bar) stay on the screen, and cursor movement inside the region
/// shapes the lines.
/// </summary>
public class VtLineFlowTests
{
    private sealed class Probe
    {
        public Probe(int columns = 30, int rows = 8, AnsiParserOptions? options = null)
        {
            Parser = new AnsiParser(options);
            Parser.ResizeScreen(columns, rows);
            Parser.LineCompleted += Lines.Add;
            Parser.ScreenChanged += () => Changes.Add(Parser.Screen.Snapshot());
        }

        public AnsiParser Parser { get; }
        public List<StyledLine> Lines { get; } = [];
        public List<VtDisplay> Changes { get; } = [];
        public List<string> Texts => [.. Lines.Select(l => l.Text)];
        public string Partial => Parser.PeekPartialLine().Text;

        public Probe Feed(params string[] chunks)
        {
            foreach (var chunk in chunks) Parser.Feed(chunk);
            return this;
        }

        public string[] Bottom => [.. Parser.Screen.BottomRows().Select(l => l.Text)];
        public string[] Top => [.. Parser.Screen.TopRows().Select(l => l.Text)];
    }

    /// <summary>What a MUD with a two-row status bar sends on an 8-row screen (rows 1-6 scroll, 7 and 8 are its own).</summary>
    private const string SetUp = "\u001b[1;6r\u001b[6;1H";

    private static string Status(string hp, string room) =>
        $"\u001b7\u001b[7;1H\u001b[1;37;44m HP {hp} \u001b[K\u001b[8;1H\u001b[0m{room}\u001b[K\u001b8";

    [Fact]
    public void Text_in_the_region_becomes_lines_and_the_status_rows_do_not()
    {
        var p = new Probe().Feed(SetUp, "Welcome.\r\n", Status("100", "Temple"), "You are in the temple.\r\nExits: north\r\n");
        Assert.Equal(["Welcome.", "You are in the temple.", "Exits: north"], p.Texts);
        Assert.Equal([" HP 100", "Temple"], p.Bottom.Select(r => r.TrimEnd()));
        Assert.Empty(p.Top);
        var last = p.Changes[^1];
        Assert.Equal(2, last.FixedRows);
        Assert.Equal("Temple", last.Bottom[1].Text);
    }

    [Fact]
    public void The_status_bar_is_updated_in_place()
    {
        var p = new Probe().Feed(SetUp, Status("100", "Temple"), "north\r\n", Status("95", "Square"));
        Assert.Equal(["north"], p.Texts);
        Assert.Equal([" HP 95", "Square"], p.Bottom.Select(r => r.TrimEnd()));
        Assert.True(p.Parser.Screen.BottomRows()[0].Runs[0].Style.Background == AnsiPalette.ZMud[4]); // its colours
    }

    [Fact]
    public void A_prompt_keeps_its_line_while_the_status_bar_is_painted()
    {
        var p = new Probe().Feed(SetUp, "HP:100> ", Status("100", "Temple"), "look\r\n");
        Assert.Equal(["HP:100> look"], p.Texts);
        // The status colours do not leak into the line: DECRC restores the rendition.
        Assert.All(p.Lines[0].Runs, r => Assert.Equal(TextStyle.Default, r.Style));
    }

    [Fact]
    public void The_status_bar_painted_with_absolute_moves_back_to_the_line()
    {
        // No save and restore: the MUD moves back to the region's last row itself.
        var p = new Probe().Feed(SetUp, "> ", "\u001b[8;1HRoom\u001b[K", "\u001b[6;3H", "look\r\n");
        Assert.Equal(["> look"], p.Texts);
        Assert.Equal(["", "Room"], p.Bottom); // row 7 is blank, row 8 the MUD's
    }

    [Fact]
    public void A_top_status_bar()
    {
        var p = new Probe().Feed("\u001b[3;8r\u001b[1;1HScore: 10\u001b[2;1H----\u001b[8;1H", "line one\r\nline two\r\n");
        Assert.Equal(["Score: 10", "----"], p.Top);
        Assert.Equal(["line one", "line two"], p.Texts);
    }

    [Fact]
    public void Text_on_another_row_starts_a_new_line()
    {
        var p = new Probe().Feed("first part", "\u001b[3;1H", "second");
        Assert.Equal(["first part"], p.Texts);
        Assert.Equal("second", p.Partial);
    }

    [Fact]
    public void Moving_away_and_back_without_writing_keeps_the_line()
    {
        var p = new Probe().Feed("abc", "\u001b[5;1H\u001b[1;4H", "def\r\n");
        Assert.Equal(["abcdef"], p.Texts);
    }

    [Fact]
    public void Moves_to_the_right_pad_the_line()
    {
        var p = new Probe().Feed("Name\u001b[11GLevel\u001b[3CClass\r\n");
        Assert.Equal(["Name      Level   Class"], p.Texts);
        p.Feed("\u001b[5;4Hindented\r\n"); // CUP to a column of a new row
        Assert.Equal("   indented", p.Texts[1]);
    }

    [Fact]
    public void Moves_to_the_left_keep_what_was_sent()
    {
        var p = new Probe().Feed("12345\u001b[3DXY\r\n");
        Assert.Equal(["12345XY"], p.Texts);
    }

    [Fact]
    public void Blank_lines_are_kept_and_bare_line_feeds_are_not_padded()
    {
        var p = new Probe().Feed("a\r\n\r\nb\n\nc\nd\n");
        Assert.Equal(["a", "", "b", "", "c", "d"], p.Texts);
    }

    [Fact]
    public void A_line_longer_than_the_screen_stays_one_line()
    {
        var p = new Probe(columns: 10).Feed(SetUp, "0123456789abcdefghijKLM\r\nnext\r\n");
        Assert.Equal(["0123456789abcdefghijKLM", "next"], p.Texts);
        Assert.Empty(p.Bottom); // the wrapped text scrolled inside the region
    }

    [Fact]
    public void Erase_does_not_touch_the_scrollback()
    {
        var p = new Probe().Feed("old line\r\n\u001b[2J\u001b[Hnew line\r\n");
        Assert.Equal(["old line", "new line"], p.Texts);
    }

    [Fact]
    public void The_alternate_screen_stays_out_of_the_scrollback()
    {
        var p = new Probe(20, 4).Feed("$ vi\r\n", "\u001b[?1049h\u001b[H~\r\n~\r\n\u001b[4;1H\"file\" 2L", "\u001b[?1049l", "$ ");
        Assert.Equal(["$ vi"], p.Texts);
        Assert.Equal("$ ", p.Partial);
        // (the cursor, after the text, is a reverse-video space)
        Assert.Contains(p.Changes, c => c.IsFullScreen && c.Screen![3].Text == "\"file\" 2L " && c.Screen[0].Text == "~");
        Assert.False(p.Changes[^1].IsFullScreen);
    }

    [Fact]
    public void Without_vt100_the_status_text_goes_to_the_scrollback()
    {
        var p = new Probe(options: new AnsiParserOptions { Vt100 = false }).Feed(SetUp, "HP:100> ", Status("100", "Temple"), "look\r\n");
        Assert.Equal(["HP:100>  HP 100 Templelook"], p.Texts);
        Assert.Empty(p.Changes);
    }

    [Fact]
    public void Switching_vt100_off_drops_the_status_rows()
    {
        var options = new AnsiParserOptions();
        var p = new Probe(options: options).Feed(SetUp, Status("100", "Temple"));
        Assert.Equal(2, p.Changes[^1].FixedRows);
        options.Vt100 = false;
        p.Feed("text\r\n");
        Assert.Same(VtDisplay.Empty, p.Changes[^1]);
        Assert.Equal(["text"], p.Texts);
    }

    [Fact]
    public void Screen_changes_are_reported_once_per_feed_and_only_for_the_status()
    {
        var p = new Probe().Feed(SetUp);
        var count = p.Changes.Count;
        p.Feed("lots\r\nof\r\nscrolling\r\ntext\r\n");
        Assert.Equal(count, p.Changes.Count);
        p.Feed(Status("1", "a") + Status("2", "b"));
        Assert.Equal(count + 1, p.Changes.Count);
    }

    [Fact]
    public void Sequences_split_across_packets()
    {
        var p = new Probe().Feed("\u001b[1;", "6r\u001b[6;1Hhello\u001b", "7\u001b[8;1HRo", "om\u001b8 world\r", "\n");
        Assert.Equal(["hello world"], p.Texts);
        Assert.Equal(["", "Room"], p.Bottom);
    }

    [Fact]
    public void The_line_mode_escape_of_mxp_still_works()
    {
        // ESC [ n z is MXP's, not the VT100's: it is not a cursor sequence.
        var p = new Probe().Feed("\u001b[1zplain\r\n");
        Assert.Equal(["plain"], p.Texts);
    }
}
