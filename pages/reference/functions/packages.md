---
summary: Returns or sets the list of packages enabled for a window.
syntax:
  - "%packages([window [, list]])"
categories: [Misc, Windows]
related: ["%curwin", "#WINDOW"]
---

A package is a module of settings that a window can load. `%packages` returns the packages enabled for a window, and
can replace that list.

## Parameters

| Parameter | Description |
|---|---|
| `window` | Optional. The window to ask about. Without it, the current window is used. |
| `list` | Optional. A list of package names to enable for the window. Without it, the list is only read. |

## Details

- Returns the list of enabled packages (after the change, when you set a list).
- `%packages(%curwin)` and `%packages()` are the same.
- A package has to be loaded before you can enable it.

## Examples

```
#SHOW %packages()
```
Shows the packages enabled for the current window.

```
$templist = %packages(%curwin)
#ADDITEM $templist NewPackage
#CALL %packages(%curwin, $templist)
```
Reads the current packages, adds `NewPackage` and enables the new list.
