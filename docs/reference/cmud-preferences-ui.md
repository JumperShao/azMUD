# cMUD's Preferences window

This page transcribes cMUD 3.34's Preferences window from 41 screenshots of a live install (the Aardwolf module,
October 2026), control by control. It is the source for the layout of azMUD's Preferences window
(`PreferenceCatalog.Layout`), the order of the options on each tab, and the list of what azMUD does not have yet.

Sources:

- The screenshots (kept locally, not in the repository). The table below gives the number of each one.
- cMUD's help pages for the window, `references/extracted/cmud-help/cmud_pref_*.txt` (knowledge base topics
  2791–2837; they describe cMUD 2.x, so a few pages differ from 3.34).
- The `%pref` ID list, `references/extracted/cmud-help/cmud_%pref.txt`. Its IDs come in page order, which is how the
  unlabelled IDs below were matched to their controls.

Conventions: labels are copied exactly, including cMUD's capitalisation. **Truncated** means the label is cut off in
the screenshot; the missing text in brackets is a guess. **Illegible** means it cannot be read. The *Value* column is
the value in the screenshot (the Aardwolf module's), which is not always cMUD's default. `[x]` is a ticked check box and
`[ ]` an unticked one. The *azMUD* column names the preference that does the same thing (its `%pref` ID); "—" means azMUD
has no such preference.

## The window

- **Title**: "Preferences for Module: Aardwolf". The window edits one module's (session window's) preferences. Each
  module inherits the preferences of the module loaded before it, down to the base "Master Defaults"
  (`cmud_pref_advanced.txt`).
- **Top left**: a drop-down arrow button above the category list. It opens the *advanced menu*: Bold changed options,
  Bold Global options, Relative options, Absolute options, Modules (pick another module to edit), Inherited and
  Dependant (`cmud_pref_advanced.txt`; the menu itself is not in the screenshots).
- **Left**: the category list, a column of large buttons, each an icon and a name. The selected one is highlighted
  (orange). Names are truncated to the column's width.
- **Right**: a row of tabs across the top for the category's pages (Styles and Sounds have none), and the page under
  them.
- **Bottom** (under the page, right of the category list): **Set as Default** (a ticked-box icon) and **Reset** (a blue
  undo arrow) on the left; **OK** (a green tick), **Apply** (a green refresh arrow) and **Help** (a blue question mark) on
  the right. There is no Cancel button: the title bar's close box closes the window.
