using System.Globalization;
using System.Text;
using AzMud.Core.Text;

namespace AzMud.Client.Ansi;

/// <summary>
/// What the output shows of the VT100 screen (<see cref="VtScreen.Snapshot"/>): the rows outside the scroll region
/// (a MUD's status bar, shown in fixed panes above and below the scrollback), the whole screen while a full-screen
/// program has the alternate screen, and the keyboard modes the program asked for.
/// </summary>
/// <param name="Top">The rows above the scroll region, without the blank rows at the top of the screen.</param>
/// <param name="Bottom">The rows below the scroll region, without the blank rows at the bottom of the screen.</param>
/// <param name="Screen">Every row of the alternate screen (vi, less, a shell's full-screen program), the cursor shown in
/// reverse video; null while the main screen is shown.</param>
/// <param name="CursorKeysApplication">DECCKM: the arrow keys send ESC O A…D instead of ESC [ A…D.</param>
/// <param name="KeypadApplication">DECKPAM: the numeric keypad sends ESC O p…y instead of its digits.</param>
public sealed record VtDisplay(
    IReadOnlyList<StyledLine> Top,
    IReadOnlyList<StyledLine> Bottom,
    IReadOnlyList<StyledLine>? Screen,
    bool CursorKeysApplication,
    bool KeypadApplication)
{
    /// <summary>No fixed rows, the main screen, the normal keyboard modes.</summary>
    public static VtDisplay Empty { get; } = new([], [], null, false, false);

    /// <summary>A full-screen program has the alternate screen: the output shows <see cref="Screen"/> instead of the scrollback.</summary>
    public bool IsFullScreen => Screen is not null;

    /// <summary>The number of rows shown in the fixed panes.</summary>
    public int FixedRows => Top.Count + Bottom.Count;
}

/// <summary>
/// A VT100/VT102 screen (with the xterm additions MUDs and shells use): a grid of character cells with a cursor, a
/// scroll region (DECSTBM), deferred wrap at the right margin (DECAWM), origin mode, insert mode, tab stops, saved
/// cursors and the alternate screen. <see cref="AnsiParser"/> drives it when <see cref="AnsiParserOptions.Vt100"/> is on
/// (cMUD's "VT102 emulation", <c>DoVT100</c>), and routes the text that lands in the scroll region to the scrollback.
/// </summary>
/// <remarks>
/// Rows and columns are 0-based here (the escape sequences' are 1-based). Each UTF-16 character takes one cell (a
/// surrogate pair one); East Asian wide characters and combining marks are not given their own widths. Not thread-safe.
/// </remarks>
public sealed class VtScreen
{
    private struct Cell
    {
        public char Ch;
        public char Low; // the low surrogate of a character outside the BMP
        public TextStyle Style;
    }

    private readonly record struct SavedCursor(int Row, int Column, bool PendingWrap, bool OriginMode, TextStyle Style);

    private Cell[][] _main;
    private Cell[][] _alternate;
    private Cell[][] _grid;
    private bool[] _tabs;
    private SavedCursor? _savedMain, _savedAlternate;
    private int _lastRow = -1, _lastColumn = -1; // the cell printed last (a low surrogate joins it)
    private readonly int[] _parameters = new int[16];

    public VtScreen(int columns = 80, int rows = 24)
    {
        Columns = Math.Max(1, columns);
        Rows = Math.Max(1, rows);
        _main = NewGrid(Columns, Rows);
        _alternate = NewGrid(Columns, Rows);
        _grid = _main;
        _tabs = DefaultTabs(Columns);
        ScrollBottom = Rows - 1;
    }

    public int Columns { get; private set; }

    public int Rows { get; private set; }

    /// <summary>The cursor's row (0-based, from the top of the screen).</summary>
    public int CursorRow { get; private set; }

    /// <summary>The cursor's column (0-based).</summary>
    public int CursorColumn { get; private set; }

    /// <summary>
    /// A character was written in the last column: the cursor stays there until the next printable character, which
    /// goes to the start of the next row (DEC's deferred wrap; a cursor movement cancels it).
    /// </summary>
    public bool PendingWrap { get; private set; }

    /// <summary>The first row of the scroll region (DECSTBM; 0-based).</summary>
    public int ScrollTop { get; private set; }

