---
summary: "Opens, closes or redirects output to a named window, with options for its place and look."
syntax:
  - "#MAKEWINDOW name [action [options]]"
categories: [Windows, User interface]
related: ["#WINDOW", "#CLOSE", "#EXECWIN", "#CAPTURE", "#C+", "#CLR"]
---

`#MAKEWINDOW` makes and controls extra windows for a session, such as a window for tells or for a chat channel. It is a
more capable form of [[#WINDOW]].

## Parameters

| Parameter | Description |
|---|---|
| `name` | The window's name. `_top` is the session's main window, and `_previous` is the window that had focus before this one was made. |
| `action` | `open` (the default), `close`, or `redirect`. |
| `options` | Optional. A record or a list `option=value\|option=value`, used when the window is opened. |

The actions:

- `open` makes the window if it is not open. The main window cannot be opened or closed.
- `close` closes it.
- `redirect` sends all of the MUD's output to the window, opening it first if needed. Redirecting to `_top` or `_previous`
  sends it back to the main window.

## Options

| Option | Meaning |
|---|---|
| `scrolling=yes\|no` | Whether the text in the window scrolls. |
| `internal` | Docks the window inside the session window, on the edge given by `align`. Then `floating`, `left`, `top`, `width` and `height` are ignored. |
| `floating` | Keeps the window on top. Not for docked windows. |
| `align=left\|right\|top\|bottom` | The edge a docked window sticks to. |
| `left=`, `top=`, `width=`, `height=` | The window's place and size. |
| `title=text` | The window's caption. |
| `persistant` | Saves the window's place and size when it closes and uses them the next time it opens. |
| `force` | With `persistant`, ignores the saved place and uses the values given. |

A size or position is in pixels (`50`), a percentage of the screen (`50%`) or in text characters (`10c`).

## Examples

```
#MAKEWINDOW Tells open "scrolling=yes|left=50%|top=0|width=50%|height=30%|persistant"
```
Opens a window for tells on the upper right of the screen.

```
#MAKEWINDOW Tells redirect
```
Sends all the MUD's text to the `Tells` window.

```
#MAKEWINDOW _previous redirect
```
Sends the text back to the window that had focus before.

```
#MAKEWINDOW Tells close
```
Closes the window.
