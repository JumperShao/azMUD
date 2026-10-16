---
summary: Returns the last characters of a string.
syntax:
  - "%rightback(string, n)"
categories: [String, Extraction]
related: ["%right", "%left", "%leftback", "%copy"]
---

`%rightback` returns the last `n` characters of a string.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text. |
| `n` | How many characters to return. |

## Details

- Returns the last `n` characters. When `n` is more than the length, the whole string; when it is 0 or less, an empty string.

## Examples

```
#SHOW %rightback("abcdef", 2)
```
Shows `ef`.