    /// <summary>The last row of the scroll region (0-based, inclusive).</summary>
    public int ScrollBottom { get; private set; }

    /// <summary>A scroll region smaller than the screen is set: the rows outside it stay put (a status bar).</summary>
    public bool HasScrollRegion => ScrollTop > 0 || ScrollBottom < Rows - 1;

    /// <summary>The alternate screen is shown (xterm's ?47, ?1047 and ?1049: vi, less and other full-screen programs).</summary>
    public bool IsAlternateScreen => ReferenceEquals(_grid, _alternate);

    /// <summary>DECAWM: printing past the last column wraps to the next row (on by default).</summary>
    public bool AutoWrap { get; set; } = true;

    /// <summary>DECOM: cursor positions are relative to the scroll region, and the cursor stays inside it.</summary>
    public bool OriginMode { get; private set; }

    /// <summary>IRM: printed characters push the rest of the row to the right.</summary>
    public bool InsertMode { get; set; }

    /// <summary>LNM: a line feed also returns the cursor to the first column.</summary>
    public bool NewLineMode { get; set; }

    /// <summary>DECCKM: the cursor keys send their application codes (ESC O A…D).</summary>
    public bool CursorKeysApplication { get; private set; }

    /// <summary>DECKPAM / DECKPNM: the numeric keypad sends its application codes (ESC O p…y).</summary>
    public bool KeypadApplication { get; private set; }

    /// <summary>DECTCEM: the cursor is shown.</summary>
    public bool CursorVisible { get; private set; } = true;

    /// <summary>
    /// A line feed on the main screen also returns to the first column, as MUD clients treat LF: MUDs end lines with
    /// LF CR, CR LF or a bare LF. The alternate screen (a full-screen program) always gets the VT100's line feed.
    /// </summary>
    public bool LineFeedIsNewLine { get; set; }

    /// <summary>The attributes printed characters get, and (their background) erased cells (xterm's BCE).</summary>
    public TextStyle Style { get; set; } = TextStyle.Default;

    /// <summary>Incremented on every change (cells, cursor, modes).</summary>
    public long Version { get; private set; }

    /// <summary>
    /// Incremented when what <see cref="Snapshot"/> returns may have changed: a row outside the scroll region, the scroll
    /// region itself, the alternate screen (any change while it is shown), the size or a keyboard mode.
    /// </summary>
    public long DisplayVersion { get; private set; }

    /// <summary>An answer for the host (a cursor position or status report, the device attributes).</summary>
    public event Action<string>? Reply;

    /// <summary>True when <paramref name="row"/> is inside the scroll region.</summary>
    public bool IsInScrollRegion(int row) => row >= ScrollTop && row <= ScrollBottom;

    /// <summary>The row the next printed character lands on (after a pending wrap).</summary>
    public int NextPrintRow => PendingWrap && AutoWrap
        ? CursorRow == ScrollBottom ? CursorRow : Math.Min(CursorRow + 1, Rows - 1)
        : CursorRow;

    // ------------------------------------------------------------------ size and reset

    /// <summary>
    /// Changes the size (the window size azMUD reports by NAWS). The top-left of the screen is kept; the cursor and the
    /// scroll region are kept inside the new size (a region that reached the last row still does).
    /// </summary>
    public void Resize(int columns, int rows)
    {
        columns = Math.Max(1, columns);
        rows = Math.Max(1, rows);
        if (columns == Columns && rows == Rows) return;
        var fullRegion = !HasScrollRegion;
        var toBottom = ScrollBottom == Rows - 1;
        var alternate = IsAlternateScreen;
        _main = Copy(_main, columns, rows);
        _alternate = Copy(_alternate, columns, rows);
        _grid = alternate ? _alternate : _main;
        var tabs = DefaultTabs(columns);
        Array.Copy(_tabs, tabs, Math.Min(_tabs.Length, columns));
        _tabs = tabs;
        Columns = columns;
        Rows = rows;
        if (fullRegion || toBottom) ScrollBottom = rows - 1;
        ScrollBottom = Math.Min(ScrollBottom, rows - 1);
        if (ScrollTop >= ScrollBottom)
        {
            ScrollTop = 0;
            ScrollBottom = rows - 1;
        }
        CursorRow = Math.Min(CursorRow, rows - 1);
        CursorColumn = Math.Min(CursorColumn, columns - 1);
        PendingWrap = false;
        _lastRow = _lastColumn = -1;
        ChangedAll();
    }

