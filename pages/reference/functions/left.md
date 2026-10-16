---
summary: Returns the first characters of a string.
syntax:
  - "%left(string, count)"
categories: [String, Extraction]
related: ["%right", "%leftback", "%rightback", "%copy", "%len"]
---

`%left` returns the leftmost `count` characters of `string`. `%left(s,n)` followed by [[%right|%right(s,n)]] makes `s`
again. To drop characters from the end instead, use [[%leftback]].

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text. |
| `count` | How many characters to keep. |

## Details

- Returns the characters. A `count` of 0 or less gives an empty string; one longer than the text gives all of it.

## Examples

```
#SHOW %left("abcdef", 2)
```
Shows `ab`.
