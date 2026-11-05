# The main window

Everything in azMUD happens in one window: a menu bar, a toolbar, a strip of session tabs, and under them the session itself, which is a set of panes arranged around the output.

![The main window](../images/shots/main-window.png){ .shot }

*The main window with a session connected and the map docked on the right.*

## The menu bar

On macOS the menus are in the screen's menu bar. On Windows and Linux they are in the window. They follow cMUD's layout, so cMUD users will find things where they expect them. Menu commands act on the active tab.

| Menu | What is in it |
|---|---|
| **File** | New Connection…, Open Session…, Open Recent, Save Session As…, Reconnect, Disconnect, Close Window, Close All, the imports and Export Settings…, the log commands, Save Buffer…, View Log…, Print |
| **Edit** | Cut, Copy, Paste, Copy Special, Select All, Clear, Spell Check, Find…, Find Next, Find Previous |
| **View** | The package editor opened on one kind of setting (All Settings, Aliases, Variables, Paths, Triggers, Macro Keys, Buttons and so on), Timestamps, Freeze Output, Sounds, scrolling, text size |
| **Options** | General…, Colours…, Fonts… and Sounds… (the Preferences window at that page), Theme (Dark, Light, Follow the System), Parse, Lua Command Line, Enable Triggers, Session Properties…, Map Preferences…, Set Up Auto-Login…, MSP Sounds… |
| **Actions** | Make Alias…, Record Alias, Record Path, Speedwalk to Path…, Simple Trigger Wizard…, Make Trigger…, Define Macro Key…, Make Button…, Add Tab Word…, Pick Colour…, Define Status Bar…, Tick Timer…, Sync Timer, Send File To Server…, Execute Script… |
| **Tools** | AutoMapper, the Map submenu, Room Properties…, Room Properties Pane, Command History…, Script Debugger, Status Window, Claude Assistant (when Claude Code is installed), Statistics…, Check Scripts… |
| **Layout** | Auto-save Layout, Lock Layout, Lock Buttons, Main Toolbar, Command Line at Top, Panels, Float Panel, Dock Floating Panels, Split Window, Clear Window, Empty Scrollback, the layout save and load commands, Reset Layout |
| **Window** | Stay on Top, Transparency, Next Window, Previous Window, Move to New Window (or Merge into Main Window), Status Window, Reference, Script Debugger, Mapper Window, and the list of open sessions |
| **Help** | Contents, Search…, Getting Started, Importing from cMUD and zMUD, Differences from cMUD, Language Reference, Mapper Reference, Commands and Functions, cMUD Online Help |

A **Scripts** menu appears before Window while the session has `#MENU` items.

The Preferences window is **azMUD › Preferences…** on macOS (++cmd+comma++), and **Options › General…** everywhere (++ctrl+comma++ on Windows and Linux).

## The toolbar

The toolbar sits under the title bar. From the left:

- **Sessions** opens the sessions list. Its **▾** lists the saved sessions, then **Reconnect** and **Disconnect**.
- **Settings** opens the package editor on everything. **Aliases**, **Variables**, **Paths**, **Triggers**, **Macros** and **Buttons** open it on that kind of setting.
- **Prefs** opens Preferences, and **Map** shows or hides the map panel.

The toolbar can be hidden with **Layout › Main Toolbar**. **Library** is there for cMUD's community package library, which azMUD does not have, so it is disabled.

## Session tabs

Each session opens in its own tab under the toolbar, with its own output, command line, history, windows, map and layout. The tab shows:

- a dot for the connection state: brighter when the MUD has sent text you have not seen, red when the connection is gone, yellow after an automatic reconnect;
- the session's name or icon;
- **×** to close the tab, which also disconnects it.

Switch tabs by clicking, with **Window › Next/Previous Window**, or with ++ctrl+tab++ and ++ctrl+shift+tab++. To give a session a window of its own, drag its tab off the strip, double-click it, or right-click it and choose **Move to New Window**. Drag the window's caption back onto the tab strip, or choose **Merge into Main Window**, to put it back. On macOS the Dock icon's badge counts the sessions with new text.

See [Sessions and characters](sessions.md) for working with several sessions.

## Output and scrollback

The output shows the MUD's text with its colours and styles. It keeps 20,000 lines by default (**Preferences › Session › Scrollback**).