    /// <summary>RIS: the power-on state (both screens cleared, the modes, tab stops and scroll region reset).</summary>
    public void Reset()
    {
        _main = NewGrid(Columns, Rows);
        _alternate = NewGrid(Columns, Rows);
        _grid = _main;
        _tabs = DefaultTabs(Columns);
        _savedMain = _savedAlternate = null;
        ScrollTop = 0;
        ScrollBottom = Rows - 1;
        CursorRow = CursorColumn = 0;
        PendingWrap = false;
        AutoWrap = true;
        OriginMode = InsertMode = NewLineMode = CursorKeysApplication = KeypadApplication = false;
        CursorVisible = true;
        Style = TextStyle.Default;
        _lastRow = _lastColumn = -1;
        ChangedAll();
    }

    // ------------------------------------------------------------------ printing and control characters

    public void Print(ReadOnlySpan<char> text)
    {
        foreach (var c in text) Print(c);
    }

    /// <summary>Writes a character at the cursor, and moves the cursor on (or wraps, DECAWM).</summary>
    public void Print(char c)
    {
        if (char.IsLowSurrogate(c) && _lastRow >= 0 && _lastRow < Rows && _lastColumn < Columns)
        {
            ref var last = ref _grid[_lastRow][_lastColumn];
            if (char.IsHighSurrogate(last.Ch) && last.Low == '\0')
            {
                last.Low = c;
                Changed(_lastRow);
                return;
            }
        }
        if (PendingWrap)
        {
            PendingWrap = false;
            if (AutoWrap)
            {
                CursorColumn = 0;
                Index();
            }
        }
        var row = _grid[CursorRow];
        if (InsertMode) Array.Copy(row, CursorColumn, row, CursorColumn + 1, Columns - CursorColumn - 1);
        row[CursorColumn] = new Cell { Ch = c, Style = Style };
        _lastRow = CursorRow;
        _lastColumn = CursorColumn;
        Changed(CursorRow);
        if (CursorColumn < Columns - 1) CursorColumn++;
        else if (AutoWrap) PendingWrap = true;
    }

    /// <summary>CR: to the first column.</summary>
    public void CarriageReturn()
    {
        CursorColumn = 0;
        PendingWrap = false;
        Moved();
    }

    /// <summary>LF, VT and FF: down a row, scrolling the region at its last row (and to the first column in LNM, or <see cref="LineFeedIsNewLine"/>).</summary>
    public void LineFeed()
    {
        Index();
        if (NewLineMode || LineFeedIsNewLine && !IsAlternateScreen) CursorColumn = 0;
    }

    /// <summary>IND (ESC D): down a row, scrolling the region up at its last row.</summary>
    public void Index()
    {
        PendingWrap = false;
        if (CursorRow == ScrollBottom) ScrollUp(1);
        else if (CursorRow < Rows - 1) CursorRow++;
        Moved();
    }

    /// <summary>RI (ESC M): up a row, scrolling the region down at its first row.</summary>
    public void ReverseIndex()
    {
        PendingWrap = false;
        if (CursorRow == ScrollTop) ScrollDown(1);
        else if (CursorRow > 0) CursorRow--;
        Moved();
    }

    /// <summary>NEL (ESC E): to the first column of the next row.</summary>
    public void NextLine()
    {
        Index();
        CursorColumn = 0;
    }

    /// <summary>BS: a column to the left (not past the first).</summary>
    public void Backspace()
    {
        PendingWrap = false;
        if (CursorColumn > 0) CursorColumn--;
        Moved();
    }

    /// <summary>HT (and CHT): to the next tab stop, or the last column.</summary>
    public void Tab(int count = 1)
    {
        PendingWrap = false;
        for (var n = 0; n < Math.Max(1, count) && CursorColumn < Columns - 1; n++)
        {
            CursorColumn++;
            while (CursorColumn < Columns - 1 && !_tabs[CursorColumn]) CursorColumn++;
        }
        Moved();
    }

