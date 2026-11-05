using AzMud.Client.Ansi;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Ansi;

/// <summary>
/// The VT100 screen model (cMUD's "VT102 emulation", <c>DoVT100</c>) driven through the parser, as a MUD drives it: cursor
/// movement, erase, the scroll region, insert and delete, deferred wrap, the modes and the reports.
/// </summary>
public class VtScreenTests
{
    private sealed class Term
    {
        public Term(int columns = 10, int rows = 5, bool vtLineFeed = true)
        {
            Parser = new AnsiParser();
            Parser.ResizeScreen(columns, rows);
            // The VT100's own line feed (down a row, same column); azMUD's parser makes it a new line, as MUDs expect.
            Screen.LineFeedIsNewLine = !vtLineFeed;
            Parser.LineCompleted += Lines.Add;
            Parser.Reply += Replies.Add;
        }

        public AnsiParser Parser { get; }
        public VtScreen Screen => Parser.Screen;
        public List<StyledLine> Lines { get; } = [];
        public List<string> Replies { get; } = [];

        public Term Feed(string text)
        {
            Parser.Feed(text);
            return this;
        }

        public string Row(int row) => Screen.GetText(row);

        public string[] Rows => [.. Enumerable.Range(0, Screen.Rows).Select(Row)];

        public (int Row, int Column) Cursor => (Screen.CursorRow, Screen.CursorColumn);
    }

    // ------------------------------------------------------------------ printing and cursor movement

    [Fact]
    public void Text_is_written_at_the_cursor_which_moves_on()
    {
        var t = new Term().Feed("abc");
        Assert.Equal("abc", t.Row(0));
        Assert.Equal((0, 3), t.Cursor);
    }

    [Fact]
    public void Cup_and_hvp_are_one_based_and_clamped()
    {
        var t = new Term().Feed("\u001b[3;4HX");
        Assert.Equal("   X", t.Row(2));
        t.Feed("\u001b[99;99H");
        Assert.Equal((4, 9), t.Cursor);
        t.Feed("\u001b[H");
        Assert.Equal((0, 0), t.Cursor);
        t.Feed("\u001b[2;5f");
        Assert.Equal((1, 4), t.Cursor);
        t.Feed("\u001b[;3H"); // an empty row is 1
        Assert.Equal((0, 2), t.Cursor);
    }

    [Fact]
    public void Relative_moves_default_to_one_and_stop_at_the_edges()
    {
        var t = new Term().Feed("\u001b[3;5H");
        t.Feed("\u001b[A");
        Assert.Equal((1, 4), t.Cursor);
        t.Feed("\u001b[0B"); // 0 is 1
        Assert.Equal((2, 4), t.Cursor);
        t.Feed("\u001b[2C");
        Assert.Equal((2, 6), t.Cursor);
        t.Feed("\u001b[3D");
        Assert.Equal((2, 3), t.Cursor);
        t.Feed("\u001b[20A\u001b[20D");
        Assert.Equal((0, 0), t.Cursor);
        t.Feed("\u001b[20B\u001b[20C");
        Assert.Equal((4, 9), t.Cursor);
    }

    [Fact]
    public void Line_and_column_positioning()
    {
        var t = new Term().Feed("\u001b[3;5H\u001b[E"); // CNL: next line, first column
        Assert.Equal((3, 0), t.Cursor);
        t.Feed("\u001b[5C\u001b[2F"); // CPL
        Assert.Equal((1, 0), t.Cursor);
        t.Feed("\u001b[7G"); // CHA
        Assert.Equal((1, 6), t.Cursor);
        t.Feed("\u001b[4d"); // VPA keeps the column
        Assert.Equal((3, 6), t.Cursor);
        t.Feed("\u001b[2`"); // HPA
        Assert.Equal((3, 1), t.Cursor);
    }

    [Fact]
    public void Carriage_return_backspace_and_tab()
    {
        var t = new Term(20).Feed("abcdef\rX");
        Assert.Equal("Xbcdef", t.Row(0));
        t.Feed("\b\bY"); // not past the first column
        Assert.Equal("Ybcdef", t.Row(0));
        t.Feed("\tZ");
        Assert.Equal("Ybcdef  Z", t.Row(0));
        Assert.Equal((0, 9), t.Cursor);
        t.Feed("\t\t"); // the last column at most
        Assert.Equal((0, 19), t.Cursor);
    }

