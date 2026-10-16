---
summary: "Sets the text of the status window, or shows or hides it."
syntax:
  - "#STWIN {text} [class id]"
  - "#STWIN + {text}"
  - "#STWIN on|off"
categories: [Windows, User interface]
related: ["#STATUS", "#UPDATE", "#GAUGE", "%ansi"]
---

The status window is a small pane of its own that can hold several lines of text with colours, unlike the status bar
that [[#STATUS]] fills. `#STWIN` sets what it shows. The text can contain variables and functions, and `%cr` starts a new
line.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The new text of the window. Use `%cr` for a line break and [[%ansi]] for colours. A leading `+` adds the text to what is already there, on a new line. `on` or `off` alone shows or hides the window. |
| `class` | Optional. The class to create the item in. |
| `id` | Optional. A name for this item. Several items with different ids are shown one under another. Without an id, the standard status window item is used. |

## Details

- With no arguments, the status window items are listed.
- Variables in the text are shown with their current values. [[#UPDATE]] redraws status items on request.
- `#STWIN on` and `#STWIN off` enable or disable all status window items.

## Examples

```
#STWIN { Hp: @hp %cr Exp: @exp %cr %ansi(red)Tank: @tank}
```
Shows three lines, the last in red.

```
#STWIN + Amazing
```
Adds a line with the word `Amazing` below the existing text.

```
#STWIN off
```
Hides the status window.