    /// <summary>CBT: to the previous tab stop, or the first column.</summary>
    public void BackTab(int count = 1)
    {
        PendingWrap = false;
        for (var n = 0; n < Math.Max(1, count) && CursorColumn > 0; n++)
        {
            CursorColumn--;
            while (CursorColumn > 0 && !_tabs[CursorColumn]) CursorColumn--;
        }
        Moved();
    }

    /// <summary>HTS (ESC H): a tab stop at the cursor's column.</summary>
    public void SetTabStop() => _tabs[CursorColumn] = true;

    /// <summary>TBC: 0 clears the tab stop at the cursor, 3 every tab stop.</summary>
    public void ClearTabStop(int mode)
    {
        if (mode == 0) _tabs[CursorColumn] = false;
        else if (mode == 3) Array.Clear(_tabs);
    }

    // ------------------------------------------------------------------ cursor movement

    /// <summary>CUU: up, stopping at the scroll region's first row when the cursor is inside it.</summary>
    public void CursorUp(int count)
    {
        var top = CursorRow >= ScrollTop ? ScrollTop : 0;
        CursorRow = Math.Max(top, CursorRow - Math.Max(1, count));
        PendingWrap = false;
        Moved();
    }

    /// <summary>CUD: down, stopping at the scroll region's last row when the cursor is inside it.</summary>
    public void CursorDown(int count)
    {
        var bottom = CursorRow <= ScrollBottom ? ScrollBottom : Rows - 1;
        CursorRow = Math.Min(bottom, CursorRow + Math.Max(1, count));
        PendingWrap = false;
        Moved();
    }

    /// <summary>CUF: right, stopping at the last column.</summary>
    public void CursorForward(int count)
    {
        CursorColumn = Math.Min(Columns - 1, CursorColumn + Math.Max(1, count));
        PendingWrap = false;
        Moved();
    }

    /// <summary>CUB: left, stopping at the first column.</summary>
    public void CursorBack(int count)
    {
        CursorColumn = Math.Max(0, CursorColumn - Math.Max(1, count));
        PendingWrap = false;
        Moved();
    }

    /// <summary>CUP and HVP: to a row and column (0-based; relative to the scroll region in origin mode).</summary>
    public void MoveTo(int row, int column)
    {
        CursorRow = OriginMode ? Math.Clamp(ScrollTop + row, ScrollTop, ScrollBottom) : Math.Clamp(row, 0, Rows - 1);
        CursorColumn = Math.Clamp(column, 0, Columns - 1);
        PendingWrap = false;
        Moved();
    }

    /// <summary>CHA and HPA: to a column of the cursor's row (0-based).</summary>
    public void MoveToColumn(int column)
    {
        CursorColumn = Math.Clamp(column, 0, Columns - 1);
        PendingWrap = false;
        Moved();
    }

    /// <summary>VPA: to a row, keeping the column (0-based; relative to the scroll region in origin mode).</summary>
    public void MoveToRow(int row) => MoveTo(row, CursorColumn);

    /// <summary>DECSC (ESC 7, CSI s): saves the cursor position, the attributes, the pending wrap and origin mode.</summary>
    public void SaveCursor()
    {
        var saved = new SavedCursor(CursorRow, CursorColumn, PendingWrap, OriginMode, Style);
        if (IsAlternateScreen) _savedAlternate = saved;
        else _savedMain = saved;
    }

    /// <summary>DECRC (ESC 8, CSI u): restores what <see cref="SaveCursor"/> saved (the home position if nothing was).</summary>
    public void RestoreCursor()
    {
        var saved = (IsAlternateScreen ? _savedAlternate : _savedMain) ?? new SavedCursor(0, 0, false, false, TextStyle.Default);
        CursorRow = Math.Min(saved.Row, Rows - 1);
        CursorColumn = Math.Min(saved.Column, Columns - 1);
        PendingWrap = saved.PendingWrap && CursorColumn == Columns - 1;
        OriginMode = saved.OriginMode;
        Style = saved.Style;
        Moved();
    }

    // ------------------------------------------------------------------ scroll region and scrolling

