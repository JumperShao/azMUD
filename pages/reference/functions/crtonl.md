---
summary: Turns lone carriage returns in text into line breaks.
syntax:
  - "%crtonl(text)"
categories: [String, Conversion]
related: ["%nltocr", "%stripansi"]
---

`%crtonl` converts text that uses a carriage return (CR) alone as its line end to the CR+LF pairs that azMUD and most
text uses. Use it on text from the clipboard or a file made by other programs. [[%nltocr]] does the reverse.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to convert. |

## Details

- Returns the text with every CR that is not already followed by a line feed changed into CR+LF.
- A CR+LF that is already there is left alone, so it is safe to run twice.

## Examples

```
#SHOW %crtonl(%clip())
```
Shows the clipboard text with proper line breaks.
