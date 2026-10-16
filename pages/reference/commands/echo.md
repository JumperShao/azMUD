---
summary: "Displays text in your window, without sending it to the MUD."
syntax:
  - "#ECHO text"
categories: [Display]
related: ["#SAY", "#SHOW", "#ECHOPROMPT", "#EVALUATE", "#WINDOW"]
---

`#ECHO` shows a line of text locally. The MUD never sees it. Use it for messages from your own scripts.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to show. Variables and functions in it are expanded. It is everything after the command, so braces and quotes are not needed. |

## Details

- Inside a trigger, the echoed line appears just after the line that fired the trigger.
- Text shows in the window the script is running for. If output has been sent to another window with [[#MAKEWINDOW]],
  it goes there.
- Colour codes in the text are shown as colours.
- `#ECHO` can itself fire triggers, unlike [[#SHOW]], which only displays.

## Examples

```
#TRIGGER {The glow fades} {#ECHO {Sanc out in window %window}}
```
Shows a reminder when the spell ends.

```
#ECHO Gold: @gold
```
Shows the value of the variable `gold`.

## Differences from cMUD

- cMUD's help says `#ECHO` shows in the window you are looking at, unlike `#SAY`. In aMUD `#ECHO` and `#SAY` are the
  same command.