    /// <summary>
    /// DECSTBM: the scroll region, 1-based rows as the sequence gives them (0 = the screen's first or last row). A bottom
    /// past the screen is taken as the last row; a region of less than two rows is ignored. The cursor goes home.
    /// </summary>
    public void SetScrollRegion(int top, int bottom)
    {
        var t = top <= 0 ? 0 : top - 1;
        var b = bottom <= 0 ? Rows - 1 : Math.Min(bottom, Rows) - 1;
        if (t >= b) return;
        ScrollTop = t;
        ScrollBottom = b;
        ChangedAll();
        MoveTo(0, 0);
    }

    /// <summary>SU (and a line feed at the region's last row): the region's rows move up, blank rows at its bottom.</summary>
    public void ScrollUp(int count)
    {
        count = Math.Min(Math.Max(1, count), ScrollBottom - ScrollTop + 1);
        var rows = _grid;
        for (var r = ScrollTop; r <= ScrollBottom; r++)
        {
            if (r + count <= ScrollBottom) (rows[r], rows[r + count]) = (rows[r + count], rows[r]);
            else Blank(rows[r], 0, Columns);
            Changed(r);
        }
        _lastRow = -1;
    }

    /// <summary>SD (and a reverse index at the region's first row): the region's rows move down, blank rows at its top.</summary>
    public void ScrollDown(int count)
    {
        count = Math.Min(Math.Max(1, count), ScrollBottom - ScrollTop + 1);
        var rows = _grid;
        for (var r = ScrollBottom; r >= ScrollTop; r--)
        {
            if (r - count >= ScrollTop) (rows[r], rows[r - count]) = (rows[r - count], rows[r]);
            else Blank(rows[r], 0, Columns);
            Changed(r);
        }
        _lastRow = -1;
    }

    /// <summary>IL: blank rows at the cursor's, the rows below move down within the region (outside it: nothing).</summary>
    public void InsertLines(int count)
    {
        if (!IsInScrollRegion(CursorRow)) return;
        var top = ScrollTop;
        ScrollTop = CursorRow;
        ScrollDown(count);
        ScrollTop = top;
        CarriageReturn();
    }

    /// <summary>DL: the cursor's row and the ones after it go, the rows below move up within the region.</summary>
    public void DeleteLines(int count)
    {
        if (!IsInScrollRegion(CursorRow)) return;
        var top = ScrollTop;
        ScrollTop = CursorRow;
        ScrollUp(count);
        ScrollTop = top;
        CarriageReturn();
    }

    // ------------------------------------------------------------------ erase, insert and delete characters

    /// <summary>ED: 0 from the cursor to the end of the screen, 1 from the start to the cursor, 2 (and 3) the whole screen.</summary>
    public void EraseInDisplay(int mode)
    {
        switch (mode)
        {
            case 0:
                EraseInLine(0);
                for (var r = CursorRow + 1; r < Rows; r++) EraseRow(r, 0, Columns);
                break;
            case 1:
                for (var r = 0; r < CursorRow; r++) EraseRow(r, 0, Columns);
                EraseInLine(1);
                break;
            case 2 or 3:
                for (var r = 0; r < Rows; r++) EraseRow(r, 0, Columns);
                break;
        }
        PendingWrap = false;
    }

    /// <summary>EL: 0 from the cursor to the end of the row, 1 from its start to the cursor, 2 the whole row.</summary>
    public void EraseInLine(int mode)
    {
        switch (mode)
        {
            case 0: EraseRow(CursorRow, CursorColumn, Columns); break;
            case 1: EraseRow(CursorRow, 0, CursorColumn + 1); break;
            case 2: EraseRow(CursorRow, 0, Columns); break;
        }
        PendingWrap = false;
    }

    /// <summary>ECH: blanks characters from the cursor, which does not move.</summary>
    public void EraseChars(int count)
    {
        EraseRow(CursorRow, CursorColumn, Math.Min(Columns, CursorColumn + Math.Max(1, count)));
        PendingWrap = false;
    }