- **Select and copy.** Drag to select, double-click for a word, triple-click for a line. Copy with ++cmd+c++ or ++ctrl+c++. **Edit › Copy Special** copies as HTML or with ANSI colour codes, and **Copy with Timestamps** keeps each line's time.
- **Links.** Web addresses in the text, and MXP links the MUD sends, are clickable. Right-click a link for its menu.
- **Right-click menu.** It has Copy, Find, **Create Trigger from Selection…** and **Create Alias from Selection…**, which open the package editor with the selected text already in place.
- **Timestamps.** **View › Timestamps** (++cmd+alt+t++ on macOS, ++ctrl+alt+t++ elsewhere) adds a time column at the left of each line.
- **Save.** **File › Save Buffer…** writes the scrollback as text, HTML or ANSI, by the file's extension. **Empty Scrollback** clears it.

### Scrolling back

Scroll up with the wheel, ++page-up++, or the scroll bar. The view stops following new text, and the window splits: your place in the scrollback stays in the top pane while the live output keeps scrolling in a smaller pane below, so you never miss what is happening. A **N new lines below** button jumps back to the end. Scroll to the bottom to join the panes again.

![Scrolled back while output arrives, with the live pane below](../images/shots/scrollback-split.png){ .shot }

*Scrolled back while output arrives: the live pane is below.*

The split can be switched off in **Preferences › Session › Scrollback** ("Splitscreen scrolling"). ++cmd+home++ and ++cmd+end++ (++ctrl+home++ and ++ctrl+end++ elsewhere) jump to the start and end.

### Find

**Edit › Find…** (++cmd+f++ or ++ctrl+f++) opens a find bar above the output. It searches the whole scrollback as you type, highlights every match, and shows a count such as "3 of 17".

- ++enter++ or ++cmd+g++ goes to the next match; ++shift+enter++ or ++cmd+shift+g++ goes to the previous one.
- **Aa** matches case, and **.*** treats the text as a regular expression.
- ++esc++ closes the bar.

On Windows and Linux use ++ctrl++ in place of ++cmd++.

![Find in the scrollback](../images/shots/find.png){ .shot }

*Find in the scrollback.*

## The command line

The command line is at the bottom of the output. Whatever you type is run as a script line: it can send commands to the MUD, call an alias, or run a `#command`. Text that is not a command or an alias goes to the MUD as you typed it.

![The command line with a multi-command entry and the history](../images/shots/command-line.png){ .shot }

*The command line with several commands on one line and the history list.*

### Sending

| Key | What it does |
|---|---|
| ++enter++ | Sends the line |
| ++shift+enter++ | Starts a new line, so you can send several lines at once; the box grows up to eight lines |
| ++esc++ | Clears the line and stops running scripts |
| ++ctrl+shift+enter++ | Opens the command editor for a long entry (++cmd+shift+enter++ on macOS also works) |
| ++f1++ | Opens help at the word under the caret |

Several commands on one line are separated with `;`: `get all;wear all`.

### History

- ++up++ and ++down++ walk through earlier commands.
- Type the first few letters, then press ++up++: azMUD recalls the last command that starts with them.
- ++down++ on a line you have typed, without sending it, puts the line in the history and clears the box. Use it to park a long message while you send something urgent.
- The arrow beside the line lists the last 20 commands. **Tools › Command History…** shows them all (++cmd+y++ on macOS, ++ctrl+h++ elsewhere).

The history size is in **Preferences › User Interface › Command line**.

### Special characters

The special characters decide how the line is read. These are the defaults:

| Character | Meaning |
|---|---|
| `#` | Starts a command, such as `#SAY hello` |
| `;` | Separates commands on one line |
| `@` | Starts a variable, such as `@hp` |
| `%` | Starts a function, such as `%len(@name)`, or a parameter, such as `%1` |
| `.` | Starts a speedwalk, such as `.3n2e` |
| `~` | Makes the next character plain text: `~@` sends a literal `@` |
| `` ` `` | At the start of the line, sends the whole line exactly as typed |

To type a line that must not be interpreted at all, turn parsing off with **Options › Parse** (++ctrl+r++). A "No parse" badge shows on the command line and the status bar says NO PARSE. You can change every special character in **Preferences › Scripting › Special Characters**. See [Preferences](preferences.md).

### Tab completion

Press ++tab++ to complete the word before the caret, first from your tab words (set up with `#TAB` or **Actions › Add Tab Word…**) and then from words that appeared in recent MUD output. ++shift+tab++ uses only the MUD's output. Press ++tab++ again to cycle through the choices.

