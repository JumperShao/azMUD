---
summary: "Clears the window's text."
syntax:
  - "#CLR"
categories: [Display, Windows]
related: ["#C+", "#WINDOW", "#MAKEWINDOW", "#CMD"]
---

`#CLR` empties the output of a window. Run it normally and it clears the session window. Run it by a script that
redirects output to another window and it clears that window.

## Details

- It takes no arguments.
- azMUD has a single output buffer, so `#CLR` removes the text from the scrollback as well.

## Examples

```
#CLR
```
Clears the screen.

```
#TRIGGER {^You are thirsty} {#CLR}
```
Clears the screen when a line arrives.

## Differences from cMUD

- cMUD's `#CLR` clears only the visible screen and leaves the scrollback buffer. azMUD clears all of it.