    [Fact]
    public void Tab_stops_can_be_set_and_cleared()
    {
        var t = new Term(20).Feed("\u001b[4G\u001bH\r\tA"); // HTS at column 4
        Assert.Equal("   A", t.Row(0));
        t.Feed("\u001b[4G\u001b[g\r\tB"); // TBC 0 clears it
        Assert.Equal("   A    B", t.Row(0));
        t.Feed("\u001b[3g\r\tC"); // TBC 3 clears all: to the last column
        Assert.Equal((0, 19), t.Cursor);
        t.Feed("\u001b[5G\u001b[Z"); // CBT to the previous stop (none: the first column)
        Assert.Equal((0, 0), t.Cursor);
    }

    [Fact]
    public void Save_and_restore_cursor_keep_the_position_and_the_colours()
    {
        var t = new Term().Feed("\u001b[2;3H\u001b[31m\u001b7\u001b[5;1H\u001b[32mG\u001b8R");
        Assert.Equal((1, 3), t.Cursor);
        Assert.Equal(AnsiPalette.ZMud[1], t.Screen.StyleAt(1, 2).Foreground); // red again after DECRC
        Assert.Equal(AnsiPalette.ZMud[2], t.Screen.StyleAt(4, 0).Foreground);
        t.Feed("\u001b[4;4H\u001b[s\u001b[H\u001b[u"); // the SCO forms
        Assert.Equal((3, 3), t.Cursor);
        Assert.Equal(AnsiPalette.ZMud[1], t.Parser.CurrentStyle.Foreground);
    }

    [Fact]
    public void Restore_without_save_goes_home()
    {
        var t = new Term().Feed("\u001b[3;3H\u001b8");
        Assert.Equal((0, 0), t.Cursor);
    }

    // ------------------------------------------------------------------ erase

    [Fact]
    public void Erase_in_line()
    {
        var t = new Term().Feed("0123456789\u001b[1;5H\u001b[K");
        Assert.Equal("0123", t.Row(0));
        t.Feed("\u001b[1;1H0123456789\u001b[1;5H\u001b[1K");
        Assert.Equal("     56789", t.Row(0));
        t.Feed("\u001b[2K");
        Assert.Equal("", t.Row(0));
        Assert.Equal((0, 4), t.Cursor); // the cursor does not move
    }

    [Fact]
    public void Erase_in_display()
    {
        static void Fill(Term t)
        {
            for (var r = 0; r < 5; r++) t.Feed($"\u001b[{r + 1};1Hrow{r}");
        }
        var t = new Term();
        Fill(t);
        t.Feed("\u001b[3;3H\u001b[J");
        Assert.Equal(["row0", "row1", "ro", "", ""], t.Rows);
        Fill(t);
        t.Feed("\u001b[3;3H\u001b[1J");
        Assert.Equal(["", "", "   2", "row3", "row4"], t.Rows);
        Fill(t);
        t.Feed("\u001b[2J");
        Assert.All(t.Rows, r => Assert.Equal("", r));
        Assert.Equal((4, 4), t.Cursor); // ED 2 does not move the cursor
    }

    [Fact]
    public void Erase_characters_and_the_background_of_erased_cells()
    {
        var t = new Term().Feed("0123456789\u001b[1;3H\u001b[3X");
        Assert.Equal("01   56789", t.Row(0));
        Assert.Equal((0, 2), t.Cursor);
        // xterm's BCE: erased cells take the current background colour, so a status bar row is filled with it.
        t.Feed("\u001b[2;1H\u001b[44m\u001b[K");
        Assert.Equal(new string(' ', 10), t.Row(1));
        Assert.Equal(AnsiPalette.ZMud[4], t.Screen.StyleAt(1, 9).Background);
    }

    // ------------------------------------------------------------------ insert and delete

    [Fact]
    public void Insert_and_delete_characters()
    {
        var t = new Term().Feed("0123456789\u001b[1;3H\u001b[2@");
        Assert.Equal("01  234567", t.Row(0));
        t.Feed("\u001b[3P");
        Assert.Equal("0134567", t.Row(0));
    }

    [Fact]
    public void Insert_mode_pushes_the_row_right()
    {
        var t = new Term().Feed("abcdef\u001b[1;2H\u001b[4hXY\u001b[4lZ");
        Assert.Equal("aXYZcdef", t.Row(0)); // Z overwrites again
    }

