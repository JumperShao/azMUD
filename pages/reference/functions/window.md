---
summary: Returns 1 when a window with that name is open, otherwise 0.
syntax:
  - "%window(name)"
  - "%window(number)"
categories: [Windows, Misc]
related: ["#WINDOW", "#MAKEWINDOW", "#CLOSE", "%names"]
---

`%window` tests whether a window is open. Use it to avoid opening a window twice or to write to a window only when it is
there.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The window's name, or the start of it. |
| `number` | The position of an open window, counting from 1. |

## Details

- Returns `1` when a window is open whose name begins with `name`, whatever the case of the letters, and `0` when none is.
  `%window(Te)` is `1` when a window called `Test` is open.
- It sees this session's own window, the named windows opened by scripts and the other windows the application reports.
- An empty name gives `0`.
- `%window(n)` with a number returns the name of the nth open window (in [[%names]] order), or empty.
- Do not confuse the function `%window(name)` with the variable `%window` (no parentheses), which holds the name of the
  current window.

## Examples

```
#IF (!%window(Chat)) {#WINDOW Chat}
```
Opens the `Chat` window only when it is not open yet.

```
#SHOW %window(Te)
```
Shows `1` when a window whose name starts with `Te` is open.

