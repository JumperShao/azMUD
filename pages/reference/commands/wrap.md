---
summary: "Turns word wrap on or off, or wraps lines at a column."
syntax:
  - "#WRAP [column]"
categories: [Display, Settings]
related: ["#FREEZE"]
---

## Parameters

| Parameter | Description |
|---|---|
| `column` | Optional. The column to wrap at. This also turns word wrap on. Without it, word wrap is toggled. |

## Examples

```
#WRAP 80
```
Wraps lines at column 80.

```
#WRAP
```
Switches word wrap on or off.

## Differences from cMUD

- In cMUD, `#WRAP` with no column wraps at the window width. In azMUD it toggles word wrap.
