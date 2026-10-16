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
- The text is not run through triggers. [[#SHOW]] is the command that treats the text as if the MUD had sent it, so
  triggers fire on it.
- [[#PRINT]] and [[#ECHO]] do the same as `#SAY`.

## Examples

```
#SAY You have @gold coins
```
Shows the number of coins you have.

```
#TRIGGER {aura fades} {#SAY SANC IS OUT!!!!;#COLOR red}
```
Shows a warning under the line, and colours the line that fired the trigger red.

```
#TRIGGER {aura fades} {#SAY %ansi(red)SANC IS OUT!!!!}
```
The same, with the colour in the message.

## Differences from cMUD

- In cMUD, triggers can fire on `#SAY` text. In aMUD they never do; use [[#SHOW]] for text that triggers should see.