    /// <summary>ICH: blank characters at the cursor, the rest of the row moves right (and off its end).</summary>
    public void InsertChars(int count)
    {
        count = Math.Min(Math.Max(1, count), Columns - CursorColumn);
        var row = _grid[CursorRow];
        Array.Copy(row, CursorColumn, row, CursorColumn + count, Columns - CursorColumn - count);
        Blank(row, CursorColumn, CursorColumn + count);
        PendingWrap = false;
        Changed(CursorRow);
    }

    /// <summary>DCH: characters at the cursor go, the rest of the row moves left, blanks at its end.</summary>
    public void DeleteChars(int count)
    {
        count = Math.Min(Math.Max(1, count), Columns - CursorColumn);
        var row = _grid[CursorRow];
        Array.Copy(row, CursorColumn + count, row, CursorColumn, Columns - CursorColumn - count);
        Blank(row, Columns - count, Columns);
        PendingWrap = false;
        Changed(CursorRow);
    }

    // ------------------------------------------------------------------ modes

    /// <summary>SM / RM (<paramref name="isPrivate"/>: DECSET / DECRST) for one mode number.</summary>
    public void SetMode(int mode, bool isPrivate, bool on)
    {
        if (!isPrivate)
        {
            switch (mode)
            {
                case 4: InsertMode = on; break;
                case 20: NewLineMode = on; break;
            }
            return;
        }
        switch (mode)
        {
            case 1:
                CursorKeysApplication = on;
                ChangedAll();
                break;
            case 6:
                OriginMode = on;
                MoveTo(0, 0);
                break;
            case 7: AutoWrap = on; break;
            case 25:
                CursorVisible = on;
                if (IsAlternateScreen) ChangedAll();
                break;
            case 47: SwitchScreen(on, clear: false); break;
            case 1047:
                if (!on && IsAlternateScreen) ClearGrid(_alternate);
                SwitchScreen(on, clear: false);
                break;
            case 1048:
                if (on) SaveCursor();
                else RestoreCursor();
                break;
            case 1049:
                if (on)
                {
                    if (IsAlternateScreen) return;
                    SaveCursor();
                    SwitchScreen(true, clear: true);
                }
                else if (IsAlternateScreen)
                {
                    SwitchScreen(false, clear: false);
                    RestoreCursor();
                }
                break;
        }
    }

    /// <summary>DECKPAM (ESC =) and DECKPNM (ESC &gt;).</summary>
    public void SetKeypadApplication(bool on)
    {
        if (KeypadApplication == on) return;
        KeypadApplication = on;
        ChangedAll();
    }

    private void SwitchScreen(bool alternate, bool clear)
    {
        if (alternate == IsAlternateScreen) return;
        if (alternate && clear) ClearGrid(_alternate);
        _grid = alternate ? _alternate : _main;
        PendingWrap = false;
        _lastRow = -1;
        ChangedAll();
    }

    // ------------------------------------------------------------------ escape sequences

