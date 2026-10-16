---
summary: Returns a string without its last characters.
syntax:
  - "%leftback(string, count)"
categories: [String, Extraction]
related: ["%left", "%right", "%rightback", "%len"]
---

`%leftback` returns all of `string` except the last `count` characters. `%leftback(s,n)` and `%rightback(s,n)` put
together make `s`.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text. |
| `count` | How many characters to cut off the end. |

## Details

- Returns what is left. A `count` of 0 gives the whole string; one longer than the text gives an empty string.

## Examples

```
#SHOW %leftback("abcdef", 2)
```
Shows `abcd`.
