---
summary: Returns or sets the text on the clipboard.
syntax:
  - "%clip([text])"
categories: [System, Misc]
related: ["%nltocr", "%stripansi"]
---

`%clip` reads the clipboard, or puts text on it.

## Parameters

| Parameter | Description |
|---|---|
| `text` | Optional. The text to put on the clipboard. Without it the clipboard is only read. |

## Details

- Without an argument, returns the clipboard text, or an empty string if there is none.
- With an argument, puts the text on the clipboard and returns it.
- Needs the azMUD window; a script running without one gets an empty string and a warning.

## Examples

```
#SEND %clip()
```
Sends the clipboard text to the MUD.

```
#CALL %clip(%stripansi(%line(1)))
```
Copies the last line shown, without its colour codes, to the clipboard.
