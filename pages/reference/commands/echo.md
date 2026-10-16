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
- When the script runs for a named window (typed in that window's command line, or run with [[#EXECWIN]]), the text
  goes to that window. Use [[#WINDOW]] to write to a window by name.
- ANSI colour codes, `%ansi(...)` and MXP tags in the text are shown as colours.
- The text is not run through triggers. [[#SHOW]] is the command that treats text as if the MUD had sent it.
- [[#SAY]] and [[#PRINT]] do the same as `#ECHO`.

## Examples

```
#TRIGGER {The glow fades} {#ECHO {Sanc out in window %window}}
```
Shows a reminder, with the window's name, when the spell ends.

```
#ECHO Gold: @gold
```
Shows the value of the variable `gold`.

## Differences from cMUD

- In cMUD, `#ECHO` shows its text in the window you are looking at, while `#SAY` uses the window of the session that ran
  it. In aMUD `#ECHO` and `#SAY` are the same command.
- In cMUD, triggers can fire on `#ECHO` and `#SAY` text. In aMUD they never do; use [[#SHOW]] for text that triggers
  should see.
