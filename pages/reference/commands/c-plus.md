---
summary: "Starts copying everything the MUD sends into a window, or into the command line."
syntax:
  - "#C+ [windowname]"
categories: [Display, Windows]
related: ["#C-", "#CAPTURE", "#WINDOW", "#MAKEWINDOW"]
---

`#C+` starts capturing: every line that arrives from the MUD is also sent to the window you name. Stop with [[#C-]].
To copy only a few lines that have already arrived, use [[#CAPTURE]].

## Parameters

| Parameter | Description |
|---|---|
| `windowname` | Optional. The window to copy lines to. It is created if it does not exist. Without a name, the lines are put into the command line. |

## Details

- Lines are still shown in the main window as well.
- Using `#C+` again changes the window the lines go to.
- If you have not named a window, the lines are put in the command line.

## Examples

```
#C+ temp
```
Copies all incoming lines into a window called `temp`.

```
#C-
```
Stops it again.