    /// <summary>
    /// Runs a CSI sequence: <paramref name="parameters"/> is what came between <c>ESC [</c> and <paramref name="final"/>
    /// (a private marker such as <c>?</c> first). False when the sequence is not a VT100 one (SGR, MXP's <c>z</c>...).
    /// </summary>
    public bool DispatchCsi(char final, ReadOnlySpan<char> parameters)
    {
        var marker = parameters.Length > 0 && parameters[0] is '?' or '<' or '=' or '>' ? parameters[0] : '\0';
        if (marker != '\0') parameters = parameters[1..];
        if (parameters.IndexOfAnyInRange(' ', '/') >= 0) return false; // intermediates (DECSTR, DECSCUSR...): not supported
        var p = _parameters;
        Array.Clear(p);
        var count = Parse(parameters, p);
        int Arg(int i, int fallback = 0) => i < count && p[i] > 0 ? p[i] : fallback;
        int N(int i = 0) => Arg(i, 1);

        if (marker == '?')
        {
            if (final is not ('h' or 'l')) return false;
            for (var i = 0; i < Math.Max(1, count); i++) SetMode(p[i], isPrivate: true, on: final == 'h');
            return true;
        }
        if (marker != '\0')
        {
            // CSI > c (secondary device attributes) and the like: consumed, not answered.
            return final is 'c' or 'n' or 'm' or 'q' or 'p';
        }

        switch (final)
        {
            case 'A': CursorUp(N()); break;
            case 'B' or 'e': CursorDown(N()); break;
            case 'C' or 'a': CursorForward(N()); break;
            case 'D': CursorBack(N()); break;
            case 'E':
                CursorDown(N());
                CarriageReturn();
                break;
            case 'F':
                CursorUp(N());
                CarriageReturn();
                break;
            case 'G' or '`': MoveToColumn(N() - 1); break;
            case 'H' or 'f': MoveTo(N(0) - 1, N(1) - 1); break;
            case 'd': MoveToRow(N() - 1); break;
            case 'I': Tab(N()); break;
            case 'Z': BackTab(N()); break;
            case 'J': EraseInDisplay(Arg(0)); break;
            case 'K': EraseInLine(Arg(0)); break;
            case 'X': EraseChars(N()); break;
            case '@': InsertChars(N()); break;
            case 'P': DeleteChars(N()); break;
            case 'L': InsertLines(N()); break;
            case 'M': DeleteLines(N()); break;
            case 'S': ScrollUp(N()); break;
            case 'T' when count <= 1: ScrollDown(N()); break;
            case 'r': SetScrollRegion(Arg(0), Arg(1)); break;
            case 's' when count == 0: SaveCursor(); break;
            case 'u' when count == 0: RestoreCursor(); break;
            case 'g': ClearTabStop(Arg(0)); break;
            case 'h' or 'l':
                for (var i = 0; i < Math.Max(1, count); i++) SetMode(p[i], isPrivate: false, on: final == 'h');
                break;
            case 'n':
                if (Arg(0) == 5) Reply?.Invoke("\x1b[0n");
                else if (Arg(0) == 6)
                {
                    var row = OriginMode ? CursorRow - ScrollTop : CursorRow;
                    Reply?.Invoke(string.Create(CultureInfo.InvariantCulture, $"\x1b[{row + 1};{CursorColumn + 1}R"));
                }
                break;
            case 'c' when Arg(0) == 0: Reply?.Invoke("\x1b[?1;2c"); break; // a VT100 with advanced video
            default: return false;
        }
        return true;
    }

    private static int Parse(ReadOnlySpan<char> parameters, Span<int> values)
    {
        if (parameters.IsEmpty) return 0;
        var count = 0;
        var value = 0;
        foreach (var c in parameters)
        {
            if (c is >= '0' and <= '9') value = Math.Min(99_999, value * 10 + (c - '0'));
            else if (c is ';' or ':')
            {
                if (count < values.Length) values[count++] = value;
                value = 0;
            }
        }
        if (count < values.Length) values[count++] = value;
        return count;
    }

    // ------------------------------------------------------------------ reading the screen

    /// <summary>A row as styled text, without its trailing blank cells.</summary>
    public StyledLine GetLine(int row)
    {
        var line = new StyledLine();
        if (row < 0 || row >= Rows) return line;
        var cells = _grid[row];
        var end = Columns;
        while (end > 0 && IsBlank(cells[end - 1])) end--;
        var sb = new StringBuilder();
        var style = TextStyle.Default;
        for (var c = 0; c < end; c++)
        {
            var cell = cells[c];
            var cellStyle = StyleOf(cell);
            if (cellStyle != style && sb.Length > 0)
            {
                line.Append(sb.ToString(), style);
                sb.Clear();
            }
            style = cellStyle;
            sb.Append(cell.Ch == '\0' ? ' ' : cell.Ch);
            if (cell.Low != '\0') sb.Append(cell.Low);
        }
        if (sb.Length > 0) line.Append(sb.ToString(), style);
        return line;
    }

    /// <summary>A row's text, without its trailing blanks.</summary>
    public string GetText(int row) => GetLine(row).Text;

    /// <summary>The style of a cell (tests).</summary>
    public TextStyle StyleAt(int row, int column) => StyleOf(_grid[row][column]);

    /// <summary>A cell never written (or cleared) has the default style.</summary>
    private static TextStyle StyleOf(Cell cell) => cell.Ch == '\0' ? TextStyle.Default : cell.Style;

    /// <summary>The rows above the scroll region, less the blank rows at the top of the screen.</summary>
    public IReadOnlyList<StyledLine> TopRows()
    {
        if (!HasScrollRegion || ScrollTop == 0) return [];
        var first = 0;
        while (first < ScrollTop && IsBlankRow(first)) first++;
        return Lines(first, ScrollTop);
    }

