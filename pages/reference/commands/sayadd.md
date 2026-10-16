---
summary: "Adds text to the end of the current line."
syntax:
  - "#SAYADD text"
categories: [Display]
related: ["#SAY", "#PSUB", "#SUBSTITUTE", "#SAYPROMPT"]
---

`#SAYADD` is [[#SAY]] without starting a new line: the text is added on to the end of the line that a trigger is working on.
Use it to append notes to lines of MUD output.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to add. It can hold ANSI codes and MXP tags. |

## Details

- It needs a line to add to, so use it in a trigger. Outside a trigger, the text is shown as a line of its own.

## Examples

```
#TRIGGER {gold coins} {#SAYADD { <-- loot}}
```
Adds a note after the line that mentions gold.

## Differences from cMUD

None.