- **Status bar**: the hint of the control under the mouse (screenshot 28 shows "Display a message when the <RELOCATE>
  tag is used by the MUD" for "Report <RELOCATE> usage").

### Categories and tabs

| # | Category (as shown) | Full name | Tabs (as shown → full name) | Screenshots |
|---|---|---|---|---|
| 1 | User Interfa… | User Interface | Command li… → Command line; Spelling; Window optio… → Window options; Back… → Backups (guess); Buttons | 01–05 |
| 2 | Session | Session | Emulati… → Emulation; Keyboard; Scrollba… → Scrollback; Loggi… → Logging; Word wr… → Word wrap; Prom… → Prompt; Anti spa… → Anti spam | 06–12 |
| 3 | Scripti… | Scripting | General Scripti… → General Scripting; Special Charact… → Special Characters; Slow walki… → Slow walking; Packag… → Packages | 13–16 |
| 4 | Netwo… | Network | Proxy serv… → Proxy server; Connecti… → Connection; DNS Look… → DNS Lookup | 17–19 |
| 5 | Styles | Styles | (no tabs: a tree of styles) | 20 |
| 6 | ANSI Col… | ANSI Colors (truncated; the help topic is "ANSI Color") | Attribut… → Attributes; Foreground Col… → Foreground Colors; Background Col… → Background Colors; Color Synt… → Color Syntax | 21–24 |
| 7 | Sounds | Sounds | (no tabs) | 25 |
| 8 | M… (a list with a red note) | MSP (guess, from the tabs and the help topic "MSP") | Sound Protocol (MSP) Opti… → Sound Protocol (MSP) Options; MSP Soun… → MSP Sounds | 26–27 |
| 9 | M… (a window with radio buttons) | MXP (guess, from the tabs and the help topic "MXP") | MXP/HTML Opti… → MXP/HTML Options; MXP Eleme… → MXP Elements; MXP Entiti… → MXP Entities; MXP Ta… → MXP Tags | 28–32 |
| 10 | Protoc… | Protocols (guess) | GM… → GMCP; General G… → General GSL; GSL Col… → GSL Colors; GSL Variabl… → GSL Variables; GSL Valu… → GSL Values | 33–37 |
| 11 | S… (a globe with a padlock) | SSH (guess: the tabs are SSH options; cMUD Pro and TeSSH have SSH) | General; Algorith… → Algorithms; Termi… → Terminal; Environme… → Environment | 38–41 |

"Styles" and "Sounds" fit the column, so "MSP", "MXP" and "SSH" should fit too; the real names of categories 8, 9 and
11 are longer than those (perhaps "MSP Sounds", "MXP/HTML", "SSH Options"). **Unknown**: revisit with a wider window.

cMUD 2.x's help has two more categories, *Colors* (Schemes, Color Syntax) and *Fonts*, and calls category 10
*Simutronics*. cMUD 3.34 replaced Colors and Fonts with **Styles** and moved Color Syntax to ANSI Colors.

## 1. User Interface

### Command line (screenshot 01)

Two columns of check boxes, then three number fields and a check box.

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Smart command line | checkbox | [x] | `SmartCom` | `SmartCom` (per session) |
| Activate NumLock | checkbox | [x] | `NumLock` | — (N/A on macOS) |
| Auto-clear command line | checkbox | [ ] | `AutoClear` | `AutoClear` |
| Word-wrap command line | checkbox | [x] | `WrapCommand` | `WrapCommand` |
| Use threads for command line | checkbox | [x] | (none known) | — |
| *(gap)* | | | | |
| Macros override menu shortcuts | checkbox | [x] | `MacroOverride` | `MacroOverride` (a macro takes its key from the menu; keys macOS reserves still need freeing in System Settings) |
| Ctrl-Alt-key sends Ctrl-key | checkbox | [ ] | `CtrlAlt` | `CtrlAlt` (on macOS ⌃⌥-key) |
| F1 opens Help instead of Reference | checkbox | [ ] | (none) | — (azMUD has one help window) |
| *right column:* Show clock | checkbox | [x] | `Clock` | `Clock` |
| 24-hour clock | checkbox | [ ] | `TwentyFourhr` | `TwentyFourhr` |
| Show tick timer | checkbox | [ ] | (none) | `ShowTickTimer` |
| *(gap)* | | | | |
| Allow any key to be a macro | checkbox | [ ] | `AnyMacro` | `AnyMacro` |
| Enable Macros in Character Mode | checkbox | [x] | `CharMacros` | `CharMacros` |
| Expand Aliases with tab completion | checkbox | [ ] | (none known) | `TabExpandAliases` (azMUD's ID) |
| Server-based Tab completion | checkbox | [ ] | (none known) | — (what it sends is not documented) |
| Number of commands to save in histor[y] (truncated) | number | 1000 | `HistoryNum` | `HistoryNum` |
| Minimum command length to sav[e] (truncated) | number | 2 | (none known) | `HistoryMinLength` (azMUD's ID) |
| Bell Colum[n] (truncated) | number | -1 | `BellColumn` | `BellColumn` |
| Show column number | checkbox | [ ] | `ColumnNum` | `ColumnNum` |

azMUD adds on this tab: `TabOutputWords`, `ForceLower` (a zMUD ID), `HistoryPrefix`, `ScrollOnInput`.

**Not implemented in azMUD**: Activate NumLock (N/A), Use threads for command line, F1
opens Help instead of Reference (N/A), Server-based Tab completion (its behaviour is not documented).

### Spelling (screenshot 02)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Enable spell checking | checkbox | [x] | `SpellCheck` | `SpellCheck` |
| Auto Correct (indented) | checkbox | [ ] | `AutoCorrect` | `AutoCorrect` (the list is azMUD's `AutoCorrectList`) |
| Spellcheck Commands (indented) | checkbox | [ ] | `SpellCommands` | `SpellCommands` |
| Spellcheck Functions | checkbox | [ ] | `SpellFunctions` | `SpellFunctions` |
| Spellcheck Variables | checkbox | [ ] | `SpellVars` | `SpellVars` |
| Spellcheck Aliases | checkbox | [ ] | `SpellAliases` | `SpellAliases` |
| Ignore first word | checkbox | [ ] | `IgnoreFirst` | `IgnoreFirst` |

The indented options only apply while spell checking is on. azMUD adds `SpellCheckEditor` (a cMUD ID that has no
control on this page) and `AutoCorrectList` (the auto-correct list; cMUD's spell checker, Addict 4, kept it in its
user dictionary) here.

**Not implemented in azMUD**: nothing on this page.

### Window options (screenshot 03)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Automatically bring to front window with activity | checkbox | [ ] | `AutoFront` | `AutoFront` |
| Use ALT for docking | checkbox | [ ] | `ALTDock` | — ("Not currently used in CMUD") |
| Update main icon with status | checkbox | [x] | `Activity` | `Activity` (the Dock badge; the tabs always show their state) |
| *(gap)* | | | | |
| Show session output | checkbox | [x] | (none known) | — |
| Automatically copy highlighted text to clipboard | checkbox | [x] | (none known) | `AutoCopySelection` (azMUD's ID) |
| *(gap)* | | | | |
| Show Close button on window tabs | checkbox | [ ] | (none known) | — (azMUD's tabs always have one) |

azMUD adds on this tab: `ThemeName`, `ShowSessionsOnStartup`, `RestoreWindow`, `RestoreSessions`, `AutoSaveLayout`,
`LockLayout`, `StayOnTop` and `Alpha` (cMUD's system-menu Stay on Top and Transparency; `Alpha` is cMUD's `%pref` ID, with
no control on any page), and the hidden window bounds, which only scripts read.

**Not implemented in azMUD**: Use ALT for docking (N/A), Show session output
(meaning unclear: probably the session window's output pane), Show Close button on window tabs (switch).

### Back[ups] (screenshot 04; the tab name is truncated)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Automatic backups | checkbox | [ ] | `Backup` | — |
| Number of backup files to kee[p] (truncated) | number | 1 | (none known) | — |
| Minimum time between backups (minute[s]) (truncated) | number | 30 | (none known) | — |

**Not implemented in azMUD**: the whole tab (azMUD saves atomically and `#BACKUP` works, but it keeps no backup copies).
azMUD hides the tab.

### Buttons (screenshot 05)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Toolbar 1: | choice + a colour button | Top | `Toolbar1` | `Toolbar1` |
| Toolbar 2: | choice + a colour button | Bottom | `Toolbar2` | `Toolbar2` |
| Toolbar 3: | choice + a colour button | Left | `Toolbar3` | `Toolbar3` |
| Toolbar 4: | choice + a colour button | Right | `Toolbar4` | `Toolbar4` |
| Default button width | number | 60 | `DefButtonWidth` | `DefButtonWidth` (default 0: the caption's width) |
| Default button height | number | 23 | `DefButtonHeight` | `DefButtonHeight` (default 0: the theme's) |

The choices are Top, Bottom, Left, Right and None (`cmud_pref_buttons.txt`). The square button right of each choice
looks like a colour button (the bar's background colour?); its purpose is **unknown**. azMUD adds `ButtonBarStyle`.

**Not implemented in azMUD**: the button next to each toolbar choice (purpose unknown).

## 2. Session

### Emulation (screenshot 06)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| ANSI Color | checkbox | [x] | `DoANSI` | — (always on) |
| VT102 emulation | checkbox | [x] | `DoVT100` | `DoVT100` |
| MrTerm emulation | checkbox | [ ] | `DoMrTerm` | — (N/A) |
| MCP Emulation | checkbox | [x] | `DoMCP` | `DoMCP` |
| Pueblo emulation | checkbox | [x] | `DoPueblo` | `DoPueblo` (Pueblo's HTML subset once detected or `#PUEBLO`) |
| ATCP emulation | checkbox | [ ] | `DoATCP` | — (N/A: superseded by GMCP) |
| GMCP emulation | checkbox | [x] | (none listed) | `DoGMCP` (on the Protocols › GMCP tab) |
| Emulate control codes | checkbox | [x] | `ControlCodes` | — (always) |
| Display control codes | checkbox | [ ] | `DisplayControl` | — |
| *right column:* Telnet options | checkbox | [x] | `TelnetOptions` | `TelnetOptions` |
| MXP/HTML (indented) | checkbox | [x] | `DoMXP` | `DoMXP` |
| MSP (Sound Protocol) | checkbox | [x] | (none listed) | — (azMUD's `DoMSP` covers telnet option 90 and MSP itself) |
| Compression (MCCP) | checkbox | [x] | `DoMCCP` | `DoMCCP` |
| Send window resize (NAWS) | checkbox | [x] | `DoNAWS` | `DoNAWS` |
| Use GA/EOR for prompt | checkbox | [x] | `DoEOR` | `DoEOR` |
| Strict Telnet | checkbox | [ ] | `StrictTelnet` | — (N/A) |
| Terminal Typ[e] (truncated) | choice (editable) | cmud | `TermType` | `TermType` (default XTERM-256COLOR) |
| Send lowercase terminal type | checkbox | [x] | (none listed) | — |

azMUD adds on this tab: `DoCharset`, `DoMSDP`, `DoMSSP`, `TelnetExtraOptions`.

**Not implemented in azMUD**: ANSI Color (switch), MrTerm emulation (N/A),
ATCP emulation (N/A), Emulate control codes (switch), Display control codes, a separate MSP telnet switch, Strict
Telnet (N/A), Send lowercase terminal type.

### Keyboard (screenshot 07)

- Text: "In Character Mode, keys entered into the main window are sent to the server immediately when pressed (such as
  control keys)".
- Character mode — checkbox [ ] (`CharMode`); Local echo — checkbox [ ] (`LocalEcho`).
- Text: "Select which keys DO NOT send control codes to the server in Character Mod[e]" (truncated).
- **Normal mode:** a checked list in three columns, scrolled horizontally: PageUp [x], PageDn [x], Home, End, Ins, Del,
  Up, Down, Left, Right, Esc, Ctrl-A … Ctrl-Z, Ctrl-[, Ctrl-\, Ctrl-], Ctrl-^, Ctrl-_, F1, F2, F3, and more to the right
  (cut off by the scroll bar).
- **VT100 Keypad mode:** the same list, all unticked.

azMUD has Character mode (`CharMode`) and Local echo (`LocalEcho`), and puts its `KeypadNav` (the numeric keypad walks)
on this tab after them. The key lists are cMUD's defaults, built in: in normal mode PageUp and PageDown scroll and every
other key sends its code; in VT100 keypad mode (the MUD sent DECKPAM, `ESC =`) every key sends, PageUp and PageDown
their ESC[5~ and ESC[6~ and the numeric keypad its application codes (ESC O p…y).

**Not implemented in azMUD**: the two key lists as settings (Normal mode, VT100 Keypad mode).

### Scrollback (screenshot 08)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Maximum lines to save in scrollback windo[w] (truncated) | number | 1000 | `MemMain` | `MemMain` (default 20,000) |
| Refresh Amoun[t] (truncated) | number | 6 | `RefreshNum` | — (N/A: output is batched) |
| Splitscreen scrolling | checkbox | [x] | (none listed) | `SplitScroll` |
| Scrollbars | checkbox | [x] | (none listed) | — (always shown) |
| Show timestamps | checkbox | [ ] | `ShowTime` | `ShowTime` |
| Show delta time | checkbox | [ ] | `DeltaTime` | `DeltaTime` |
| Timestamp forma[t] (truncated) | text | hh:nn:ssa/p | (none listed) | `TimeFormat` (default hh:nn:ss) |

azMUD adds on this tab: `MemChild` (a cMUD ID with no control here; a capture window's Window Options can give it a number
of its own), `ShowTimeWindows`.

**Not implemented in azMUD**: Refresh Amount (N/A), Scrollbars (switch).

### Logging (screenshot 09)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Log Commands | checkbox | [x] | `LogCommands` | `LogCommands` |
| Log after triggers are executed | checkbox | [x] | `LogAfterTrig` | `LogAfterTrig` |
| Log ANSI color | checkbox | [ ] | `LogANSI` | `LogANSI` |
| Log MXP/HTML | checkbox | [ ] | (none listed) | — |
| Log timestamps | checkbox | [ ] | (none listed) | `LogTimestamps` |
| Save scrollback buffer to log when log opened | checkbox | [ ] | `SaveScrollback` | `SaveScrollback` |
| *(gap)* | | | | |
| Save command history across sessions | checkbox | [ ] | (none listed) | — (azMUD always saves it with the session) |

azMUD adds `LogGagged`.

**Not implemented in azMUD**: Log MXP/HTML, Save command history across sessions (switch).

### Word wrap (screenshot 10)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Word Wrap | checkbox | [x] | `WordWrap` | `WordWrap` |
| Auto Wrap | checkbox | [x] | `AutoWrap` | `AutoWrap` |
| Wrap Colum[n] (truncated) | number | -1 | `WrapCol` | `WrapCol` (default 80) |
| Wrap Indent | number | 3 | `WrapIndent` | `WrapIndent` |

Nothing missing.

### Prom[pt] (screenshot 11)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Text that session prompt starts with | text | (empty) | `MUDPrompt` | — (`#SETPROMPT` only) |
| Variables to load with numbers from promp[t] (truncated) | list (multi-line text) | (empty) | `PromptVars` | — (`#SETPROMPT` only) |

azMUD puts its prompt detection options on this tab: `PromptTimeout`, `PromptMarkerEndsLine`, `EchoOnPromptLine`,
`HidePromptMarker` (drop the `> ` some MUDs send just before IAC GA in the Telnet layer, so prompts, triggers and logs
all see the stripped text), and `CommandEchoFormat` (azMUD's own: a template for the command echo, e.g.
`<cyan>></> %command <gray>[%time]</>` — `%command` and `%time` are placeholders, `<red>`/`<#RRGGBB>`/`<b>`/`<i>`/
`<u>`/`<s>`/`<on blue>`/`</>` are colour tags; `%time` uses the `TimeFormat` preference. Empty keeps the plain echo).

**Not implemented in azMUD**: both fields as preferences (`#SETPROMPT` sets them).

### Anti spa[m] (screenshot 12)

- Text: "Anti-spam prevents the same command from being sent too many times in a ro[w]" (truncated), then "When the same
  command is sent (Count) times, the (Command) is sent before sending the repeating text again".

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Count (maximum number of times same command is se[nt]) (truncated) | number | 0 | `SpamLimit` | `SpamLimit` |
| Max command length (commands shorter than this are ignore[d]) (truncated) | number | 1 | `SpamLen` | `SpamLen` |
| Command to send in between repeating tex[t] (truncated) | text | (empty) | `SpamCommand` | `SpamCommand` |

Nothing missing.

## 3. Scripting

### General Scripting (screenshot 13)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Echo commands | checkbox | [x] | `EchoCom` | `EchoCom` |
| Show information messages | checkbox | [x] | `EchoMessage` | — |
| Show trigger debug messages | checkbox | [ ] | `ShowTrig` | — (the debugger's trace instead) |
| Do not display password text | checkbox | [x] | `GagPassword` | — (always, for #PW and hidden input) |
| Allow wildcards within {} trigger patterns | checkbox | [x] | `Wildcards` (probably) | — |
| Output compatible string lists | checkbox | [x] | (none known) | — |
| Delay between speedwalk step[s] (truncated) | number | 5 | `SendDelay` | `SendDelay` |
| Delay between sending editor lines | number | 0 | (none known) | — |
| Default scripting language | choice | zScript | (none known) | — |

azMUD adds `zMUDCompat` (a cMUD ID with no control here).

**Not implemented in azMUD**: Show information messages, Show trigger debug messages, Do not display password text
(switch), Allow wildcards within {} trigger patterns (switch), Output compatible string lists, Delay between sending editor lines, Default scripting language.

### Special Characters (screenshot 14)

Two columns, each a text box of one character and an **Enabled** check box. The labels' first letters are cut off
("[C]ommand Char:", "[S]eparator Char:"…).

| Control | Type | Value | Enabled | cMUD IDs | azMUD |
|---|---|---|---|---|---|
| Command Char: | char + checkbox | # | [x] | `iComChar`, `ComCharEn` | both |
| Separator Char: | char + checkbox | ; | [x] | `iSepChar`, `SepCharEn` | both |
| Variable Char: | char + checkbox | @ | [x] | `iVarChar`, `VarCharEn` | both |
| Parameter Char: | char + checkbox | % | [x] | `iParamChar`, `ParamCharEn` | both |
| Focus Char: | char + checkbox | : | [x] | `iFocusChar`, `FocusCharEn` | both |
| Class Char: | char + checkbox | / | [x] | `iClassChar`, `ClassCharEn` | `ClassCharEn` only |
| *right column:* Line Quote Char: | char + checkbox | ` | [x] | (none listed) | `iLineQuoteChar`, `LineQuoteCharEn` (azMUD's IDs) |
| History Char: | char + checkbox | ! | [x] | `iHistChar`, `HistCharEn` | both |
| Quote Char: | char + checkbox | ~ | [x] | `iQuoteChar`, `QuoteCharEn` | both |
| Database Char: | char + checkbox | & | [x] | `iDBChar`, `DBCharEn` | `DBCharEn` only |
| Movement Char: | char + checkbox | . | [x] | `iMoveChar`, `MoveCharEn` | both |
| MapDir Char: | char + checkbox | > | [x] | `iMapDirChar`, `MapDirCharEn` | both |

Switched off, a character is plain text on the command line; stored scripts keep it, as cMUD's help says. The Class
Char's switch ends `@class/name` at the slash, the Database Char's makes `&field` plain text.

**Not implemented in azMUD**: changing the Class Char on this page (scripts change it with `#DEFAULT` position 11 or `%pref(iClassChar)`) and changing the Database Char (`#DEFAULT` position 10 and `%pref(iDBChar)` record it for `%char` and `%def`; parsing keeps `&`).

### Slow walki[ng] (screenshot 15)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Timeout aborts walk | checkbox | [x] | `AbortWalk` | `AbortWalk` |
| Timeout value (1000 = 1 sec[)] (truncated) | number | 5000 | `WalkTimeout` | `WalkTimeout` |
| Strings to determine successful slow wal[k] (truncated) | list (multi-line text) | (empty) | (none listed) | — |

**Not implemented in azMUD**: the list of success strings (room data and `#OK` confirm a step).

### Packag[es] (screenshot 16)

- "List of default packages loaded for new session:" — a list: English Directions, English Keypad, Clickable URLs.
  Buttons on the right, top to bottom: edit (a pencil: opens the Shared Package Library), add (+: pick a `.pkg` file),
  remove (−), move up, move down.
- `%pref` ID `DefPackages`.

azMUD: `DefPackages`, a list with one package per line (a shared-library name or a package file); New in the sessions
list starts a session with them. azMUD's equivalents of cMUD's three defaults are built in (`KeypadNav`, the English
directions, `UrlLinks`), so the list starts empty. **Not implemented in azMUD**: the list's buttons (edit in the
library, add a file, reorder): the list is typed.

azMUD adds a **Tick timer** tab at the end of Scripting (`TickTime`, `TickMargin`, `TickMess`, `TickCommand`: cMUD edits
them in its Tick Timer window).

## 4. Network

### Proxy serv[er] (screenshot 17)

Radio buttons choose the proxy; the fields of the other kinds are disabled (grey).

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| No Proxy server / SOCKS4 Proxy server / SOCKS5 Proxy server / Telnet Proxy server | radio | No Proxy server | `ProxyType` | `ProxyType` (a choice) |
| SOCKS: Hostname | text (disabled) | (empty) | `ProxyHost` | `ProxyHost` |
| SOCKS: Port | number (disabled) | 1080 | `ProxyPort` | `ProxyPort` |
| SOCKS: Username | text (disabled) | (empty) | `ProxyUser` | `ProxyUser` |
| SOCKS: [P]assword (truncated) | text (disabled) | (empty) | `ProxyPassword` | `ProxyPassword` |
| Telnet: Hostnam[e] | text (disabled) | (empty) | `TelnetHost` | `TelnetHost` |
| Telnet: Port | number (disabled) | 23 | `TelnetPort` | `TelnetPort` |
| Telnet: Username | text (disabled) | (empty) | `TelnetUser` | `TelnetUser` |
| Telnet: [P]assword | text (disabled) | (empty) | `TelnetPassword` | `TelnetPassword` |
| Telnet Connect Cm[d] (truncated) | text (disabled) | connect %host %port | `ProxyCommand` | `ProxyCommand` (default `telnet %host %port`) |
| WWW Proxy: Hostnam[e] | text | (empty) | `WWWHost` | — (the system proxy) |
| WWW Proxy: Port | number | 0 | `WWWPort` | — (the system proxy) |

Oddity: each row's labels are "Hostname … Port" over the first field and "Username … Password" over the second, so
the label layout does not match the fields exactly.

**Not implemented in azMUD**: the WWW proxy fields (web requests use the system's proxy settings).

### Connecti[on] (screenshot 18)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Check for new versions | checkbox | [x] | `CheckVers` | — |
| Auto reconnect | checkbox | [x] | `AutoConnect` | `AutoConnect` |
| Reconnect retry interval (first 20 attempts[)] (truncated) | number | 10 | `ConnTime` | `ConnTime` |
| Reconnect retry interval (second 20 attempt[s]) (truncated) | number | 60 | `ConnTime2` | `ConnTime2` |
| Connect timeou[t] (truncated) | number | 0 | `ConnTimeout` | `ConnTimeout` (default 30 s) |
| Show connection timer | checkbox | [x] | `ConnTimer` | `ConnTimer` |
| Set KeepAlive for network socket | checkbox | [x] | (none listed) | — (azMUD always sets it) |

The labels say "first 20" and "second 20" attempts; cMUD's help says 20 attempts in all, 10 at each interval. azMUD
follows the help (10 + 10). azMUD adds `ConnRetries`, `QuitCommands` and `UseTls` here.

**Not implemented in azMUD**: Check for new versions (it needs a release feed, which azMUD does not publish yet), Set
KeepAlive (switch).

### DNS Look[up] (screenshot 19)

- Text: "Converting hostnames to IP addresses uses a non-reliable network protocol called DNS. Thus, several lookup
  attempts are made." and "The parameters below specify the timeout value for the first lookup attempt, the timeout
  value for the last lookup attempt, and the number of seconds to add to the timeout value after each failure".
- Min Timeout — number, 3 (`MinLookup`); Max Timeout — number, 10 (`MaxLookup`); Timeout Inc — number, 1
  (`LookupInc`).
- Text: "All values are Integers in second[s]".

**Not implemented in azMUD**: the whole tab (N/A: the system resolver retries). azMUD hides the tab.

## 5. Styles (screenshot 20)

No tabs. On the left, a tree headed **Global Styles**; on the right, the selected style's editor.

The tree (as far as it is visible; it scrolls):

- General: Command lin[e text], Status windo[w], Text Editor, Debugger wi[ndow] (twice; both truncated, so the two
  names are **unknown**)
- Session: Default sessio[n text], Information m[essages], Command ec[ho], Timestamp, URLs
- User styles
- Syntax Editor (collapsed)
- MXP styles
- zScript (collapsed), ADA, Apache Config, BASH, Batch (collapsed), and more below (languages of the syntax
  highlighter)

The editor, for "Command line text":

| Control | Type | Value |
|---|---|---|
| Style name: | text | Command line text |
| Text color: | colour choice (swatch + name) + a palette button | WindowText (black) |
| Background color: | colour choice + a palette button | Window (white) |
| Font name: | font choice + a font dialog button | Courier New |
| Font size: | number | 10 |
| Use default font | checkbox | [ ] |
| Bold | checkbox | [ ] |
| Underline | checkbox | [ ] |
| Italic | checkbox | [ ] |
| Hot spot | checkbox | [ ] |

cMUD's `%pref` IDs for these are the older ones: `InputFontName`, `InputFontSize` (Command line text),
`StatusFontName`, `StatusFontSize`, `StatusColor` (Status window), `EditorFontName`, `EditorFontSize` (Text Editor),
`OutputFontName`, `OutputFontSize`, `DefColor` (Default session text), `MessageColor` (Information messages),
`CommandColor` (Command echo), `HighlightColor`, `Scheme`, `VerticalAdjust` (cMUD 2's Fonts and Colors pages), and
the `stx…` IDs (Syntax Editor).

**How azMUD shows it.** azMUD has no style tree. Its Styles category has tabs named after the tree's folders: **General**
(the command-line, status window and text editor fonts, the status window colours), **Session** (the output font and line spacing,
the default text and background colours, information messages, command echo and its style, selected text, web links),
**Syntax Editor** (the nine `stx…` colours, then a **Pretty printing** group with cMUD's `ppSpaceBefore`, `ppCapCom`,
`ppExpandCom`, `ppLowerFunc`, `ppAlignBlock`, `ppSingleBlock` and `ppIndent`, in `%pref`'s order: cMUD 3.34's window
shows no control for them, so their labels are zMUD's Pretty Printing page's, and the two zMUD did not have are
azMUD's), and azMUD's **Schemes** tab (`Scheme`: cMUD 2's colour schemes).

**Not implemented in azMUD**: the style tree and per-style editor; per-style Bold, Underline, Italic, Hot spot and "Use
default font"; the Text Editor style's colours (its font is `EditorFontName`, `EditorFontSize`) and the Debugger window style; a Timestamp style of
its own (`#STYLE 3` sets its colour); User styles; MXP styles; the syntax styles of the other languages; the
`stxAlias`, `stxTrigWildcard`, `stxTrigSaved`, `stxTrigRange`, `stxTrigSelection`, `stxTrigAnchor` and `stxWindow`
colours; the pretty-printing options `ppMouseEval`, `ppMouseVar` and `ppClickVar` (a variable's or an expression's
value on hover, a double-click to edit a variable); the palette and font dialog buttons (azMUD has its own palette
flyout and a font name box).

## 6. ANSI Colors

### Attribut[es] (screenshot 21)

Headings: "ANSI Attribut[e]" and "Resulting CMUD Attribut[e]" (both truncated).

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Bold ESC [ 1 m | choice | Highlight color | `ANSIBold` | `ANSIBold` |
| Underline ESC [ 4 m | choice | Underline | `ANSIUnderline` | `ANSIUnderline` |
| Blink ESC [ 5 m | choice | Blink | `ANSIBlink` | `ANSIBlink` |
| Reverse ESC [ 7 m | choice | Reverse video | `ANSIReverse` | `ANSIReverse` |
| Strikeout ESC [ 9 m | choice | Strikeout | `ANSIStrike` | `ANSIStrike` |

The choices (`cmud_pref_attributes.txt`): Disable, Highlight color, Toggle Bright/Dim, Bold font, Underline, Blink,
Reverse video, Italic, Strikeout. Nothing missing.

### Foreground Col[ors] (screenshot 22)

- Sixteen colour boxes in two rows, numbered 0–7 above and 8–15 below. The numbers are cMUD's colour numbers: 0 black,
  1 navy, 2 green, 3 teal, 4 maroon, 5 purple, 6 olive, 7 silver; 8 grey, 9 blue, 10 lime, 11 aqua, 12 red, 13 fuchsia,
  14 yellow, 15 white. This is the DOS order (1 is blue, 4 is red), which confirms the order of `ForeCol0` …
  `ForeCol15` that azMUD assumed.
- Buttons: **Reverse Bright/Dim** (swaps the dim and bright halves) and **Set colors to default** (the same undo-arrow
  icon as the window's Reset button).

**Not implemented in azMUD**: the Reverse Bright/Dim and Set colors to default buttons (each colour row has its own
reset).

### Background Col[ors] (screenshot 23)

- Eight colour boxes, 0–7 (the same colours as foreground 0–7); **Set colors to default** button; **Lock Background**
  checkbox [ ] (`LockBack`).

**Not implemented in azMUD**: the Set colors to default button.

### Color Synt[ax] (screenshot 24)

- Text: "Enter the syntax that your server uses to send color commands in your text. In the syntax sections, use F for
  foreground color code, and B for background".
- **Foreground Color Code[s]** (truncated): sixteen swatches, each with a text box (two columns: 0–7 and 8–15)
  (`colstxFore0` … `colstxFore15`); **Background** (with a small reset icon): eight swatches with text boxes
  (`colstxBack0` … `colstxBack7`). All empty.
- Syntax Enabled — checkbox [ ] (`ColorSyntax`).
- Syntax for foreground colo[r] (`colsyxFore`), Syntax for background colo[r] (`colsyxBack`), Syntax for setting both
  colors (`colsyxBoth`), Syntax for resetting colors (`colsyxReset`): text boxes, empty.

Nothing missing (azMUD lists the same fields as rows).

## 7. Sounds (screenshot 25)

No tabs.

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Enable Sounds | checkbox | [x] | `Sound` | `Sound` |
| Beep Sound | text + browse + play buttons | 0 | `BeepSound` | `BeepSound` |
| Startup Sound | text + browse + play | (empty) | `StartupSound` | `StartupSound` |
| [C]onnect Sound | text + browse + play | (empty) | `ConnectSound` | `ConnectSound` |
| [D]isconnect Sound | text + browse + play | chimes.wav | `DisconnectSound` | `DisconnectSound` |
| Sound Directory | text | \windows\media\ | `SoundDir` | `SoundDir` |

**Not implemented in azMUD**: the browse and play buttons (type a path; `#PLAY` tests a sound). A numeric Beep Sound
(a Windows system sound number) is N/A.

## 8. MSP

### Sound Protocol (MSP) Opti[ons] (screenshot 26)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Enable Sound Protocol (MSP) | checkbox | [x] | `DoMSP` | `DoMSP` |
| Echo MSP triggers | checkbox | [ ] | `EchoMSP` | `EchoMSP` |
| Allow inline MSP | checkbox | [x] | `InlineMSP` | `InlineMSP` |
| Enable sound downloading | checkbox | [ ] | `DownloadSound` | `DownloadSound` |
| Show download progress window | checkbox | [x] | `DownloadProgress` | — (N/A: downloads run in the background) |
| Play sound after download | checkbox | [x] | `DownloadPlay` | `DownloadPlay` |
| Default URL path | text | (empty) | `SoundURL` | `SoundURL` |

**Not implemented in azMUD**: Show download progress window (N/A).

### MSP Soun[ds] (screenshot 27)

- **MSP Sound[s]** (truncated): a filter choice (-All-) and a list of the sounds received (empty).
- Text: "The Sound Protocol is used to trigger sound[s]", "Select MSP sounds in the list on the left", "Sounds in red
  could not be found on disk".
- Class: and Trigger: (labels showing the selected sound's), URL: (text + a download button), Filename: (text + browse
  and play buttons), Enable this sound (checkbox), **Enable Class** and **Disable Class** buttons.

**Not in the Preferences window in azMUD**: this is azMUD's Options › MSP Sounds… window (per sound enable, file, URL,
sound classes). The tab has no preferences, so azMUD hides it.

## 9. MXP

### MXP/HTML Opti[ons] (screenshot 28)

| Control | Type | Value | cMUD ID | azMUD |
|---|---|---|---|---|
| Enable Local MXP/HTML | checkbox | [x] | (none known) | — |
| Force remote MXP | checkbox | [ ] | (none known) | — |
| Show unknown tags | checkbox | [ ] | (none known) | — |
| Report <RELOCATE> usage | checkbox | [x] | `ReportRelocate` | `ReportRelocate` (asks before moving) |
| Capture MXP | checkbox | [x] | (none known) | — |
| *Pueblo emulation (group):* Auto-detect Pueblo | checkbox | [x] | `PuebloDetect` | `PuebloDetect` (answers `PUEBLOCLIENT 2.01`) |
| Hide image-map clicks | checkbox | [x] | `PuebloImagemap` | — |
| Popup Pueblo windows | checkbox | [x] | `PuebloPopup` | `PuebloPopup` (`<xch_pane>` frames) |
| *right column:* Allow commands in MXP menus | checkbox | [x] | `MXPCommandMenu` | `MXPCommandMenu` |
| Allow MXP in Status Window | checkbox | [x] | `MXPStatus` | `MXPStatus` |
| Allow Image downloads | checkbox | [x] | `DownloadImage` | `DownloadImage` (the inline images' URLs) |
| Automatic Gauges | checkbox | [x] | `MXPGauges` | `MXPGauges` |
| Automatic Stat Bar | checkbox | [x] | `MXPStatbar` | `MXPStatbar` |
| Debug MXP | checkbox | [ ] | `MXPDebug` | `MXPDebug` |

The `%pref` list also has `MXPUnderline` and `ExpandMXP` just before `ReportRelocate`; cMUD 3.34 shows no control for
them. azMUD keeps both on this tab.

**Not implemented in azMUD**: Enable Local MXP/HTML, Force remote MXP, Show unknown tags, Capture MXP, and Hide
image-map clicks.

### MXP Eleme[nts] (screenshots 29, 30)

- A checked list of element definitions, e.g. `<!attlist (name) FLAG='!at' EMPTY>`, `<a (href hint target expire
  xch_hint xch_cmd) FLAG='!a'>`, `<b FLAG='!b' OPEN>`, `<frame (name action title left top width height scroll scrolling
  resize align internal floating fit dock persistent) FLAG='!fr' EM…` (cut off), `<gauge (var max caption color)
  FLAG='!ga' EMPTY>`, `<h1 '<b><font size=7>'>`… All ticked.
- Sub-tabs at the bottom: **Server** (29: empty list), **User**, **Syste[m]** (30). The help calls the first one "MUD".

azMUD: the script debugger's MXP tab lists every element with a switch; azMUD's `MXPDisabledElements` (on this tab)
keeps the switched-off names.

**Not implemented in azMUD**: the element list in the Preferences window itself.

### MXP Entiti[es] (screenshot 31)

- A list of entities, e.g. `AElig=Æ`, `Aacute=Á`, `Acirc=Â` … `Otilde=Õ`; sub-tabs Server, User, System (System
  shown).

**Not implemented in azMUD**: the list in the Preferences window (the script debugger's MXP tab and `%mud` show them).
The tab has no preferences, so azMUD hides it.

### MXP Ta[gs] (screenshot 32)

- A list "20: DISABLED" … "43: DISABLED" (scrolls on, to 99 per the help), and for the selected tag: "Tag: 20",
  Enabled (checkbox [ ]), Gag lines with this tag (checkbox [ ]), Line Text Color (colour), Line Background Color
  (colour), Window Name: (text).

azMUD: `MXPTags`, one line per tag (`20 gag`, `21 fore=red back=navy`, `22 window=Chat`, `23 off`).

**Not implemented in azMUD**: the per-tag list editor (azMUD edits the same settings as text).

## 10. Protocols

### GM[CP] (screenshot 33)

- GMCP Emulation — checkbox [x] (azMUD: `DoGMCP`).
- Names of supported packages — a list (multi-line text): Core 1, Char 1, Room 1, Comm 1, IRE.Composer 1.

azMUD's `GmcpModulesAdd` and `GmcpModulesRemove` change its standard list instead of replacing it, and its other GMCP
options (merging, the channel window, the vitals gauges, `Client.Media`, `Core.Ping`) are on this tab. azMUD adds a
**GMCP room data** tab at the end of Protocols; the mapper's GMCP paths themselves are in Map Preferences › Configuration ›
Room data ([`cmud-map-preferences-ui.md`](cmud-map-preferences-ui.md)), which the tab's button opens.

**Not implemented in azMUD**: editing the whole package list as one list (it is the standard list plus and minus
azMUD's two lists).

### General G[SL] (screenshot 34)

- Enable GSL (Simutronics) emulation — checkbox [x] (`DoGSL`); MUD Promp[t] — text ">" (`GSLPrompt`); GSL Client —
  choice "zmud" (`GSLClient`); GSL Mode — choice, empty (no ID known).

### GSL Col[ors] (screenshot 35)

- Highlighted text colo[r], Room name colo[r], Room description colo[r]: colour boxes, black (`GSLHighCol`,
  `GSLNameCol`, `GSLDescCol`).

### GSL Variabl[es] (screenshot 36)

- Text: "Enter the names of variables to keep track of values / Variables will be created in the System|GSL class
  folde[r]".
- Hitpoints: hp; Max Hitpoints: maxhp; Spirit/life: spirit; Max spirit: maxspirit; Mana/power: mana; Max mana: maxmana
  (text boxes; `GSLHp`, `GSLMaxHp`, `GSLLife`, `GSLMaxLife`, `GSLMana`, `GSLMaxMana`). The left labels are clipped.

### GSL Valu[es] (screenshot 37)

- An empty grid with scroll bars (the GSL values received so far).

**Not implemented in azMUD**: all four GSL tabs (N/A: Simutronics' retired protocol). azMUD hides them.

## 11. SSH

### General (screenshot 38)

- SSHv1 [x], SSHv2 [x]; Force Compression [ ]; Compression Leve[l] — number, 5.
- **Authentication Methods** (group): RHosts [ ], Public Key [ ], Password [x], Host-based [ ], Keyboard interactive [x].
- **Generate Keys** button.
- Right: Auto SFTP Connection [x].

### Algorith[ms] (screenshot 39)

Four checked, reorderable lists (up and down arrows):

- Encryption algorithm[s]: arcfour128, aes256-cbc, aes192-cbc, aes128-cbc, blowfish-cbc, 3des-cbc (selected),
  twofish256-cbc (partly visible), more below.
- Public Key algorithm[s]: ssh-rsa, ssh-dss (selected), x509v3-sign-rsa, x509v3-sign-dss, spki-sign-rsa, spki-sign-dss,
  pgp-sign-rsa (partly visible), more below.
- Key exchange algorithm[s]: diffie-hellman-group-exchange-s… (selected, truncated), diffie-hellman-group14-sha1,
  diffie-hellman-group1-sha1, diffie-hellman-group-exchange-s… (truncated).
- MAC algorithm[s]: hmac-sha1 (selected), hmac-sha1-96, hmac-md5, hmac-md5-96, hmac-ripemd160, hmac-ripemd,
  hmac-ripemd160@openssh.co[m] (partly visible), more below.

All ticked.

### Termi[nal] (screenshot 40)

- Terminal Typ[e] — choice "cmud"; "Must Reconnect for changes to take effec[t]".
- A grid with columns Mode and Value: "<No data to display>".

### Environme[nt] (screenshot 41)

- Text: "Enter environment variables for shell as Variable=Value lines" and "Note: Not all SSH Servers support sending
  environment variables"; a multi-line text box, empty.

**Not implemented in azMUD**: the whole category (azMUD has no SSH connections). None of these options has a `%pref` ID.
azMUD hides the category.

## azMUD's window, compared

What azMUD's Preferences window (`PreferencesWindow`, `PreferencesViewModel`) takes from this, and where it differs.

- **Title**: "Preferences for <session>" when it edits the session's own values, "Preferences for All sessions"
  otherwise. azMUD has no modules; its two levels are the session and All sessions (`PreferenceScope`).
- **Scope**: azMUD keeps its scope switch (All sessions / This session) and its search box in a bar at the top, where
  cMUD has the advanced menu. The bold labels are cMUD's "Bold changed options".
- **Categories and tabs**: cMUD's, in cMUD's order, then azMUD's **Mapper** category (one page with a button that
  opens Map Preferences, where the mapper's options are, [`cmud-map-preferences-ui.md`](cmud-map-preferences-ui.md)). A tab or category without any azMUD
  preference is hidden (Backups, Packages, DNS Lookup, MSP Sounds, MXP Entities, the GSL tabs, SSH). azMUD's own tabs
  come last in their category: User Interface › **Package editor**, Scripting › **Tick timer**, Styles › **Schemes**,
  Protocols › **GMCP room data**. Styles gets tabs of its own (see §5); Sounds has one page and no tab strip. The
  options of each tab are in cMUD's order, azMUD's own after them (`PreferenceCatalog.PageOrder`).
- **Labels**: cMUD's where azMUD has the same option (with cMUD's spelling: "color"); azMUD's own options keep their
  labels. Each row keeps its help text, its `%pref` ID and the scope note under it.
- **Set as Default**: the session's own values become the All sessions values. For every preference with both levels
  (`ProfileWithAppDefault`) that the session has a value of its own for (stored, or edited in the window), the value
  becomes the All sessions value and the session's own value is removed, so the session inherits it. Preferences with
  only one level are left alone. It only makes drafts: nothing is stored until OK or Apply. It is only available in the
  session scope. cMUD's help does not describe the button; this is the reading that matches its inheritance model.
- **Reset**: the preferences on the tab shown (or the search results) go back to what they inherit, as drafts: in the
  session scope the All sessions value, under All sessions the built-in default. cMUD's help does not describe it
  either; its icon is the one of "Set colors to default" on the ANSI colour tabs, so it resets to the defaults rather
  than undoing the window's edits (Cancel does that in azMUD).
- **OK / Apply**: as cMUD. azMUD adds **Cancel**, which discards the drafts (the user asked for explicit Save and
  Cancel; closing the window does the same).
- **Help**: opens cMUD's knowledge base page for the tab shown (topic ids 2791–2837), else the Preferences topic.
- **Deep links**: Options › General… opens User Interface, Colours… opens ANSI Colors, Fonts… opens Styles › Session
  (the output font), Sounds… opens Sounds. They open with the session's own values, as cMUD's window edits the current
  module; with no session open they edit All sessions. The macOS application menu's Preferences… (⌘,) opens All
  sessions, as a Mac application's preferences do. Older page names ("Display/Fonts", "Colours", "Telnet and
  protocols/GMCP"…) still open the right tab (`PreferenceCatalog.PageAliases`).
