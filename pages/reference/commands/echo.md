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
- The text goes to the session window that has the keyboard focus. When that is another session's window, the line is
  shown and triggered there.
- When the script runs for a named window (typed in that window's command line, or run with [[#EXECWIN]]), the text
  goes to that window. Use [[#WINDOW]] to write to a window by name.
- ANSI colour codes, `%ansi(...)` and MXP tags in the text are shown as colours.
- Triggers fire on the text. [[#SHOW]] is the command that treats text as if the MUD had sent it.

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

None.
- A braced value that lists a key or item reference only builds the list: `{X|@t.hp}` is `X|50`. In cMUD 3.34 it also adds the other items to that member, so `t.hp` becomes `50|X` and so does the list. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **{X|@t.hp} changes @t.hp** (`CmudListInPlace`) on, and in a package that runs as cMUD.