    [Fact]
    public void Insert_and_delete_lines_inside_the_scroll_region()
    {
        var t = new Term();
        for (var r = 0; r < 5; r++) t.Feed($"\u001b[{r + 1};1Hrow{r}");
        t.Feed("\u001b[2;4r\u001b[3;3H\u001b[L"); // region rows 2-4, insert at row 3
        Assert.Equal(["row0", "row1", "", "row2", "row4"], t.Rows); // row3 is pushed out of the region; row4 stays
        Assert.Equal((2, 0), t.Cursor);
        t.Feed("\u001b[2M");
        Assert.Equal(["row0", "row1", "", "", "row4"], t.Rows);
        t.Feed("\u001b[5;1H\u001b[L"); // outside the region: nothing
        Assert.Equal("row4", t.Row(4));
    }

    // ------------------------------------------------------------------ wrap at the right margin

    [Fact]
    public void Wrap_is_deferred_until_the_next_character()
    {
        var t = new Term().Feed("0123456789");
        Assert.Equal((0, 9), t.Cursor);
        Assert.True(t.Screen.PendingWrap);
        t.Feed("A");
        Assert.Equal(["0123456789", "A", "", "", ""], t.Rows);
        Assert.Equal((1, 1), t.Cursor);
    }

    [Fact]
    public void A_full_row_then_cr_lf_leaves_no_blank_row()
    {
        var t = new Term().Feed("0123456789\r\nnext");
        Assert.Equal(["0123456789", "next", "", "", ""], t.Rows);
    }

    [Fact]
    public void A_cursor_move_cancels_the_pending_wrap()
    {
        var t = new Term().Feed("0123456789\u001b[D!");
        Assert.Equal("01234567!9", t.Row(0));
        Assert.False(t.Screen.PendingWrap);
    }

    [Fact]
    public void Without_autowrap_the_last_column_is_overwritten()
    {
        var t = new Term().Feed("\u001b[?7l0123456789XYZ");
        Assert.Equal(["012345678Z", "", "", "", ""], t.Rows);
        t.Feed("\u001b[?7h\rabcdefghijk");
        Assert.Equal("k", t.Row(1));
    }

    [Fact]
    public void Wrapping_on_the_last_row_scrolls()
    {
        var t = new Term(4, 2).Feed("abcdefghij");
        Assert.Equal(["efgh", "ij"], t.Rows);
    }

    // ------------------------------------------------------------------ scrolling and the scroll region

    [Fact]
    public void Line_feed_on_the_last_row_scrolls_the_screen()
    {
        var t = new Term(10, 3).Feed("a\r\nb\r\nc\r\nd");
        Assert.Equal(["b", "c", "d"], t.Rows);
    }

    [Fact]
    public void The_vt100_line_feed_keeps_the_column()
    {
        var t = new Term().Feed("ab\ncd");
        Assert.Equal(["ab", "  cd", "", "", ""], t.Rows);
        t.Feed("\u001b[20h\nef"); // LNM: a line feed also returns
        Assert.Equal("ef", t.Row(2));
    }

    [Fact]
    public void The_scroll_region_scrolls_alone()
    {
        var t = new Term(10, 5).Feed("\u001b[5;1HSTATUS\u001b[1;1HTOP");
        t.Feed("\u001b[2;4r"); // rows 2-4
        Assert.Equal((0, 0), t.Cursor); // DECSTBM homes the cursor
        Assert.True(t.Screen.HasScrollRegion);
        t.Feed("\u001b[2;1Ha\r\nb\r\nc\r\nd\r\ne");
        Assert.Equal(["TOP", "c", "d", "e", "STATUS"], t.Rows);
        Assert.Equal((3, 1), t.Cursor);
    }

    [Fact]
    public void Below_the_region_a_line_feed_on_the_last_row_does_not_scroll()
    {
        var t = new Term(10, 5).Feed("\u001b[1;3r\u001b[5;1Hx\r\ny");
        Assert.Equal(["", "", "", "", "y"], t.Rows);
    }

    [Fact]
    public void Vertical_moves_stop_at_the_region_edges_from_inside()
    {
        var t = new Term(10, 6).Feed("\u001b[2;5r\u001b[3;1H\u001b[10A");
        Assert.Equal(1, t.Screen.CursorRow);
        t.Feed("\u001b[10B");
        Assert.Equal(4, t.Screen.CursorRow);
        t.Feed("\u001b[6;1H\u001b[10A"); // from below the region: up to its top
        Assert.Equal(1, t.Screen.CursorRow);
        t.Feed("\u001b[1;1H\u001b[10B"); // from above it: down to its bottom
        Assert.Equal(4, t.Screen.CursorRow);
    }