### Other things on the command line

- **Spell checking** underlines misspelt words; right-click for suggestions. It is on by default and can be turned off under **Preferences › User Interface › Spelling**.
- **Password mode.** When the MUD asks for a password, the line is masked, the status bar says PASSWORD MODE, and nothing goes into the history.
- **Lua.** ++ctrl+grave++ (the backtick key) switches the command line to Lua. A blue "Lua" badge shows, and ++ctrl+grave++ again returns to zScript.
- **Position.** The command line is a toolbar: drag its grip to the top or bottom of the window, or use **Layout › Command Line at Top**.

## The status bar

The strip at the bottom of the window shows the connection ("Connected", "Offline" and so on), status messages, and badges such as FROZEN, LUA and PASSWORD MODE. It also has the tick timer and the connection timer, the size of the output in columns and rows, and the caret's column when that is switched on.

Scripts can add gauges and status items to a status strip of their own. See the [Scripting](../scripting/index.md) section.

![A status bar with gauges](../images/shots/status-gauges.png){ .shot }

*A status bar and gauges driven by `#STATUS` and `#GAUGE`.*

## Docking panes and layouts

The output and command line are always in the middle. Everything else is a **pane** around them, and each session has its own arrangement:

| Pane | Where it appears |
|---|---|
| **Map** | Docked on the right by default, when the session has a map. **Tools › AutoMapper** (++cmd+shift+m++ or ++ctrl+shift+m++) shows and hides it. |
| **Named windows** | Created by `#WIN` and `#CAPTURE`, or by the MUD. They dock below the output, tabbed together. |
| **Package editor** | Opens in a window of its own the first time; dock it like any other pane. Use it to edit aliases, triggers and the rest. |
| **Status window** | A column at the right, for `#STWIN` text. |
| **Button bars** | Thin strips on the window's edges, shown while they have buttons. |
| **Script Debugger** | Its own window by default; it can be docked. |

Any pane can be:

- **dragged** by its header to another edge, or into another pane as a tab;
- **floated** into a window of its own (**Float** in the header's ▾ menu, or **Layout › Float Panel**);
- **pinned** to an edge as a tab that slides out when you point at it (**Auto Hide** in the ▾ menu, or the pin button);
- **closed** with **×**, and brought back from **Layout › Panels**.

![Named windows docked beside the output](../images/shots/named-windows.png){ .shot }

*Named windows capturing chat, docked beside the output.*

![The package editor docked in the window](../images/shots/package-editor.png){ .shot }

*The package editor: the tree of classes and settings on the left, the selected trigger on the right.*

### Saving layouts

azMUD saves each session's layout as you change it (**Layout › Auto-save Layout**). The Layout menu also has:

- **Save Layout As…** and **Load Layout…** for named layouts, kept in the session's folder.
- **Save Layout as Default**, the layout used by sessions that do not have their own.
- **Reset Layout**, which puts the open panes back in their usual places.
- **Lock Layout**, which stops panes being dragged by accident.

**File › Import cMUD Layout…** applies a cMUD layout file to the active tab.

## Themes and text size

azMUD starts in a dark theme. **Options › Theme** switches between **Dark**, **Light** and **Follow the System**. **View › Bigger Text**, **Smaller Text** and **Actual Size** (++cmd+plus++, ++cmd+minus++, ++cmd+0++; ++ctrl++ on Windows and Linux) change the output's text size.

![The main window in the light theme](../images/shots/main-window-light.png){ .shot }

*The same window in the light theme.*

## The Claude assistant

If the Claude Code command-line tool is installed on your computer, **Tools › Claude Assistant** opens a pane where you can describe what you want ("when I'm hungry, eat bread from my bag") and Claude proposes aliases, triggers and the like. Proposals are drafts in the package editor until you save them. If Claude Code is not installed, the menu items are hidden. See [The Claude assistant](../scripting/assistant.md).

![The Claude assistant pane with a proposed trigger](../images/shots/claude.png){ .shot }

*The Claude assistant pane with a proposed trigger.*
