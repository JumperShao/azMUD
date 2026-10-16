---
summary: Returns a string with its ANSI colour and control codes removed.
syntax:
  - "%stripansi(text)"
categories: [String, Colour]
related: ["%ansi", "%color", "%stripq", "%line"]
---

Text from the MUD can contain ANSI escape codes that set colours and styles. `%stripansi` removes them and leaves
the plain text, which is what you want before comparing, measuring or logging a line.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to clean. |

## Details

- Returns the text with every ANSI escape sequence removed. Text without codes comes back unchanged.

## Examples

```
#SHOW %len(%stripansi(%line(0)))
```
Shows the length of the current line without its colour codes.

## Differences from cMUD

- None.