    /// <summary>The rows below the scroll region, less the blank rows at the bottom of the screen.</summary>
    public IReadOnlyList<StyledLine> BottomRows()
    {
        if (!HasScrollRegion || ScrollBottom == Rows - 1) return [];
        var end = Rows;
        while (end > ScrollBottom + 1 && IsBlankRow(end - 1)) end--;
        return Lines(ScrollBottom + 1, end);
    }

    /// <summary>What the output shows of the screen (see <see cref="VtDisplay"/>).</summary>
    public VtDisplay Snapshot()
    {
        if (IsAlternateScreen)
        {
            var screen = new List<StyledLine>(Rows);
            for (var r = 0; r < Rows; r++)
            {
                var line = GetLine(r);
                if (r == CursorRow && CursorVisible) ShowCursor(line, CursorColumn);
                screen.Add(line);
            }
            return new VtDisplay([], [], screen, CursorKeysApplication, KeypadApplication);
        }
        var top = TopRows();
        var bottom = BottomRows();
        if (top.Count == 0 && bottom.Count == 0 && !CursorKeysApplication && !KeypadApplication) return VtDisplay.Empty;
        return new VtDisplay(top, bottom, null, CursorKeysApplication, KeypadApplication);
    }

    private static void ShowCursor(StyledLine line, int column)
    {
        if (line.Length <= column) line.Append(new string(' ', column - line.Length + 1), TextStyle.Default);
        line.Restyle(column, 1, s => s with { Attributes = s.Attributes ^ TextAttributes.Reverse });
    }

    private List<StyledLine> Lines(int start, int end)
    {
        var lines = new List<StyledLine>(Math.Max(0, end - start));
        for (var r = start; r < end; r++) lines.Add(GetLine(r));
        return lines;
    }

    private bool IsBlankRow(int row)
    {
        foreach (var cell in _grid[row])
            if (!IsBlank(cell)) return false;
        return true;
    }

    /// <summary>A cell that shows nothing: a space (or never written) without a background, reverse video or underline.</summary>
    private static bool IsBlank(Cell cell) =>
        cell.Ch == '\0' || cell.Ch == ' ' && cell.Style.Background.IsDefault
        && (cell.Style.Attributes & (TextAttributes.Reverse | TextAttributes.Underline | TextAttributes.Strikethrough)) == 0;

    // ------------------------------------------------------------------ helpers

    private void EraseRow(int row, int start, int end)
    {
        Blank(_grid[row], start, end);
        Changed(row);
    }

    private void Blank(Cell[] row, int start, int end)
    {
        var blank = new Cell { Ch = ' ', Style = new TextStyle(RgbColor.Default, Style.Background) };
        for (var c = Math.Max(0, start); c < Math.Min(end, row.Length); c++) row[c] = blank;
    }

    private void ClearGrid(Cell[][] grid)
    {
        foreach (var row in grid) Array.Clear(row);
        ChangedAll();
    }

    private void Changed(int row)
    {
        Version++;
        if (IsAlternateScreen || !IsInScrollRegion(row)) DisplayVersion++;
    }

    private void ChangedAll()
    {
        Version++;
        DisplayVersion++;
    }

    private void Moved()
    {
        Version++;
        if (IsAlternateScreen) DisplayVersion++; // the cursor is drawn on the alternate screen
    }

    private static Cell[][] NewGrid(int columns, int rows)
    {
        var grid = new Cell[rows][];
        for (var r = 0; r < rows; r++) grid[r] = new Cell[columns];
        return grid;
    }

    private static Cell[][] Copy(Cell[][] from, int columns, int rows)
    {
        var grid = NewGrid(columns, rows);
        for (var r = 0; r < Math.Min(rows, from.Length); r++)
            Array.Copy(from[r], grid[r], Math.Min(columns, from[r].Length));
        return grid;
    }

    private static bool[] DefaultTabs(int columns)
    {
        var tabs = new bool[columns];
        for (var c = 8; c < columns; c += 8) tabs[c] = true;
        return tabs;
    }
}
