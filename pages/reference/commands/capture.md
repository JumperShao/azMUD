---
summary: "Copies the last lines received into a window, or into the command line."
syntax:
  - "#CAPTURE [number] [windowname]"
categories: [Display, Windows]
related: ["#C+", "#C-", "#WINDOW", "#GAG", "#TRIGGER"]
---

`#CAPTURE` copies lines that have already arrived. It is usually used in a trigger to move a line, such as a tell, out
of the main window.

## Parameters

| Parameter | Description |
|---|---|
| `number` | Optional. How many lines, counting back from the last one. The default is 1, the last line. `-1` captures all the lines held in the buffer. `0` counts as 1. |
| `windowname` | Optional. The window to copy to, created if it does not exist. Without a name, the lines go to the command line. |

## Details

- In a trigger, the line that fired the trigger counts as the last line, so `#CAPTURE` in a trigger copies that line.
- Lines copied to a window keep their colours. A later [[#GAG]] in the same trigger hides the line in the main window
  but not the copy.
- With a number but no window name, the captured lines are put in the command line as plain text, joined by line
  breaks.
- With just a name, one line is captured.

## Examples

```
#CAPTURE
```
Puts the last line into the command line.

```
#TRIGGER {tells you} {#CAPTURE tell;#GAG}
```
Copies each tell into a window called `tell` and hides it from the main window.

## Differences from cMUD

- In cMUD, `0` captures a block of lines ending with a blank line. In azMUD `0` captures one line.
