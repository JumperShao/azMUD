---
summary: Returns a line from the screen, counting back from the current one.
syntax:
  - "%line(n)"
categories: [Misc, Extraction]
related: ["%stripansi", "%match"]
---

`%line` gets the text of a line that is on the screen, so a trigger can look at the lines that came before the one
that fired it.

## Parameters

| Parameter | Description |
|---|---|
| `n` | How many lines before the current line. 0 is the current line, 1 the line before it, and so on. |

## Details

- Returns the line's text. The current line is the line that fired the trigger; outside a trigger it is the last
  line shown.
- Returns an empty string when `n` is negative or goes back further than the screen holds.
- This is a function. The predefined variables `%line`, `%line2` and `%line3` are different things.

## Examples

```
#TRIGGER {^You are hungry} {#SHOW The line before: %line(1)}
```
Shows the line that came before the hunger message.
