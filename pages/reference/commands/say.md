---
summary: "Shows text on your screen without sending it to the MUD."
syntax:
  - "#SAY text"
categories: [Display]
related: ["#SHOW", "#PRINT", "#ECHO", "#SAYADD", "#SAYPROMPT", "#SHOWPROMPT"]
---

`#SAY` displays a line of local text: a message from your own script, such as a reminder or a status report. It is not sent
to the MUD.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to show. A new line is added at the end. Use `%cr` for more lines. |

## Details

- The text can hold ANSI colour codes, `%ansi(...)` and MXP tags, which need no escaping: `#SAY <color red>Hello</color>`
  shows `Hello` in red. Text in angle brackets that is not a tag, such as `<notatag>`, is shown as written.
- In a trigger the text appears after the line that fired the trigger. When the script runs for a named window (typed in
  that window's command line, or run with [[#EXECWIN]]), the text goes to that window.
- Triggers fire on the text, as in cMUD; only colour codes and MXP tags in it are interpreted (use [[#SHOW]] for text
  processed as if from the MUD, telnet codes included).
- [[#ECHO]] is the same but shows the text in the window that has the focus; [[#PRINT]]'s text does not fire triggers.

## Examples

```
#SAY You have @gold coins
```
Shows the number of coins you have.

```
#TRIGGER {aura fades} {#SAY SANC IS OUT!!!!;#COLOR red}
```
Shows a warning under the line, and colours the line that fired the trigger red. Triggers fire on the warning text too.

```
#TRIGGER {aura fades} {#SAY %ansi(red)SANC IS OUT!!!!}
```
The same, with the colour in the message.

## Differences from cMUD

None.
- A braced value that lists a key or item reference only builds the list: `{X|@t.hp}` is `X|50`. In cMUD 3.34 it also adds the other items to that member, so `t.hp` becomes `50|X` and so does the list. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **{X|@t.hp} changes @t.hp** (`CmudListInPlace`) on, and in a package that runs as cMUD.