    [Fact]
    public void Origin_mode_positions_relative_to_the_region()
    {
        var t = new Term(10, 6).Feed("\u001b[3;5r\u001b[?6h");
        Assert.Equal((2, 0), t.Cursor);
        t.Feed("\u001b[2;2HX\u001b[9;1H");
        Assert.Equal("", t.Row(1));
        Assert.Equal(" X", t.Row(3));
        Assert.Equal(4, t.Screen.CursorRow); // kept inside the region
        t.Feed("\u001b[6n");
        Assert.Equal("\u001b[3;1R", t.Replies[^1]); // reported relative to the region
        t.Feed("\u001b[?6l");
        Assert.Equal((0, 0), t.Cursor);
    }

    [Fact]
    public void Reverse_index_at_the_region_top_scrolls_down()
    {
        var t = new Term(10, 5).Feed("\u001b[2;4r\u001b[2;1Ha\u001b[3;1Hb\u001b[4;1Hc\u001b[5;1Hz\u001b[2;1H\u001bM");
        Assert.Equal(["", "", "a", "b", "z"], t.Rows);
        t.Feed("\u001bD\u001bD\u001bD\u001bD"); // IND at the bottom scrolls up
        Assert.Equal(["", "b", "", "", "z"], t.Rows);
    }

    [Fact]
    public void Scroll_up_and_down()
    {
        var t = new Term(10, 4);
        for (var r = 0; r < 4; r++) t.Feed($"\u001b[{r + 1};1H{r}");
        t.Feed("\u001b[2S");
        Assert.Equal(["2", "3", "", ""], t.Rows);
        t.Feed("\u001b[T");
        Assert.Equal(["", "2", "3", ""], t.Rows);
    }

    [Fact]
    public void Invalid_regions_are_ignored_and_a_bottom_past_the_screen_is_the_last_row()
    {
        var t = new Term(10, 5).Feed("\u001b[4;2r");
        Assert.False(t.Screen.HasScrollRegion);
        t.Feed("\u001b[3;3r");
        Assert.False(t.Screen.HasScrollRegion);
        t.Feed("\u001b[2;99r");
        Assert.Equal((1, 4), (t.Screen.ScrollTop, t.Screen.ScrollBottom));
        t.Feed("\u001b[r"); // reset
        Assert.False(t.Screen.HasScrollRegion);
    }

    // ------------------------------------------------------------------ the rows outside the region

    [Fact]
    public void The_rows_outside_the_region_are_the_status_rows()
    {
        var t = new Term(12, 6).Feed("\u001b[1;1HTitle\u001b[2;5r\u001b[6;1H\u001b[7mHP 100\u001b[0m");
        Assert.Equal(["Title"], t.Screen.TopRows().Select(l => l.Text)); // row 1, above the region (rows 2-5)
        Assert.Equal(["HP 100"], t.Screen.BottomRows().Select(l => l.Text));
        Assert.True(t.Screen.BottomRows()[0].Runs[0].Style.Has(TextAttributes.Reverse));
    }

    [Fact]
    public void Blank_rows_at_the_screen_edges_are_left_out_of_the_status_rows()
    {
        // A MUD that thinks the screen has 5 rows on a screen of 8: its status is on rows 4 and 5, rows 6-8 are blank.
        var t = new Term(12, 8).Feed("\u001b[1;3r\u001b[4;1HHP\u001b[5;1HSP");
        Assert.Equal(["HP", "SP"], t.Screen.BottomRows().Select(l => l.Text));
        t.Feed("\u001b[4;1H\u001b[2K"); // a blank row between the region and the status stays
        Assert.Equal(["", "SP"], t.Screen.BottomRows().Select(l => l.Text));
        Assert.Empty(new Term(12, 8).Feed("\u001b[3;8r").Screen.TopRows());
    }

    [Fact]
    public void Display_version_changes_for_the_status_rows_not_for_the_region()
    {
        var t = new Term(12, 6).Feed("\u001b[1;4r");
        var version = t.Screen.DisplayVersion;
        t.Feed("\u001b[4;1Hscrolling text\r\nmore\r\n");
        Assert.Equal(version, t.Screen.DisplayVersion);
        t.Feed("\u001b7\u001b[6;1HHP 99\u001b8");
        Assert.NotEqual(version, t.Screen.DisplayVersion);
    }

