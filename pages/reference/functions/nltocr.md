---
summary: Converts the line breaks of a string to single carriage returns.
syntax:
  - "%nltocr(string)"
categories: [String, Conversion]
related: ["%crtonl", "%clip", "#STWIN"]
---

`%nltocr` replaces each line break with a single carriage return character. The Status window wants a carriage return
between lines, so use it to show multi-line text there.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to convert. |

## Details

- A carriage return plus line feed pair and a lone line feed each become one carriage return.
- Returns the converted string. Text without line breaks is returned unchanged.
- [[%crtonl]] does the opposite.

## Examples

```
#STW + %nltocr(%clip())
```
Shows the clipboard text in the Status window, one line per line of the text.
