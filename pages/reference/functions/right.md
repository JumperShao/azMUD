---
summary: Returns a string without its first characters.
syntax:
  - "%right(string, n)"
categories: [String, Extraction]
related: ["%left", "%rightback", "%leftback", "%copy", "%pos"]
---

`%right` returns what is left of a string after the first `n` characters. It pairs with [[%left]]: `%left(s,n)`
followed by `%right(s,n)` is `s` again. To get the last `n` characters instead, use [[%rightback]].

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text. |
| `n` | How many characters to skip from the left. |

## Details

- Returns the string from character `n+1` to the end.
- A number below 0 skips nothing (the whole string), and one beyond the length gives an empty string.

## Examples

```
#SHOW %right("abcdef", 2)
```
Shows `cdef`.

```
#SHOW %right(@line, %len(@prefix))
```
Removes a prefix of known length from a line.