    // ------------------------------------------------------------------ modes, reports and the alternate screen

    [Fact]
    public void Cursor_and_status_reports_are_answered()
    {
        var t = new Term().Feed("\u001b[3;7H\u001b[6n\u001b[5n\u001b[c\u001b[0c");
        Assert.Equal(["\u001b[3;7R", "\u001b[0n", "\u001b[?1;2c", "\u001b[?1;2c"], t.Replies);
        t.Feed("\u001b[>c"); // secondary device attributes: not answered
        Assert.Equal(4, t.Replies.Count);
    }

    [Fact]
    public void Keyboard_modes()
    {
        var t = new Term().Feed("\u001b[?1h\u001b=");
        Assert.True(t.Screen.CursorKeysApplication);
        Assert.True(t.Screen.KeypadApplication);
        var display = t.Screen.Snapshot();
        Assert.True(display.CursorKeysApplication);
        Assert.True(display.KeypadApplication);
        t.Feed("\u001b[?1l\u001b>");
        Assert.False(t.Screen.CursorKeysApplication);
        Assert.False(t.Screen.KeypadApplication);
        Assert.Same(VtDisplay.Empty, t.Screen.Snapshot());
    }

    [Fact]
    public void The_alternate_screen_keeps_the_main_screen()
    {
        var t = new Term().Feed("main\u001b[2;3H\u001b[?1049h");
        Assert.True(t.Screen.IsAlternateScreen);
        Assert.All(t.Rows, r => Assert.Equal("", r)); // cleared
        t.Feed("\u001b[1;1Hvi here\u001b[?25l");
        var display = t.Screen.Snapshot();
        Assert.True(display.IsFullScreen);
        Assert.Equal("vi here", display.Screen![0].Text);
        t.Feed("\u001b[?1049l");
        Assert.False(t.Screen.IsAlternateScreen);
        Assert.Equal("main", t.Row(0));
        Assert.Equal((1, 2), t.Cursor); // restored
        Assert.False(t.Screen.Snapshot().IsFullScreen);
    }

    [Fact]
    public void The_alternate_screen_shows_the_cursor_in_reverse_video()
    {
        var t = new Term().Feed("\u001b[?47h\u001b[2;4H");
        var row = t.Screen.Snapshot().Screen![1];
        Assert.Equal("    ", row.Text);
        Assert.True(row.StyleAt(3).Has(TextAttributes.Reverse));
        t.Feed("\u001b[?25l");
        Assert.Equal("", t.Screen.Snapshot().Screen![1].Text);
    }

    [Fact]
    public void Reset_clears_everything()
    {
        var t = new Term().Feed("text\u001b[2;4r\u001b[?1h\u001b=\u001bc");
        Assert.All(t.Rows, r => Assert.Equal("", r));
        Assert.False(t.Screen.HasScrollRegion);
        Assert.False(t.Screen.CursorKeysApplication);
        Assert.False(t.Screen.KeypadApplication);
    }

    [Fact]
    public void Resize_keeps_the_top_left_and_the_region_inside()
    {
        var t = new Term(10, 5).Feed("abcdefghij\u001b[5;1Hlast\u001b[2;5r\u001b[5;9H");
        t.Parser.ResizeScreen(6, 8);
        Assert.Equal("abcdef", t.Row(0));
        Assert.Equal("last", t.Row(4));
        Assert.Equal((1, 7), (t.Screen.ScrollTop, t.Screen.ScrollBottom)); // it reached the last row, and still does
        Assert.Equal((4, 5), t.Cursor);
        t.Feed("\u001b[2;4r");
        t.Parser.ResizeScreen(6, 3);
        Assert.Equal((1, 2), (t.Screen.ScrollTop, t.Screen.ScrollBottom));
    }

    // ------------------------------------------------------------------ character sets

    [Fact]
    public void Dec_line_drawing()
    {
        var t = new Term(20).Feed("\u001b(0lqqk\u001b(B x\r\n\u001b)0\x0Ex\x0Fx");
        Assert.Equal("┌──┐ x", t.Row(0));
        Assert.Equal("│x", t.Row(1));
        Assert.Equal("┌──┐ x", t.Lines[0].Text); // the scrollback gets the same characters
    }

    [Fact]
    public void A_character_outside_the_bmp_takes_one_cell()
    {
        var t = new Term().Feed("a😀b");
        Assert.Equal("a😀b", t.Row(0));
        Assert.Equal((0, 3), t.Cursor);
    }
}
