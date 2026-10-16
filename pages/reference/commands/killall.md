---
summary: "Deletes all the settings in the current module or window, or in every package."
syntax:
  - "#KILLALL [all]"
categories: [Removing settings, Settings]
related: ["#UNALIAS", "#UNTRIGGER", "#UNKEY", "#UNVAR", "#MODULE", "#CLASS"]
---

`#KILLALL` removes classes, keys, aliases, variables, triggers, buttons, menus and tab words in one go. It cannot be
undone, except by loading your settings again.

## Parameters

| Parameter | Description |
|---|---|
| `all` | Optional. The word `all` removes every setting of every package and module. |

## Details

- Without `all`, it removes the settings of the current module (see [[#MODULE]]). If no module is current, it removes
  the settings of the window, but leaves the modules alone.

## Examples

```
#KILLALL
```
Clears the current module, or the window's own settings.

```
#KILLALL all
```
Clears everything.
