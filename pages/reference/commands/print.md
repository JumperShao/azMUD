---
summary: "Shows text on your screen without sending it to the MUD."
syntax:
  - "#PRINT text"
categories: [Display]
related: ["#SAY", "#SHOW", "#ECHO", "#SAYPROMPT", "#SAYADD"]
---

`#PRINT` displays a line of text locally. Nothing goes to the MUD and no trigger fires on the text, so it is safe to use
inside triggers without looping.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to show. A new line is added at the end. Use `%cr` for more lines. |

## Details

- ANSI colour codes, `%ansi(...)` and MXP tags in the text are understood.
- In a trigger the text appears after the line that fired the trigger. Inside a script that was started in a named
  window, it goes to that window.
- Unlike [[#SAY]] and [[#ECHO]], triggers never see `#PRINT`'s text. Use [[#SHOW]] when triggers should see the text as well.

## Examples

```
#PRINT You have @gold coins
```
Shows the number of coins you have.

```
#TRIGGER {Zugg} {#SUB Darker}
#PRINT "Something to do with Zugg."
```
Prints the line without triggering `#SUB`, so it still says `Zugg`.

## Differences from cMUD

None. `#PRINT` was added in cMUD and is not in zMUD.
