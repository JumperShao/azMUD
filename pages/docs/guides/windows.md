# Windows, the status bar and gauges

The main output shows everything the MUD sends. Named windows, the status bar and gauges let you pull parts of it out and
keep them where you can see them: chat in its own window, your hit points in a bar.

## Named windows

A named window is an extra pane with its own scrollback. It is created the first time text is sent to it, and it is docked
below the output, tabbed with any other named windows.

![Named windows capturing chat, docked beside the output](../images/shots/named-windows.png){ .shot }

*A `tells` window capturing chat, beside the main output.*

### Send text to a window

[[#WINDOW]] opens a window, and writes text to it if you give some:

```
#WINDOW tells
#WINDOW tells "Hello Zugg"
```

The text is displayed, not run as a command, and may hold ANSI colour codes. To run commands in a window or another session, see [several characters](multiple-sessions.md).

### Capture lines

[[#CAPTURE]] copies lines that have already arrived into a window. Inside a trigger, the line that fired the trigger is the
last line. Combine it with [[#GAG]] to move chat out of the main window:

```
#TRIGGER {^(*) tells you,} {#CAPTURE 1 tells;#GAG}
#TRIGGER {^~[Chat~]} {#CAPTURE 1 chat;#GAG}
```

`#CAPTURE 3 tells` copies the last three lines. In a pattern, `[` starts a range, so the literal `[Chat]` is written
`~[Chat~]`. With no window name, the lines go into the command line.

You can also write to a window yourself, with the captured text changed:

```
#TRIGGER {^(%w) tells you, '(*)'} {#WINDOW tells "%1: %2";#GAG}
```

### Close, clear and arrange

- [[#CLOSE]] closes a window by name. [[#CLR]] clears it. The window's tab ×, and **Layout › Panels**, close it too; the
  next text sent to it makes it again.
- Drag a window by its header onto any edge of the session window to dock it somewhere else, or into a dock as a tab. The
  header's ▾ menu has **Float**, **Dock At** and **Auto Hide**. Floating windows are their own OS windows and keep in front
  of the main window. See [the interface](../getting-started/interface.md).
- **Layout › Save Session Layout** keeps the arrangement. Windows made by a script come back, empty, in their places when
  the session opens.

[[#MAKEWINDOW]] opens a window with a place and a look in one command:

```
#MAKEWINDOW tells open "internal|align=right|title=Tells"
#MAKEWINDOW chat open "floating|left=50|top=50|width=400|height=300"
```

`internal` docks it in the session window at the edge `align` names. `floating`, `left`, `top`, `width` and `height` (in
pixels, `50%` of the screen, or `10c` characters) float it. `persistant` remembers where it was.

### A window's own options

Right-click a named window for **Show/Hide Command Line**, **Show/Hide Status Bar** and **Window Options…**. A window's
own command line runs what you type in the session. **Window Options…** sets how many lines the window keeps, word wrap
and timestamps. These settings are remembered for that window name.

Text that arrives through MXP (`<DEST>` and `<FRAME>`) also goes to named windows, and GMCP channel text can go to one
(see [protocols](protocols.md)).

## The status bar

The status bar is the thin strip under the output. It shows gauges and the items you define with [[#STATUS]]. It only
shows while it has something to show.

```
#STATUS {Gold: @gold  Tank: @tank}
#STATUS {Room: %roomname() Exits: %roomexit()} "" room
```

The text can hold `@variables`, `%functions`, `%ansi` colours and MXP tags. Variables are read each time the bar is
drawn, and the bar updates when a variable changes. For an item that depends on a function, run [[#UPDATE]]. With several
items, they are joined by a space, in priority order.

A class and an id turn an item into one you can find again. Put the text in braces, then the class (`""` for none) and the
id. Items can be switched off with [[#T-]].

**Actions › Define Status Bar…** makes an item with a dialog. A click on an MXP link in an item runs it.

![A status bar and gauges driven by #STATUS and #GAUGE](../images/shots/status-gauges.png){ .shot }

*A status line and gauges for hit points and mana.*

The window's own status bar, at the very bottom, shows the connection status, the tick timer ("Tick 23", when it is
switched on) and the time connected.

## Gauges

A gauge is a bar that fills in proportion to a value. [[#GAUGE]] makes one:

```
#GAUGE hp "hp" @hp @maxhp (@maxhp/10) "" "blue" "red"
```

The arguments are the id, the caption, the value, the maximum, a low threshold, a class, the colour of the bar and its
colour below the threshold. The value and maximum are expressions, written without working them out (`@hp`, not its value),
because azMUD works them out again whenever it draws the gauge. Run `#GAUGE` with the same id to change a gauge.

A gauge goes on the status bar, or on a button bar if its **Toolbar** option names one (see [buttons](buttons.md)). In the
[package editor](package-editor.md), **New ▾ › Gauge** has fields for the value, **Maximum**, **Low value** and **Colour**.
MXP `<GAUGE>` and `<STAT>` tags from the MUD add gauges and items to the bar too, for the length of the connection. GMCP
vitals can drive gauges: see [protocols](protocols.md).

## The status window

The status window is a pane of its own for several lines of text, one under another. [[#STWIN]] sets what it shows:

```
#STWIN {Hp: @hp %cr Exp: @exp %cr %ansi(red)Tank: @tank}
#STWIN + Another line
#STWIN off
```

`%cr` starts a new line, a leading `+` adds a line to what is there, and `on` and `off` show and hide the window. Items
with an id are shown one under another. Open it with **Tools › Status Window** or **Layout › Panels**; it shows while it has
lines, and appears as a column at the right.

## Examples

A healer's status line, with a chat window:

```
#GAUGE hp "HP" @hp @maxhp (@maxhp/5) "" "green" "red"
#GAUGE mp "MP" @mana @maxmana "" "" "blue"
#STATUS {Target: @target}
#TRIGGER {^(*) tells you,} {#CAPTURE 1 tells;#GAG}
```

Fill the variables from the prompt (see [triggers](triggers.md)):

```
#TRIGGER {^<(%d)/(%d)hp (%d)/(%d)mana>} {hp = %1;maxhp = %2;mana = %3;maxmana = %4} "" "prompt"
```
